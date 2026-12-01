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

        /// <summary>The current plan as an editor, read from the stage stats and the saved or default plan.</summary>
        public PlanEditor Read() => new PlanEditor(Psgs.LogicalPlan?.Plan ?? new LogicalPlan(), VacStats, Psgs.MinDeltaV);

        /// <summary>Keeps editor's plan as the vessel's own, edited plan.</summary>
        public void Apply(PlanEditor editor)
        {
            if (CanEdit) Launch.SetEditedPlan(editor.Plan());
        }

        /// <summary>Forgets the edits: the plan is the default one again, every burn guided with no coast.</summary>
        public void ResetPlan() => Launch.ResetPlan();

        // the stage stats and the plan follow the vessel while the window is open, also while the optimizer runs
        protected override void OnModuleEnabled() => Launch.AddPlanUser(this, true);

        protected override void OnModuleDisabled() => Launch.RemovePlanUser(this);

        // drives no autopilot: being a user of MechJebModuleAscentLaunch, which engages the ascent, doesn't make it active
        public override bool IsActive() => false;

        public override string GetName() => "PSG Stages";

        public override string IconName() => "PSGStages";
    }
}
