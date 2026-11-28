/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// What a tree's check boxes show and do, without the view: TreeList paints each row's box from the tree's part flags through a
    /// PartBinder with the check look, and a press on it is ToggleCheck (the tree's own rules, tested in TreeCollectionTests).
    /// </summary>
    public class TreeChecksTests
    {
        private sealed class Box : IPartPaint
        {
            public StyleFlags Flags;

            public void SetWidgetFlags(StyleFlags set, StyleFlags mask) => Flags = (Flags & ~mask) | (set & mask);
        }

        // Orbit (open) holds Apoapsis and Periapsis; Surface holds Latitude
        private static TreeCollection<int> Tree()
        {
            var t = new TreeCollection<int> { Label = "Info" };
            t.AddBranch("orbit", "Orbit");
            t.Add("orbit/ap", "Apoapsis", 0, "orbit");
            t.Add("orbit/pe", "Periapsis", 0, "orbit");
            t.AddBranch("surface", "Surface");
            t.Add("surface/lat", "Latitude", 0, "surface");
            t.OpenAll();
            return t;
        }

        // one box per visible row, painted as TreeList paints them
        private static Box[] Boxes(TreeCollection<int> t, out PartBinder binder)
        {
            var boxes = new Box[t.VisibleRows.Count];
            for (int i = 0; i < boxes.Length; i++) boxes[i] = new Box();
            binder = new PartBinder(t, StyleStates.FromModel, look: StyleStates.FromCheck).BindRows(TreeCollection<int>.NodeSlot, k => k < boxes.Length ? boxes[k] : null);
            return boxes;
        }

        [Fact]
        public void ACheckBoxIsOnWhenAllTheLeavesAreCheckedAndHighlightedWhenOnlySomeAre()
        {
            Assert.Equal(StyleFlags.On, StyleStates.FromCheck(PartFlags.On));
            Assert.Equal(StyleFlags.Highlighted, StyleStates.FromCheck(PartFlags.Mixed));
            Assert.Equal(StyleFlags.None, StyleStates.FromCheck(PartFlags.Expanded));
            Assert.Equal(StyleFlags.Disabled, StyleStates.FromCheck(PartFlags.Disabled));
        }

        [Fact]
        public void ThePlainLookStillIgnoresMixed()
        {
            Assert.Equal(StyleFlags.None, StyleStates.From(PartFlags.Mixed));
        }

        [Fact]
        public void CheckingABranchPaintsItAndEveryRowUnderItOn()
        {
            TreeCollection<int> t = Tree();
            Box[] boxes = Boxes(t, out _);
            Assert.True(t.ToggleCheck("orbit", ChangeSource.Pointer));
            Assert.Equal(StyleFlags.On, boxes[t.RowOf("orbit")].Flags);
            Assert.Equal(StyleFlags.On, boxes[t.RowOf("orbit/ap")].Flags);
            Assert.Equal(StyleFlags.On, boxes[t.RowOf("orbit/pe")].Flags);
            Assert.Equal(StyleFlags.None, boxes[t.RowOf("surface")].Flags);
        }

        [Fact]
        public void UncheckingOneChildLeavesItsParentMixedAndTheOtherChildOn()
        {
            TreeCollection<int> t = Tree();
            Box[] boxes = Boxes(t, out _);
            t.ToggleCheck("orbit", ChangeSource.Pointer);
            t.ToggleCheck("orbit/pe", ChangeSource.Pointer);
            Assert.Equal(StyleFlags.Highlighted, boxes[t.RowOf("orbit")].Flags);
            Assert.Equal(StyleFlags.On, boxes[t.RowOf("orbit/ap")].Flags);
            Assert.Equal(StyleFlags.None, boxes[t.RowOf("orbit/pe")].Flags);
        }

        [Fact]
        public void APressOnAMixedBranchChecksItAllAndAPressOnACheckedOneUnchecksItAll()
        {
            TreeCollection<int> t = Tree();
            t.Check("orbit/ap", true);
            Assert.Equal(CheckState.Some, t.StateOf("orbit"));
            t.ToggleCheck("orbit", ChangeSource.Pointer);
            Assert.Equal(CheckState.All, t.StateOf("orbit"));
            t.ToggleCheck("orbit", ChangeSource.Pointer);
            Assert.Equal(CheckState.None, t.StateOf("orbit"));
        }

        [Fact]
        public void APressOnACheckReportsThePointerAndTheItemPress()
        {
            TreeCollection<int> t = Tree();
            var seen = new List<ValueChange<CheckState>>();
            t.CheckChanged += (k, c) => seen.Add(c);
            t.ToggleCheck("surface/lat", ChangeSource.Pointer);
            Assert.Single(seen);
            Assert.Equal(ChangeSource.Pointer, seen[0].Source);
            Assert.Equal(ChangeReason.ItemPress, seen[0].Reason);
        }

        [Fact]
        public void ABoxFollowsAChangeTheProgramMakesToo()
        {
            TreeCollection<int> t = Tree();
            Box[] boxes = Boxes(t, out _);
            t.Check("surface", true);
            Assert.Equal(StyleFlags.On, boxes[t.RowOf("surface/lat")].Flags);
            t.Check("surface", false);
            Assert.Equal(StyleFlags.None, boxes[t.RowOf("surface/lat")].Flags);
        }

        [Fact]
        public void ADetachedBinderPaintsNothingMore()
        {
            TreeCollection<int> t = Tree();
            Box[] boxes = Boxes(t, out PartBinder binder);
            binder.Detach();
            t.Check("surface", true);
            Assert.Equal(StyleFlags.None, boxes[t.RowOf("surface")].Flags);
        }

        [Fact]
        public void ADropMovesARowAmongItsSiblingsOnlyAndTheChecksStayWithTheirKeys()
        {
            TreeCollection<int> t = Tree();
            t.Check("orbit/pe", true);
            var reorder = new TreeReorder<int>(t);
            Assert.True(reorder.Move(t.RowOf("orbit/pe"), t.RowOf("orbit/ap"), ChangeSource.Pointer, ChangeReason.Drag));
            Assert.Equal(new[] { "orbit/pe", "orbit/ap" }, new[] { t.Get("orbit").Children[0].Key, t.Get("orbit").Children[1].Key });
            Assert.Equal(CheckState.All, t.StateOf("orbit/pe"));
            Assert.Equal(CheckState.Some, t.StateOf("orbit"));
        }
    }
}
