extern alias JetBrainsAnnotations;
using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.PSG;

#nullable enable

namespace MuMech
{
    /// <summary>
    ///     The PSG Stages window: the vessel's stages as the PSG plan uses them, and the plan edited directly (PlanEditor). An
    ///     edit keeps the plan as the vessel's own (PSGSimulation.PlanEdited); Reset plan goes back to the default plan. The
    ///     plan is locked once the ascent is engaged or the vessel leaves the ground (PSGSimulation.PlanLocked), so the window
    ///     only shows it then.
    /// </summary>
    public class MechJebModuleAscentPSGStagesMenu : DisplayModule
    {
        public MechJebModuleAscentPSGStagesMenu(MechJebCore core) : base(core) { }

        public override bool ShowInMenu => false;

        private MechJebModulePSGSimulation Psgs => Core.PSGSimulation;

        public List<FuelStats> VacStats => Core.StageStats.VacStats;

        // edits the plan and keeps it current: this window forwards to it
        private MechJebModuleAscentLaunch? _launch;
        private MechJebModuleAscentLaunch Launch => _launch ??= Core.GetComputerModule<MechJebModuleAscentLaunch>();

        public bool CanEdit => Launch.CanEditPlan;

        public bool PlanEdited => Psgs.PlanEdited;

        // what the window has selected, kept here because a rebuild makes a new view: a burn row's index in flight order, or the
        // coast
        public int SelectedBurn;
        public bool CoastSelected;

        /// <summary>
        ///     The current plan as an editor, read from the stage stats and the saved or default plan. While the plan is locked,
        ///     through a copy of the flight plan reconciled with the stage stats: the stages flown are gone from them.
        /// </summary>
        public PlanEditor Read()
        {
            FlightPlan? flown = null;
            if (Psgs.PlanLocked && Psgs.FlightPlan != null)
            {
                flown = Psgs.FlightPlan.DeepCopy();
                flown.ReconcileStages(VacStats, Core.StageStats.AtmoStats, Psgs.MinDeltaV);
            }

            return new PlanEditor(Psgs.LogicalPlan?.Plan ?? new LogicalPlan(), VacStats, Psgs.MinDeltaV, flown);
        }

        /// <summary>Whether the minimum altitude can be turned on or changed: the plan isn't locked and has something to hold above it.</summary>
        internal bool CanSetMinAltitude(PlanEditor editor) => CanEdit && editor.CanHoldMinRadius;

        /// <summary>Keeps editor's plan as the vessel's own, edited plan.</summary>
        public void Apply(PlanEditor editor)
        {
            editor.MinRadius = Psgs.MinRadius;
            Launch.SetEditedPlan(editor.Plan());
        }

        /// <summary>Forgets the edits: the plan is the default one again, every burn guided with no coast.</summary>
        public void ResetPlan() => Launch.ResetPlan();

        // the stage stats and the plan follow the vessel while the window is open, for a PSG ascent until the optimizer runs
        protected override void OnModuleEnabled() => Launch.Users.Add(this);

        protected override void OnModuleDisabled() => Launch.Users.Remove(this);

        public override string GetName() => "PSG Stages";

        public override string IconName() => "PSGStages";
    }
}
