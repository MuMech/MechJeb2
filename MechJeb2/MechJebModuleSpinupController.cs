/*
 * Copyright Lamont Granquist (lamont@scriptkiddie.org)
 * Dual licensed under the MIT (MIT-LICENSE) license
 * and GPLv2 (GPLv2-LICENSE) license or any later version.
 */

#nullable enable

extern alias JetBrainsAnnotations;
using System;

namespace MuMech
{
    public class MechJebModuleSpinupController : ComputerModule
    {
        // SPUN: at the rate, held there with the staging released
        private enum SpinupState { INITIALIZED, STARTING, STABILIZING, SPINUP, SPUN, FINISHED }

        public double RollAngularVelocity = 0;

        public MechJebModuleSpinupController(MechJebCore core) : base(core)
        {
        }

        private SpinupState _state;
        private double _startTime;

        protected override void OnModuleEnabled()
        {
            _state = SpinupState.INITIALIZED;
            _startTime = Math.Max(VesselState.Time, _startTime);
            Core.Attitude.Users.Add(this);
        }

        protected override void OnModuleDisabled()
        {
            _state = SpinupState.FINISHED;
            Core.Attitude.SetOmegaTarget(roll: double.NaN);
            Core.Attitude.SetActuationControl();
            Core.Staging.AutoStageLimitRemove(this);
            Core.Attitude.Users.Remove(this);
            Core.RCS?.Users.Remove(this);
            base.OnModuleDisabled();
        }

        public override void OnStart(PartModule.StartState state) => GameEvents.onStageActivate.Add(HandleStageEvent);

        public override void OnDestroy() => GameEvents.onStageActivate.Remove(HandleStageEvent);

        private void HandleStageEvent(int data) =>
            // wait a second to enable after staging because aerodynamics may kick us,
            // but on the first tick we may think we are stable
            _startTime = VesselState.Time + 1.0;

        // when AssertStart was last called
        private double _askedAt;

        // how long the spin outlasts its last request: a tick or two without one (between two unguided burns) doesn't stop it
        private const double REQUEST_GRACE = 0.5;

        public override void Drive(FlightCtrlState s)
        {
            if (_state == SpinupState.INITIALIZED)
                return;

            // the spin lasts as long as it is asked for, each tick: without it the attitude and the staging go back
            if (VesselState.Time - _askedAt > REQUEST_GRACE)
            {
                Stop();
                return;
            }

            // The spin is held, whatever the steering asks (the attitude target resets the roll rate each tick): stopping at the
            // rate would let the steering damp the spin out again before the stage it is for.  Only the staging waits for it.
            if (_state != SpinupState.SPUN)
            {
                Core.Staging.AutoStageLimitRequest(Vessel.currentStage, this);

                if (VesselState.Time < _startTime)
                    return;

                if (_state == SpinupState.STARTING)
                    _state = SpinupState.STABILIZING;

                if (_state == SpinupState.SPINUP && Vessel.angularVelocityD.y / RollAngularVelocity >= 0.99)
                {
                    _state = SpinupState.SPUN;
                    Core.Staging.AutoStageLimitRemove(this);
                }
            }

            // kept on through the RCS controller until the spin ends (Stop, or OnModuleDisabled)
            Core.RCS.Users.Add(this);

            if (_state == SpinupState.STABILIZING && (Core.Attitude.AttitudeAngleFromTarget() > 1.0 || Core.vessel.angularVelocity.magnitude > 0.001))
                return;

            if (_state != SpinupState.SPUN)
                _state = SpinupState.SPINUP;

            Core.Attitude.SetOmegaTarget(roll: RollAngularVelocity);
            Core.Attitude.SetActuationControl(false, false);
        }

        // the spin is no longer asked for: the attitude, the RCS and the staging go back, and the next request starts again
        private void Stop()
        {
            _state = SpinupState.INITIALIZED;
            Core.Attitude.SetOmegaTarget(roll: double.NaN);
            Core.Attitude.SetActuationControl();
            Core.Staging.AutoStageLimitRemove(this);
            Core.RCS.Users.Remove(this);
        }

        /// <summary>Spins the vessel up, then holds the spin. Asked each tick the spin is wanted.</summary>
        public void AssertStart()
        {
            _askedAt = VesselState.Time;
            if (_state == SpinupState.INITIALIZED)
                _state = SpinupState.STARTING;
        }
    }
}
