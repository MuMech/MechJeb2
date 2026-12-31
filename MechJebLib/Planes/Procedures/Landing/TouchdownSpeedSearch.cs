/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Finds the fastest touchdown from which the plane stops on the runway.  Its owner predicts one landing at a time, so that
    ///     no physics step has to wait for more than one: it predicts the one that is <see cref="Asked" /> and gives the answer to
    ///     <see cref="Take" />, until the search is over.
    /// </summary>
    public sealed class TouchdownSpeedSearch
    {
        /// <summary>The shortage of a landing with the usual touchdown speed, and of one with the slowest.</summary>
        private const double USUAL   = 0;
        public const  double SLOWEST = 1;

        /// <summary>The search is over when the shortage is known this well.</summary>
        private const double CLOSE_ENOUGH = 0.04;

        // between these two is the shortage that is looked for: with the first the plane doesn't stop, with the second it does
        private double              _tooFast;
        private double              _slowEnough;
        private TouchdownPrediction _planned;

        public bool IsRunning { get; private set; }

        /// <summary>
        ///     The shortage to predict a landing for: 0 for one with the usual touchdown speed, 1 for one with the slowest.
        /// </summary>
        public double Asked { get; private set; }

        /// <summary>A search has come to its end.  The next one leaves its result in place until it has another.</summary>
        public bool HasResult { get; private set; }

        /// <summary>From 0, the runway is long enough for the usual touchdown speed, to 1, it needs the slowest one.</summary>
        public double Shortage { get; private set; }

        /// <summary>The landing with that shortage.</summary>
        public TouchdownPrediction Planned { get; private set; } = TouchdownPrediction.None;

        /// <summary>The plane doesn't stop on it, even from the slowest touchdown.</summary>
        public bool RunwayIsTooShort { get; private set; }

        public void Start()
        {
            IsRunning = true;
            Asked     = USUAL;
        }

        /// <param name="prediction">Of the landing with the shortage that was asked for.</param>
        /// <param name="runwayLength">[m]</param>
        public void Take(in TouchdownPrediction prediction, double runwayLength)
        {
            // the place where an unreliable one stops is only a guess
            bool stops = prediction.IsReliable && prediction.StopsOn(runwayLength);
            if (Asked <= USUAL)
                TakeTheUsualOne(prediction, stops);
            else if (Asked >= SLOWEST)
                TakeTheSlowestOne(prediction, stops);
            else
                TakeOneBetween(prediction, stops);
        }

        private void TakeTheUsualOne(in TouchdownPrediction prediction, bool stops)
        {
            if (stops)
            {
                Finish(USUAL, prediction, false);
                return;
            }

            _tooFast = USUAL;
            Asked    = SLOWEST;
        }

        private void TakeTheSlowestOne(in TouchdownPrediction prediction, bool stops)
        {
            if (!stops)
            {
                Finish(SLOWEST, prediction, true);
                return;
            }

            _slowEnough = SLOWEST;
            _planned    = prediction;
            Asked       = 0.5 * (_tooFast + _slowEnough);
        }

        private void TakeOneBetween(in TouchdownPrediction prediction, bool stops)
        {
            if (stops)
            {
                _slowEnough = Asked;
                _planned    = prediction;
            }
            else
            {
                _tooFast = Asked;
            }

            if (_slowEnough - _tooFast < CLOSE_ENOUGH)
                Finish(_slowEnough, _planned, false);
            else
                Asked = 0.5 * (_tooFast + _slowEnough);
        }

        private void Finish(double shortage, in TouchdownPrediction planned, bool runwayIsTooShort)
        {
            Shortage         = shortage;
            Planned          = planned;
            RunwayIsTooShort = runwayIsTooShort;
            HasResult        = true;
            IsRunning        = false;
        }
    }
}
