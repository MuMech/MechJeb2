/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // A headless window: each factory's model setup recorded as a node with no view (SpecRecorders), acted on through its model,
    // synced each frame without allocating, and outlined with no widths. No Unity object is made anywhere here.
    [Collection("SpecKinds")]
    public class SpecRecordersTests
    {
        // USING.md step 6 lists the kinds Draw builds headless: a recorder added or taken off changes that list
        [Fact]
        public void TheDrawnKindsWithARecorderAreTheOnesUsingLists()
        {
            string[] listed = { SpecKinds.Label, SpecKinds.Header, SpecKinds.Paragraph, SpecKinds.Rule, SpecKinds.Row, SpecKinds.Panel, SpecKinds.Box,
                                SpecKinds.Readout, SpecKinds.Button, "Switch", "CheckBox", "Field" };
            Assert.Equal(listed.OrderBy(k => k, StringComparer.Ordinal), SpecKinds.Drawn.Where(SpecRecorders.Has).OrderBy(k => k, StringComparer.Ordinal));
        }

        static WindowSpec Headless(out CommitPath path)
        {
            path = new CommitPath("Test window");
            return new WindowSpec("Test window", path);
        }

        // the values the window's controls edit
        sealed class Values
        {
            public bool On;
            public bool Box;
            public int Mode;
            public string Text = "12";
            public double Speed = 3;
            public float Ratio = 0.5f;
            public int Pick;
            public int Clicks;
            public StatusTone Tone = StatusTone.Warn;
            public string SpeedText => speedText ?? (speedText = Speed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            string speedText;
            public void Nudge(double d)
            {
                Speed += d;
                speedText = null;
            }
        }

        // one node of each kind a headless window records, in a body that can be locked
        static Dictionary<string, SpecNode> Window(WindowSpec spec, Values v, out SpecNode body, out FoldModel fold)
        {
            var n = new Dictionary<string, SpecNode>();
            SpecNode root = spec.Root;
            n["header"] = SpecRecorders.Header(root, "#Header", true);
            body = SpecRecorders.Container(root, SpecKinds.Panel);
            SpecNode row = SpecRecorders.Container(body, SpecKinds.Row);
            n["label"] = SpecRecorders.Label(row, "#Label_on");
            n["switch"] = SpecRecorders.Toggle(row, "Switch", null, () => v.On, x => v.On = x, StyleParts.Switch);
            n["check"] = SpecRecorders.Toggle(body, "CheckBox", "#Box", () => v.Box, x => v.Box = x, StyleParts.CheckBox);
            n["choice"] = SpecRecorders.Choice(body, "Segmented", new[] { "#A", "#B", "#C" }, () => v.Mode, x => v.Mode = x, "#Mode", PartRole.Radio,
                StyleParts.Segment, out _);
            n["stepper"] = SpecRecorders.Stepper(body, () => v.SpeedText, s => v.Speed = double.Parse(s, System.Globalization.CultureInfo.InvariantCulture),
                v.Nudge, () => 1, null, "#Speed", out _);
            n["field"] = SpecRecorders.Field(body, () => v.Text, s => v.Text = s, null, "#Field", null);
            n["number"] = SpecRecorders.Field(body, () => v.Text, s => v.Text = s, null, "#Number", new NumberRange { Min = 0, Max = 100 });
            n["slider"] = SpecRecorders.Slider(body, () => v.Ratio, x => v.Ratio = x, 0, 1, "#Ratio", ScaleKind.Linear, out _);
            n["combo"] = SpecRecorders.Combo(body, () => v.Pick, x => v.Pick = x, () => new[] { "one", "two" }, "#Pick", out _);
            n["button"] = SpecRecorders.Button(body, "#Go", () => v.Clicks++, StyleParts.ButtonPrimary, out _);
            n["readout"] = SpecRecorders.Readout(body, "000.0 m/s", () => v.SpeedText);
            var chars = new CharBuffer();
            chars.Append("42 m");
            n["chars"] = SpecRecorders.Chars(body, "000 m", chars);
            n["badge"] = SpecRecorders.Badge(body, "#Auto");
            n["status"] = SpecRecorders.Status(body, () => v.Tone, out _);
            SpecRecorders.Label(n["status"], "#Status_text");
            n["meter"] = SpecRecorders.Meter(body, "#Fuel", new GaugeModel(() => 0.25));
            n["pips"] = SpecRecorders.Pips(body, new PipsModel(() => v.Speed, () => 5, true) { Label = "#Steps" });
            n["section"] = SpecRecorders.Fold(root, SpecKinds.Section, "#Section", new Disclosure<string>(remembersClosed: true), "Test window/#Section",
                false, out fold);
            n["inside"] = SpecRecorders.Label(n["section"], "#Inside");
            n["grid"] = SpecRecorders.Container(root, SpecKinds.Grid);
            n["rule"] = SpecRecorders.Container(root, SpecKinds.Rule);
            return n;
        }

        [Fact]
        public void EachRecorderMakesItsKindsNodeCompleteWithItsModelAndTargetAndNoView()
        {
            WindowSpec spec = Headless(out CommitPath path);
            Dictionary<string, SpecNode> n = Window(spec, new Values(), out _, out _);
            Assert.True(spec.Headless);
            foreach (KeyValuePair<string, SpecNode> e in n)
            {
                Assert.Null(e.Value.View);
                Assert.True(e.Value.Missing == SpecNeeds.None, e.Key + " lacks " + e.Value.Missing);
            }
            Assert.IsType<ToggleModel>(n["switch"].Model);
            Assert.IsType<ToggleModel>(n["check"].Model);
            Assert.IsType<ChoiceModel>(n["choice"].Model);
            Assert.IsType<StepperModel>(n["stepper"].Model);
            Assert.IsType<TextFieldModel>(n["field"].Model);
            Assert.IsType<NumberModel>(n["number"].Model);
            Assert.IsType<SliderModel>(n["slider"].Model);
            Assert.IsType<ComboModel>(n["combo"].Model);
            Assert.IsType<ButtonModel>(n["button"].Model);
            Assert.IsType<StatusModel>(n["status"].Model);
            Assert.IsType<FoldModel>(n["section"].Model);
            // pips: a model and no target, named by the model's label
            Assert.IsType<PipsModel>(n["pips"].Model);
            Assert.Null(n["pips"].Target);
            Assert.Equal("#Steps", n["pips"].Text);
            // each control is a target on the window's path, of its factory's kind, named by its label
            foreach (string k in new[] { "switch", "check", "choice", "stepper", "field", "number", "slider", "combo" })
            {
                Assert.NotNull(n[k].Target);
                Assert.Same(path, n[k].Target.Path);
                Assert.Same(n[k].Model, n[k].Target.Model);
            }
            Assert.Equal(new[] { "Switch", "CheckBox", "Segmented", "Stepper", "Field", "Field", "Slider", "ComboBox" },
                path.Targets.Select(t => t.Kind).ToArray());
            // a control given no label takes the label right before it in its row, as a drawn one
            Assert.Equal("#Label_on", n["switch"].Target.Label);
            Assert.Equal("#Label_on", n["switch"].Target.Id);
            Assert.Equal("#Box", n["check"].Text);
            // a button named by its key, for the bridge
            Assert.Equal("#Go", n["button"].Name);
            Assert.Equal(StyleParts.ButtonPrimary, n["button"].Part);
            // the section's children go in its body
            Assert.Same(n["section"].Body, n["inside"].Parent);
        }

        [Fact]
        public void ItsControlsActThroughTheirModelsAndCommitOnTheWindowsPath()
        {
            WindowSpec spec = Headless(out CommitPath path);
            var v = new Values();
            Dictionary<string, SpecNode> n = Window(spec, v, out _, out FoldModel fold);
            Assert.Null(ControlActions.Run(n["switch"].Target, "flip", null));
            Assert.True(v.On);
            Assert.Null(ControlActions.Run(n["check"].Target, "flip", null));
            Assert.True(v.Box);
            Assert.Null(ControlActions.Run(n["choice"].Target, "select", new[] { "#C" }));
            Assert.Equal(2, v.Mode);
            Assert.Null(ControlActions.Run(n["stepper"].Target, "increment", null));
            Assert.Equal(4, v.Speed);
            Assert.Null(ControlActions.Run(n["field"].Target, "set", new[] { "34" }));
            Assert.Equal("34", v.Text);
            // the number field writes only a number in its range
            Assert.NotNull(ControlActions.Run(n["number"].Target, "set", new[] { "500" }));
            Assert.Equal("34", v.Text);
            Assert.Null(ControlActions.Run(n["slider"].Target, "set", new[] { "0.75" }));
            Assert.Equal(0.75f, v.Ratio);
            Assert.Null(ControlActions.Run(n["combo"].Target, "select", new[] { "two" }));
            Assert.Equal(1, v.Pick);
            ((ButtonModel)n["button"].Model).Activate(ChangeSource.Agent);
            Assert.Equal(1, v.Clicks);
            Assert.All(path.Targets, t => Assert.True(t.Path.Total > 0));
            Assert.Equal(ChangeSource.Agent, path.Last.Source);
            // a fold opens through its model, and its body shows
            Assert.False(n["inside"].Shown);
            fold.Toggle(ChangeSource.Agent);
            Assert.True(n["inside"].Shown);
        }

        [Fact]
        public void ALockedPartRefusesInputToAllItHoldsAsACanvasGroupWould()
        {
            WindowSpec spec = Headless(out _);
            var v = new Values();
            Dictionary<string, SpecNode> n = Window(spec, v, out SpecNode body, out _);
            bool auto = true;
            body.EnableWhen(() => !auto);
            Assert.NotNull(ControlActions.Run(n["switch"].Target, "flip", null));
            Assert.False(v.On);
            Assert.False(((ButtonModel)n["button"].Model).Enabled);
            Assert.False(((ChoiceModel)n["choice"].Model).Enabled);
            auto = false;
            Assert.Null(ControlActions.Run(n["switch"].Target, "flip", null));
            Assert.True(v.On);
            Assert.True(((ButtonModel)n["button"].Model).Enabled);
        }

        [Fact]
        public void VisibilityIsTheNodesConditionsAndAHeaderHiddenByTheSettingStaysHidden()
        {
            WindowSpec spec = Headless(out _);
            SpecNode shownHeader = SpecRecorders.Header(spec.Root, "#H", true);
            SpecNode hiddenHeader = SpecRecorders.Header(spec.Root, "#H2", false);
            SpecNode panel = SpecRecorders.Container(spec.Root, SpecKinds.Panel);
            SpecNode inside = SpecRecorders.Label(panel, "#In");
            bool show = false;
            panel.AddVisible(() => show);
            Assert.True(shownHeader.Shown);
            Assert.False(hiddenHeader.Shown);
            Assert.False(inside.Shown);
            show = true;
            Assert.True(inside.Shown);
        }

        [Fact]
        public void AControlGivenNoLabelTakesTheTextRightBeforeItAsADrawnWindowDoes()
        {
            WindowSpec spec = Headless(out _);
            SpecRecorders.Header(spec.Root, "#Mode", true);
            SpecNode afterHeader = SpecRecorders.Choice(spec.Root, "Segmented", new[] { "#A", "#B" }, () => 0, _ => { }, null, PartRole.Radio,
                null, out _);
            SpecRecorders.Label(spec.Root, "Speed:");
            SpecNode afterLabel = SpecRecorders.Toggle(spec.Root, "Switch", null, () => false, _ => { }, null);
            SpecRecorders.Container(spec.Root, SpecKinds.Space);
            SpecNode afterSpace = SpecRecorders.Toggle(spec.Root, "Switch", null, () => false, _ => { }, null);
            Assert.Equal("#Mode", afterHeader.Target.Label);
            Assert.Equal("Speed", afterLabel.Target.Label);
            Assert.Null(afterSpace.Target.Label);
        }

        [Fact]
        public void AnInlineEditWritesADraftThatParsesAndRefusesWhileItIsOff()
        {
            WindowSpec spec = Headless(out _);
            string value = "3";
            bool on = true;
            SpecNode n = SpecRecorders.InlineEdit(spec.Root, () => value, s => value = s, s => int.TryParse(s, out _), () => on, s => s.Trim(), "Count");
            Assert.Equal("Field", n.Kind);
            Assert.Equal("InlineEdit", n.Target.Kind);
            Assert.IsType<InlineEditModel>(n.Model);
            Assert.Same(n.Model, n.Target.Model);
            Assert.Equal("Count", n.Target.Label);

            Assert.Null(ControlActions.Run(n.Target, "set", new[] { " 7 " }));
            Assert.Equal("7", value);
            ControlActions.Run(n.Target, "set", new[] { "x" });
            Assert.Equal("7", value);
            on = false;
            spec.Sync();
            ControlActions.Run(n.Target, "set", new[] { "9" });
            Assert.Equal("7", value);
        }

        [Fact]
        public void ATimeFieldIsANodeOnItsModelWhoseSetIsOneCommitAndRefusedWhileItIsOff()
        {
            WindowSpec spec = Headless(out CommitPath path);
            double value = 60;
            bool on = true;
            SpecNode n = SpecRecorders.TimeField(spec.Root, "Lead time", () => value, x => value = x, KspCalendar.Kerbin, TimeFieldMode.Duration, true,
                out TimeFieldModel model);
            Assert.Equal("TimeField", n.Kind);
            Assert.Equal("TimeField", n.Target.Kind);
            Assert.Equal(StyleParts.Field, n.Part);
            Assert.Same(model, n.Model);
            Assert.Same(model, n.Target.Model);
            Assert.Equal("Lead time", n.Target.Label);
            Assert.True(model.AllowNone);
            Assert.Equal(SpecNeeds.None, n.Missing);
            int commits = 0;
            path.Committed += _ => commits++;
            Assert.Null(ControlActions.Run(n.Target, "set", new[] { "1:00:05" }));
            Assert.Equal(3605, value);
            Assert.Equal(1, commits);
            n.EnableWhen(() => on);
            on = false;
            spec.Sync();
            ControlActions.Run(n.Target, "set", new[] { "10" });
            Assert.Equal(3605, value);
        }

        [Fact]
        public void AWidgetOfItsOwnIsACustomNodeOnItsModelWithNoTarget()
        {
            WindowSpec spec = Headless(out _);
            var split = new SplitButtonModel(new[] { MenuEntry.Item("Go", _ => { }) }) { Label = "Do" };
            SpecNode n = SpecRecorders.Custom(spec.Root, split, "Do");
            Assert.Equal(SpecKinds.Custom, n.Kind);
            Assert.Same(split, n.Model);
            Assert.Equal("Do", n.Text);
            Assert.Null(n.Target);
            Assert.Same(n, spec.Find(split));
            Assert.Throws<ArgumentNullException>(() => SpecRecorders.Custom(spec.Root, null, null));
            Assert.Single(spec.Root.Children);
        }

        [Fact]
        public void ABreadcrumbIsACustomNodeWhosePartsFollowItsEnabledFunctionEachFrame()
        {
            WindowSpec spec = Headless(out _);
            bool on = true;
            var path = new BreadcrumbModel(4, () => on);
            path.SetPath(new[] { "a", "b" });
            SpecNode n = SpecRecorders.Breadcrumb(spec.Root, path);
            Assert.Equal(SpecKinds.Custom, n.Kind);
            Assert.Same(path, n.Model);
            Assert.Null(n.Text);
            spec.Sync();
            int version = path.PartsVersion;
            spec.Sync();
            Assert.Equal(version, path.PartsVersion);
            on = false;
            spec.Sync();
            Assert.NotEqual(version, path.PartsVersion);
        }

        [Fact]
        public void ARangeSliderIsANodeOnItsModelNamedByTheLabelBeforeItAndRefusedWhileItIsOff()
        {
            WindowSpec spec = Headless(out _);
            var value = new FloatRange(2, 8);
            bool given = true, node = true;
            SpecRecorders.Label(spec.Root, "Altitude:");
            SpecNode n = SpecRecorders.RangeSlider(spec.Root, () => value, r => value = r, 0, 10, 1, 2, null, ScaleKind.Linear, () => given, out RangeSliderModel model);
            Assert.Equal("RangeSlider", n.Kind);
            Assert.Equal("RangeSlider", n.Target.Kind);
            Assert.Equal(StyleParts.RangeSlider, n.Part);
            Assert.Same(model, n.Model);
            Assert.Same(model, n.Target.Model);
            Assert.Equal("Altitude", n.Target.Label);
            Assert.Equal(SpecNeeds.None, n.Missing);
            Assert.True(model.SetThumb(0, 3, ChangeSource.Pointer));
            Assert.Equal(3, value.Low);
            n.EnableWhen(() => node);
            node = false;
            Assert.False(model.SetThumb(0, 4, ChangeSource.Pointer));
            node = true;
            given = false;
            Assert.False(model.SetThumb(0, 4, ChangeSource.Pointer));
            Assert.Equal(3, value.Low);
        }

        [Fact]
        public void ATableIsItsModelsNodeNamedByItsLabel()
        {
            WindowSpec spec = Headless(out _);
            var m = new TableModel(() => 2, (int row, int key, CharBuffer into, ref string unit) => into.AppendInt(row)) { Label = "Stages" };
            SpecNode n = SpecRecorders.Table(spec.Root, m);
            Assert.Equal(SpecKinds.Table, n.Kind);
            Assert.Same(m, n.Model);
            Assert.Equal("Stages", n.Text);
            Assert.Throws<ArgumentNullException>(() => SpecRecorders.Table(spec.Root, null));
        }

        [Fact]
        public void AShortcutsKeyIsAFieldOnItsModelWhoseSetIsOneCommit()
        {
            WindowSpec spec = Headless(out CommitPath path);
            var actions = new ActionRegistry();
            actions.Add(new UiAction("window:Ascent", UiActionKind.ToggleWindow, () => "Ascent Guidance", () => { }));
            var map = new ShortcutMap(actions, () => false, () => false);
            var key = new ShortcutKeyModel(map, "window:Ascent", k => k == 121 ? "Y" : k == ShortcutKeys.RightControl ? "RightControl" : k.ToString(),
                s => s == "Y" ? 121 : s == "RightControl" ? ShortcutKeys.RightControl : -1);
            SpecNode n = SpecRecorders.ShortcutKey(spec.Root, key, "Ascent Guidance");
            Assert.Equal("Field", n.Kind);
            Assert.Equal("ShortcutKey", n.Target.Kind);
            Assert.Same(key, n.Model);
            Assert.Equal("Ascent Guidance", n.Target.Label);
            int commits = 0;
            path.Committed += _ => commits++;
            Assert.Null(ControlActions.Run(n.Target, "set", new[] { "RightControl+Y" }));
            Assert.Equal("RightControl+Y", key.Text);
            Assert.Equal(1, commits);
        }

        [Fact]
        public void ItsSyncsRunInOrderAndOneThatThrowsIsReportedOnceWhileTheOthersRun()
        {
            WindowSpec spec = Headless(out _);
            var ran = new List<int>();
            var failures = new List<Exception>();
            spec.SyncFailed += failures.Add;
            spec.AddSync(() => ran.Add(1));
            spec.AddSync(() => throw new InvalidOperationException("broken"));
            spec.AddSync(() => ran.Add(3));
            spec.Sync();
            spec.Sync();
            Assert.Equal(new[] { 1, 3, 1, 3 }, ran);
            Assert.Single(failures);
        }

        [Fact]
        public void TheWindowsPerFrameSyncAllocatesNothing()
        {
            WindowSpec spec = Headless(out _);
            var v = new Values();
            Dictionary<string, SpecNode> n = Window(spec, v, out _, out _);
            Assert.True(spec.SyncCount >= 10);
            spec.Sync();
            AssertionExtensions.ShouldNotAllocate(() => spec.Sync());
            // the models follow the values the syncs read
            v.On = true;
            v.Nudge(-1.5);
            spec.Sync();
            Assert.True(((ToggleModel)n["switch"].Model).On);
            Assert.Equal(1.5, ((PipsModel)n["pips"].Model).Value);
            Assert.Equal(5, ((PipsModel)n["pips"].Model).Count);
        }

        [Fact]
        public void AFactoryWithNoHeadlessFormNamesItselfInItsError()
        {
            NotSupportedException e = SpecRecorders.Unsupported("ScrollList");
            Assert.Contains("ScrollList", e.Message);
            Assert.Contains("headless", e.Message);
        }

        [Fact]
        public void ADrawnNodesRecorderSetsUpKodeKitsOwnKindsAndAModsKindIsRegistered()
        {
            WindowSpec spec = Headless(out CommitPath path);
            bool on = false;
            SpecNode sw = spec.Root.Add("Switch");
            sw.Model = ValueBinding.Of(() => on, x => on = x);
            sw.Text = "#Lights";
            SpecRecorders.Of("Switch")(sw);
            Assert.IsType<ToggleModel>(sw.Model);
            Assert.Equal("#Lights", sw.Target.Id);
            Assert.Null(ControlActions.Run(sw.Target, "flip", null));
            Assert.True(on);
            Assert.Same(path, sw.Target.Path);

            Assert.Throws<ArgumentException>(() => SpecRecorders.Register(SpecKinds.Label, SpecNeeds.None, SpecRecorders.Plain));
            const string kind = "TestDial";
            try
            {
                SpecRecorders.Register(kind, SpecNeeds.Model, node => node.Part = "dial");
                Assert.True(SpecRecorders.Has(kind));
                SpecNode dial = spec.Root.Add(kind);
                dial.Model = new object();
                SpecRecorders.Of(kind)(dial);
                Assert.Equal("dial", dial.Part);
            }
            finally
            {
                SpecRecorders.Unregister(kind);
            }
            Assert.False(SpecRecorders.Has(kind));
        }

        // the bridge's outline of a headless window: its nodes in order, controls by their refs, and no widths (there is no layout)
        sealed class Json : IOutlineWriter
        {
            readonly StringBuilder sb = new StringBuilder();
            public void Value(string s) => sb.Append('"').Append(s).Append("\",");
            public void OpenObject() => sb.Append('{');
            public void CloseObject() => sb.Append("},");
            public void OpenArray(string name) => sb.Append(name == null ? "[" : "\"" + name + "\":[");
            public void CloseArray() => sb.Append("],");
            public void Prop(string name, string value) => sb.Append('"').Append(name).Append("\":\"").Append(value).Append("\",");
            public void Prop(string name, bool value) => sb.Append('"').Append(name).Append("\":").Append(value ? "true," : "false,");
            public void Prop(string name, int value) => sb.Append('"').Append(name).Append("\":").Append(value).Append(',');
            public override string ToString() => sb.ToString();
        }

        sealed class NoView : IOutlineSource
        {
            public string TextOf(SpecNode n) => n.Value != null ? n.Value() : n.Text;
            public bool Shown(SpecNode n) => true;
            public void Look(IOutlineWriter j, SpecNode n) => SpecOutline.WriteLook(j, n);
        }

        [Fact]
        public void ItsOutlineIsWrittenFromItsNodesWithNoWidths()
        {
            WindowSpec spec = Headless(out _);
            Dictionary<string, SpecNode> n = Window(spec, new Values(), out _, out _);
            var o = new SpecOutline();
            int i = 0;
            foreach (SpecNode node in spec.Root.Descendants())
                if (node.Target != null || node.Model is ButtonModel || node.Model is FoldModel)
                    o.Anchor(node, "w1.c" + i++);
            var j = new Json();
            j.OpenObject();
            o.Write(j, spec.Root, null, new NoView());
            j.CloseObject();
            string json = j.ToString();
            Assert.Contains("\"layout\":[", json);
            Assert.Contains("\"text\":\"#Label_on\"", json);
            Assert.Contains("\"text\":\"42 m\"", json);
            Assert.Contains("\"fold\":\"w1.", json);
            Assert.DoesNotContain("width", json);
            // every control is placed once, by its ref
            for (int k = 0; k < i; k++) Assert.Equal(1, CountOf(json, "\"w1.c" + k + "\""));
            Assert.NotNull(n["section"]);
        }

        [Fact]
        public void ASplitsNodeHoldsItsModelWhichIsOffWhileTheNodeOrItsCallerIs()
        {
            WindowSpec spec = Headless(out _);
            bool on = true, group = true;
            SpecNode panel = SpecRecorders.Container(spec.Root, SpecKinds.Panel);
            panel.EnableWhen(() => group);
            SpecNode n = SpecRecorders.Split(panel, 3, true, "id", null, null, () => on, out SplitModel model);
            Assert.Equal(SpecKinds.Split, n.Kind);
            Assert.Same(model, n.Model);
            Assert.Equal(3, model.PanelCount);
            Assert.True(model.Enabled);
            on = false;
            Assert.False(model.Enabled);
            on = true;
            group = false;
            Assert.False(model.Enabled);
        }

        [Fact]
        public void ASectionsSummaryIsAReadOutBesideItsBodyReadWhileItIsFolded()
        {
            WindowSpec spec = Headless(out _);
            SpecNode n = SpecRecorders.Fold(spec.Root, SpecKinds.Section, "#Sec", new Disclosure<string>(), "w/#Sec", false, out FoldModel fold, () => "3 fairings");
            Assert.Equal(new[] { SpecKinds.Panel, SpecKinds.Readout }, new[] { n.Children[0].Kind, n.Children[1].Kind });
            Assert.Same(n.Children[0], n.Body);
            Assert.False(n.Body.Shown);
            Assert.True(n.Children[1].Shown);
            Assert.Equal("3 fairings", n.Children[1].Value());
            fold.Open(ChangeSource.Agent);
            Assert.True(n.Body.Shown);
        }

        [Fact]
        public void ADrawnSectionsSummaryComesBeforeItsBodyAsItsHeaderIsDrawnFirst()
        {
            WindowSpec spec = Headless(out _);
            SpecNode n = SpecRecorders.Fold(spec.Root, SpecKinds.Section, "#Sec", new Disclosure<string>(), "w/#Sec", true, out _, () => "3 fairings");
            SpecNode inBody = n.Body.Add(SpecKinds.Readout);
            SpecNode summary = SpecRecorders.HeaderSummary(n);
            Assert.Equal(new[] { summary, n.Body }, n.Children);
            Assert.Equal("3 fairings", summary.Value());
            Assert.Same(n.Body, inBody.Parent);
            // a section with no summary has none, whatever its body holds
            SpecNode plain = SpecRecorders.Fold(spec.Root, SpecKinds.Section, "#B", new Disclosure<string>(), "w/#B", true, out _);
            plain.Body.Add(SpecKinds.Readout);
            Assert.Null(SpecRecorders.HeaderSummary(plain));
            Assert.Equal(new[] { plain.Body }, plain.Children);
        }

        [Fact]
        public void AMasterDetailsListIsAChoiceOfOptionsWhoseCommitIsNoEditToSave()
        {
            WindowSpec spec = Headless(out CommitPath path);
            int picked = -1;
            string[] names = { "Circularize", "Hohmann" };
            SpecNode n = SpecRecorders.MasterList(spec.Root, names.Length, i => names[i], () => picked, v => picked = v, "Operations", out ChoiceModel model);
            Assert.Equal("MasterDetail", n.Kind);
            Assert.Same(model, n.Model);
            Assert.Contains(n.Target, path.Targets);
            Assert.Same(model, n.Target.Model);
            Assert.False(n.Target.Persist);
            Assert.Equal("Operations", n.Target.Label);
            Assert.Equal(names, model.ItemLabels);
            Assert.Equal(PartRole.Option, model.ItemRole);
            Assert.Equal(StyleParts.ListRow, model.ItemStyle);
            Assert.Equal(SpecNeeds.None, n.Missing);
            // nothing is chosen at first; a pick goes through the target
            Assert.False(model.IsOn(0));
            model.Select(1, ChangeSource.Agent);
            Assert.Equal(1, picked);
            // changed elsewhere: the model follows at the window's next update
            picked = 0;
            spec.Sync();
            Assert.True(model.IsOn(0));
            // a disabled node takes no pick
            n.EnableWhen(() => false);
            model.Select(1, ChangeSource.Agent);
            Assert.Equal(0, picked);
        }

        [Fact]
        public void ACanvasNodeHoldsTheModelItIsDrawnFrom()
        {
            WindowSpec spec = Headless(out _);
            var view = new ViewportModel(0, 100, 10);
            SpecNode graph = SpecRecorders.Canvas(spec.Root, view);
            Assert.Equal(SpecKinds.Canvas, graph.Kind);
            Assert.Same(view, graph.Model);
            Assert.Null(graph.Part);
            Assert.Null(graph.Text);
            Assert.Same(spec.Root, graph.Parent);
            Assert.Equal(SpecNeeds.None, graph.Missing);
            var nodes = new CanvasModel(new CanvasNode[0], new CanvasLink[0], null, null, null, null);
            Assert.Equal(StyleParts.CanvasArea, SpecRecorders.Canvas(spec.Root, nodes, StyleParts.CanvasArea).Part);
            // a canvas is drawn from its model: none is an error, not an empty picture
            Assert.Throws<ArgumentNullException>(() => SpecRecorders.Canvas(spec.Root, null));
            Assert.Equal(2, spec.Root.Children.Count);
        }

        [Fact]
        public void AFormsNodeHoldsItsModelAndItsTargetNamedByItsLabel()
        {
            WindowSpec spec = Headless(out CommitPath path);
            SpecNode n = SpecRecorders.Form(spec.Root, "#Form", out FormModel model);
            Assert.Equal("Form", n.Kind);
            Assert.Same(model, n.Model);
            Assert.Same(model.Target, n.Target);
            Assert.Contains(model.Target, path.Targets);
            Assert.Equal("#Form", n.Text);
            Assert.Equal("#Form", model.Target.Label);
            Assert.Equal(SpecNeeds.None, n.Missing);
        }

        [Fact]
        public void DrawInAHeadlessWindowRecordsTheNodeThroughItsKindsRecorder()
        {
            WindowSpec spec = Headless(out _);
            int clicks = 0;
            SpecNode b = SpecRecorders.Draw(spec.Root, SpecKinds.Button, (Action)(() => clicks++), "#Go", null, null);
            Assert.Equal(SpecKinds.Button, b.Kind);
            Assert.Null(b.View);
            Assert.IsType<ButtonModel>(b.Model);
            ((ButtonModel)b.Model).Activate(ChangeSource.Agent);
            Assert.Equal(1, clicks);
            SpecNode r = SpecRecorders.Draw(spec.Root, SpecKinds.Readout, null, null, null, () => "42");
            Assert.Equal("42", r.Value());
        }

        [Fact]
        public void DrawOfAKindWithNoRecorderIsUnsupportedAndLeavesNoNode()
        {
            WindowSpec spec = Headless(out _);
            int before = spec.Root.Children.Count;
            Assert.Throws<NotSupportedException>(() => SpecRecorders.Draw(spec.Root, "NoSuchKind", null, null, null, null));
            // a recorder that throws takes its node out again
            Assert.Throws<ArgumentException>(() => SpecRecorders.Draw(spec.Root, SpecKinds.Readout, null, null, null, null));
            Assert.Equal(before, spec.Root.Children.Count);
        }

        static int CountOf(string s, string part)
        {
            int count = 0;
            for (int at = s.IndexOf(part, StringComparison.Ordinal); at >= 0; at = s.IndexOf(part, at + 1, StringComparison.Ordinal)) count++;
            return count;
        }
    }
}
