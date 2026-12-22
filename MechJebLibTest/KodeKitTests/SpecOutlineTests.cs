/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.Text;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // the agent bridge's layout, labels and values read from a window's description (SpecOutline), with no GameObject
    public class SpecOutlineTests
    {
        // the JSON the bridge's writer would write, as compact text
        sealed class Json : IOutlineWriter
        {
            readonly StringBuilder sb = new StringBuilder();
            readonly Stack<bool> first = new Stack<bool>();

            public Json() => first.Push(true);

            void Comma()
            {
                if (!first.Pop()) sb.Append(',');
                first.Push(false);
            }

            void Name(string n)
            {
                Comma();
                if (n != null) sb.Append('"').Append(n).Append("\":");
            }

            public void Value(string s)
            {
                Comma();
                sb.Append('"').Append(s).Append('"');
            }

            public void OpenObject()
            {
                Comma();
                sb.Append('{');
                first.Push(true);
            }

            public void CloseObject()
            {
                first.Pop();
                sb.Append('}');
            }

            public void OpenArray(string name)
            {
                Name(name);
                sb.Append('[');
                first.Push(true);
            }

            public void CloseArray()
            {
                first.Pop();
                sb.Append(']');
            }

            public void Prop(string name, string value)
            {
                Name(name);
                sb.Append('"').Append(value).Append('"');
            }

            public void Prop(string name, bool value)
            {
                Name(name);
                sb.Append(value ? "true" : "false");
            }

            public void Prop(string name, int value)
            {
                Name(name);
                sb.Append(value);
            }

            public override string ToString() => sb.ToString();
        }

        // texts as set (no localization), and no view: every node is described by the tree alone
        sealed class Source : IOutlineSource
        {
            public readonly HashSet<SpecNode> ViewHidden = new HashSet<SpecNode>();
            public bool Shown(SpecNode n) => !ViewHidden.Contains(n);
            public string TextOf(SpecNode n) => n.Value != null ? n.Value() : n.Text;

            public void Look(IOutlineWriter j, SpecNode n) => SpecOutline.WriteLook(j, n);
        }

        static string Text(SpecNode n) => n.Value != null ? n.Value() : n.Text;

        static SpecNode Label(SpecNode parent, string text)
        {
            SpecNode n = parent.Add(SpecKinds.Label);
            n.Text = text;
            return n;
        }

        static string Write(SpecOutline o, WindowSpec spec, SpecNode titleBar = null, Source src = null)
        {
            var j = new Json();
            j.OpenObject();
            o.Write(j, spec.Root, titleBar, src ?? new Source());
            j.CloseObject();
            return j.ToString();
        }

        [Fact]
        public void ARowWritesItsLabelAndControlInOrderAndALoneControlByItsRef()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            Label(row, "Lead time");
            SpecNode field = row.Add("Field");
            SpecNode alone = spec.Root.Add(SpecKinds.Button);
            var o = new SpecOutline();
            o.Anchor(field, "w1.Field#1");
            o.Anchor(alone, "w1.b0");
            Assert.Equal("{\"layout\":[{\"row\":[{\"text\":\"Lead time\"},\"w1.Field#1\"]},\"w1.b0\"]}", Write(o, spec));
        }

        [Fact]
        public void APictureAPageDoesNotShowWritesNothingAndThePartsBesideItStay()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            SpecRecorders.Canvas(row, new PictureModel(18, 14, "Swatch"));
            Label(row, "Node edge");
            SpecRecorders.Canvas(spec.Root, new PlotModel(null, null));
            SpecRecorders.Custom(spec.Root, new ResizeModel(), null);
            // a plot alone in its row and column: groups with nothing in them, which the page drops
            SpecRecorders.Canvas(spec.Root.Add(SpecKinds.Row).Add(SpecKinds.Column), new ViewportModel(0, 1));
            Assert.Equal("{\"layout\":[{\"row\":[{\"text\":\"Node edge\"}]},{\"row\":[{\"col\":[]}]}]}", Write(new SpecOutline(), spec));
        }

        [Fact]
        public void ANodeWhoseViewIsHiddenOutsideTheTreeIsLeftOut()
        {
            // a pooled row set inactive (SetActive) keeps its node and its old text: the view says it is hidden
            var spec = new WindowSpec("w");
            Label(spec.Root, "Engine 1");
            SpecNode pooled = Label(spec.Root, "Engine 2");
            var src = new Source();
            src.ViewHidden.Add(pooled);
            Assert.Equal("{\"layout\":[{\"text\":\"Engine 1\"}]}", Write(new SpecOutline(), spec, null, src));
        }

        [Fact]
        public void AHiddenNodeIsLeftOutAndAHiddenCellKeepsItsColumn()
        {
            var spec = new WindowSpec("w");
            bool shown = false;
            SpecNode gone = Label(spec.Root, "gone");
            gone.AddVisible(() => shown);
            SpecNode grid = spec.Root.Add(SpecKinds.Columns);
            grid.FlexColumn = 2;
            SpecNode row = grid.Add(SpecKinds.Row);
            row.Add(SpecKinds.Space);
            Label(row, "Mass");
            SpecNode unit = Label(row, "t");
            unit.AddVisible(() => shown);
            SpecNode hiddenRow = grid.Add(SpecKinds.Row);
            hiddenRow.AddVisible(() => shown);
            Label(hiddenRow, "never");
            Assert.Equal("{\"layout\":[{\"flex\":2,\"table\":[{\"cells\":[[],[{\"text\":\"Mass\"}],[]]}]}]}", Write(new SpecOutline(), spec));
            shown = true;
            Assert.Contains("{\"text\":\"gone\"}", Write(new SpecOutline(), spec));
        }

        // a mod's folding header: no KodeKit type, only what the bridge asks of a node's model
        sealed class ModHeader : IAgentControl, IAgentNode
        {
            public bool IsOpen = true;
            public string Kind(CommitTarget target) => "disclosure";
            public void Read(CommitTarget target, ControlInfo into) => into.Kind = "disclosure";

            public bool Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
            {
                refusal = null;
                return false;
            }

            public string ShownText => null;
            public bool? Open => IsOpen;
        }

        [Fact]
        public void AModsHeaderModelIsOutlinedAsAFoldByWhatItDeclares()
        {
            var spec = new WindowSpec("w");
            var header = new ModHeader();
            SpecNode section = spec.Root.Add(SpecKinds.Section);
            section.Model = header;
            section.Text = "Options:";
            SpecNode summary = section.Add(SpecKinds.Readout).ReadsValue(() => "3 on");
            SpecNode body = section.Add(SpecKinds.Panel);
            section.Body = body;
            Label(body, "inside");
            var o = new SpecOutline();
            o.Anchor(section, "w1.d0");
            o.Anchor(summary, "w1.r0");
            Assert.True(SpecOutline.HeaderOpen(section));
            Assert.Equal("{\"layout\":[{\"fold\":\"w1.d0\",\"head\":[\"w1.r0\"],\"items\":[{\"text\":\"inside\"}]}]}", Write(o, spec));
            header.IsOpen = false;
            Assert.False(SpecOutline.HeaderOpen(section));
            Assert.Equal("{\"layout\":[{\"fold\":\"w1.d0\",\"head\":[\"w1.r0\"],\"items\":[]}]}", Write(o, spec));
            Assert.Equal("Options:", SpecOutline.LabelNear(summary, Text));
            // a button's model heads nothing, and a node with no model is no header
            section.Model = new ButtonModel(() => { }, null, () => "Go");
            Assert.Null(SpecOutline.HeaderOpen(section));
            section.Model = null;
            Assert.Null(SpecOutline.HeaderOpen(section));
        }

        [Fact]
        public void AFoldWritesItsHeaderControlsAndItsBodyOnlyWhileOpen()
        {
            var spec = new WindowSpec("w");
            var fold = new FoldModel(new Disclosure<string>(remembersClosed: true), "w/s", true);
            SpecNode section = spec.Root.Add(SpecKinds.Section);
            section.Model = fold;
            section.Text = "Options";
            SpecNode summary = section.Add(SpecKinds.Readout).ReadsValue(() => "3 on");
            SpecNode body = section.Add(SpecKinds.Panel);
            body.AddVisible(() => fold.IsOpen);
            section.Body = body;
            Label(body, "inside");
            var o = new SpecOutline();
            o.Anchor(section, "w1.d0");
            o.Anchor(summary, "w1.r0");
            Assert.Equal("{\"layout\":[{\"fold\":\"w1.d0\",\"head\":[\"w1.r0\"],\"items\":[{\"text\":\"inside\"}]}]}", Write(o, spec));
            fold.Close(ChangeSource.Pointer);
            Assert.Equal("{\"layout\":[{\"fold\":\"w1.d0\",\"head\":[\"w1.r0\"],\"items\":[]}]}", Write(o, spec));
            // the summary is labelled by the header's title
            Assert.Equal("Options", SpecOutline.LabelNear(summary, Text));
        }

        [Fact]
        public void TheTitleBarComesFirstAndAnOpenPopoverLastNeverWhereItsTriggerIs()
        {
            var spec = new WindowSpec("w");
            SpecNode bar = spec.Root.Add(SpecKinds.Row);
            Label(bar, "Title");
            SpecNode close = bar.Add(SpecKinds.Button);
            SpecNode trigger = spec.Root.Add(SpecKinds.Button);
            var pop = new PopoverModel();
            SpecNode panel = trigger.Add(SpecKinds.Panel);
            panel.Model = pop;
            panel.AddVisible(() => pop.IsOpen);
            SpecNode inPanel = panel.Add(SpecKinds.Button);
            var o = new SpecOutline();
            o.Anchor(close, "w1.b0");
            o.Anchor(trigger, "w1.b1");
            o.Anchor(inPanel, "w1.b2");
            // the trigger holds no control: its panel lies elsewhere
            Assert.False(o.Holds(trigger));
            Assert.Equal("{\"layout\":[{\"bar\":[\"w1.b0\"]},\"w1.b1\"]}", Write(o, spec, bar));
            pop.Open(null, ChangeSource.Pointer);
            Assert.Equal("{\"layout\":[{\"bar\":[\"w1.b0\"]},\"w1.b1\",{\"popover\":[\"w1.b2\"]}]}", Write(o, spec, bar));
        }

        [Fact]
        public void EachKindWritesItsShape()
        {
            var spec = new WindowSpec("w");
            Label(spec.Root.Add(SpecKinds.Flow), "f");
            Label(spec.Root.Add(SpecKinds.Grid), "g");
            Label(spec.Root.Add(SpecKinds.Box), "b");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            Label(row.Add(SpecKinds.Column), "c");
            Label(spec.Root.Add(SpecKinds.Panel), "spliced");
            spec.Root.Add(SpecKinds.Rule);
            spec.Root.Add(SpecKinds.Header).Text = "Head";
            spec.Root.Add(SpecKinds.Badge).Text = "ON";
            spec.Root.Add(SpecKinds.Space);
            Label(spec.Root, "");
            spec.Root.Add(SpecKinds.Button); // a button the bridge doesn't list
            Assert.Equal("{\"layout\":[{\"wrap\":true,\"row\":[{\"text\":\"f\"}]},{\"grid\":[{\"text\":\"g\"}]},{\"frame\":[{\"text\":\"b\"}]},{\"row\":[{\"col\":[{\"text\":\"c\"}]}]},"
                         + "{\"text\":\"spliced\"},{\"rule\":true},{\"header\":\"Head\"},{\"row\":[{\"text\":\"ON\"}]}]}", Write(new SpecOutline(), spec));
        }

        [Fact]
        public void ATextSaysHowItSitsInItsRow()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            SpecNode name = Label(row, "Mass");
            name.Grow = true;
            SpecNode value = Label(row, "12");
            value.Align = TableAlignment.Right;
            StatusTone tone = StatusTone.Dim;
            value.Tone = () => tone;
            SpecNode note = Label(spec.Root, "a note");
            note.Wraps = true;
            Assert.Equal("{\"layout\":[{\"row\":[{\"text\":\"Mass\",\"grow\":true},{\"text\":\"12\",\"align\":\"right\",\"tone\":\"dim\"}]},"
                         + "{\"text\":\"a note\",\"wrap\":true}]}", Write(new SpecOutline(), spec));
            tone = StatusTone.Normal;
            Assert.DoesNotContain("tone", Write(new SpecOutline(), spec));
        }

        [Fact]
        public void SpacesKeepTheirPlaceInRowsAndGrids()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            Label(row, "a");
            row.Add(SpecKinds.Space).Grow = true;
            row.Add(SpecKinds.Space);
            Label(row, "b");
            SpecNode grid = spec.Root.Add(SpecKinds.Grid);
            grid.Columns = 3;
            grid.Add(SpecKinds.Space);
            Label(grid, "N");
            grid.Add(SpecKinds.Panel);
            Assert.Equal("{\"layout\":[{\"row\":[{\"text\":\"a\"},{\"space\":true,\"grow\":true},{\"space\":true},{\"text\":\"b\"}]},"
                         + "{\"cols\":3,\"grid\":[{\"space\":true},{\"text\":\"N\"},{\"space\":true}]}]}", Write(new SpecOutline(), spec));
        }

        [Fact]
        public void ACheckBoxGivenAWidthInARowKeepsItsCell()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row), box = row.Add("CheckBox"), free = row.Add("CheckBox");
            box.Width = 52;
            var o = new SpecOutline();
            o.Anchor(box, "w1.c0");
            o.Anchor(free, "w1.c1");
            Assert.Equal("{\"layout\":[{\"row\":[{\"w\":52,\"row\":[\"w1.c0\"]},\"w1.c1\"]}]}", Write(o, spec, null, new Source()));
        }

        [Fact]
        public void ARowInARowWritesTheWidthItWasGivenAndARowOnItsOwnWritesNone()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row), drawn = row.Add(SpecKinds.Row), column = row.Add(SpecKinds.Column);
            Label(drawn, "a");
            Label(column, "b").Align = TableAlignment.Left;
            var src = new Source();
            row.Width = 300;
            drawn.Width = 251.6f;
            Assert.Equal("{\"layout\":[{\"row\":[{\"w\":252,\"row\":[{\"text\":\"a\"}]},{\"col\":[{\"text\":\"b\",\"align\":\"left\"}]}]}]}",
                Write(new SpecOutline(), spec, null, src));
        }

        [Fact]
        public void AnEmptyCellGivenAWidthKeepsItsPlace()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row), corner = Label(row, "");
            Label(row, "Velocity");
            var src = new Source();
            Assert.Equal("{\"layout\":[{\"row\":[{\"text\":\"Velocity\"}]}]}", Write(new SpecOutline(), spec, null, src));
            corner.Width = 224;
            Assert.Equal("{\"layout\":[{\"row\":[{\"space\":true,\"w\":224},{\"text\":\"Velocity\"}]}]}", Write(new SpecOutline(), spec, null, src));
        }

        [Fact]
        public void AWindowWithNoTitleBarNodeWritesTheNodesMarkedForIt()
        {
            var spec = new WindowSpec("w");
            Label(spec.Root, "first");
            SpecNode help = spec.Root.Add(SpecKinds.Button), hidden = spec.Root.Add(SpecKinds.Button);
            help.InTitle = hidden.InTitle = true;
            hidden.AddVisible(() => false);
            var o = new SpecOutline();
            o.Anchor(help, "w1.b0");
            o.Anchor(hidden, "w1.b1");
            Assert.Equal("{\"layout\":[{\"bar\":[\"w1.b0\"]},{\"text\":\"first\"}]}", Write(o, spec));
        }

        [Fact]
        public void ASwitchThatShowsItsTextWritesItBesideIt()
        {
            var spec = new WindowSpec("w");
            SpecNode toggle = spec.Root.Add("CheckBox");
            toggle.Text = "Autostage";
            toggle.ShowsText = true;
            toggle.Tone = () => StatusTone.Warn;
            var o = new SpecOutline();
            o.Anchor(toggle, "w1.c0");
            Assert.Equal("{\"layout\":[{\"row\":[\"w1.c0\",{\"text\":\"Autostage\",\"tone\":\"warn\"}]}]}", Write(o, spec));
            toggle.Text = "";
            Assert.Equal("{\"layout\":[\"w1.c0\"]}", Write(o, spec));
        }

        [Fact]
        public void AListsAddSourcesArePlacedByTheListsRef()
        {
            var spec = new WindowSpec("w");
            SpecNode list = spec.Root.Add(SpecKinds.List);
            spec.Root.Add(SpecKinds.List).AddsTo = list;
            var o = new SpecOutline();
            Assert.Equal("{\"layout\":[]}", Write(o, spec));
            o.Anchor(list, "w1.l0");
            Assert.Equal("{\"layout\":[\"w1.l0\",{\"sources\":\"w1.l0\"}]}", Write(o, spec));
        }

        [Fact]
        public void TheTextStampFollowsThePlainTextsAndNotTheReadouts()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            SpecNode label = Label(row, "Phase");
            bool shown = true;
            StatusTone tone = StatusTone.Dim;
            label.AddVisible(() => shown);
            label.Tone = () => tone;
            string value = "1";
            row.Add(SpecKinds.Readout).ReadsValue(() => value);
            int first = SpecOutline.TextStamp(spec.Root);
            value = "2";
            Assert.Equal(first, SpecOutline.TextStamp(spec.Root));
            tone = StatusTone.Good;
            int toned = SpecOutline.TextStamp(spec.Root);
            Assert.NotEqual(first, toned);
            label.Text = "Coast";
            Assert.NotEqual(toned, SpecOutline.TextStamp(spec.Root));
            shown = false;
            Assert.NotEqual(toned, SpecOutline.TextStamp(spec.Root));
        }

        [Fact]
        public void APartFadesWithWhatHoldsIt()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            SpecNode label = Label(row, "Lead time"), other = Label(spec.Root, "Other");
            bool faded = false;
            row.Faded = () => faded;
            Assert.False(label.FadedNow);
            faded = true;
            Assert.True(row.FadedNow);
            Assert.True(label.FadedNow);
            Assert.False(other.FadedNow);
        }

        [Fact]
        public void AHeaderDropsItsColon()
        {
            var spec = new WindowSpec("w");
            spec.Root.Add(SpecKinds.Header).Text = "Target: ";
            Assert.Equal("{\"layout\":[{\"header\":\"Target\"}]}", Write(new SpecOutline(), spec));
        }

        [Fact]
        public void AControlThatHoldsOthersIsABoxOfWhatItsNodesHold()
        {
            var spec = new WindowSpec("w");
            SpecNode split = spec.Root.Add(SpecKinds.Split);
            SpecNode left = split.Add(SpecKinds.Panel);
            SpecNode b = left.Add(SpecKinds.Button);
            SpecNode table = spec.Root.Add(SpecKinds.Table);
            spec.Root.Add(SpecKinds.Custom);
            var o = new SpecOutline();
            o.Anchor(split, "w1.p0");
            o.Anchor(b, "w1.b0");
            o.Anchor(table, "w1.t0");
            // the table holds no node: it is the control alone, and the custom widget, which holds none either, writes nothing
            Assert.Equal("{\"layout\":[{\"box\":\"w1.p0\",\"items\":[\"w1.b0\"]},\"w1.t0\"]}", Write(o, spec, null, new Source()));
        }

        [Fact]
        public void AReadoutIsLabelledByTheTextBeforeItInItsRowElseAfterElseTheOneAboveInAColumn()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            Label(row, "Apoapsis");
            SpecNode v = row.Add(SpecKinds.Readout).ReadsValue(() => "100 km");
            Label(row, "km");
            Assert.Equal("Apoapsis", SpecOutline.LabelNear(v, Text));

            SpecNode after = spec.Root.Add(SpecKinds.Row);
            SpecNode first = after.Add(SpecKinds.Readout).ReadsValue(() => "1");
            Label(after, "units");
            Assert.Equal("units", SpecOutline.LabelNear(first, Text));

            SpecNode col = spec.Root.Add(SpecKinds.Column);
            Label(col, "Above");
            Label(col, "Not this");
            SpecNode below = col.Add(SpecKinds.Readout).ReadsValue(() => "2");
            Assert.Equal("Not this", SpecOutline.LabelNear(below, Text));
            SpecNode top = spec.Root.Add(SpecKinds.Column).Add(SpecKinds.Readout).ReadsValue(() => "3");
            Assert.Equal("", SpecOutline.LabelNear(top, Text));
        }

        [Fact]
        public void APlainTextIsNoControlsAndNoReadoutsOwnAndTheFirstTextInsideAContainer()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            SpecNode button = row.Add(SpecKinds.Button);
            button.Text = "Go";
            Label(row, "after the button");
            // the first text in the row is the button's own: none
            Assert.Null(SpecOutline.PlainText(row, Text));
            Assert.Null(SpecOutline.PlainText(button, Text));
            SpecNode box = spec.Root.Add(SpecKinds.Box);
            Label(box.Add(SpecKinds.Row), "deep");
            Label(box, "second");
            Assert.Equal("deep", SpecOutline.PlainText(box, Text));
            Assert.Null(SpecOutline.PlainText(spec.Root.Add(SpecKinds.Readout).ReadsValue(() => "x"), Text));
        }

        [Fact]
        public void AReadoutFilledWithCharactersReadsThemAsItsValue()
        {
            var spec = new WindowSpec("w");
            var chars = new CharBuffer();
            SpecNode n = spec.Root.Add(SpecKinds.Readout).ReadsChars(chars);
            chars.Append("12.5");
            Assert.Same(chars, n.Chars);
            Assert.Equal("12.5", n.Value());
            chars.Clear().Append("13");
            Assert.Equal("13", n.Value());
            // a string value replaces them
            n.ReadsValue(() => "s");
            Assert.Null(n.Chars);
        }
    }
}
