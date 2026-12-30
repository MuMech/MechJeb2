/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;

namespace MechJebLib.Parachutes
{
    /// <summary>The canopy of a parachute part in FAR, in m, s and K.</summary>
    public struct RealChuteLiteSettings
    {
        public double PreDeployedDiameter;
        public double DeployedDiameter;
        public double DragCoefficient;
        public double MinPressureAtm;

        /// <summary>Above the ground, or the sea.</summary>
        public double FullDeployAltitude;

        public double PreDeployTime;
        public double DeployTime;
        public double MaxTemperature;
    }

    /// <summary>
    ///     The canopy of a parachute part in FAR, which replaces the stock parachutes with RealChuteLite, a simple version of RealChute: one
    ///     canopy that opens on the air's pressure to its pre-deployed diameter, then to its full one below an altitude.
    /// </summary>
    public sealed class RealChuteLiteCanopy : ICanopies
    {
        private RealChuteLiteSettings _settings;

        private bool   _active;
        private double _randomDelay;

        // when its conditions were first met, which starts its random delay; NaN before
        private double _delayStart;

        // when the opening it is in, or the last one, started
        private double _openingStart;

        public CanopyState State { get; private set; }

        /// <summary>Something keeps the air off the part: it does not open.</summary>
        public bool Shielded;

        public double AutopilotAltitude { get; set; }

        /// <summary>Makes it a canopy as it is at <paramref name="time" />.</summary>
        /// <param name="settings">The canopy</param>
        /// <param name="state">Its state now; FAR's canopies are never <see cref="CanopyState.LowDeployed" /></param>
        /// <param name="active">Activated: it opens on its own conditions, safe or not</param>
        /// <param name="timer">For how long it has been in that state, for an open one, in s</param>
        /// <param name="randomDelay">How long it waits once its conditions are met, in s</param>
        /// <param name="time">Now</param>
        public void Set(in RealChuteLiteSettings settings, CanopyState state, bool active, double timer, double randomDelay, double time)
        {
            _settings         = settings;
            _active           = active;
            _randomDelay      = randomDelay;
            _delayStart       = double.NaN;
            _openingStart     = time - timer;
            State             = state;
            Shielded          = false;
            AutopilotAltitude = 0;
        }

        public double FullDeployAltitude => State == CanopyState.Cut ? 0 : _settings.FullDeployAltitude;

        public double HighestOpeningAltitude(Func<double, double> altitudeForPressure) =>
            State == CanopyState.Cut ? 0 : altitudeForPressure(_settings.MinPressureAtm);

        public double LandingDragArea => State == CanopyState.Cut ? 0 : _settings.DragCoefficient * DiskArea(_settings.DeployedDiameter);

        public bool WouldOpenSafely(in ChuteConditions air) =>
            State == CanopyState.Stowed && MayOpen(air) && air.Temperature <= _settings.MaxTemperature;

        public bool WouldChange(in ChuteConditions air)
        {
            switch (State)
            {
                case CanopyState.Stowed:
                    return _active ? MayOpen(air) : AutopilotActivates(air);
                case CanopyState.PreDeployed:
                    return InVacuum(air) || air.Altitude <= _settings.FullDeployAltitude;
                case CanopyState.Deployed:
                    return InVacuum(air);
                default:
                    return false;
            }
        }

        public bool Step(in ChuteConditions air, double time)
        {
            if (!_active && AutopilotActivates(air))
                _active = true;

            switch (State)
            {
                case CanopyState.Stowed:
                    StepStowed(air, time);
                    break;
                case CanopyState.PreDeployed:
                    bool preDeployed = time - _openingStart >= _settings.PreDeployTime;
                    if (InVacuum(air))
                        State = CanopyState.Cut;
                    else if (preDeployed && air.Altitude <= _settings.FullDeployAltitude)
                        Open(CanopyState.Deployed, time);
                    break;
                case CanopyState.Deployed:
                    if (InVacuum(air))
                        State = CanopyState.Cut;
                    break;
            }

            return IsOpening(time);
        }

        private void StepStowed(in ChuteConditions air, double time)
        {
            if (!_active || !MayOpen(air))
                return;

            if (double.IsNaN(_delayStart))
                _delayStart = time;
            if (time - _delayStart >= _randomDelay)
                Open(CanopyState.PreDeployed, time);
        }

        private void Open(CanopyState state, double time)
        {
            State         = state;
            _openingStart = time;
        }

        public double DragArea(double time) => _settings.DragCoefficient * DiskArea(Diameter(time));

        private double Diameter(double time)
        {
            double elapsed = time - _openingStart;
            switch (State)
            {
                case CanopyState.PreDeployed:
                    return Grow(0, _settings.PreDeployedDiameter, elapsed, _settings.PreDeployTime);
                case CanopyState.Deployed:
                    return Grow(_settings.PreDeployedDiameter, _settings.DeployedDiameter, elapsed, _settings.DeployTime);
                default:
                    return 0;
            }
        }

        private static double Grow(double start, double end, double elapsed, double duration)
        {
            if (elapsed >= duration)
                return end;

            return start + (end - start) * elapsed / duration;
        }

        private bool IsOpening(double time)
        {
            double elapsed = time - _openingStart;
            switch (State)
            {
                case CanopyState.PreDeployed:
                    return elapsed < _settings.PreDeployTime;
                case CanopyState.Deployed:
                    return elapsed < _settings.DeployTime;
                default:
                    return false;
            }
        }

        private bool AutopilotActivates(in ChuteConditions air) => air.Altitude < AutopilotAltitude && WouldOpenSafely(air);

        private bool MayOpen(in ChuteConditions air) => !Shielded && !InVacuum(air) && air.PressureAtm >= _settings.MinPressureAtm;

        private static bool InVacuum(in ChuteConditions air) => air.PressureAtm <= 0;

        private static double DiskArea(double diameter) => Math.PI * diameter * diameter / 4;
    }
}
