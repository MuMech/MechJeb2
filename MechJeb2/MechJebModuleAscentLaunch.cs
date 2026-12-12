using MechJebLib.PSG;

namespace MuMech
{
    /// <summary>
    ///     The work of the Ascent Guidance and PSG Stages windows that isn't display: it aborts the timed launches, edits the PSG
    ///     plan, and keeps that plan current on the ground while it has a user. The windows forward to it. The ascent autopilot's
    ///     user stays the Ascent Guidance window (MechJebModuleAscentMenu), which other mods add and remove by that instance.
    /// </summary>
    public class MechJebModuleAscentLaunch : ComputerModule
    {
        public MechJebModuleAscentLaunch(MechJebCore core) : base(core) { }

        private MechJebModulePSGSimulation Psgs => Core.PSGSimulation;

        // ---- the PSG plan refresh ----

        // Keeps the PSG LogicalPlan, and the FlightPlan built from it, current for a PSG ascent while this module has a user (the
        // Ascent Guidance and PSG Stages windows, while open): the plan follows the stage stats, which are kept current too, at
        // the cost of a stage stats update every tick. Once the optimizer runs it keeps the stage stats current itself, and the
        // plan is locked (PSGSimulation.PlanLocked). Without a user, the PSG ascent autopilot builds both itself when it is
        // engaged (kOS launches).
        public override void OnFixedUpdate()
        {
            if (Vessel == null || !Vessel.isActiveVessel)
                return;

            if (Core.AscentSettings.AscentType != AscentType.PSG || Psgs.Enabled)
                return;

            Core.StageStats.RequestUpdate();
            Psgs.UpdateLogicalPlan();
        }

        // ---- the timed launch abort ----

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
