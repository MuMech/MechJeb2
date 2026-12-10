/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;

namespace MechJebLib.Staging
{
    /// <summary>
    ///     The autostaging timer: the stage limits, the post delay after a stage that fired a decoupler, and the pre-delay, a
    ///     countdown that runs while a stage is asked for every tick. It also holds the stage limits the autopilots request
    ///     (PSG's coasts).
    /// </summary>
    public sealed class StageTimer
    {
        private readonly Dictionary<object, int> _moduleLimits = new Dictionary<object, int>();

        private double _lastStageTime;
        private bool   _countingDown;
        private double _countdownStart;
        private double _lastRequestTime;

        /// <summary>
        ///     A stage is asked for at <paramref name="time" />: true when it should be fired now. Nothing is asked for with no
        ///     stage left, at or below the user's limit, or in the post delay. Otherwise the pre-delay counts down while the
        ///     stage is asked for every tick; a tick without the request (a gap over 1.5 ticks) starts it over.
        /// </summary>
        public bool Request(double time, double dt, int currentStage, in StagingRuleSettings rules)
        {
            if (currentStage <= 0 || currentStage <= rules.AutostageLimit || time - _lastStageTime < rules.AutostagePostDelay)
                return false;

            if (!_countingDown || time - _lastRequestTime > 1.5 * dt)
            {
                _countingDown   = true;
                _countdownStart = time;
            }

            _lastRequestTime = time;

            return time - _countdownStart >= rules.AutostagePreDelay;
        }

        /// <summary>The stage being fired fires a decoupler: the post delay starts at <paramref name="time" />.</summary>
        public void DecouplerStaged(double time) => _lastStageTime = time;

        /// <summary>A stage was fired: the countdown stops, and the next request starts it over.</summary>
        public void Fired() => _countingDown = false;

        /// <summary>
        ///     Records the <paramref name="user" />'s stage limit. <see cref="Request" /> does not read it: the caller holds
        ///     stages at or below <see cref="ActiveModuleLimit" /> (the staging rules let a payload-fairing-only stage through).
        /// </summary>
        public void LimitRequest(object user, int stage) => _moduleLimits[user] = stage;

        public void LimitRemove(object user) => _moduleLimits.Remove(user);

        public void ClearLimits() => _moduleLimits.Clear();

        /// <summary>The highest of the users' stage limits, 0 with none.</summary>
        public int ActiveModuleLimit()
        {
            int limit = 0;
            foreach (int value in _moduleLimits.Values)
            {
                if (value > limit)
                    limit = value;
            }

            return limit;
        }
    }
}
