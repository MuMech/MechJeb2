/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     The aircraft the plane autopilot is tested on.  They are KSP-like, not copies of real planes.
    /// </summary>
    public static class Fleet
    {
        private const Axes ELEVON = Axes.PITCH | Axes.ROLL;

        public static Plane Prop() =>
            new Plane("prop", 3, new V3(9, 9, 16), 0.55, 6) { FullThrust = 14, PropellerPower = 450, SpoolUp = 2, SpoolDown = 2 }
                .WingPair(-0.05, 2.6, 0, 0.75, 2)
                .ControlPair(-0.35, 4.4, 0, 0.18, 20, 30, Axes.ROLL, 2)
                .ControlPair(-4.2, 1, 0, 0.25, 20, 30, Axes.PITCH)
                .Rudder(-4.4, 0, -0.9, 0.37, 0.4, 20, 30);

        public static Plane Airliner() => AirlinerWithAilerons("airliner", 0);

        /// <summary>The airliner with so little drag that it hardly slows down on a final.</summary>
        public static Plane CleanAirliner() => AirlinerWithAilerons("clean airliner", 0, 1);

        /// <summary>The airliner with swept ailerons: stock gives them less of the roll command.</summary>
        public static Plane SweptAirliner() => AirlinerWithAilerons("swept airliner", 25);

        /// <summary>Not among <see cref="All" />: only landings and takeoffs move the flaps.</summary>
        public static Plane AirlinerWithFlaps() => AirlinerWithAilerons("airliner with flaps", 0).MovingFlapPair(0.2, 6, 0, 1.72, 15, 1);

        private static Plane AirlinerWithAilerons(string name, double sweep, double bodyDrag = 3) =>
            new Plane(name, 60, new V3(1100, 2600, 3500), bodyDrag, 30) { FullThrust = 384, SpoolUp = 0.12, SpoolDown = 0.5 }
                .WingPair(0.9, 7, 0, 11, 3)
                .ControlPair(-1, 13, 0, 0.86, 15, 25, Axes.ROLL, 2, sweep: sweep)
                .WingPair(-16, 3, -1, 1.6)
                .ControlPair(-17, 3, -1, 0.86, 15, 25, Axes.PITCH)
                .Rudder(-16, 0, -4, 2.69, 0.37, 15, 25);

        /// <summary>A light plane with a large tail far behind: very stable in pitch, so its load follows late.</summary>
        public static Plane VeryStable() =>
            new Plane("very stable", 54, new V3(1100, 450, 1300), 3, 30) { FullThrust = 384, SpoolUp = 0.12, SpoolDown = 0.5 }
                .WingPair(-1, 7, 0, 7, 3)
                .ControlPair(-2.9, 13, 0, 0.86, 15, 25, Axes.ROLL, 2)
                .WingPair(-16, 3, -1, 3.2)
                .ControlPair(-17, 3, -1, 2.6, 25, 25, Axes.PITCH)
                .Rudder(-16, 0, -4, 2.69, 0.37, 15, 25);

        public static Plane Fighter() => FighterWithWingAt("fighter", 0.1);

        /// <summary>The fighter with its wing moved forward, until its angle of attack doubles every 0.2 s without control.</summary>
        public static Plane TooUnstable() => FighterWithWingAt("fighter, too unstable", 1.1);

        private static Plane FighterWithWingAt(string name, double wing) =>
            new Plane(name, 12, new V3(16, 95, 105), 1.1, 14) { FullThrust = 180, SpoolUp = 0.8, SpoolDown = 0.8 }
                .WingPair(wing, 1.8, 0, 2.6)
                .ControlPair(wing - 1.7, 2.6, 0, 0.42, 20, 30, ELEVON)
                .ControlPair(3.6, 1, -0.2, 0.4, 20, 35, Axes.PITCH)
                .Rudder(-4, 0.8, -1, 0.65, 0.4, 20, 35)
                .Rudder(-4, -0.8, -1, 0.65, 0.4, 20, 35);

        public static Plane Orbiter() =>
            new Plane("orbiter", 30, new V3(190, 1000, 1100), 5, 30)
                {
                    ReactionWheels = new V3(20, 30, 30), AirbrakeArea = 9, AspectRatio = 2
                }
                .WingPair(-0.5, 3.2, 0.5, 4)
                .ControlPair(-5.6, 3.4, 0.5, 1.16, 25, 40, ELEVON)
                .WingPair(6, 1.6, 0.4, 0.5)
                .Rudder(-6.5, 0, -3.2, 3.49, 0.29, 25, 35);

        /// <summary>The orbiter with a rudder that turns past its stall, as the Shuttle's does, and without reaction wheels.</summary>
        public static Plane LongRudder() =>
            new Plane("long rudder", 30, new V3(190, 1000, 1100), 5, 30) { AirbrakeArea = 9, AspectRatio = 2 }
                .WingPair(-0.5, 3.2, 0.5, 4)
                .ControlPair(-5.6, 3.4, 0.5, 1.16, 25, 40, ELEVON)
                .WingPair(6, 1.6, 0.4, 0.5)
                .Rudder(-6.5, 0, -3.2, 3.49, 0.29, 35, 35);

        public static Plane Glider() =>
            new Plane("glider", 1.5, new V3(14, 4, 17), 0.08, 1) { AspectRatio = 12 }
                .WingPair(0.14, 3.5, 0, 0.55, 2)
                .ControlPair(-0.25, 6, 0, 0.12, 15, 25, Axes.ROLL, 2)
                .ControlPair(-3.8, 0.8, 0, 0.12, 20, 30, Axes.PITCH)
                .Rudder(-4, 0, -0.7, 0.2, 0.4, 20, 30);

        public static Plane Tailless() =>
            new Plane("tailless", 9, new V3(55, 22, 75), 0.7, 10) { FullThrust = 70, SpoolUp = 0.4, SpoolDown = 0.5 }
                .WingPair(-0.15, 3, 0, 2)
                .ControlPair(-1.9, 3.6, 0, 0.42, 20, 30, ELEVON)
                .Fin(-2, 5.5, -0.5, 0.25)
                .Fin(-2, -5.5, -0.5, 0.25);

        public static Plane WeakControls() =>
            new Plane("weak controls", 25, new V3(300, 700, 900), 1.6, 25) { FullThrust = 130, SpoolUp = 0.4, SpoolDown = 0.5 }
                .WingPair(0.75, 4.5, 0, 5, 2)
                .ControlPair(-0.6, 5.5, 0, 0.18, 10, 20, Axes.ROLL, 1)
                .ControlPair(-8, 1.5, 0, 0.25, 10, 20, Axes.PITCH)
                .WingPair(-7.6, 1.5, 0, 0.6)
                .Rudder(-8, 0, -2, 1.2, 0.2, 10, 20);

        public static Plane ReversedPair() =>
            new Plane("one elevon pair reversed", 9, new V3(55, 45, 85), 0.7, 10) { FullThrust = 70, SpoolUp = 0.4, SpoolDown = 0.5 }
                .WingPair(0.45, 3, 0, 2)
                .ControlPair(-2.6, 2.4, 0, 0.42, 20, 30, ELEVON)
                .ControlPair(-2.6, 3.6, 0, 0.25, 20, 30, ELEVON, authority: -1)
                .Rudder(-3.5, 0, -1.2, 0.61, 0.4, 25, 25);

        public static Plane WheelHeavy() =>
            new Plane("wheel heavy", 6, new V3(10, 25, 30), 0.8, 8)
                {
                    FullThrust = 60, SpoolUp = 0.4, SpoolDown = 0.5, ReactionWheels = new V3(45, 60, 45)
                }
                .WingPair(-0.15, 2.2, 0, 1.6)
                .ControlPair(-3, 1, 0, 0.12, 20, 30, ELEVON)
                .Rudder(-3.2, 0, -0.9, 0.37, 0.4, 20, 30);

        public static IEnumerable<Plane> All()
        {
            yield return Prop();
            yield return Airliner();
            yield return SweptAirliner();
            yield return Fighter();
            yield return TooUnstable();
            yield return Orbiter();
            yield return Glider();
            yield return Tailless();
            yield return WeakControls();
            yield return ReversedPair();
            yield return WheelHeavy();
        }
    }
}
