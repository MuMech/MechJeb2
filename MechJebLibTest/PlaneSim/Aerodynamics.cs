/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     The forces of the air on a plane [kN, kN m], in body axes.  The stock and the FAR-like form differ in how a
    ///     surface lifts and stalls, how it mixes the commands and how it moves.
    /// </summary>
    public abstract class Aerodynamics
    {
        protected readonly Plane Plane;

        protected Aerodynamics(Plane plane)
        {
            Plane = plane;
        }

        /// <summary>The force of one surface, turned by an angle, in air of this direction and pressure.</summary>
        protected abstract V3 SurfaceForce(int index, V3 normal, V3 airDirection, double dynamicPressure, double mach);

        /// <summary>The share of each command (roll, pitch, yaw) in a surface's action, before its authority.</summary>
        public abstract V3 Mix(Surface surface);

        /// <summary>Moves a surface towards its target for one step and returns its new action, in ranges.</summary>
        public abstract double Move(Surface surface, double action, double target, double step);

        /// <summary>Called at the end of a step, for a stall that remembers.</summary>
        public virtual void RememberStall(V3 velocity, V3 rate, double[] actions) { }

        /// <summary>The share of the surfaces' area with such a stall now.</summary>
        public virtual double StalledShare => 0;

        /// <summary>Where a surface goes for these commands, in ranges.</summary>
        public double Target(Surface surface, V3 command)
        {
            return Target(surface, command, surface.Deployed);
        }

        /// <summary>The same with another deployed angle than the present one [ranges].</summary>
        public double Target(Surface surface, V3 command, double deployed)
        {
            double mixed = Clamp(V3.Dot(Mix(surface), command), -1, 1);
            return Clamp(mixed * surface.Authority + deployed, -1.5, 1.5);
        }

        /// <summary>Dynamic pressure [kPa].</summary>
        private static double DynamicPressure(double density, double speed) => 0.5 * density * speed * speed / 1000;

        public V3 ForceOfSurface(int index, V3 velocity, V3 rate, AirSample air, double action)
        {
            Surface surface = Plane.Surfaces[index];
            V3 localVelocity = velocity + V3.Cross(rate, surface.Position);
            double speed = Max(localVelocity.magnitude, 0.1);
            V3 direction = localVelocity / speed;
            double pressure = DynamicPressure(air.Density, speed);
            double mach = speed / air.SpeedOfSound;

            V3 still = SurfaceForce(index, surface.Normal, direction, pressure, mach);
            if (surface.MovingShare <= 0)
                return still;

            V3 turned = SurfaceForce(index, TurnedNormal(surface, action), direction, pressure, mach);
            return (1 - surface.MovingShare) * still + surface.MovingShare * turned;
        }

        public V3 MomentOfSurface(int index, V3 velocity, V3 rate, AirSample air, double action) =>
            V3.Cross(Plane.Surfaces[index].Position, ForceOfSurface(index, velocity, rate, air, action));

        /// <summary>Force and moment of the whole plane, without engine and reaction wheels.</summary>
        public void Loads(V3 velocity, V3 rate, AirSample air, double[] actions, double airbrake, out V3 force, out V3 moment)
        {
            force  = BodyForce(velocity, air, airbrake);
            moment = V3.zero;
            for (int i = 0; i < Plane.Surfaces.Count; i++)
            {
                V3 surfaceForce = ForceOfSurface(i, velocity, rate, air, actions[i]);
                force  += surfaceForce;
                moment += V3.Cross(Plane.Surfaces[i].Position, surfaceForce);
            }

            force -= DynamicPressure(air.Density, velocity.magnitude) * Plane.ExtraLiftOfPull * PullOf(actions) * V3.down;
        }

        /// <summary>The pitch command that the surfaces have reached, on average.</summary>
        private double PullOf(double[] actions)
        {
            double sum = 0;
            int count = 0;
            for (int i = 0; i < actions.Length; i++)
            {
                Surface surface = Plane.Surfaces[i];
                if ((surface.Axes & Axes.PITCH) == 0)
                    continue;
                sum += Sign(Mix(surface).y * surface.Authority) * actions[i];
                count++;
            }

            return count > 0 ? sum / count : 0;
        }

        /// <summary>The fuselage: it acts at the centre of mass.</summary>
        private V3 BodyForce(V3 velocity, AirSample air, double airbrake)
        {
            double speed = Max(velocity.magnitude, 0.1);
            V3 direction = velocity / speed;
            double pressure = DynamicPressure(air.Density, speed);
            double mach = speed / air.SpeedOfSound;
            double across = Sqrt(direction.y * direction.y + direction.z * direction.z);

            double dragArea = Plane.FrontArea * Abs(direction.x) * StockCurves.TipDragByMach.Evaluate(mach);
            dragArea += Plane.SideArea * across;
            dragArea += Plane.AirbrakeArea * airbrake;

            V3 drag = -0.8 * pressure * dragArea * direction;
            V3 side = -pressure * Plane.SideArea * new V3(0, direction.y, direction.z);
            return drag + side;
        }

        protected static V3 TurnedNormal(Surface surface, double action)
        {
            double angle = action * surface.Range;
            return surface.Normal * Cos(angle) - surface.Chord * Sin(angle);
        }

        protected static double Mixed(Surface surface, Axes axis, double share) => (surface.Axes & axis) != 0 ? share : 0;
    }

    /// <summary>Stock KSP 1.12.5, from ModuleLiftingSurface and ModuleControlSurface.</summary>
    public sealed class StockAerodynamics : Aerodynamics
    {
        public StockAerodynamics(Plane plane) : base(plane) { }

        protected override V3 SurfaceForce(int index, V3 normal, V3 airDirection, double dynamicPressure, double mach)
        {
            double size = Plane.Surfaces[index].Size;
            double sine = Clamp(V3.Dot(airDirection, normal), -1, 1);
            double lift = StockCurves.Lift.Evaluate(Abs(sine)) * StockCurves.LiftByMach.Evaluate(mach) * size * 36 * dynamicPressure;
            double drag = StockCurves.Drag.Evaluate(Abs(sine)) * StockCurves.DragByMach.Evaluate(mach) * size * 15 * dynamicPressure;
            return -Sign(sine) * lift * normal - drag * airDirection;
        }

        /// <summary>
        ///     Stock mixes roll by half the offset along the hinge in metres, less for a swept hinge, and pitch and yaw by the
        ///     side of the centre of mass.
        /// </summary>
        public override V3 Mix(Surface surface)
        {
            V3 hinge = surface.Hinge;
            double alongHinge = V3.Dot(surface.Position, hinge);
            double alongChord = V3.Dot(surface.Position, surface.Chord);

            V3 acrossChord = (surface.Position - alongChord * surface.Chord).safeNormalized;
            double slant = Abs(V3.Dot(acrossChord, V3.forward));
            double roll = -0.5 * (1 - slant) * alongHinge;

            double side = Sign(alongChord);
            return new V3(
                Mixed(surface, Axes.ROLL, roll),
                Mixed(surface, Axes.PITCH, side * Abs(hinge.y)),
                Mixed(surface, Axes.YAW, side * hinge.z));
        }

        public override double Move(Surface surface, double action, double target, double step)
        {
            double largest = surface.Speed * step;
            return action + Clamp(target - action, -largest, largest);
        }
    }

    /// <summary>
    ///     Stands in for FAR: lift by aspect ratio, a sharp stall that stays until the angle is well below it, surfaces that
    ///     follow with a lag.  It is not FAR's model.
    /// </summary>
    public sealed class FarLikeAerodynamics : Aerodynamics
    {
        public const double SURFACE_LAG = 0.25;

        /// <summary>Wing area [m²] for KSP's deflectionLiftCoeff of 1.</summary>
        public const double AREA_PER_SIZE = 3.5;

        private const double DRAG_AT_NO_LIFT = 0.02;
        private const double OSWALD          = 0.8;
        private const double LIFT_LEFT       = 0.6;

        private static readonly double _stallAngle    = Deg2Rad(15);
        private static readonly double _stallWidth    = Deg2Rad(5);
        private static readonly double _reattachAngle = Deg2Rad(11);

        private readonly bool[] _stalled;

        public FarLikeAerodynamics(Plane plane) : base(plane)
        {
            _stalled = new bool[plane.Surfaces.Count];
        }

        protected override V3 SurfaceForce(int index, V3 normal, V3 airDirection, double dynamicPressure, double mach)
        {
            double area = Plane.Surfaces[index].Size * AREA_PER_SIZE;
            double angle = SafeAsin(-V3.Dot(airDirection, normal));

            double attached = LiftSlope(mach) * Sin(angle) * Cos(angle);
            double lost = LiftLost(index, Abs(angle));
            double lift = attached * (1 - lost);
            double drag = DRAG_AT_NO_LIFT + lift * lift / (PI * OSWALD * Plane.AspectRatio);
            if (lost > 0)
                drag += 2 * Sin(angle) * Sin(angle);

            V3 across = V3.ProjectOnPlane(normal, airDirection).safeNormalized;
            return dynamicPressure * area * (lift * across - drag * airDirection);
        }

        private double LiftSlope(double mach)
        {
            double slope = 2 * PI * Plane.AspectRatio / (Plane.AspectRatio + 2);
            return slope * Compressibility(mach);
        }

        /// <summary>1/√|1 - M²| away from Mach 1, a straight line across it.</summary>
        private static double Compressibility(double mach)
        {
            const double BELOW = 0.85;
            const double ABOVE = 1.2;

            if (mach > BELOW && mach < ABOVE)
            {
                double across = (mach - BELOW) / (ABOVE - BELOW);
                return Lerp(Compressibility(BELOW), Compressibility(ABOVE), across);
            }

            return 1 / Sqrt(Abs(1 - mach * mach));
        }

        /// <summary>The share of the lift lost to the stall.</summary>
        private double LiftLost(int index, double angle)
        {
            if (_stalled[index])
                return 1 - LIFT_LEFT;
            if (angle <= _stallAngle)
                return 0;
            return (1 - LIFT_LEFT) * Min((angle - _stallAngle) / _stallWidth, 1);
        }

        public override void RememberStall(V3 velocity, V3 rate, double[] actions)
        {
            for (int i = 0; i < _stalled.Length; i++)
            {
                Surface surface = Plane.Surfaces[i];
                V3 air = (velocity + V3.Cross(rate, surface.Position)).safeNormalized;
                V3 normal = surface.Normal * (1 - surface.MovingShare) + TurnedNormal(surface, actions[i]) * surface.MovingShare;
                double angle = Abs(SafeAsin(V3.Dot(air, normal.safeNormalized)));

                if (angle > _stallAngle + _stallWidth)
                    _stalled[i] = true;
                else if (angle < _reattachAngle)
                    _stalled[i] = false;
            }
        }

        public override double StalledShare
        {
            get
            {
                double all = 0;
                double stalled = 0;
                for (int i = 0; i < _stalled.Length; i++)
                {
                    double size = Plane.Surfaces[i].Size;
                    all += size;
                    if (_stalled[i])
                        stalled += size;
                }

                return stalled / all;
            }
        }

        /// <summary>FAR mixes by the side of the centre of mass alone.</summary>
        public override V3 Mix(Surface surface)
        {
            double side = Sign(surface.Position.x);
            return new V3(
                Mixed(surface, Axes.ROLL, -Sign(surface.Position.y)),
                Mixed(surface, Axes.PITCH, side),
                Mixed(surface, Axes.YAW, side));
        }

        public override double Move(Surface surface, double action, double target, double step) =>
            action + (target - action) * (1 - Exp(-step / Plane.SurfaceLag));
    }
}
