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
    ///     What a plane is like in steady flight, found from its aerodynamics alone: trim, stall speed, glide ratio, stability.
    /// </summary>
    public sealed class PlaneAnalysis
    {
        private readonly Plane        _plane;
        private readonly Aerodynamics _aerodynamics;
        private readonly AirSample    _air;
        private readonly double[]     _actions;

        /// <summary>The share of the pitch command that may be used to hold the highest angle of attack.</summary>
        public double PitchShare = 0.9;

        /// <summary>No angle of attack above this one [deg]: the peak of stock's lift.</summary>
        public double HighestAngle = 30;

        public PlaneAnalysis(Plane plane, Aerodynamics aerodynamics, double height = 0)
        {
            _plane        = plane;
            _aerodynamics = aerodynamics;
            _air          = Atmosphere.At(height);
            _actions      = new double[plane.Surfaces.Count];
        }

        public readonly struct Trim
        {
            public readonly double AngleOfAttack, PitchCommand, GlideRatio, Drag;

            public Trim(double angleOfAttack, double pitchCommand, double glideRatio, double drag)
            {
                AngleOfAttack = angleOfAttack;
                PitchCommand  = pitchCommand;
                GlideRatio    = glideRatio;
                Drag          = drag;
            }
        }

        /// <summary>Lift and drag [kN], and the moment with the reaction wheels [kN m], with the controls settled.</summary>
        public void Loads(double speed, double angleOfAttack, V3 command, V3 rate, out double lift, out double drag, out V3 moment)
        {
            for (int i = 0; i < _actions.Length; i++)
            {
                Surface surface = _plane.Surfaces[i];
                _actions[i] = surface.Moves ? _aerodynamics.Target(surface, command) : 0;
            }

            var velocity = new V3(speed * Cos(angleOfAttack), 0, speed * Sin(angleOfAttack));
            _aerodynamics.Loads(velocity, rate, _air, _actions, 0, out V3 force, out moment);
            lift =  force.x * Sin(angleOfAttack) - force.z * Cos(angleOfAttack);
            drag = -force.x * Cos(angleOfAttack) - force.z * Sin(angleOfAttack);
            moment += V3.Scale(command, _plane.ReactionWheels);
        }

        /// <summary>The pitch command that balances the plane, or NaN when none does.</summary>
        public double PitchTrim(double speed, double angleOfAttack)
        {
            double low = -1;
            double high = 1;
            double momentAtLow = PitchMoment(speed, angleOfAttack, low);
            double momentAtHigh = PitchMoment(speed, angleOfAttack, high);
            if (momentAtLow * momentAtHigh > 0)
                return double.NaN;

            for (int i = 0; i < 30; i++)
            {
                double middle = 0.5 * (low + high);
                if (PitchMoment(speed, angleOfAttack, middle) * momentAtLow > 0)
                    low = middle;
                else
                    high = middle;
            }

            return 0.5 * (low + high);
        }

        private double PitchMoment(double speed, double angleOfAttack, double pitch)
        {
            Loads(speed, angleOfAttack, new V3(0, pitch, 0), V3.zero, out _, out _, out V3 moment);
            return moment.y;
        }

        /// <summary>The largest angle of attack the pitch command can hold, in steps of 0.5° [rad].</summary>
        public double LargestHeldAngle(double speed)
        {
            double largest = 3;
            for (double angle = 3.5; angle <= HighestAngle; angle += 0.5)
            {
                double pitch = PitchTrim(speed, Deg2Rad(angle));
                if (double.IsNaN(pitch) || Abs(pitch) > PitchShare)
                    break;
                largest = angle;
            }

            return Deg2Rad(largest);
        }

        /// <summary>The lowest speed at which that angle carries the weight.</summary>
        public double StallSpeed()
        {
            double low = 10;
            double high = 300;
            for (int i = 0; i < 14; i++)
            {
                double speed = 0.5 * (low + high);
                double angle = LargestHeldAngle(speed);
                if (TrimmedLift(speed, angle) >= Weight)
                    high = speed;
                else
                    low = speed;
            }

            return high;
        }

        /// <summary>Steady level flight at this speed.</summary>
        public Trim Level(double speed)
        {
            double low = Deg2Rad(-6);
            double high = LargestHeldAngle(speed);
            for (int i = 0; i < 24; i++)
            {
                double angle = 0.5 * (low + high);
                if (TrimmedLift(speed, angle) < Weight)
                    low = angle;
                else
                    high = angle;
            }

            double pitch = PitchTrim(speed, high);
            Loads(speed, high, new V3(0, pitch, 0), V3.zero, out double lift, out double drag, out _);
            return new Trim(high, pitch, lift / drag, drag);
        }

        public double BestGlideRatio(double stallSpeed)
        {
            double best = 0;
            for (double speed = 1.05 * stallSpeed; speed < 260; speed += 4)
                best = Max(best, Level(speed).GlideRatio);
            return best;
        }

        /// <summary>How fast the angle of attack runs away without control [1/s]; below 0 it settles.</summary>
        public double LeastStablePole(double speed)
        {
            const double SMALL = 1e-4;

            Trim trim = Level(speed);
            var command = new V3(0, trim.PitchCommand, 0);
            Loads(speed, trim.AngleOfAttack, command, V3.zero, out double lift, out _, out V3 moment);
            Loads(speed, trim.AngleOfAttack + SMALL, command, V3.zero, out double liftHigher, out _, out V3 momentHigher);
            Loads(speed, trim.AngleOfAttack, command, new V3(0, SMALL, 0), out _, out _, out V3 momentTurning);

            double liftDamping = (liftHigher - lift) / SMALL / _plane.Mass / speed;
            double pitchDamping = -(momentTurning.y - moment.y) / SMALL / _plane.Inertia.y;
            double momentSlope = (momentHigher.y - moment.y) / SMALL / _plane.Inertia.y;

            double middle = -(liftDamping + pitchDamping) / 2;
            double half = (liftDamping - pitchDamping) / 2;
            double square = half * half + momentSlope;
            return square > 0 ? middle + Sqrt(square) : middle;
        }

        /// <summary>Angular acceleration for a small command, over that command [rad/s²].  Reaction wheels excluded.</summary>
        public double SurfaceSlope(double speed, int axis)
        {
            const double SMALL = 0.02;

            double pitch = Level(speed).PitchCommand;
            var less = new V3(0, pitch, 0);
            var more = new V3(0, pitch, 0);
            less[axis] -= SMALL;
            more[axis] += SMALL;
            return (SurfaceMoment(speed, more, axis) - SurfaceMoment(speed, less, axis)) / (2 * SMALL) / _plane.Inertia[axis];
        }

        private double SurfaceMoment(double speed, V3 command, int axis)
        {
            Loads(speed, Level(speed).AngleOfAttack, command, V3.zero, out _, out _, out V3 moment);
            return moment[axis] - command[axis] * _plane.ReactionWheels[axis];
        }

        private double TrimmedLift(double speed, double angle)
        {
            TrimmedLoads(speed, angle, out double lift, out _);
            return lift;
        }

        /// <summary>Lift and drag in balance [kN].</summary>
        public void TrimmedLoads(double speed, double angle, out double lift, out double drag)
        {
            double pitch = PitchTrim(speed, angle);
            if (double.IsNaN(pitch))
                pitch = 0;
            Loads(speed, angle, new V3(0, pitch, 0), V3.zero, out lift, out drag, out _);
        }

        private double Weight => _plane.Mass * PlaneSimulator.GRAVITY;
    }
}
