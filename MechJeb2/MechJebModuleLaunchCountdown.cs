using System.Collections.Generic;
using KSP.Localization;
using KSP.UI.Screens;
using MechJebLib.Functions;

namespace MuMech
{
    /// <summary>
    ///     The launch sequence the ascent autopilots share: the countdown, warping to it, the prelaunch, and staging at T-0, which
    ///     waits while an autopilot isn't ready to fly (SetLaunchHold).  The autopilots hold the vessel on the pad until T-0.
    ///     An engaged autopilot adds itself to Users, so a countdown started while no autopilot is engaged doesn't run until one is.
    ///     The countdown owns the launch mode (the three Launching* flags of the ascent settings): only Abort ends it, not a window.
    /// </summary>
    public class MechJebModuleLaunchCountdown : ComputerModule
    {
        public MechJebModuleLaunchCountdown(MechJebCore core) : base(core) { }

        private MechJebModuleAscentSettings AscentSettings => Core.AscentSettings;

        private double _launchTime;
        private double _lastTMinus = 999;

        private enum LaunchKind { PLANE_OF_TARGET, TARGET_LAN, LAN }

        // what the countdown counts down to, to time it again when an autopilot is engaged after T-0
        private LaunchKind _launchKind;

        public bool Active { get; private set; }

        public double TMinus => _launchTime - VesselState.Time;

        /// <summary>The target's LAN when a launch into its plane or to its LAN started: the LAN that launch flies to.</summary>
        public double TargetLan { get; private set; }

        // the users holding T-0, the staging, until they are ready to fly
        private readonly HashSet<object> _launchHolds = new HashSet<object>();

        /// <summary>
        ///     Holds T-0, the staging, while user isn't ready to fly: the PSG autopilot until it has a Solution.  Starting a
        ///     countdown flushes the PSG solution and the optimizer restarts cold late in the countdown, which can take longer than
        ///     the countdown does, and staging with no solution would release the rocket at zero throttle.  The PSG autopilot sets
        ///     its hold as it engages and as its Solution is flushed, so this module ticking first never sees a gap, and refreshes
        ///     it every tick.
        /// </summary>
        public void SetLaunchHold(object user, bool hold)
        {
            if (hold)
                _launchHolds.Add(user);
            else
                _launchHolds.Remove(user);
        }

        // the target inclination, one for both ascent types
        public EditableDouble InclinationSetting => AscentSettings.DesiredInclination;

        /// <summary>Counts down to the next launch into the target's plane and sets the inclination to match. Returns the launch UT.</summary>
        public double StartToPlaneOfTarget()
        {
            AscentSettings.LaunchingToPlane = true;
            _launchKind                     = LaunchKind.PLANE_OF_TARGET;

            Orbit targetOrbit = Core.Target.TargetOrbit;
            TargetLan = targetOrbit.LAN;
            (double timeToPlane, double inclination) = Astro.MinimumTimeToPlane(
                MainBody.rotationPeriod,
                VesselState.Latitude,
                VesselState.CelestialLongitude,
                targetOrbit.LAN - AscentSettings.LaunchLANDifference,
                targetOrbit.inclination);

            InclinationSetting.Val = inclination;
            return Start(timeToPlane);
        }

        /// <summary>Counts down to the next launch matching the target's LAN at the set inclination. Returns the launch UT.</summary>
        public double StartToTargetLan()
        {
            AscentSettings.LaunchingToMatchLan = true;
            _launchKind                        = LaunchKind.TARGET_LAN;
            TargetLan = Core.Target.TargetOrbit.LAN;
            return Start(TimeToPlane(TargetLan - AscentSettings.LaunchLANDifference));
        }

        /// <summary>Counts down to the next launch to the PSG LAN setting at the set inclination. Returns the launch UT.</summary>
        public double StartToLan()
        {
            AscentSettings.LaunchingToLan = true;
            _launchKind                   = LaunchKind.LAN;
            return Start(TimeToPlane(Core.PSGSimulation.LAN));
        }

        // whether the countdown asked the warp controller for a warp, so Abort (also on Disengage) and unticking Auto-warp end it
        private bool _warping;

        /// <summary>
        ///     Stops the countdown and ends the launch to plane or LAN, whose flags the PSG guidance keeps flying to after T-0.
        ///     Disengaging an ascent autopilot calls it, so a countdown never outlives the launch it was started for.
        /// </summary>
        public void Abort()
        {
            Active = false;
            AscentSettings.LaunchingToPlane = AscentSettings.LaunchingToMatchLan = AscentSettings.LaunchingToLan = false;
            StopWarping();
        }

        private void StopWarping()
        {
            if (!_warping)
                return;
            _warping = false;
            Core.Warp.MinimumWarp();
        }

        /// <summary>
        ///     One tick of an autopilot's prelaunch: hold the vessel until T-10 (when there is a countdown), then get the solar panels
        ///     out of the way. Returns true once prelaunch is finished, and right away if the vessel is already flying.
        /// </summary>
        public bool DrivePrelaunch(AscentStatus status)
        {
            if (Vessel.LiftedOff() && !Vessel.Landed)
            {
                status.Set(Localizer.Format("#MechJeb_Ascent_status4")); //"Vessel is not landed, skipping pre-launch"
                return true;
            }

            Core.Thrust.ThrustOff();
            Core.Attitude.SetAxisControl(false, false, false);

            if (Active && TMinus > 10.0)
            {
                status.Set(Localizer.Format("#MechJeb_Ascent_status1")); //"Pre Launch"
                return false;
            }

            if (Core.Solarpanel.RetractForLaunch())
                return true;

            status.Set(Localizer.Format("#MechJeb_Ascent_status5")); //"Retracting solar panels"
            return false;
        }

        // The countdown only runs while an autopilot is engaged. One started with none engaged and engaged after T-0 counts down
        // to the next launch of the same kind, rather than launch at once, off the window it was timed for.
        protected override void OnModuleEnabled()
        {
            if (!Active || TMinus >= 0)
                return;

            switch (_launchKind)
            {
                case LaunchKind.PLANE_OF_TARGET:
                    if (Core.Target.TargetOrbit != null) StartToPlaneOfTarget();
                    else Abort();
                    break;
                case LaunchKind.TARGET_LAN:
                    if (Core.Target.TargetOrbit != null) StartToTargetLan();
                    else Abort();
                    break;
                case LaunchKind.LAN:
                    StartToLan();
                    break;
            }
        }

        public override void OnFixedUpdate()
        {
            if (!Active)
                return;

            if (TMinus < 3 * VesselState.DeltaT || (TMinus > 10.0 && _lastTMinus < 1.0))
            {
                // StageManager stages the active vessel, so T-0 holds while the player is on another one
                if (_launchHolds.Count == 0 && Vessel.isActiveVessel)
                {
                    if (VesselState.ThrustAvailable < 10E-4) // only stage if we have no engines active
                        StageManager.ActivateNextStage();
                    Active = false;
                    // the warp ended with the countdown: a later disengage must not touch the player's own warp
                    _warping = false;
                }
            }
            else
            {
                if (AscentSettings.Autowarp)
                {
                    Core.Warp.AutopilotWarpToUT(_launchTime - System.Math.Max(AscentSettings.WarpCountDown, 0)); // never past T-0
                    _warping = true;
                }
                else
                {
                    StopWarping();
                }
            }

            _lastTMinus = TMinus;
        }

        private double TimeToPlane(double lan) =>
            Astro.TimeToPlane(MainBody.rotationPeriod, VesselState.Latitude, VesselState.CelestialLongitude, lan, InclinationSetting);

        // every launch tag comes through here, so they all drop the old PSG solution the same way
        private double Start(double timeToLaunch)
        {
            if (AscentSettings.AscentType == AscentType.PSG)
                Core.PSGSimulation.FlushSolution();

            double launchTime = VesselState.Time + timeToLaunch;
            // a countdown started anew may warp again, even after the player stopped the last warp
            Core.Warp.ClearStop();

            if (AscentSettings.OverrideWarpToPlane)
            {
                Active = false;
                _launchTime = VesselState.Time;
                _lastTMinus = 0;
            }
            else
            {
                Active = true;
                _launchTime = launchTime;
                _lastTMinus = 999;
            }

            return launchTime;
        }
    }
}
