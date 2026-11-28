/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>A popover (PopoverModel): a panel under a trigger, with its own close rules.</summary>
    public class PopoverModelTests
    {
        private static readonly object Trigger = "trigger";

        [Fact]
        public void OpeningRecordsTheOwnerAndTheSourceAndRaisesTheEventsOnce()
        {
            var m = new PopoverModel { Label = "Filters" };
            var changes = new List<OpenChange>();
            int opened = 0;
            m.OpenChanged += c => changes.Add(c);
            m.Opened += () => opened++;
            Assert.True(m.Open(Trigger, ChangeSource.Pointer));
            Assert.False(m.Open(Trigger, ChangeSource.Pointer));
            Assert.True(m.IsOpen);
            Assert.Same(Trigger, m.Owner);
            Assert.Equal(ChangeSource.Pointer, m.LastSource);
            Assert.Equal(1, opened);
            Assert.Single(changes);
            Assert.True(changes[0].Open);
        }

        [Fact]
        public void ClosingRecordsTheReasonOnceAndForgetsTheOwner()
        {
            var m = new PopoverModel();
            var reasons = new List<CloseReason>();
            m.Closed += r => reasons.Add(r);
            m.Open(Trigger, ChangeSource.Pointer);
            Assert.True(m.Close(CloseReason.OwnerClosed, ChangeSource.Program));
            Assert.False(m.Close(CloseReason.Program, ChangeSource.Program));
            Assert.False(m.IsOpen);
            Assert.Null(m.Owner);
            Assert.Equal(CloseReason.OwnerClosed, m.LastClose);
            Assert.Equal(new[] { CloseReason.OwnerClosed }, reasons.ToArray());
        }

        [Fact]
        public void ThePressOnTheTriggerTogglesItAsTheTriggersOwnPress()
        {
            var m = new PopoverModel { Label = "Filters" };
            Assert.True(m.Press(PopoverModel.TriggerSlot, 0, ChangeSource.Pointer));
            Assert.True(m.IsOpen);
            Assert.True(m.Press(PopoverModel.TriggerSlot, 0, ChangeSource.Pointer));
            Assert.False(m.IsOpen);
            Assert.Equal(CloseReason.Program, m.LastClose);
            Assert.False(m.Press(PopoverModel.PanelSlot, 0, ChangeSource.Pointer));
        }

        [Fact]
        public void AnOutsidePressClosesItByDefault()
        {
            var m = new PopoverModel();
            m.Open(Trigger, ChangeSource.Pointer);
            Assert.True(m.OutsidePress());
            Assert.Equal(CloseReason.OutsidePress, m.LastClose);
            Assert.Equal(ChangeSource.Pointer, m.LastSource);
        }

        [Fact]
        public void WithCloseOnOutsideOffAnOutsidePressLeavesItOpen()
        {
            var m = new PopoverModel { CloseOnOutside = false };
            m.Open(Trigger, ChangeSource.Pointer);
            Assert.False(m.OutsidePress());
            Assert.True(m.IsOpen);
            Assert.False(m.ClosesOnOutside);
        }

        [Fact]
        public void AModalPopoverTakesTheOutsidePressAndStaysOpenButAnOwnerClosingStillClosesIt()
        {
            var m = new PopoverModel { Modal = true };
            m.Open(Trigger, ChangeSource.Pointer);
            Assert.False(m.OutsidePress());
            Assert.True(m.IsOpen);
            Assert.True(m.Close(CloseReason.OwnerClosed, ChangeSource.Program));
        }

        [Fact]
        public void ItIsNotModalByDefault()
        {
            var m = new PopoverModel();
            Assert.False(m.Modal);
            Assert.True(m.CloseOnOutside);
        }

        [Fact]
        public void EscapeClosesItOnTheModelsKeyAndNoOtherKeyDoes()
        {
            var m = new PopoverModel();
            m.Open(Trigger, ChangeSource.Pointer);
            foreach (PartKey k in System.Enum.GetValues(typeof(PartKey)))
                if (k != PartKey.Escape) Assert.False(m.Key(k, ChangeSource.Keyboard));
            Assert.True(m.IsOpen);
            Assert.True(m.Key(PartKey.Escape, ChangeSource.Keyboard));
            Assert.Equal(CloseReason.Escape, m.LastClose);
            Assert.Equal(ChangeSource.Keyboard, m.LastSource);
            Assert.False(m.Key(PartKey.Escape, ChangeSource.Keyboard));
        }

        [Fact]
        public void ThePanelIsAPartOnlyWhileItIsOpenAndTheTriggerIsExpanded()
        {
            var m = new PopoverModel { Label = "Filters" };
            Assert.Equal(0, m.ItemCount(PopoverModel.PanelSlot));
            Assert.False(m.Flags(PopoverModel.TriggerSlot, 0).HasFlag(PartFlags.Expanded));
            m.Open(Trigger, ChangeSource.Pointer);
            Assert.Equal(1, m.ItemCount(PopoverModel.PanelSlot));
            Assert.True(m.Flags(PopoverModel.TriggerSlot, 0).HasFlag(PartFlags.Expanded));
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Equal(PartRole.Dialog, parts.Single(p => p.Name == "panel").Role);
        }

        [Fact]
        public void ThePartsMoveWhenItOpensAndCloses()
        {
            var m = new PopoverModel();
            int v = m.PartsVersion;
            m.Open(Trigger, ChangeSource.Pointer);
            Assert.True(m.PartsVersion > v);
            v = m.PartsVersion;
            m.Close(CloseReason.Program, ChangeSource.Program);
            Assert.True(m.PartsVersion > v);
        }

        [Fact]
        public void ToggleAndReadingTheFlagsAllocateNothing()
        {
            var m = new PopoverModel { Label = "Filters" };
            m.Toggle(Trigger, ChangeSource.Pointer);
            m.Toggle(Trigger, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    m.Toggle(Trigger, ChangeSource.Pointer);
                    m.Flags(PopoverModel.TriggerSlot, 0);
                    m.ItemCount(PopoverModel.PanelSlot);
                    m.OutsidePress();
                }
            });
        }
    }
}
