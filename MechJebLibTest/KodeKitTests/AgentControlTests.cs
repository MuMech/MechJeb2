/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// The agent surface each model declares (<see cref="IAgentControl"/>): what <see cref="ControlInfo.Of(CommitTarget)"/> and
    /// <see cref="ControlActions.Run"/> ask, model by model, and a model of another mod joining the bridge through it.
    /// </summary>
    [Collection("SpecKinds")]
    public class AgentControlTests
    {
        private static CommitPath Path() => new CommitPath("Window", () => 0);

        private static ControlInfo Read(IAgentControl m, CommitTarget t = null)
        {
            var info = new ControlInfo();
            m.Read(t, info);
            return info;
        }

        // ---- every model the bridge's switches knew declares itself ----

        [Fact]
        public void EveryModelTheBridgeListsDeclaresItsAgentSurface()
        {
            Type[] models =
            {
                typeof(ToggleModel), typeof(Switch3Model), typeof(ChoiceModel), typeof(StepperModel), typeof(NumberModel), typeof(TextFieldModel),
                typeof(InlineEditModel), typeof(TimeFieldModel), typeof(ComboModel), typeof(ToggleGroupModel), typeof(SliderModel),
                typeof(RangeSliderModel), typeof(ColorModel), typeof(FormModel), typeof(ListEdits), typeof(ButtonModel), typeof(FoldModel),
                typeof(GaugeModel), typeof(PipsModel), typeof(TableModel), typeof(SplitModel), typeof(ScrollAreaModel), typeof(CanvasModel),
                typeof(DialogModel), typeof(OrbitModel)
            };
            var missing = new List<string>();
            foreach (Type t in models)
                if (!typeof(IAgentControl).IsAssignableFrom(t)) missing.Add(t.Name);
            Assert.True(missing.Count == 0, "models without an agent surface: " + string.Join(", ", missing));
        }

        // ---- the value models: their Read is what ControlInfo.Of lists, their Run what ControlActions.Run does ----

        [Fact]
        public void AToggleSaysItsKindWithNoTargetAndFlipsAsAClick()
        {
            bool on = false;
            var m = new ToggleModel(ToggleKind.CheckBox, () => on, (v, s) => on = v) { Label = "Stages" };
            IAgentControl a = m;
            Assert.Equal("checkbox", a.Kind(null));
            ControlInfo info = Read(m);
            Assert.Equal("false", info.Value);
            Assert.Equal(new[] { "flip", "set" }, info.Actions);
            Assert.True(a.Run(null, "flip", new string[0], ChangeSource.Agent, out string refusal));
            Assert.Null(refusal);
            Assert.True(on);
            // an action it doesn't take is the caller's to answer
            Assert.False(a.Run(null, "nudge", new string[0], ChangeSource.Agent, out _));
        }

        [Fact]
        public void AThreeWaySwitchSelectsAPositionByItsName()
        {
            int v = 0;
            IAgentControl a = new Switch3Model(new[] { "Off", "Auto", "On" }, () => v, (x, s) => v = x);
            Assert.True(a.Run(null, "select", new[] { "on" }, ChangeSource.Agent, out string refusal));
            Assert.Null(refusal);
            Assert.Equal(2, v);
            Assert.True(a.Run(null, "select", new[] { "Never" }, ChangeSource.Agent, out refusal));
            Assert.StartsWith("no item \"Never\"", refusal);
        }

        [Fact]
        public void AComboDrawnAsArrowsListsNextAndPreviousWhichStepItWithReasonStep()
        {
            CommitPath p = Path();
            int v = 0;
            CommitTarget<int> t = p.Target("ComboBox", () => v, x => v = x);
            var m = new ComboModel(() => v, t.Set);
            m.SetItems(new[] { "a", "b", "c" });
            t.Model = m;
            Assert.Equal(new[] { "select" }, ControlInfo.Of(t).Actions);
            Assert.Equal("no action \"next\" on combo \"\"; it has select", ControlActions.Run(t, "next", null));

            m.Arrows = true;
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("combo", c.Kind);
            Assert.Equal(new[] { "a", "b", "c" }, c.Items);
            Assert.Equal(new[] { "select", "next", "previous" }, c.Actions);
            Assert.Null(ControlActions.Run(t, "previous", null));
            Assert.Equal(2, v);
            Assert.Equal(ChangeReason.Step, p.Last.Reason);
            Assert.Equal(ChangeSource.Agent, p.Last.Source);
            Assert.Null(ControlActions.Run(t, "next", null));
            Assert.Equal(0, v);
            Assert.Null(ControlActions.Run(t, "select", new[] { "b" }));
            Assert.Equal(1, v);
        }

        [Fact]
        public void AComboOfChipsOrAFreeTextDrawnAsArrowsHasNoNextOrPrevious()
        {
            int v = 0;
            var chips = new ComboModel(() => v, (x, s) => v = x) { MultiSelect = true, Arrows = true };
            Assert.Equal(new[] { "select" }, Read(chips).Actions);
            Assert.False(((IAgentControl)chips).Run(null, "next", new string[0], ChangeSource.Agent, out _));
            var typed = new ComboModel(() => v, (x, s) => v = x) { FreeText = true, Arrows = true };
            Assert.Equal(new[] { "select", "set" }, Read(typed).Actions);
            Assert.False(((IAgentControl)typed).Run(null, "previous", new string[0], ChangeSource.Agent, out _));
        }

        [Fact]
        public void ADisabledComboDrawnAsArrowsRefusesNextAndCallsNothing()
        {
            int v = 1, calls = 0;
            var m = new ComboModel(() => v, (x, s) =>
            {
                calls++;
                v = x;
            }) { Arrows = true, EnabledWhen = () => false };
            m.SetItems(new[] { "a", "b", "c" });
            Assert.True(((IAgentControl)m).Run(null, "next", new string[0], ChangeSource.Agent, out string refusal));
            Assert.Equal("refused", refusal);
            Assert.Equal(0, calls);
            Assert.Equal(1, v);
        }

        [Fact]
        public void AChoiceOnAnArrowSelectorIsACycleWhoseSelectTakesOnlyAnIndexWithinItsCount()
        {
            CommitPath p = Path();
            int v = 0;
            CommitTarget<int> t = p.Target("ArrowSelector", () => v, x => v = x);
            t.Model = new ChoiceModel(3, () => v, x => v = x) { ItemLabels = new[] { "a", "b", "c" }, Listing = ChoiceListing.Cycle };
            Assert.Equal("cycle", ControlInfo.KindOf(t));
            ControlInfo c = ControlInfo.Of(t);
            Assert.Null(c.Items);
            Assert.Equal(new[] { "select", "next", "previous" }, c.Actions);
            Assert.Equal("no item #5 (3 items)", ControlActions.Run(t, "select", new[] { "#5" }));
            Assert.Null(ControlActions.Run(t, "select", new[] { "#2" }));
            Assert.Equal(2, v);
        }

        [Fact]
        public void ANumberFieldGivesItsBoundsAsTheRangeAndKeepsThatText()
        {
            string text = "5";
            var m = new NumberModel(() => text, (s, src) => text = s) { Min = 0, Max = 10, Label = "Lead" };
            ControlInfo first = Read(m);
            Assert.Equal("number", first.Kind);
            Assert.Equal("0..10", first.Range);
            Assert.Equal(new[] { "set" }, first.Actions);
            // read again with the same bounds: the same string, made once
            Assert.Same(first.Range, Read(m).Range);
            m.Max = 20;
            Assert.Equal("0..20", Read(m).Range);
            Assert.True(((IAgentControl)m).Run(null, "nudge", new string[0], ChangeSource.Agent, out string refusal));
            Assert.Equal("the field has no step", refusal);
        }

        [Fact]
        public void ATargetsRangeAndInvalidComeFromItsModel()
        {
            CommitPath p = Path();
            float v = 0.5f;
            CommitTarget<float> t = p.Target("Slider", () => v, x => v = x);
            t.Model = new SliderModel(() => v, (x, src) => v = x, 0, 2);
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("0..2", c.Range);
            Assert.False(c.Invalid);
            Assert.Null(ControlActions.Run(t, "set", new[] { "1.5" }));
            Assert.Equal(1.5f, v);
        }

        [Fact]
        public void AnInlineEditIsInlineAndAFieldIsText()
        {
            string s = "x";
            Assert.Equal("inline", ((IAgentControl)new InlineEditModel(() => s, (x, src) => s = x)).Kind(null));
            Assert.Equal("text", ((IAgentControl)new TextFieldModel(() => s, (x, src) => s = x, TextCommit.AsTyped)).Kind(null));
        }

        [Fact]
        public void AListWithNoReorderLeavesMoveToTheCallerWhichRefusesIt()
        {
            CommitPath p = Path();
            CommitTarget<int> t = p.Target("ItemList", () => 0, x => { });
            t.Model = new ListEdits { Count = () => 2, Label = i => "row " + i };
            Assert.False(((IAgentControl)t.Model).Run(t, "move", new[] { "#0", "1" }, ChangeSource.Agent, out _));
            Assert.Equal("items has no action \"move\"", ControlActions.Run(t, "move", new[] { "#0", "1" }));
            Assert.Equal("the list has no selection", ControlActions.Run(t, "select", new[] { "#0" }));
        }

        // ---- the models listed with no commit target ----

        [Fact]
        public void ATableListsItsVisibleHeadersAndRowsAndHidesAColumn()
        {
            var shown = new[] { true, true };
            var m = new TableModel(() => 2, (int row, int key, CharBuffer into, ref string unit) => into.AppendInt(row * 10 + key)) { Label = "Stages" }
                .WithColumnState(k => shown[k], null)
                .WithHide((k, source) => shown[k] = false);
            m.AddColumn(0, "A");
            m.AddColumn(1, "B");
            m.Sync();
            ControlInfo info = Read(m);
            Assert.Equal("table", info.Kind);
            Assert.Equal("Stages", info.Label);
            Assert.Equal(new[] { "A", "B" }, info.Items);
            Assert.Equal("0\t1\n10\t11", info.Value);
            Assert.Equal("select", info.Actions[0]);
            IAgentControl a = m;
            Assert.True(a.Run(null, "hide", new[] { "b" }, ChangeSource.Agent, out string refusal));
            Assert.Null(refusal);
            Assert.Equal(new[] { "A" }, Read(m).Items);
            a.Run(null, "hide", new[] { "Z" }, ChangeSource.Agent, out refusal);
            Assert.Equal("no visible column \"Z\"", refusal);
            // fit measures the drawn cells: the grid's act, not the model's
            a.Run(null, "resize", new[] { "A", "fit" }, ChangeSource.Agent, out refusal);
            Assert.NotNull(refusal);
            // an unknown action names the table's actions, with or without arguments
            a.Run(null, "bogus", new string[0], ChangeSource.Agent, out refusal);
            Assert.Equal("a table takes select, hide, sort or resize", refusal);
            a.Run(null, "select", new string[0], ChangeSource.Agent, out refusal);
            Assert.Equal("select takes a row number", refusal);
        }

        [Fact]
        public void ASplitRefusesASizeWithoutItsPanelAndUnits()
        {
            IAgentControl a = new SplitModel(2, true) { Label = "Panels" };
            Assert.Equal("split", Read(a).Kind);
            Assert.Equal(new[] { "size", "collapse" }, Read(a).Actions);
            a.Run(null, "size", new[] { "0" }, ChangeSource.Agent, out string refusal);
            Assert.Equal("size takes a panel number and a size in canvas units", refusal);
            a.Run(null, "spin", new string[0], ChangeSource.Agent, out refusal);
            Assert.Equal("a split takes size or collapse", refusal);
        }

        [Fact]
        public void AFoldingHeaderExpandsAndCollapsesAsTheAgent()
        {
            var fold = new FoldModel(new Disclosure<string>(remembersClosed: true), "w/agent", false);
            IAgentControl a = fold;
            Assert.Equal("closed", Read(a).Value);
            Assert.True(a.Run(null, "expand", new string[0], ChangeSource.Agent, out string refusal));
            Assert.Null(refusal);
            Assert.True(fold.IsOpen);
            a.Run(null, "expand", new string[0], ChangeSource.Agent, out refusal);
            Assert.True(fold.IsOpen);
            a.Run(null, "spin", new string[0], ChangeSource.Agent, out refusal);
            Assert.Equal("a header takes expand, collapse or toggle", refusal);
        }

        [Fact]
        public void AButtonIsPressedThroughItsModel()
        {
            int ran = 0;
            IAgentControl a = new ButtonModel(() => ran++, null, () => "<b>Engage</b>");
            ControlInfo info = Read(a);
            Assert.Equal("button", info.Kind);
            Assert.Equal("Engage", info.Label);
            Assert.Equal(new[] { "press" }, info.Actions);
            a.Run(null, "press", new string[0], ChangeSource.Agent, out string refusal);
            Assert.Null(refusal);
            Assert.Equal(1, ran);
            a.Run(null, "click", new string[0], ChangeSource.Agent, out refusal);
            Assert.Equal("a button takes press", refusal);
        }

        [Fact]
        public void AButtonSaysItsShownTextAndBusyWhilePendingAndHeadsNoSection()
        {
            bool pending = false;
            var m = new ButtonModel(() => { }, null, () => "Warp") { Pending = () => pending };
            IAgentNode n = m;
            Assert.Equal("Warp", n.ShownText);
            Assert.Null(n.Open);
            Assert.False(Read(m).Busy);
            pending = true;
            Assert.True(Read(m).Busy);
            // a fold's text is its node's, its state its own
            var fold = new FoldModel(new Disclosure<string>(remembersClosed: true), "w/x", false);
            Assert.Null(((IAgentNode)fold).ShownText);
            Assert.False(((IAgentNode)fold).Open);
        }

        [Fact]
        public void AMeterTakesTheLabelItsNodeGivesOverItsOwn()
        {
            IAgentControl g = new GaugeModel(() => double.NaN) { Label = "Own" };
            var into = new ControlInfo();
            into.Clear();
            into.Label = "Node's";
            g.Read(null, into);
            Assert.Equal("Node's", into.Label);
            Assert.StartsWith("Node's", into.Value);
            Assert.Equal("Own", Read(g).Label);
        }

        [Fact]
        public void ANumberFieldSaysWhyItRefusesAText()
        {
            string text = "5";
            IAgentField f = new NumberModel(() => text, (s, src) => text = s) { Min = 0, Max = 10 };
            Assert.Equal("the field does not accept \"12\": above its maximum 10", f.RefusalOf("12"));
            Assert.Equal("the field does not accept \"x\"", f.RefusalOf("x"));
        }

        [Fact]
        public void AChoiceIsACycleOrAGridByItsListingNotByItsTargetsWidgetName()
        {
            CommitPath p = Path();
            int v = 1;
            CommitTarget<int> t = p.Target("ModPicker", () => v, x => v = x);
            var m = new ChoiceModel(3, () => v, x => v = x) { ItemLabels = new[] { "a", "b", "c" }, Listing = ChoiceListing.Grid };
            t.Model = m;
            Assert.Equal("grid", ControlInfo.KindOf(t));
            Assert.Equal(new[] { "select" }, ControlInfo.Of(t).Actions);
            Assert.Null(ControlInfo.Of(t).Items);
            m.Listing = ChoiceListing.Entries;
            CommitTarget<int> arrows = p.Target("ArrowSelector", () => v, x => v = x);
            arrows.Model = m;
            Assert.Equal("choice", ControlInfo.KindOf(arrows));
            Assert.Equal("b", ControlInfo.Of(arrows).Value);
        }

        [Fact]
        public void ATargetWithNoModelIsListedByItsWidgetKindWithNoActions()
        {
            CommitPath p = Path();
            bool on = true;
            CommitTarget<bool> t = p.Target("ModLamp", () => on, x => on = x);
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("modlamp", c.Kind);
            Assert.Equal("modlamp", ControlInfo.KindOf(t));
            Assert.Equal("true", c.Value);
            Assert.Empty(c.Actions);
        }

        [Fact]
        public void AMeterAndPipsAreReadOnly()
        {
            IAgentControl g = new GaugeModel(() => double.NaN) { Label = "Acceleration" };
            Assert.Equal("meter", Read(g).Kind);
            g.Run(null, "set", new[] { "1" }, ChangeSource.Agent, out string refusal);
            Assert.Equal("a meter has no action", refusal);
            IAgentControl p = new PipsModel(() => 3.5, 5, true) { Label = "Rating" };
            Assert.Equal("0..5", Read(p).Range);
            p.Run(null, "set", new[] { "1" }, ChangeSource.Agent, out refusal);
            Assert.Equal("pips have no action", refusal);
        }

        // ---- a model of another mod, implementing only IAgentControl ----

        // a dial with a level from 0 to 10, turned by "set <n>"
        private sealed class Dial : IAgentControl
        {
            public bool Unnamed;
            public int Level;
            public ChangeSource Source;

            public string Kind(CommitTarget target) => "dial";

            public void Read(CommitTarget target, ControlInfo into)
            {
                into.Kind = "dial";
                into.Label = Unnamed ? null : "Dial";
                into.Value = Level.ToString(CultureInfo.InvariantCulture);
                into.Range = "0..10";
                into.Actions = new[] { "set" };
            }

            public bool Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
            {
                refusal = null;
                if (action != "set") return false;
                if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 0 || n > 10) refusal = "set takes 0 to 10";
                else
                {
                    Level = n;
                    Source = source;
                }
                return true;
            }
        }

        [Fact]
        public void AModelOfAnotherModOnACommitTargetIsReadAndActedOnWithNoKodeKitEdit()
        {
            CommitPath p = Path();
            var dial = new Dial { Level = 3 };
            CommitTarget<int> t = p.Target("Dial", () => dial.Level, x => dial.Level = x);
            t.Model = dial;
            Assert.Equal("dial", ControlInfo.KindOf(t));
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("dial", c.Kind);
            Assert.Equal("Dial", c.Label);
            Assert.Equal("3", c.Value);
            Assert.Equal("0..10", c.Range);
            Assert.Equal(new[] { "set" }, c.Actions);
            Assert.Null(ControlActions.Run(t, "set", new[] { "7" }));
            Assert.Equal(7, dial.Level);
            Assert.Equal(ChangeSource.Agent, dial.Source);
            Assert.Equal("set takes 0 to 10", ControlActions.Run(t, "set", new[] { "11" }));
            // what it doesn't take: answered as for any control
            Assert.Equal("dial has no action \"flip\"", ControlActions.Run(t, "flip", new string[0]));
            Assert.Equal("no action \"zap\" on dial \"Dial\"; it has set", ControlActions.Run(t, "zap", new string[0]));
        }

        [Fact]
        public void AModelOfAnotherModJoinsTheBridgeAsANodeKindWithNoHooksWritten()
        {
            AgentKinds.Register("agent-test-model-dial", SpecNeeds.Text);
            try
            {
                var spec = new WindowSpec("w");
                SpecNode n = spec.Root.Add("agent-test-model-dial");
                var dial = new Dial { Level = 4 };
                n.Model = dial;
                n.Text = "#dial";
                Assert.True(AgentKinds.Lists(n));
                Assert.Equal(SpecNeeds.Model | SpecNeeds.Text, SpecKinds.Needs("agent-test-model-dial"));
                var info = new ControlInfo { Range = "stale", Invalid = true };
                Assert.True(AgentKinds.Describe(n, info));
                Assert.Equal("dial", info.Kind);
                Assert.Equal("4", info.Value);
                Assert.Equal("0..10", info.Range);
                Assert.Equal("#dial", info.Id);
                Assert.False(info.Invalid);
                Assert.Null(AgentKinds.Act(n, "set", new[] { "9" }));
                Assert.Equal(9, dial.Level);
                Assert.Equal("a agent-test-model-dial has no action \"zap\"", AgentKinds.Act(n, "zap", new string[0]));
                // a set with no value is refused before the model reads its argument
                Assert.Equal("set takes a value", AgentKinds.Act(n, "set", new string[0]));
                // a model with no label of its own keeps the node's text as the label
                dial.Unnamed = true;
                n.Text = "Volume";
                info = new ControlInfo { Label = "Volume" };
                Assert.True(AgentKinds.Describe(n, info));
                Assert.Equal("Volume", info.Label);
            }
            finally
            {
                AgentKinds.Unregister("agent-test-model-dial");
            }
        }

        [Theory]
        [InlineData(" <b>Go</b> <color=#FF8800>now</color><#80FF00>!", "Go now!")]
        [InlineData("limit < 1 ° to 3 >", "limit < 1 ° to 3 >")]
        [InlineData("a <b <i>x</i>", "a <b x")]
        [InlineData("ends <", "ends <")]
        [InlineData(null, "")]
        public void ACleanTextKeepsALessThanSignThatOpensNoTag(string text, string clean) => Assert.Equal(clean, AgentControl.Clean(text));
    }
}
