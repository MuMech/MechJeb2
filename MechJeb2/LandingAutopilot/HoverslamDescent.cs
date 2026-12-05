using KSP.Localization;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    namespace Landing
    {
        /// <summary>
        ///     The braking and the touchdown flown by the hoverslam autopilot, with its own settings: the landing engages it, waits
        ///     until it disengages (landed, or stopped by the player), then ends. A hoverslam that loses its plan before its burn
        ///     hands the braking back to the landing's own deceleration burn.
        /// </summary>
        public class HoverslamDescent : AutopilotStep
        {
            // how long the hoverslam may wait without a plan before its burn
            private const double NO_PLAN_TIMEOUT = 3;

            private bool   _engaged;
            private double _noPlanSince = double.NaN;

            public HoverslamDescent(MechJebCore core) : base(core)
            {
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
                    _engaged          = true;
                }

                // landed (it disengages itself), or disengaged by the player: the landing is over too
                if (!hoverslam.Enabled)
                {
                    Core.Landing.StopLanding();
                    return null;
                }

                if (!hoverslam.Braking && !IsFinite(Core.Hoverslam.IgnitionUT))
                {
                    if (double.IsNaN(_noPlanSince)) _noPlanSince = VesselState.Time;
                    if (VesselState.Time - _noPlanSince > NO_PLAN_TIMEOUT)
                    {
                        hoverslam.Enabled = false;
                        return new DecelerationBurn(Core, false);
                    }
                }
                else
                {
                    _noPlanSince = double.NaN;
                }

                Status = Localizer.Format("#MechJeb_LandingGuidance_Status18", hoverslam.HoverslamState); //"Hoverslam: <<1>>"
                return this;
            }
        }
    }
}
