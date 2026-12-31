/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>The commands a control surface answers to.</summary>
    [Flags]
    public enum Axes
    {
        NONE  = 0,
        ROLL  = 1,
        PITCH = 2,
        YAW   = 4
    }

    /// <summary>
    ///     A wing, a fin or a control surface.  Body axes: x forward, y right, z down, in metres from the centre of mass.
    /// </summary>
    public sealed class Surface
    {
        public V3 Position;
        public V3 Normal;

        /// <summary>From the hinge to the leading edge, square to the normal.  It points outwards on a wing swept back.</summary>
        public V3 Chord = V3.forward;

        /// <summary>The axis the surface turns about.</summary>
        public V3 Hinge => V3.Cross(Chord, Normal);

        /// <summary>KSP's deflectionLiftCoeff.</summary>
        public double Size;

        /// <summary>The part of the surface that turns, 0 for a wing, 1 for an all-moving surface.</summary>
        public double MovingShare;

        /// <summary>Largest deflection [rad].</summary>
        public double Range;

        /// <summary>How fast it turns, in ranges per second.</summary>
        public double Speed;

        public Axes Axes;

        /// <summary>KSP's authority limiter over 100: below 0 the builder reversed the surface.</summary>
        public double Authority = 1;

        /// <summary>Deflection added by a deployed surface (a flap), in ranges.</summary>
        public double Deployed;

        /// <summary>The same for a flap that the autopilot moves, when it is out.  0 for another surface.</summary>
        public double DeployedWhenOut;

        public bool Moves => MovingShare > 0;
    }

    /// <summary>
    ///     An aircraft of the simulator: mass in tonnes, inertia in t m², forces in kN, areas in m².
    /// </summary>
    public sealed class Plane
    {
        public readonly string  Name;
        public          double  Mass;
        public          V3      Inertia;
        public readonly double  FrontArea;
        public readonly double  SideArea;
        public readonly List<Surface> Surfaces = new List<Surface>();

        /// <summary>Torque of the reaction wheels about each axis [kN m].</summary>
        public V3 ReactionWheels = V3.zero;

        /// <summary>Full thrust [kN], 0 for a plane without an engine.</summary>
        public double FullThrust;

        /// <summary>Power of a propeller [kW]: its thrust is at most the power over the speed.  0 for a jet.</summary>
        public double PropellerPower;

        /// <summary>How fast the engine follows the throttle, up and down [1/s].</summary>
        public double SpoolUp = 1, SpoolDown = 1;

        /// <summary>Drag area added by the airbrakes, fully open [m²].</summary>
        public double AirbrakeArea;

        /// <summary>The brakes are split rudders, which stay closed in the flare.  Airbrakes may open there.</summary>
        public bool BrakesAreSplitRudders;

        /// <summary>Its wheels can brake.  Else only their rolling friction and the drag stop it.</summary>
        public bool HasWheelBrakes = true;

        /// <summary>How far the nose is below the horizon when the plane stands on its wheels [rad].</summary>
        public double StandsNoseDown;

        /// <summary>The nose wheel is broken: the plane stands on what is left of it, and that never tells that it touches.</summary>
        public bool NoseWheelIsBroken;

        /// <summary>Aspect ratio of the wings, used by the FAR-like aerodynamics.</summary>
        public double AspectRatio = 4;

        /// <summary>The lag of its control surfaces in the FAR-like aerodynamics [s].  The autopilot's model has FAR's usual one.</summary>
        public double SurfaceLag = FarLikeAerodynamics.SURFACE_LAG;

        /// <summary>
        ///     Lift that a full pull adds to that of the elevator, for a dynamic pressure of 1 kPa and without any moment [kN].  Below 0
        ///     it is lost, as by a larger elevator nearer to the centre of mass.
        /// </summary>
        public double ExtraLiftOfPull;

        public Plane(string name, double mass, V3 inertia, double frontArea, double sideArea)
        {
            Name      = name;
            Mass      = mass;
            Inertia   = inertia;
            FrontArea = frontArea;
            SideArea  = sideArea;
        }

        /// <summary>The same wing on both sides, raised by an incidence in degrees.</summary>
        public Plane WingPair(double x, double y, double z, double size, double incidence = 0)
        {
            Surfaces.Add(Wing(x, y, z, size, incidence));
            Surfaces.Add(Wing(x, -y, z, size, incidence));
            return this;
        }

        /// <summary>The same control surface on both sides; range and sweep in degrees, speed in degrees per second.</summary>
        public Plane ControlPair(double x, double y, double z, double size, double range, double speed, Axes axes, double incidence = 0,
            double authority = 1, double sweep = 0)
        {
            Surfaces.Add(MakeControl(Wing(x, y, z, size, incidence, sweep), 1, range, speed, axes, authority));
            Surfaces.Add(MakeControl(Wing(x, -y, z, size, incidence, -sweep), 1, range, speed, axes, authority));
            return this;
        }

        /// <summary>Flaps on both sides, deployed by a share of their range.  They answer to no command.</summary>
        public Plane FlapPair(double x, double y, double z, double size, double range, double deployed)
        {
            ControlPair(x, y, z, size, range, 20, Axes.NONE);
            Surfaces[Surfaces.Count - 1].Deployed = deployed;
            Surfaces[Surfaces.Count - 2].Deployed = deployed;
            return this;
        }

        /// <summary>A flap on both sides that the autopilot may put out, by a share of its range.  It answers to no command.</summary>
        public Plane MovingFlapPair(double x, double y, double z, double size, double range, double whenOut)
        {
            ControlPair(x, y, z, size, range, 25, Axes.NONE);
            Surfaces[Surfaces.Count - 1].DeployedWhenOut = whenOut;
            Surfaces[Surfaces.Count - 2].DeployedWhenOut = whenOut;
            return this;
        }

        private bool _flapsOut;

        public bool HasFlaps => Surfaces.Exists(surface => surface.DeployedWhenOut != 0);

        public bool FlapsOut
        {
            get => _flapsOut;
            set
            {
                _flapsOut = value;
                foreach (Surface surface in Surfaces)
                    if (surface.DeployedWhenOut != 0)
                        surface.Deployed = value ? surface.DeployedWhenOut : 0;
            }
        }

        /// <summary>Moves the centre of mass towards the tail [m].</summary>
        public void MoveMassBack(double distance)
        {
            foreach (Surface surface in Surfaces)
                surface.Position += new V3(distance, 0, 0);
        }

        public Plane Fin(double x, double y, double z, double size)
        {
            Surfaces.Add(new Surface { Position = new V3(x, y, z), Normal = V3.right, Size = size });
            return this;
        }

        /// <summary>A fin whose rear part is a rudder.</summary>
        public Plane Rudder(double x, double y, double z, double size, double movingShare, double range, double speed)
        {
            var fin = new Surface { Position = new V3(x, y, z), Normal = V3.right, Size = size };
            Surfaces.Add(MakeControl(fin, movingShare, range, speed, Axes.YAW, 1));
            return this;
        }

        /// <param name="turn">Turns the chord to the right [deg]: above 0 it sweeps a right wing back.</param>
        private static Surface Wing(double x, double y, double z, double size, double incidence, double turn = 0)
        {
            double angle = Deg2Rad(incidence);
            double chordTurn = Deg2Rad(turn);
            var straightChord = new V3(Cos(angle), 0, -Sin(angle));
            return new Surface
            {
                Position = new V3(x, y, z),
                Normal   = new V3(-Sin(angle), 0, -Cos(angle)),
                Chord    = Cos(chordTurn) * straightChord + Sin(chordTurn) * V3.right,
                Size     = size
            };
        }

        private static Surface MakeControl(Surface surface, double movingShare, double range, double speed, Axes axes, double authority)
        {
            surface.MovingShare = movingShare;
            surface.Range       = Deg2Rad(range);
            surface.Speed       = speed / range;
            surface.Axes        = axes;
            surface.Authority   = authority;
            return surface;
        }
    }
}
