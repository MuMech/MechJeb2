/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;

namespace MechJebLib.Parachutes
{
    public enum CanopyState
    {
        Stowed,

        /// <summary>Open to its pre-deployed area, above its full deploy altitude.</summary>
        PreDeployed,

        /// <summary>Opened below its full deploy altitude, straight to its full area.</summary>
        LowDeployed,

        /// <summary>Open to its full area after the pre-deployed one.</summary>
        Deployed,
        Cut
    }

    /// <summary>One canopy of a RealChute part, in m², m, s and K.</summary>
    public struct CanopySettings
    {
        public double PreDeployedArea;
        public double DeployedArea;
        public double DragCoefficient;

        /// <summary>It opens at <see cref="MinPressureAtm" />; otherwise below <see cref="MinDeployAltitude" />.</summary>
        public bool OpensOnPressure;

        public double MinPressureAtm;

        /// <summary>Above the ground, or the sea. 0: it opens on the ground only.</summary>
        public double MinDeployAltitude;

        public double FullDeployAltitude;

        /// <summary>It is cut below this altitude. Negative: never.</summary>
        public double CutAltitude;

        public double PreDeployTime;
        public double DeployTime;
        public double MaxTemperature;
    }

    /// <summary>
    ///     The canopies of one RealChute part: when each opens and is cut, and the drag area they have.
    /// </summary>
    public sealed class CanopyPack : ICanopies
    {
        private sealed class Canopy
        {
            public CanopySettings Settings;
            public CanopyState    State;
            public double         RandomDelay;

            // when its conditions were first met, which starts its random delay; NaN before
            public double DelayStart;

            // what RealChute's timer shows as it opens: over 0 for a canopy that was open when the game was saved
            public double SavedTimer;

            // when its timer started, and when the timer starts again: as the first opening's animation ends, or later for a canopy
            // that opens fully after that
            public double TimerStart;
            public double TimerRestart;

            public bool IsOpen => State == CanopyState.PreDeployed || State == CanopyState.LowDeployed || State == CanopyState.Deployed;
        }

        private readonly List<Canopy>  _canopies = new List<Canopy>();
        private readonly Stack<Canopy> _unused   = new Stack<Canopy>();

        // when a canopy could first open, which starts the part's timer; NaN before
        private double _waitStart = double.NaN;

        /// <summary>The part is armed or deployed: its canopies open on their own conditions, safe or not.</summary>
        public bool Active;

        public double AutopilotAltitude { get; set; }

        /// <summary>An active part still waits for its timer and to go down.</summary>
        public bool Waiting;

        /// <summary>In s.</summary>
        public double Timer;

        public bool MustGoDown;

        public int Count => _canopies.Count;

        public CanopyState StateOf(int canopy) => _canopies[canopy].State;

        public void Clear()
        {
            foreach (Canopy canopy in _canopies)
                _unused.Push(canopy);
            _canopies.Clear();

            _waitStart        = double.NaN;
            Active            = false;
            AutopilotAltitude = 0;
            Waiting           = false;
            Timer             = 0;
            MustGoDown        = false;
        }

        // Below this height above the ground, in m, the descent is over. A canopy that opens fully only below it is a drag chute, for the
        // landing roll (RealChute's drag presets open fully at 10 m), and one that is cut only below it has slowed the whole descent.
        private const double DESCENT_END = 100;

        private static bool SlowsTheDescent(Canopy canopy)
        {
            CanopySettings settings = canopy.Settings;
            if (canopy.State == CanopyState.Cut || settings.FullDeployAltitude < DESCENT_END)
                return false;

            return settings.OpensOnPressure || settings.MinDeployAltitude >= DESCENT_END;
        }

        public double FullDeployAltitude
        {
            get
            {
                double highest = 0;
                foreach (Canopy canopy in _canopies)
                    if (SlowsTheDescent(canopy))
                        highest = Math.Max(highest, canopy.Settings.FullDeployAltitude);
                return highest;
            }
        }

        public double HighestOpeningAltitude(Func<double, double> altitudeForPressure)
        {
            double highest = 0;
            foreach (Canopy canopy in _canopies)
            {
                if (!SlowsTheDescent(canopy))
                    continue;

                double opening = canopy.Settings.OpensOnPressure
                    ? altitudeForPressure(canopy.Settings.MinPressureAtm)
                    : canopy.Settings.MinDeployAltitude;
                highest = Math.Max(highest, opening);
            }

            return highest;
        }

        /// <summary>Adds a canopy as it is at <paramref name="time" />.</summary>
        /// <param name="settings">The canopy</param>
        /// <param name="state">Its state now</param>
        /// <param name="timer">The time its drag timer shows, in s</param>
        /// <param name="timerRestarted">Whether that timer already started again for the full opening</param>
        /// <param name="randomDelay">How long it waits once its conditions are met, in s</param>
        /// <param name="time">Now</param>
        public void Add(in CanopySettings settings, CanopyState state, double timer, bool timerRestarted, double randomDelay, double time = 0)
        {
            Canopy canopy = _unused.Count > 0 ? _unused.Pop() : new Canopy();
            canopy.Settings    = settings;
            canopy.State       = state;
            canopy.RandomDelay = randomDelay;
            canopy.DelayStart  = double.NaN;
            canopy.SavedTimer  = timer;

            double timerStart = time - timer;
            canopy.TimerStart   = timerStart;
            canopy.TimerRestart = timerRestarted ? timerStart : timerStart + settings.PreDeployTime;
            _canopies.Add(canopy);
        }

        public bool WouldOpenSafely(in ChuteConditions air)
        {
            bool wouldOpen = false;
            foreach (Canopy canopy in _canopies)
            {
                if (canopy.State != CanopyState.Stowed || NextState(canopy, air) == CanopyState.Stowed)
                    continue;
                if (air.Temperature > canopy.Settings.MaxTemperature)
                    return false;
                wouldOpen = true;
            }

            return wouldOpen;
        }

        public bool WouldChange(in ChuteConditions air)
        {
            if (!Active && !AutopilotActivates(air))
                return false;

            // a part armed before the launch waits during the whole climb
            bool waitsToGoDown = (Waiting || !Active) && GoesUpAgainstItsRule(air);
            return !waitsToGoDown && ACanopyWouldChange(air);
        }

        private bool GoesUpAgainstItsRule(in ChuteConditions air) => MustGoDown && air.VerticalSpeed > 0;

        private bool ACanopyWouldChange(in ChuteConditions air)
        {
            foreach (Canopy canopy in _canopies)
                if (NextState(canopy, air) != canopy.State)
                    return true;

            return false;
        }

        public bool Step(in ChuteConditions air, double time)
        {
            if (!Active && AutopilotActivates(air))
            {
                Active  = true;
                Waiting = true;
            }

            if (!Active)
                return false;

            if (Waiting)
                Waiting = StillWaits(air, time);

            if (!Waiting)
                foreach (Canopy canopy in _canopies)
                    StepCanopy(canopy, air, time);

            foreach (Canopy canopy in _canopies)
                if (IsOpening(canopy, time))
                    return true;

            return false;
        }

        public double DragArea(double time)
        {
            double dragArea = 0;
            foreach (Canopy canopy in _canopies)
                dragArea += canopy.Settings.DragCoefficient * Area(canopy, time);
            return dragArea;
        }

        // without the canopies cut before the ground
        public double LandingDragArea
        {
            get
            {
                double dragArea = 0;
                foreach (Canopy canopy in _canopies)
                {
                    bool cutBeforeTheGround = canopy.Settings.CutAltitude >= DESCENT_END;
                    if (SlowsTheDescent(canopy) && !cutBeforeTheGround)
                        dragArea += canopy.Settings.DragCoefficient * canopy.Settings.DeployedArea;
                }

                return dragArea;
            }
        }

        private bool AutopilotActivates(in ChuteConditions air)
        {
            if (AutopilotAltitude <= 0)
                return false;

            double fallDuringTimer = Timer * Math.Max(0, -air.VerticalSpeed);
            return air.Altitude < AutopilotAltitude + fallDuringTimer && WouldOpenSafely(air);
        }

        private bool StillWaits(in ChuteConditions air, double time)
        {
            if (double.IsNaN(_waitStart))
            {
                if (!ACanopyWouldChange(air))
                    return true;
                _waitStart = time;
            }

            bool timerRuns = time - _waitStart < Timer;
            return timerRuns || GoesUpAgainstItsRule(air);
        }

        private void StepCanopy(Canopy canopy, in ChuteConditions air, double time)
        {
            CanopyState next = NextState(canopy, air);
            if (next == canopy.State)
                return;

            if (canopy.State == CanopyState.Stowed)
            {
                if (double.IsNaN(canopy.DelayStart))
                    canopy.DelayStart = time;
                if (time - canopy.DelayStart < canopy.RandomDelay)
                    return;

                canopy.TimerStart = time - canopy.SavedTimer;
                // a canopy opened again after a load skips the animation, so its timer runs on
                canopy.TimerRestart = canopy.SavedTimer > 0 ? canopy.TimerStart : time + canopy.Settings.PreDeployTime;
            }
            else if (next == CanopyState.Deployed)
                canopy.TimerRestart = Math.Max(time, canopy.TimerRestart);

            canopy.State = next;
        }

        private CanopyState NextState(Canopy canopy, in ChuteConditions air)
        {
            bool inVacuum = air.PressureAtm <= 0;
            bool conditionMet = canopy.Settings.OpensOnPressure
                ? air.PressureAtm >= canopy.Settings.MinPressureAtm
                : canopy.Settings.MinDeployAltitude > 0 && air.Altitude <= canopy.Settings.MinDeployAltitude;
            bool belowCutAltitude  = IsBelowCutAltitude(canopy, air);
            bool belowFullAltitude = air.Altitude <= canopy.Settings.FullDeployAltitude;

            if (canopy.IsOpen)
            {
                if (inVacuum || (conditionMet && belowCutAltitude))
                    return CanopyState.Cut;
                if (canopy.State == CanopyState.PreDeployed && belowFullAltitude)
                    return CanopyState.Deployed;
                return canopy.State;
            }

            if (canopy.State == CanopyState.Cut || inVacuum)
                return canopy.State;

            if (conditionMet && !belowCutAltitude)
                return belowFullAltitude ? CanopyState.LowDeployed : CanopyState.PreDeployed;

            // where a canopy of the part is cut, the others may open without their own condition, but only fully
            if (!conditionMet && belowFullAltitude && ACanopyIsBelowItsCutAltitude(air))
                return CanopyState.LowDeployed;

            return CanopyState.Stowed;
        }

        private static bool IsBelowCutAltitude(Canopy canopy, in ChuteConditions air) =>
            canopy.Settings.CutAltitude >= 0 && air.Altitude <= canopy.Settings.CutAltitude;

        private bool ACanopyIsBelowItsCutAltitude(in ChuteConditions air)
        {
            if (_canopies.Count < 2)
                return false;

            foreach (Canopy canopy in _canopies)
                if (IsBelowCutAltitude(canopy, air))
                    return true;

            return false;
        }

        private static double TimerAt(Canopy canopy, double time) =>
            time >= canopy.TimerRestart ? time - canopy.TimerRestart : time - canopy.TimerStart;

        private static double Area(Canopy canopy, double time)
        {
            CanopySettings settings = canopy.Settings;
            switch (canopy.State)
            {
                case CanopyState.PreDeployed:
                    return Grow(0, settings.PreDeployedArea, time - canopy.TimerStart, settings.PreDeployTime);
                case CanopyState.LowDeployed:
                    return Grow(0, settings.DeployedArea, TimerAt(canopy, time), settings.PreDeployTime + settings.DeployTime);
                case CanopyState.Deployed:
                    return Grow(settings.PreDeployedArea, settings.DeployedArea, TimerAt(canopy, time), settings.DeployTime);
                default:
                    return 0;
            }
        }

        // RealChute's opening: slow at first, then exponential, and the full area at its end
        private static double Grow(double startArea, double endArea, double elapsed, double duration)
        {
            if (elapsed >= duration)
                return endArea;

            double share = Math.Exp(elapsed - duration) * elapsed / duration;
            return startArea + (endArea - startArea) * share;
        }

        private static bool IsOpening(Canopy canopy, double time)
        {
            CanopySettings settings = canopy.Settings;
            switch (canopy.State)
            {
                case CanopyState.PreDeployed:
                    return time < canopy.TimerStart + settings.PreDeployTime;
                case CanopyState.LowDeployed:
                    return time < canopy.TimerRestart + settings.PreDeployTime + settings.DeployTime;
                case CanopyState.Deployed:
                    return time < canopy.TimerRestart + settings.DeployTime;
                default:
                    return false;
            }
        }
    }
}
