/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The binder that paints a model's part props onto its view: style flags on painted parts, Disabled on controls.</summary>
    public class PartBinderTests
    {
        // a StyledPart as the binder sees it: the widget flags it holds, and how often they were set
        private sealed class Paint : IPartPaint
        {
            public StyleFlags Flags;
            public int Sets;

            public void SetWidgetFlags(StyleFlags set, StyleFlags mask)
            {
                Flags = (Flags & ~mask) | (set & mask);
                Sets++;
            }
        }

        private sealed class Control : IPartEnable
        {
            private bool on = true;
            public int Writes;

            public bool Interactable
            {
                get => on;
                set
                {
                    on = value;
                    Writes++;
                }
            }
        }

        private static ChoiceModel Choice(Func<int> get, Action<int> set, Func<bool> enabled = null) =>
            new ChoiceModel(3, get, set) { EnabledWhen = enabled };

        [Fact]
        public void ABindPaintsThePartsFlagsAtOnce()
        {
            var c = Choice(() => 1, i => { });
            var cells = new[] { new Paint(), new Paint(), new Paint() };
            var b = new PartBinder(c);
            for (int i = 0; i < 3; i++) b.Bind(ChoiceModel.ItemSlot, i, cells[i]);
            Assert.Equal(StyleFlags.None, cells[0].Flags);
            Assert.Equal(StyleFlags.On, cells[1].Flags); // no keys' cursor before a key
        }

        [Fact]
        public void TheBinderRepaintsWhenTheModelsPartsChange()
        {
            int v = 0;
            var c = Choice(() => v, i => v = i);
            var cells = new[] { new Paint(), new Paint(), new Paint() };
            var b = new PartBinder(c);
            for (int i = 0; i < 3; i++) b.Bind(ChoiceModel.ItemSlot, i, cells[i]);
            int repaints = b.Repaints;
            c.Select(2, ChangeSource.Pointer);
            Assert.True(b.Repaints > repaints);
            Assert.Equal(StyleFlags.None, cells[0].Flags);
            Assert.Equal(StyleFlags.On, cells[2].Flags);
            // a key shows the keys' cursor
            repaints = b.Repaints;
            c.Key(PartKey.Left, ChangeSource.Keyboard);
            Assert.True(b.Repaints > repaints);
            Assert.Equal(StyleFlags.On | StyleFlags.Highlighted, cells[1].Flags);
            // a sync that sees nothing new repaints nothing
            repaints = b.Repaints;
            c.Sync();
            Assert.Equal(repaints, b.Repaints);
        }

        [Fact]
        public void TheBinderSetsOnlyTheFlagsOfItsMask()
        {
            var c = Choice(() => 0, i => { });
            var cell = new Paint { Flags = StyleFlags.Hover | StyleFlags.Press };
            new PartBinder(c, StyleFlags.On).Bind(ChoiceModel.ItemSlot, 0, cell);
            Assert.Equal(StyleFlags.Hover | StyleFlags.Press | StyleFlags.On, cell.Flags);
        }

        [Fact]
        public void TheBinderWritesInteractableOnlyWhenDisabledChanges()
        {
            bool on = true;
            var c = Choice(() => 0, i => { }, () => on);
            var control = new Control();
            var b = new PartBinder(c);
            b.Bind(ChoiceModel.ItemSlot, 0, new Paint(), control);
            // enabled at the bind: something else may own the control's state, so nothing is written
            Assert.Equal(0, control.Writes);
            on = false;
            c.Sync();
            Assert.False(control.Interactable);
            Assert.Equal(1, control.Writes);
            b.Repaint();
            Assert.Equal(1, control.Writes);
            on = true;
            c.Sync();
            Assert.True(control.Interactable);
            Assert.Equal(2, control.Writes);
        }

        [Fact]
        public void APartBoundWhileDisabledIsTurnedOffAtTheBind()
        {
            var c = Choice(() => 0, i => { }, () => false);
            var control = new Control();
            new PartBinder(c).Bind(ChoiceModel.ItemSlot, 1, null, control);
            Assert.False(control.Interactable);
        }

        [Fact]
        public void BoundRowsPaintTheItemsTheirRowsShow()
        {
            int body = 0;
            var combo = new ComboModel(() => body, (i, s) => body = i);
            combo.SetItems(new[] { "Kerbin", "Duna", "Mun", "Minmus" });
            combo.Open();
            // two pooled rows showing items 2 and 3
            var rows = new[] { new Paint(), new Paint() };
            int first = 2;
            var b = new PartBinder(combo).BindRows(ComboModel.RowSlot, r => r >= first && r < first + rows.Length ? rows[r - first] : null);
            Assert.Equal(StyleFlags.None, rows[0].Flags);
            combo.Handle(ScopeKeys.Down);
            combo.Handle(ScopeKeys.Down);
            Assert.Equal(StyleFlags.Highlighted, rows[0].Flags);
            // scrolled: the same rows show items 0 and 1, and the view asks for a repaint
            first = 0;
            b.Repaint();
            Assert.Equal(StyleFlags.On, rows[0].Flags);
            Assert.Equal(StyleFlags.None, rows[1].Flags);
        }

        [Fact]
        public void AnItemTheSlotHasNotNowPaintsAsNoFlags()
        {
            var combo = new ComboModel(() => 0, (i, s) => { });
            combo.SetItems(new[] { "Kerbin", "Duna" });
            var row = new Paint { Flags = StyleFlags.Highlighted };
            new PartBinder(combo).Bind(ComboModel.RowSlot, 0, row);
            Assert.Equal(StyleFlags.None, row.Flags); // the list is closed: no rows
        }

        [Fact]
        public void ExpandedHasNoStyleUnlessTheBinderAsksForOne()
        {
            var popover = new PopoverModel();
            var plain = new Paint();
            var asked = new Paint();
            new PartBinder(popover).Bind(PopoverModel.TriggerSlot, 0, plain);
            new PartBinder(popover, StyleStates.FromModel, StyleFlags.Highlighted).Bind(PopoverModel.TriggerSlot, 0, asked);
            Assert.True(popover.Open(this, ChangeSource.Pointer));
            Assert.Equal(StyleFlags.None, plain.Flags);
            Assert.Equal(StyleFlags.Highlighted, asked.Flags);
            popover.Close(CloseReason.Program, ChangeSource.Pointer);
            Assert.Equal(StyleFlags.None, asked.Flags);
        }

        [Fact]
        public void AnExpandedPartPaintedAsHighlightedLeavesTheFlagsOfTheOtherStatesAlone()
        {
            var menubar = new MenubarModel { Clock = () => 0 };
            bool enabled = true;
            menubar.AddMenu("File", () => new[] { MenuEntry.Item("New", s => { }) }, () => enabled);
            var trigger = new Paint { Flags = StyleFlags.On };
            var control = new Control();
            var b = new PartBinder(menubar, StyleStates.FromModel, StyleFlags.Highlighted);
            b.Bind(MenubarModel.TriggerSlot, 0, trigger, control);
            menubar.Open(0, ChangeSource.Pointer);
            Assert.Equal(StyleFlags.Highlighted, trigger.Flags); // On was the binder's to clear (it is in its mask)
            enabled = false;
            b.Repaint();
            Assert.Equal(StyleFlags.Highlighted | StyleFlags.Disabled, trigger.Flags);
            Assert.False(control.Interactable);
        }

        [Fact]
        public void ARepaintAllocatesNothing()
        {
            int body = 0;
            var combo = new ComboModel(() => body, (i, s) => body = i);
            combo.SetItems(new[] { "Kerbin", "Duna", "Mun", "Minmus" });
            combo.Open();
            var rows = new[] { new Paint(), new Paint(), new Paint(), new Paint() };
            var b = new PartBinder(combo).BindRows(ComboModel.RowSlot, r => rows[r]);
            b.Bind(ComboModel.ButtonSlot, 0, new Paint(), new Control());
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                b.Repaint();
                combo.Handle(ScopeKeys.Down);
                combo.Handle(ScopeKeys.Up);
            });
        }
    }
}
