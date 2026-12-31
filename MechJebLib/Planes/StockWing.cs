/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>The four curves of a stock lifting surface.  Lift and drag take the sine of the angle between surface and air.</summary>
    public sealed class StockWingCurves
    {
        public readonly HermiteCurve Lift, LiftByMach, Drag, DragByMach;

        public StockWingCurves(HermiteCurve lift, HermiteCurve liftByMach, HermiteCurve drag, HermiteCurve dragByMach)
        {
            Lift       = lift;
            LiftByMach = liftByMach;
            Drag       = drag;
            DragByMach = dragByMach;
        }
    }

    /// <summary>
    ///     A wing or a control surface of stock KSP (ModuleLiftingSurface, ModuleControlSurface).  Body axes: forward, right,
    ///     down, in metres from the centre of mass.
    /// </summary>
    public sealed class StockWing
    {
        public readonly StockWingCurves Curves;

        /// <summary>What turns it, null for a fixed wing.</summary>
        public readonly Effector? Control;

        public StockWing(StockWingCurves curves, Effector? control)
        {
            Curves  = curves;
            Control = control;
        }

        /// <summary>Where the velocity of the air is taken.</summary>
        public V3 Position;

        /// <summary>Where the lift and the drag act.</summary>
        public V3 LiftPoint, DragPoint;

        /// <summary>
        ///     Across the wing, before it is turned.  A wing that moves towards its normal is pushed the other way, and a one-sided
        ///     wing lifts only then.
        /// </summary>
        public V3 Normal;

        /// <summary>
        ///     The axis a control surface turns about.  A positive angle is one to the left about this axis, since the game's
        ///     axes are left-handed.
        /// </summary>
        public V3 Hinge;

        /// <summary>KSP's deflectionLiftCoeff times its global multiplier: the lift for curves of 1 [kN per kPa].</summary>
        public double LiftSize;

        /// <summary>The same for the drag, 0 without the surface's own drag.</summary>
        public double DragSize;

        /// <summary>It lifts for air from one side only.</summary>
        public bool OneSided;

        /// <summary>Only the part of the lift square to the air counts.</summary>
        public bool PerpendicularOnly;

        /// <summary>The share of the surface that turns, 0 for a fixed wing.</summary>
        public double MovingShare;

        /// <summary>The angle for an action of 1 [rad].</summary>
        public double Range;

        /// <summary>In a cargo bay or a fairing, or gone: no force.</summary>
        public bool Shielded;

        /// <summary>
        ///     Where a moving surface that is no effector stands, in ranges: an airbrake, which answers to the commands in a way
        ///     of its own.
        /// </summary>
        public double FixedAction;

        /// <summary>It is an airbrake, which a position of the brakes may have open or shut.</summary>
        public bool IsAirbrake;

        /// <summary>Where an airbrake stands once it is open, in ranges.</summary>
        public double ActionWhenOpen;

        /// <summary>Finds where the surface stalls when it turns.</summary>
        public void FindUsefulActions(in AirState air)
        {
            V3 velocity = air.Velocity + V3.Cross(air.Rate, Position);
            V3 chord = V3.Cross(Hinge, Normal);
            Control?.FindUsefulActions(velocity, Normal, chord, Range);
        }

        /// <summary>
        ///     Turned like this, in air from straight ahead, it lifts the plane more than it does unturned.  A spoiler lifts less, and a
        ///     surface on a fin pushes to the side.
        /// </summary>
        public bool LiftsMoreWhenTurned(double action)
        {
            const double SPEED = 100;
            var ahead = new AirState(new V3(SPEED, 0, 0), V3.zero, AirState.REFERENCE_DENSITY, 340);
            V3 unturned = V3.zero;
            V3 turned = V3.zero;
            V3 moment = V3.zero;
            AddLoads(ahead, 0, ref unturned, ref moment);
            AddLoads(ahead, action, ref turned, ref moment);

            V3 added = turned - unturned;
            double moreLift = -added.z;
            return moreLift > 0 && moreLift > Abs(added.y);
        }

        public void AddLoads(in AirState air, double action, ref V3 force, ref V3 moment)
        {
            if (Shielded)
                return;

            V3 velocity = air.Velocity + V3.Cross(air.Rate, Position);
            double speed = velocity.magnitude;
            if (speed <= 0)
                return;

            V3 direction = velocity / speed;
            double pressure = 0.5 * air.Density * speed * speed / 1000;
            double mach = air.Velocity.magnitude / air.SpeedOfSound;
            double liftForOne = pressure * LiftSize * Curves.LiftByMach.Evaluate(mach);
            double dragForOne = DragSize > 0 ? pressure * DragSize * Curves.DragByMach.Evaluate(mach) : 0;

            V3 lift = V3.zero;
            V3 drag = V3.zero;
            if (MovingShare < 1)
            {
                double sine = V3.Dot(direction, Normal);
                double size = OneSided ? Max(sine, 0) : Abs(sine);
                lift = (1 - MovingShare) * liftForOne * Lift(Normal, direction, sine, size);
                drag = (1 - MovingShare) * dragForOne * Drag(direction, size);
            }

            if (MovingShare > 0)
            {
                // The game takes both sides of a turned surface, even for one that lifts on one side only.
                V3 turned = TurnedNormal(action * Range);
                double sine = V3.Dot(direction, turned);
                double size = Abs(sine);
                lift += MovingShare * liftForOne * Lift(turned, direction, sine, size);
                drag += MovingShare * dragForOne * Drag(direction, size);
            }

            force  += lift + drag;
            moment += V3.Cross(LiftPoint, lift) + V3.Cross(DragPoint, drag);
        }

        private V3 Lift(V3 normal, V3 direction, double sine, double size)
        {
            V3 lift = -Sign(sine) * Curves.Lift.Evaluate(size) * normal;
            return PerpendicularOnly ? lift - V3.Dot(lift, direction) * direction : lift;
        }

        private V3 Drag(V3 direction, double size) => -Curves.Drag.Evaluate(size) * direction;

        private V3 TurnedNormal(double angle) => Cos(angle) * Normal - Sin(angle) * V3.Cross(Hinge, Normal);
    }
}
