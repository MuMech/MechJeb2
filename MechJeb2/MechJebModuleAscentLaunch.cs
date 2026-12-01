using System.Collections.Generic;
using MechJebLib.PSG;

namespace MuMech
{
    /// <summary>
    ///     The work of the Ascent Guidance and PSG Stages windows, with or without them: it engages the ascent autopilot (as its
    ///     user, from the windows, the command palette and the action group), starts and aborts the timed launches, edits the PSG
    ///     plan, and keeps that plan current on the ground while it has a user. The windows only show it and forward to it.
    /// </summary>
    public class MechJebModuleAscentLaunch : ComputerModule
    {
        public MechJebModuleAscentLaunch(MechJebCore core) : base(core) { }

        private MechJebModulePSGSimulation Psgs => Core.PSGSimulation;

        // ---- the PSG plan refresh ----

        // The users that keep the plan current also while the optimizer runs, and for any ascent type: the PSG Stages window,
        // which shows the stage stats. The other users (the Ascent Guidance window) keep it current only for a PSG ascent, until
        // the optimizer runs.
        private readonly HashSet<object> _alwaysUsers = new HashSet<object>();

        /// <summary>
        ///     Keeps the PSG LogicalPlan, and the FlightPlan built from it, current while user stays: the plan follows the stage
        ///     stats, which are kept current too. It only runs while it has a user, as it costs a stage stats update every tick.
        ///     always: also while the optimizer runs and for a Classic ascent (the PSG Stages window), not only for a PSG ascent
        ///     before the optimizer runs (the Ascent Guidance window). Both are locked once the autopilot is engaged or the vessel
        ///     leaves the ground (PSGSimulation.PlanLocked); without a user, the PSG ascent autopilot builds them itself when it is
        ///     engaged (kOS launches).
        /// </summary>
        public void AddPlanUser(object user, bool always)
        {
            if (always) _alwaysUsers.Add(user);
            Users.Add(user);
        }

        public void RemovePlanUser(object user)
        {
            _alwaysUsers.Remove(user);
            Users.Remove(user);
        }

        protected override void OnModuleDisabled() => _alwaysUsers.Clear();

        public override void OnFixedUpdate()
        {
            if (Vessel == null || !Vessel.isActiveVessel)
                return;

            if (_alwaysUsers.Count == 0 && (Core.AscentSettings.AscentType != AscentType.PSG || Psgs.Enabled))
                return;

            Core.StageStats.RequestUpdate();
            Psgs.UpdateLogicalPlan();
        }

        // ---- engaging and the timed launches ----

        /// <summary>Engages the ascent autopilot, with this module as its user: a Disengage (Users.Clear) or Abort ends it.</summary>
        public void Engage() => Core.Ascent?.Users.Add(this);

        public void LaunchToPlaneOfTarget() => Core.LaunchCountdown.StartToPlaneOfTarget();

        public void LaunchToTargetLan() => Core.LaunchCountdown.StartToTargetLan();

        public void LaunchToLan() => Core.LaunchCountdown.StartToLan();

        // Abort cancels the launch, not only its timer: an autopilot left engaged would launch at once from a landed vessel, or
        // after T-0 without the plane. Disengaging ends the countdown too.
        public void AbortTimedLaunch()
        {
            if (Core.Ascent is { Enabled: true } autopilot)
                autopilot.Users.Clear();
            Core.LaunchCountdown.Abort();
        }

        // ---- the PSG plan edits ----

        /// <summary>Whether the plan can be edited: on the ground before the ascent is engaged, with stages to plan.</summary>
        public bool CanEditPlan => !Psgs.PlanLocked && Core.StageStats.VacStats.Count > 0;

        /// <summary>Keeps plan as the vessel's own, edited plan, and saves it.</summary>
        public void SetEditedPlan(LogicalPlan plan)
        {
            if (!CanEditPlan) return;
            if (Psgs.SetEditedPlan(plan))
                Dirty = true;
        }

        /// <summary>Forgets the edits: the plan is the default one again, every burn guided with no coast.</summary>
        public void ResetPlan()
        {
            if (!CanEditPlan) return;
            if (Psgs.ResetPlan())
                Dirty = true;
        }
    }
}
