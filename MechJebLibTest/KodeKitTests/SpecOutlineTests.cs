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
            public readonly List<SpecNode> AskedInterior = new List<SpecNode>();
            public string TextOf(SpecNode n) => n.Value != null ? n.Value() : n.Text;

            public bool Interior(IOutlineWriter j, SpecNode n, bool inRow, bool asNode)
            {
                AskedInterior.Add(n);
                return false;
            }

            public bool Cells(IOutlineWriter j, SpecNode row) => false;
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
            Assert.Equal("{\"layout\":[{\"row\":[{\"text\":\"f\"}]},{\"grid\":[{\"text\":\"g\"}]},{\"frame\":[{\"text\":\"b\"}]},{\"row\":[{\"col\":[{\"text\":\"c\"}]}]},"
                         + "{\"text\":\"spliced\"},{\"rule\":true},{\"header\":\"Head\"},{\"row\":[{\"text\":\"ON\"}]}]}", Write(new SpecOutline(), spec));
        }

        [Fact]
        public void AControlThatHoldsOthersIsABoxAndANodeTheTreeDoesntDescribeAsksItsView()
        {
            var spec = new WindowSpec("w");
            SpecNode split = spec.Root.Add(SpecKinds.Split);
            SpecNode left = split.Add(SpecKinds.Panel);
            SpecNode b = left.Add(SpecKinds.Button);
            SpecNode table = spec.Root.Add(SpecKinds.Table);
            SpecNode custom = spec.Root.Add(SpecKinds.Custom);
            var o = new SpecOutline();
            o.Anchor(split, "w1.p0");
            o.Anchor(b, "w1.b0");
            o.Anchor(table, "w1.t0");
            // a button the table draws, with no node of its own
            o.Inside(table);
            var src = new Source();
            Assert.Equal("{\"layout\":[{\"box\":\"w1.p0\",\"items\":[\"w1.b0\"]},{\"box\":\"w1.t0\",\"items\":[]}]}", Write(o, spec, null, src));
            // the table's inside and the custom widget are its view's: none here, so the tree's (nothing) is written
            Assert.Equal(new[] { table, custom }, src.AskedInterior);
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
