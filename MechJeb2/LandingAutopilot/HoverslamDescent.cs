using KSP.Localization;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    namespace Landing
    {
        /// <summary>
        ///     The braking and the touchdown flown by the hoverslam autopilot, with its own settings: the landing engages it, waits
        ///     until it disengages (landed, or stopped by the player), then ends. A hoverslam that can't engage, or has no plan for a
        ///     while before its burn, hands the braking back to the landing's own descent.
        /// </summary>
        public class HoverslamDescent : AutopilotStep
        {
            // how long, in real seconds, the hoverslam may wait without a plan before its burn: the simulation publishes about once
            // a second, and the warp stops meanwhile
            private const float NO_PLAN_TIMEOUT = 5;

            private bool  _engaged;
            private float _noPlanSince = float.NaN;

            public HoverslamDescent(MechJebCore core) : base(core)
            {
            }

            // the landing's own descent: the deceleration burn for a targeted landing (not handed back to the hoverslam), the final
            // descent for an untargeted one, as without the hoverslam
            private AutopilotStep HandBack()
            {
                Core.Landing.HoverslamAutopilot.Enabled = false;
                if (Core.Landing.LandAtTarget) return new DecelerationBurn(Core, false);
                return new FinalDescent(Core);
            }

            public override AutopilotStep OnFixedUpdate()
            {
                MechJebModuleHoverslamAutopilot hoverslam = Core.Landing.HoverslamAutopilot;

                if (!_engaged)
                {
                    Core.Thrust.ThrustOff();
                    Core.RCS.Users.Remove(Core.Landing);
                    // the warp the landing's coast started: the hoverslam warps to its burn by its own Auto-warp
                    if (Core.Warp.MechJebWarping)
                        Core.Warp.MinimumWarp();
                    hoverslam.Enabled = true;
                    if (!hoverslam.Enabled) return HandBack();
                    _engaged = true;
                }

                // landed (it disengages itself), or disengaged by the player: the landing is over too
                if (!hoverslam.Enabled)
                {
                    // Hold upright: the hoverslam engaged SmartASS, which the landing's release of the attitude would drop
                    bool holdUpright = hoverslam.HoldUpright;
                    Core.Landing.StopLanding();
                    if (holdUpright) Core.SmartASS.Engage();
                    return null;
                }

                // a targeted landing: the hoverslam's burn and vertical phase steer to the target the landing aims at (the hoverslam
                // drops it when it disengages)
                if (Core.Landing.LandAtTarget && Core.Target.PositionTargetExists)
                    hoverslam.SetSteerTarget(Core.Target.targetLatitude, Core.Target.targetLongitude);

                if (!hoverslam.Braking && !IsFinite(Core.Hoverslam.IgnitionUT))
                {
                    if (Core.Warp.MechJebWarping) Core.Warp.MinimumWarp();
                    if (float.IsNaN(_noPlanSince)) _noPlanSince = Time.unscaledTime;
                    if (Time.unscaledTime - _noPlanSince > NO_PLAN_TIMEOUT) return HandBack();
                }
                else
                {
                    _noPlanSince = float.NaN;
                }

                Status = Localizer.Format("#MechJeb_LandingGuidance_Status18", hoverslam.HoverslamState); //"Hoverslam: <<1>>"
                return this;
            }
        }
    }
}
