/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Whether a landing counts on the engine.  One that dies or comes back changes that only after some seconds, so an engine that
    ///     comes and goes doesn't bring another plan or another phase each time.
    /// </summary>
    public sealed class EngineToCountOn
    {
        /// <summary>Longer than an engine takes to start again or a gust lasts, and short for a plane that only slows down meanwhile [s].</summary>
        private const double TIME_TO_BELIEVE = 3;

        /// <summary>
        ///     Below this height of the wheels a plane is less than a minute from the ground: without its engine it can't wait, and it has
        ///     no time to go back to a plan with one [m].
        /// </summary>
        private const double LOWEST_TO_WAIT = 150;

        /// <summary>How long an engine has to be missing until it is lost, above that height and below it [s].</summary>
        private readonly double _timeToLoseHigh, _timeToLoseLow;

        private bool   _isKnown;
        private double _differsSince = double.NaN;

        /// <summary>For a plane on its way: high up it waits as long for a loss as for an engine that comes back.</summary>
        public EngineToCountOn() : this(TIME_TO_BELIEVE, 0) { }

        /// <summary>For a plane that needs its engine now, at any height.</summary>
        /// <param name="timeToLose">How long the engine has to be missing [s].</param>
        public EngineToCountOn(double timeToLose) : this(timeToLose, timeToLose) { }

        private EngineToCountOn(double timeToLoseHigh, double timeToLoseLow)
        {
            _timeToLoseHigh = timeToLoseHigh;
            _timeToLoseLow  = timeToLoseLow;
        }

        /// <summary>The engine is there, and strong enough.</summary>
        public bool Counts { get; private set; }

        /// <summary>The next look takes the engine as it is.</summary>
        public void Forget()
        {
            _isKnown = false;
            Counts   = false;
        }

        /// <summary>True when the answer changes.</summary>
        /// <param name="state"></param>
        /// <param name="isEnough">The engine is strong enough at this moment.</param>
        public bool Look(in PlaneState state, bool isEnough)
        {
            if (!_isKnown)
            {
                _isKnown      = true;
                _differsSince = double.NaN;
                Counts        = isEnough;
                return true;
            }

            if (isEnough == Counts)
            {
                _differsSince = double.NaN;
                return false;
            }

            if (double.IsNaN(_differsSince))
                _differsSince = state.Time;

            bool isLow = state.WheelHeight < LOWEST_TO_WAIT;
            double lasts = state.Time - _differsSince;
            double timeToLose = isLow ? _timeToLoseLow : _timeToLoseHigh;
            bool isLost = !isEnough && lasts >= timeToLose;
            bool isBack = isEnough && !isLow && lasts >= TIME_TO_BELIEVE;
            if (!isLost && !isBack)
                return false;

            _differsSince = double.NaN;
            Counts        = isEnough;
            return true;
        }
    }
}
