/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Primitives;

namespace MechJebLib.Aerodynamics
{
    /// <summary>
    ///     The aerodynamics of a vessel whose wings remember their stall: over a range of angles to the airflow, they stay stalled when they
    ///     come down from a larger one and stay clean when they come up from a smaller one. The range is where the grids with clean and with
    ///     stalled wings differ. It is measured from the end of the vessel that is closer to the airflow: with its tail 20 degrees off, the
    ///     wings are 20 degrees off too. The grids are only asked for the angles that decide the answer. Any number of threads can read it.
    /// </summary>
    public sealed class StallingAeroGrid
    {
        // the two grids differ by more than this part of the force with clean wings: less is the last trace of a stall
        private const double DIFFERENCE = 0.2;

        private enum Comparison { NOT_DONE, ALIKE, DIFFERENT }

        // the angles of attack from one end of the vessel, along the airflow, to one side
        private sealed class Side
        {
            // the angle of attack with that end straight ahead, in degrees
            private readonly double _angleOfEnd;

            // 1 when the angle of attack grows away from that end, -1 when it falls
            private readonly int _sign;

            // of the two grids, for each of the stall Mach numbers and each angle of the grids from that end
            public readonly Comparison[,] Comparisons;

            public Side(double angleOfEnd, int sign, int machs, int angles)
            {
                _angleOfEnd = angleOfEnd;
                _sign       = sign;
                Comparisons = new Comparison[machs, angles];
            }

            public double AngleOfAttack(double fromEnd) => _angleOfEnd + _sign * fromEnd;
        }

        private readonly ControlledAeroGrid  _clean;
        private readonly ControlledAeroGrid? _stalled;
        private readonly double[]            _stallMachs;

        // how many angles of the grids are compared on each side, from the end on
        private readonly int _anglesCompared;

        private readonly Side _noseUp;
        private readonly Side _noseDown;
        private readonly Side _tailUp;
        private readonly Side _tailDown;

        /// <param name="clean">With wings that were clean before</param>
        /// <param name="stalled">
        ///     With wings that were stalled before, with the same angle step as the clean ones; null for a vessel whose wings never stall, or
        ///     that has none
        /// </param>
        /// <param name="stallMachs">
        ///     The Mach numbers at which the two grids are compared, increasing; above the last one the wings are clean. Without stalled wings
        ///     it isn't used, and can be empty.
        /// </param>
        /// <param name="highestStallAngle">
        ///     The largest angle from the nose or the tail at which the two grids are compared, on either side, in degrees
        /// </param>
        public StallingAeroGrid(ControlledAeroGrid clean, ControlledAeroGrid? stalled, double[] stallMachs, double highestStallAngle)
        {
            if (stalled != null)
            {
                AeroGrid.CheckIncreasing(stallMachs, nameof(stallMachs));
                if (stalled.AngleStep != clean.AngleStep)
                    throw new ArgumentException("the angle step is not that of the clean wings", nameof(stalled));
            }

            _clean          = clean;
            _stalled        = stalled;
            _stallMachs     = stallMachs;
            _anglesCompared = (int)Math.Floor(highestStallAngle / clean.AngleStep) + 1;
            _noseUp         = new Side(0, 1, stallMachs.Length, _anglesCompared);
            _noseDown       = new Side(0, -1, stallMachs.Length, _anglesCompared);
            _tailUp         = new Side(180, -1, stallMachs.Length, _anglesCompared);
            _tailDown       = new Side(-180, 1, stallMachs.Length, _anglesCompared);
        }

        public bool HasPitchControls => _clean.HasPitchControls;

        /// <summary>Null when a grid it needs has no answer.</summary>
        /// <param name="mach">The Mach number</param>
        /// <param name="altitude">Above the sea, in m</param>
        /// <param name="angle">The angle of attack, in degrees</param>
        /// <param name="pitchCommand">From -1, down, to 1, up</param>
        /// <param name="flightDirection">Of the velocity through the air, in the vessel's frame, with a length of 1</param>
        /// <param name="wereStalled">The wings were stalled just before</param>
        public AeroAreas? At(double mach, double altitude, double angle, double pitchCommand, V3 flightDirection, bool wereStalled)
        {
            bool? stalled = FindStall(mach, angle, wereStalled);
            if (stalled == null)
                return null;

            ControlledAeroGrid grid = stalled.Value ? _stalled! : _clean;
            return grid.At(mach, altitude, angle, pitchCommand, flightDirection);
        }

        /// <summary>
        ///     The wings are stalled at an angle of attack (degrees), given whether they were just before. When a grid it needs has no answer,
        ///     they stay as they were.
        /// </summary>
        public bool AreWingsStalled(double mach, double angle, bool wereStalled) => FindStall(mach, angle, wereStalled) ?? wereStalled;

        // null when a grid has no answer
        private bool? FindStall(double mach, double angle, bool wereStalled)
        {
            if (_stalled == null || mach > _stallMachs[_stallMachs.Length - 1])
                return false;

            double angleOfAttack = Math.IEEERemainder(angle, 360);
            double fromNose = Math.Abs(angleOfAttack);
            if (fromNose <= 90)
            {
                Side ofNose = angleOfAttack >= 0 ? _noseUp : _noseDown;
                return FindStall(ofNose, ClosestStallMach(mach), fromNose, wereStalled);
            }

            double fromTail = 180 - fromNose;
            Side ofTail = angleOfAttack >= 0 ? _tailUp : _tailDown;
            return FindStall(ofTail, ClosestStallMach(mach), fromTail, wereStalled);
        }

        // The range goes from a step before the first angle where the two grids differ to a step past the last one, whatever is between
        // them. Below it the wings are clean, above it they are stalled.
        private bool? FindStall(Side side, int mach, double fromEnd, bool wereStalled)
        {
            if (fromEnd == 0)
                return false;

            double steps = fromEnd / _clean.AngleStep;
            bool? isBelowTheRange = AreAlikeDownFrom((int)Math.Ceiling(steps), side, mach);
            if (isBelowTheRange == null)
                return null;
            if (isBelowTheRange.Value)
                return false;

            // in the range or above it
            if (wereStalled)
                return true;

            bool? isAboveTheRange = AreAlikeUpFrom((int)Math.Floor(steps), side, mach);
            return isAboveTheRange;
        }

        // At an angle of the grids, in steps from the end of the vessel, and at all those closer to it. It stops at the first difference: the
        // angles close to the vessel's come first, since a difference is likely there. Null when a grid has no answer before that.
        private bool? AreAlikeDownFrom(int step, Side side, int mach)
        {
            int highestCompared = _anglesCompared - 1;
            for (int i = Math.Min(step, highestCompared); i >= 0; i--)
            {
                Comparison comparison = Compare(side, mach, i);
                if (comparison == Comparison.NOT_DONE)
                    return null;
                if (comparison == Comparison.DIFFERENT)
                    return false;
            }

            return true;
        }

        // at an angle and at all those farther from the end of the vessel, in the same way
        private bool? AreAlikeUpFrom(int step, Side side, int mach)
        {
            for (int i = step; i < _anglesCompared; i++)
            {
                Comparison comparison = Compare(side, mach, i);
                if (comparison == Comparison.NOT_DONE)
                    return null;
                if (comparison == Comparison.DIFFERENT)
                    return false;
            }

            return true;
        }

        private int ClosestStallMach(double mach)
        {
            int closest = 0;
            for (int i = 1; i < _stallMachs.Length; i++)
                if (Math.Abs(_stallMachs[i] - mach) < Math.Abs(_stallMachs[closest] - mach))
                    closest = i;
            return closest;
        }

        // of the two grids at one of their angles; NOT_DONE when one has no answer
        private Comparison Compare(Side side, int mach, int step)
        {
            Comparison known = side.Comparisons[mach, step];
            if (known != Comparison.NOT_DONE)
                return known;

            // two threads can make the same comparison, and either result is good; one without an answer must not replace the other's
            Comparison comparison = Compare(_stallMachs[mach], side.AngleOfAttack(step * _clean.AngleStep));
            if (comparison != Comparison.NOT_DONE)
                side.Comparisons[mach, step] = comparison;
            return comparison;
        }

        // at sea level, with the control surfaces at neutral
        private Comparison Compare(double mach, double angle)
        {
            AeroAreas? clean = _clean.AtNeutral(mach, 0, angle);
            AeroAreas? stalled = _stalled!.AtNeutral(mach, 0, angle);
            if (clean == null || stalled == null)
                return Comparison.NOT_DONE;

            V3 difference = stalled.Value.Force - clean.Value.Force;
            bool isLarge = difference.magnitude > DIFFERENCE * clean.Value.Force.magnitude;
            return isLarge ? Comparison.DIFFERENT : Comparison.ALIKE;
        }
    }
}
