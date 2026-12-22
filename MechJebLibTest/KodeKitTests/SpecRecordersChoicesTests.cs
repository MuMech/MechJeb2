/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // The recorders of the kinds a drawn window's factories build from a node: a three-position switch, a selection grid, an arrow
    // selector, a toggle group and a repeat button, each acted on through the model its node carries. No Unity object is made here.
    [Collection("SpecKinds")]
    public class SpecRecordersChoicesTests
    {
        static WindowSpec Headless(out CommitPath path)
        {
            path = new CommitPath("Test window");
            return new WindowSpec("Test window", path);
        }

        [Fact]
        public void ASwitch3PicksAPositionThroughItsTarget()
        {
            WindowSpec spec = Headless(out CommitPath path);
            int mode = 0;
            SpecNode n = SpecRecorders.Switch3(spec.Root, new[] { "Off", "Auto", "On" }, () => mode, v => mode = v, "Mode", out Switch3Model model);
            Assert.Equal("Switch3", n.Kind);
            Assert.Same(model, n.Model);
            Assert.Equal("Mode", n.Target.Label);
            Assert.Same(n.Target, path.FindId("Mode"));
            Assert.True(model.Press(Switch3Model.PositionSlot, 2, ChangeSource.Agent));
            Assert.Equal(2, mode);
            spec.Sync();
            Assert.Equal("On", model.ShownName);
        }

        [Fact]
        public void ASwitch3IsOffWhileItsNodeIs()
        {
            WindowSpec spec = Headless(out _);
            int mode = 0;
            SpecNode n = SpecRecorders.Switch3(spec.Root, new[] { "Off", "Auto", "On" }, () => mode, v => mode = v, "Mode", out Switch3Model model);
            n.EnableWhen(() => false);
            Assert.False(model.Press(Switch3Model.PositionSlot, 1, ChangeSource.Agent));
            Assert.Equal(0, mode);
        }

        [Fact]
        public void ASelectionGridIsAChoiceListedAsAGrid()
        {
            WindowSpec spec = Headless(out _);
            int pick = 0;
            SpecNode n = SpecRecorders.Grid(spec.Root, new[] { "A", "B", "C", "D" }, () => pick, v => pick = v, "Pick", 2, out ChoiceModel model);
            Assert.Equal("SelectionGrid", n.Kind);
            Assert.Equal(ChoiceListing.Grid, model.Listing);
            Assert.Equal(2, model.Columns);
            Assert.Equal(new[] { "A", "B", "C", "D" }, model.ItemLabels);
            Assert.True(model.Press(ChoiceModel.ItemSlot, 3, ChangeSource.Agent));
            Assert.Equal(3, pick);
        }

        [Fact]
        public void ASelectionGridTakesTheLabelBeforeIt()
        {
            WindowSpec spec = Headless(out CommitPath path);
            int pick = 0;
            SpecRecorders.Label(spec.Root, "Frame:");
            SpecNode n = SpecRecorders.Grid(spec.Root, new[] { "A", "B" }, () => pick, v => pick = v, null, 0, out _);
            Assert.Equal("Frame", n.Target.Label);
            Assert.Same(n.Target, path.FindId("Frame"));
        }

        [Fact]
        public void AnArrowSelectorStepsAndWrapsOverItsCountReadWhenAsked()
        {
            WindowSpec spec = Headless(out _);
            int at = 0, count = 3;
            SpecNode n = SpecRecorders.Arrows(spec.Root, () => at, v => at = v, 0, () => count, () => "stage " + at, "Stage", out ChoiceModel model);
            Assert.Equal("ArrowSelector", n.Kind);
            // the entry it is on, a read-out inside it
            Assert.Equal(SpecKinds.Readout, n.Children[0].Kind);
            Assert.Equal("stage 0", n.Children[0].Value());
            Assert.Equal(ChoiceListing.Cycle, model.Listing);
            Assert.True(model.Step(-1, true, ChangeSource.Agent));
            Assert.Equal(2, at);
            count = 5;
            Assert.True(model.Step(1, true, ChangeSource.Agent));
            Assert.Equal(3, at);
        }

        // the bridge's and the page's arrows: with no drawn button to click, the model takes next and previous
        [Fact]
        public void AnArrowSelectorTakesNextAndPreviousAsAnAgentsActs()
        {
            WindowSpec spec = Headless(out _);
            int at = 0;
            SpecNode n = SpecRecorders.Arrows(spec.Root, () => at, v => at = v, 3, null, null, "Stage", out ChoiceModel model);
            var control = (IAgentControl)model;
            Assert.True(control.Run(n.Target, "next", null, ChangeSource.Agent, out string refusal));
            Assert.Null(refusal);
            Assert.Equal(1, at);
            Assert.True(control.Run(n.Target, "previous", null, ChangeSource.Agent, out refusal));
            Assert.True(control.Run(n.Target, "previous", null, ChangeSource.Agent, out refusal));
            Assert.Null(refusal);
            Assert.Equal(2, at);
        }

        // a choice that is not stepped by arrows leaves next to whoever else handles it
        [Fact]
        public void ASelectionGridDoesNotTakeNext()
        {
            WindowSpec spec = Headless(out _);
            int pick = 0;
            SpecNode n = SpecRecorders.Grid(spec.Root, new[] { "A", "B" }, () => pick, v => pick = v, "Pick", 0, out ChoiceModel model);
            Assert.False(((IAgentControl)model).Run(n.Target, "next", null, ChangeSource.Agent, out _));
            Assert.Equal(0, pick);
        }

        [Fact]
        public void AGridAnArrowSelectorAndAToggleGroupAreOffWhileTheirNodeIs()
        {
            WindowSpec spec = Headless(out _);
            int pick = 0, at = 0;
            bool on = false;
            SpecNode grid = SpecRecorders.Grid(spec.Root, new[] { "A", "B" }, () => pick, v => pick = v, "Pick", 0, out ChoiceModel gridModel);
            SpecNode arrows = SpecRecorders.Arrows(spec.Root, () => at, v => at = v, 3, null, null, "Stage", out ChoiceModel arrowModel);
            SpecNode group = SpecRecorders.ToggleGroup(spec.Root, new[] { "R", "G" }, true, true, false, 0, StyleParts.Chip, "Colours", out ToggleGroupModel groupModel);
            foreach (SpecNode n in new[] { grid, arrows, group }) n.EnableWhen(() => on);
            Assert.False(gridModel.Press(ChoiceModel.ItemSlot, 1, ChangeSource.Agent));
            Assert.False(arrowModel.Step(1, true, ChangeSource.Agent));
            Assert.False(groupModel.Press(ToggleGroupModel.ItemSlot, 1, ChangeSource.Agent));
            Assert.Equal(0, pick);
            Assert.Equal(0, at);
            Assert.Equal("", groupModel.NamesText);
            on = true;
            Assert.True(gridModel.Press(ChoiceModel.ItemSlot, 1, ChangeSource.Agent));
            Assert.True(arrowModel.Step(1, true, ChangeSource.Agent));
            Assert.True(groupModel.Press(ToggleGroupModel.ItemSlot, 1, ChangeSource.Agent));
        }

        [Fact]
        public void AToggleGroupTakesTheLabelBeforeIt()
        {
            WindowSpec spec = Headless(out _);
            SpecRecorders.Label(spec.Root, "Colours:");
            SpecNode n = SpecRecorders.ToggleGroup(spec.Root, new[] { "R", "G" }, false, false, false, 0, StyleParts.Segment, null, out _);
            Assert.Equal("Colours", n.Target.Label);
        }

        // the path the bridge takes for a button with no drawn object
        [Fact]
        public void ARepeatButtonPressedAsAnAgentsActRunsItsActionOnce()
        {
            WindowSpec spec = Headless(out _);
            int runs = 0;
            SpecRecorders.RepeatButton(spec.Root, "+", () => runs++, StyleParts.Button, out ButtonModel model);
            Assert.True(((IAgentControl)model).Run(null, "press", null, ChangeSource.Agent, out string refusal));
            Assert.Null(refusal);
            Assert.Equal(1, runs);
        }

        [Fact]
        public void AToggleGroupIsReadAndSetByItsItemsNames()
        {
            WindowSpec spec = Headless(out _);
            SpecNode n = SpecRecorders.ToggleGroup(spec.Root, new[] { "Red", "Green", "Blue" }, true, true, false, 0, StyleParts.Chip, "Colours",
                out ToggleGroupModel model);
            Assert.Equal("ToggleGroup", n.Kind);
            Assert.Same(model, n.Model);
            Assert.True(model.Press(ToggleGroupModel.ItemSlot, 1, ChangeSource.Agent));
            Assert.Equal("Green", model.NamesText);
            var target = (CommitTarget<string>)n.Target;
            target.Set("Red,Blue", ChangeSource.Agent);
            Assert.Equal("Red, Blue", model.NamesText);
        }

        [Fact]
        public void ARepeatButtonsPressRunsItsActionOnce()
        {
            WindowSpec spec = Headless(out _);
            int runs = 0;
            SpecNode n = SpecRecorders.RepeatButton(spec.Root, "+", () => runs++, StyleParts.Button, out ButtonModel model);
            Assert.Equal(SpecKinds.Button, n.Kind);
            Assert.NotNull(model.Hold);
            Assert.True(model.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(1, runs);
            Assert.False(model.Hold.Held);
        }

        [Fact]
        public void ARecordersUpdateRunsOnlyInAHeadlessWindow()
        {
            // a drawn window's updates are its window's own: the factory that draws the node adds them there
            var drawn = new WindowSpec("Drawn", new CommitPath("Drawn"), false);
            int runs = 0;
            drawn.AddSync(() => runs++);
            drawn.Sync();
            Assert.Equal(0, runs);
            WindowSpec headless = Headless(out _);
            headless.AddSync(() => runs++);
            headless.Sync();
            Assert.Equal(1, runs);
        }

        [Fact]
        public void ACheckBoxThatSelectsDoesNotMarkTheSettingsChanged()
        {
            WindowSpec spec = Headless(out _);
            bool on = false;
            SpecNode select = SpecRecorders.Toggle(spec.Root, "CheckBox", "Row 1", () => on, v => on = v, StyleParts.CheckBox, false);
            SpecNode setting = SpecRecorders.Toggle(spec.Root, "CheckBox", "Setting", () => on, v => on = v, StyleParts.CheckBox);
            Assert.False(select.Target.Persist);
            Assert.True(setting.Target.Persist);
        }
    }
}
