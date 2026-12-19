/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>KodeKit's size steps with an automatic mode (the Topographic Map's "+", circle and "−"), without KSP or Unity.</summary>
    public class ZoomStepsModelTests
    {
        // the map's six sizes, automatic, the host showing step 2
        private static ZoomStepsModel Map()
        {
            var m = new ZoomStepsModel(6, new ZoomSteps(true, 2));
            m.Shown = 2;
            return m;
        }

        [Fact]
        public void PlusAndMinusStepFromTheSizeShownAndSwitchToByHand()
        {
            ZoomStepsModel m = Map();
            m.Shown = 4; // the host's automatic step, not the kept one
            Assert.True(m.In(ChangeSource.Pointer));
            Assert.Equal(new ZoomSteps(false, 3), m.Value);
            Assert.Equal(3, m.Current);
            m.Shown = 0; // ignored by hand
            Assert.Equal(3, m.Current);
            Assert.True(m.Out(ChangeSource.Pointer));
            Assert.Equal(new ZoomSteps(false, 4), m.Value);
        }

        [Fact]
        public void TheEndsGreyOut()
        {
            ZoomStepsModel m = Map();
            m.Set(new ZoomSteps(false, 0), ChangeSource.Program);
            Assert.False(m.CanIn);
            Assert.True(m.CanOut);
            Assert.False(m.In(ChangeSource.Pointer));
            m.Set(new ZoomSteps(false, 5), ChangeSource.Program);
            Assert.True(m.CanIn);
            Assert.False(m.CanOut);
            Assert.False(m.Out(ChangeSource.Pointer));
            // automatic: the ends are the host's step's
            m.Set(new ZoomSteps(true, 5), ChangeSource.Program);
            m.Shown = 0;
            Assert.False(m.CanIn);
            Assert.True(m.CanOut);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Equal(new[] { "in", "auto", "out" }, parts.ConvertAll(p => p.Name).ToArray());
            Assert.True(parts[0].Has(PartFlags.Disabled));
            Assert.True(parts[1].Has(PartFlags.On));
            Assert.False(parts[2].Has(PartFlags.Disabled));
        }

        [Fact]
        public void TheCircleTogglesAutomaticAndByHand()
        {
            ZoomStepsModel m = Map();
            m.Shown = 3;
            Assert.True(m.ToggleAuto(ChangeSource.Pointer)); // to by hand, at the step shown
            Assert.Equal(new ZoomSteps(false, 3), m.Value);
            m.Shown = 1;
            Assert.True(m.ToggleAuto(ChangeSource.Pointer)); // back to automatic: the host's step at once
            Assert.True(m.Value.Auto);
            Assert.Equal(1, m.Current);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.True(parts[1].Has(PartFlags.On));
        }

        [Fact]
        public void AStepIsHeldToTheStepsAndADisabledModelChangesNothing()
        {
            var m = new ZoomStepsModel(6, new ZoomSteps(false, 9));
            Assert.Equal(5, m.Value.Step);
            m.Set(new ZoomSteps(false, -3), ChangeSource.Program);
            Assert.Equal(0, m.Value.Step);
            m.Enabled = false;
            Assert.False(m.Out(ChangeSource.Pointer));
            Assert.False(m.ToggleAuto(ChangeSource.Pointer));
            Assert.False(m.CanIn || m.CanOut);
            Assert.Equal(new ZoomSteps(false, 0), m.Value);
        }

        [Fact]
        public void AChangeIsAValueChangeWithItsSourceAndReasonAndNoneWhenNothingChanged()
        {
            ZoomStepsModel m = Map();
            var seen = new List<ValueChange<ZoomSteps>>();
            m.ValueChanged += e => seen.Add(e);
            m.In(ChangeSource.Pointer);
            m.ToggleAuto(ChangeSource.Agent);
            m.Set(m.Value, ChangeSource.Program);
            Assert.Equal(2, seen.Count);
            Assert.Equal(ChangeReason.Step, seen[0].Reason);
            Assert.Equal(new ZoomSteps(true, 2), seen[0].Old);
            Assert.Equal(ChangeSource.Agent, seen[1].Source);
            Assert.Equal(ChangeReason.ItemPress, seen[1].Reason);
            Assert.Equal("auto", m.Value.ToString());
            Assert.Equal("1", new ZoomSteps(false, 1).ToString());
        }
    }
}
