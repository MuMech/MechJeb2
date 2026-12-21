extern alias JetBrainsAnnotations;
using System;
using System.Linq;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    // The warp to an event: it runs all flight, with its window (MechJebModuleWarpHelperWindow) open or closed
    public class MechJebModuleWarpHelper : ComputerModule
    {
        public enum WarpTarget { Periapsis, Apoapsis, Node, SoI, Time, PhaseAngleT, HoverslamBurn, AtmosphericEntry }

        internal static readonly string[] warpTargetStrings = { Localizer.Format("#MechJeb_WarpHelper_Combobox_text1"), Localizer.Format("#MechJeb_WarpHelper_Combobox_text2"), Localizer.Format("#MechJeb_WarpHelper_Combobox_text3"), Localizer.Format("#MechJeb_WarpHelper_Combobox_text4"), Localizer.Format("#MechJeb_WarpHelper_Combobox_text5"), Localizer.Format("#MechJeb_WarpHelper_Combobox_text6"), Localizer.Format("#MechJeb_WarpHelper_Combobox_text7"), Localizer.Format("#MechJeb_WarpHelper_Combobox_text8") }; //"periapsis""apoapsis""maneuver node""SoI transition""Time""Phase angle""hoverslam burn""atmospheric entry"

        [Persistent(pass = (int)Pass.GLOBAL)]
        public WarpTarget warpTarget = WarpTarget.Periapsis;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableTime leadTime = EditableRanges.Min(new EditableTime(0), 0);

        public bool warping;
        public readonly EditableTime timeOffset = 0;

        private double targetUT;

        [UsedImplicitly, Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble phaseAngle = 0;

        // Resolve the target time for the current warpTarget setting and begin warping. OnFixedUpdate
        // then drives Core.Warp toward (targetUT - leadTime). Callable directly (e.g. from kOS) as the
        // high-level entry point; the GUI Warp button just calls this.
        public void StartWarp()
        {
            // only start warping once the target is resolved, otherwise we would warp to the previous targetUT
            bool valid = true;

            switch (warpTarget)
            {
                case WarpTarget.Periapsis:
                    targetUT = Orbit.NextPeriapsisTime(VesselState.Time);
                    break;

                case WarpTarget.Apoapsis:
                    if (Orbit.eccentricity < 1) targetUT = Orbit.NextApoapsisTime(VesselState.Time);
                    else valid = false;
                    break;

                case WarpTarget.SoI:
                    if (Orbit.patchEndTransition != Orbit.PatchTransitionType.FINAL) targetUT = Orbit.EndUT;
                    else valid = false;
                    break;

                case WarpTarget.Node:
                    if (Vessel.patchedConicsUnlocked() && Vessel.patchedConicSolver.maneuverNodes.Any())
                        targetUT = Vessel.patchedConicSolver.maneuverNodes[0].UT;
                    else valid = false;
                    break;

                case WarpTarget.Time:
                    targetUT = VesselState.Time + timeOffset;
                    break;

                case WarpTarget.PhaseAngleT:
                    // the Sun is a target without an orbit
                    if (Core.Target.NormalTargetExists && Core.Target.TargetOrbit != null)
                    {
                        Orbit reference = null;
                        if (Core.Target.TargetOrbit.referenceBody == Orbit.referenceBody)
                            reference = Orbit; // we orbit arround the same body
                        else if (Core.Target.TargetOrbit.referenceBody == Orbit.referenceBody.referenceBody)
                            reference = Orbit.referenceBody.orbit; // the target orbits our body's parent; null when we orbit the Sun
                        // any other target (one around a moon of our body, say) has no phase angle with us
                        if (reference == null)
                        {
                            valid = false;
                            break;
                        }

                        // From Kerbal Alarm Clock
                        double angleChangePerSec = 360 / Core.Target.TargetOrbit.period - 360 / reference.period;
                        double currentAngle = reference.PhaseAngle(Core.Target.TargetOrbit, VesselState.Time);
                        double angleDigff = currentAngle - phaseAngle;
                        if (angleDigff > 0 && angleChangePerSec > 0)
                            angleDigff -= 360;
                        if (angleDigff < 0 && angleChangePerSec < 0)
                            angleDigff += 360;
                        double TimeToTarget = Math.Floor(Math.Abs(angleDigff / angleChangePerSec));
                        // equal periods: the phase angle never changes
                        if (double.IsNaN(TimeToTarget) || double.IsInfinity(TimeToTarget))
                            valid = false;
                        else
                            targetUT = VesselState.Time + TimeToTarget;
                    }
                    else
                    {
                        valid = false;
                    }

                    break;

                case WarpTarget.AtmosphericEntry:
                    // no atmosphere to enter, or already in it: the next crossing would be the datum radius, or the way out
                    if (!MainBody.atmosphere || VesselState.AltitudeASL < MainBody.RealMaxAtmosphereAltitude())
                    {
                        valid = false;
                        break;
                    }

                    try
                    {
                        targetUT = Vessel.orbit.NextTimeOfRadius(VesselState.Time,
                            MainBody.Radius + MainBody.RealMaxAtmosphereAltitude());
                    }
                    catch
                    {
                        valid = false;
                    }

                    break;

                case WarpTarget.HoverslamBurn:
                    try
                    {
                        targetUT = Core.GetComputerModule<MechJebModuleHoverslamSimulation>().IgnitionUT;
                        // NaN without a hoverslam solution
                        if (!targetUT.IsFinite()) valid = false;
                    }
                    catch
                    {
                        valid = false;
                    }

                    break;

                default:
                    targetUT = VesselState.Time;
                    break;
            }

            if (valid)
            {
                warping = true;
                // a warp the player starts anew, even after they stopped the last one
                Core.Warp.ClearStop();
            }
        }

        // Stop warping and drop back to minimum (1x) warp.
        public void AbortWarp()
        {
            warping = false;
            Core.Warp.MinimumWarp(true);
        }

        public override void OnFixedUpdate()
        {
            // a warp to the hoverslam burn keeps the simulation running until it ends, however it ends (here, Abort, kOS): the
            // prediction switched off under it would end the warp
            bool simUser = warping && warpTarget == WarpTarget.HoverslamBurn;
            if (Core.Hoverslam != null && simUser != Core.Hoverslam.Users.Contains(this))
            {
                if (simUser) Core.Hoverslam.Users.Add(this);
                else Core.Hoverslam.Users.Remove(this);
            }

            if (!warping) return;

            // the player or another mod stopped the warp: that ends this one
            if (Core.Warp.StoppedByOther)
            {
                warping = false;
                return;
            }

            if (warpTarget == WarpTarget.HoverslamBurn)
            {
                try
                {
                    targetUT = Core.GetComputerModule<MechJebModuleHoverslamSimulation>().IgnitionUT;
                }
                catch
                {
                    warping = false;
                }

                // the solution is gone: a NaN target would neither warp nor ever end
                if (!targetUT.IsFinite())
                {
                    Core.Warp.MinimumWarp(true);
                    warping = false;
                    return;
                }
            }

            double target = targetUT - leadTime;

            if (target < VesselState.Time + 1)
            {
                Core.Warp.MinimumWarp(true);
                warping = false;
            }
            else
            {
                Core.Warp.AutopilotWarpToUT(target);
            }
        }

        public MechJebModuleWarpHelper(MechJebCore core) : base(core) => Enabled = true;
    }
}
