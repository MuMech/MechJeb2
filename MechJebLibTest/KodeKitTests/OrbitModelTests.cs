/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>KodeKit's orbiting camera (a 3D figure's turn, tilt and zoom), without KSP or Unity.</summary>
    public class OrbitModelTests
    {
        private const double TOL = 1e-9;

        // the Topographic Map's: home 22°, 38°, 1; pitch 0 to 90; zoom 0.4 to 2
        private static OrbitModel Map() =>
            new OrbitModel(new OrbitView(22, 38, 1), 0, 90, 0.4, 2) { YawPerPx = 0.3, PitchPerPx = 0.25, ZoomPerNotch = 0.9 };

        [Fact]
        public void TheYawWrapsAndThePitchAndZoomAreHeld()
        {
            OrbitModel m = Map();
            m.Set(new OrbitView(400, 100, 5), ChangeSource.Program);
            Assert.Equal(40, m.Value.Yaw, 9);
            Assert.Equal(90, m.Value.Pitch);
            Assert.Equal(2, m.Value.Zoom);
            m.Set(new OrbitView(-30, -12, 0.01), ChangeSource.Program);
            Assert.Equal(330, m.Value.Yaw, 9);
            Assert.Equal(0, m.Value.Pitch);
            Assert.Equal(0.4, m.Value.Zoom);
        }

        [Fact]
        public void ANonFinitePartKeepsTheCurrentOne()
        {
            OrbitModel m = Map();
            m.Set(new OrbitView(100, 20, 1.5), ChangeSource.Program);
            Assert.False(m.Set(new OrbitView(double.NaN, double.PositiveInfinity, double.NaN), ChangeSource.Program));
            Assert.Equal(new OrbitView(100, 20, 1.5), m.Value);
            Assert.False(m.Drag(double.NaN, 0, ChangeSource.Pointer));
            Assert.False(m.Wheel(double.NaN, ChangeSource.Pointer));
        }

        [Fact]
        public void ADragMovesTheGroundWithThePointer()
        {
            // right turns the figure right (yaw falls), down tilts toward straight down; the pitch stops at its limits
            OrbitModel m = Map();
            m.Drag(100, 0, ChangeSource.Pointer);
            Assert.Equal(360 + 22 - 100 * 0.3, m.Value.Yaw, 9);
            m.Reset(ChangeSource.Pointer);
            m.Drag(0, -40, ChangeSource.Pointer);
            Assert.Equal(38 + 40 * 0.25, m.Value.Pitch, 9);
            m.Drag(0, -10000, ChangeSource.Pointer);
            Assert.Equal(90, m.Value.Pitch);
            m.Drag(0, 10000, ChangeSource.Pointer);
            Assert.Equal(0, m.Value.Pitch);
            m.Reset(ChangeSource.Pointer);
            m.Drag(1200, 0, ChangeSource.Pointer);
            Assert.Equal(22, m.Value.Yaw, 6); // 360° round
        }

        [Fact]
        public void TheWheelZoomsCloserTowardTheFigureWithinTheHostsLimits()
        {
            OrbitModel m = Map();
            m.Wheel(1, ChangeSource.Pointer);
            Assert.Equal(0.9, m.Value.Zoom, 9);
            m.ZoomLimits = (OrbitView v, out double min, out double max) =>
            {
                min = 0.5;
                max = 1.5;
            };
            m.Wheel(50, ChangeSource.Pointer);
            Assert.Equal(0.5, m.Value.Zoom, 9);
            m.Wheel(-50, ChangeSource.Pointer);
            Assert.Equal(1.5, m.Value.Zoom, 9);
        }

        [Fact]
        public void KeysTurnTiltZoomAndGoHome()
        {
            OrbitModel m = Map();
            Assert.True(m.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(22 + m.KeyYaw, m.Value.Yaw, 9);
            Assert.True(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.True(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(22 - m.KeyYaw, m.Value.Yaw, 9);
            Assert.True(m.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Equal(38 + m.KeyPitch, m.Value.Pitch, 9);
            Assert.True(m.Key(PartKey.Down, ChangeSource.Keyboard));
            Assert.True(m.Key(PartKey.PageUp, ChangeSource.Keyboard));
            Assert.Equal(0.9, m.Value.Zoom, 9);
            Assert.True(m.Key(PartKey.PageDown, ChangeSource.Keyboard));
            Assert.Equal(1, m.Value.Zoom, 9);
            Assert.True(m.Key(PartKey.Home, ChangeSource.Keyboard));
            Assert.Equal(m.Home, m.Value);
            Assert.False(m.Key(PartKey.Home, ChangeSource.Keyboard));
            Assert.False(m.Key(PartKey.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void AChangeIsAValueChangeWithItsSourceAndReasonAndNoneWhenTheViewStays()
        {
            OrbitModel m = Map();
            var seen = new List<ValueChange<OrbitView>>();
            m.ValueChanged += e => seen.Add(e);
            m.Drag(10, 0, ChangeSource.Pointer);
            m.Wheel(1, ChangeSource.Agent);
            m.Key(PartKey.Up, ChangeSource.Keyboard);
            m.Reset(ChangeSource.Pointer);
            m.Reset(ChangeSource.Pointer);
            m.Drag(0, 0, ChangeSource.Pointer);
            Assert.Equal(4, seen.Count);
            Assert.Equal(ChangeReason.Drag, seen[0].Reason);
            Assert.Equal(new OrbitView(22, 38, 1), seen[0].Old);
            Assert.Equal(ChangeSource.Agent, seen[1].Source);
            Assert.Equal(ChangeReason.Wheel, seen[1].Reason);
            Assert.Equal(ChangeReason.KeyPress, seen[2].Reason);
            Assert.Equal(m.Home, seen[3].New);
            Assert.Equal(ChangeSource.Pointer, m.LastSource);
        }

        [Fact]
        public void ADisabledViewChangesNothing()
        {
            OrbitModel m = Map();
            m.Enabled = false;
            Assert.False(m.Drag(100, 100, ChangeSource.Pointer));
            Assert.False(m.Wheel(3, ChangeSource.Pointer));
            Assert.False(m.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(m.Home, m.Value);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.True(parts[0].Has(PartFlags.Disabled));
        }

        // an act as the bridge runs it on a model with no commit target: null when done, else why not
        private static string Act(OrbitModel m, string action, params string[] args)
        {
            Assert.True(ControlActions.RunModel(m, action, args, out string refusal));
            return refusal;
        }

        [Fact]
        public void TheAgentsVerbsCallTheModel()
        {
            OrbitModel m = Map();
            Assert.Null(Act(m, "set", "200", "25", "1.4"));
            Assert.Equal(new OrbitView(200, 25, 1.4), m.Value);
            Assert.Equal(ChangeSource.Agent, m.LastSource);
            Assert.Equal("200 25 1.4", m.Value.ToString());
            Assert.Null(Act(m, "drag", "10", "0"));
            Assert.Equal(197, m.Value.Yaw, 9);
            Assert.Null(Act(m, "wheel", "1"));
            Assert.Equal(1.26, m.Value.Zoom, 9);
            Assert.Null(Act(m, "key", "home"));
            Assert.Equal(m.Home, m.Value);
            Assert.Null(Act(m, "reset"));
            Assert.NotNull(Act(m, "set", "1"));
            Assert.NotNull(Act(m, "spin"));
            Assert.NotNull(Act(m, "key", "nope"));
            m.Enabled = false;
            Assert.Equal("the 3D view is disabled", Act(m, "reset"));
        }

        [Fact]
        public void TheBridgeListsTheViewAsItsValue()
        {
            OrbitModel m = Map();
            m.Label = "<b>Topographic Map</b>";
            var info = new ControlInfo();
            IAgentControl a = m;
            a.Read(null, info);
            Assert.Equal("orbit", a.Kind(null));
            Assert.Equal("orbit", info.Kind);
            Assert.Equal("Topographic Map", info.Label);
            Assert.Equal("22 38 1", info.Value);
            Assert.Equal(new[] { "set", "drag", "wheel", "key", "reset", "click" }, info.Actions);
            Assert.True(info.Enabled);
            m.Enabled = false;
            a.Read(null, info);
            Assert.False(info.Enabled);
        }

        [Fact]
        public void AClickOnTheFigureIsToldWithItsPlaceAndChangesNoView()
        {
            OrbitModel m = Map();
            double cu = double.NaN, cv = double.NaN;
            ChangeSource cs = ChangeSource.Program;
            int clicks = 0, changes = 0;
            m.Clicked += (u, v, s) =>
            {
                clicks++;
                cu = u;
                cv = v;
                cs = s;
            };
            m.ValueChanged += e => changes++;
            Assert.True(m.Click(0.25, 0.75, ChangeSource.Pointer));
            Assert.Equal(1, clicks);
            Assert.Equal(0.25, cu);
            Assert.Equal(0.75, cv);
            Assert.Equal(ChangeSource.Pointer, cs);
            Assert.Equal(0, changes);
            // off the figure, not a number, or disabled: no click
            Assert.False(m.Click(1.5, 0.5, ChangeSource.Pointer));
            Assert.False(m.Click(double.NaN, 0.5, ChangeSource.Pointer));
            m.Enabled = false;
            Assert.False(m.Click(0.5, 0.5, ChangeSource.Pointer));
            Assert.Equal(1, clicks);
            m.Enabled = true;
            Assert.Null(Act(m, "click", "0.5", "0.4"));
            Assert.Equal(2, clicks);
            Assert.Equal(ChangeSource.Agent, cs);
            Assert.NotNull(Act(m, "click", "2", "0.4"));
            Assert.NotNull(Act(m, "click", "0.5"));
            Assert.Equal(2, clicks);
        }

        [Fact]
        public void ADragDoesNotAllocate()
        {
            OrbitModel m = Map();
            m.ValueChanged += e => { };
            m.Drag(1, 1, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                m.Drag(1, 1, ChangeSource.Pointer);
                m.Wheel(1, ChangeSource.Pointer);
            });
        }
    }
}
