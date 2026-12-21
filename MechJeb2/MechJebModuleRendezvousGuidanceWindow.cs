using KSP.Localization;

namespace MuMech
{
    // The Rendezvous Planner window: its open state and position. MechJebModuleRendezvousGuidance plans the maneuvers, with the
    // window open or closed.
    public class MechJebModuleRendezvousGuidanceWindow : DisplayModule
    {
        private MechJebModuleRendezvousGuidance _guidance;

        public MechJebModuleRendezvousGuidanceWindow(MechJebCore core) : base(core) { }

        public MechJebModuleRendezvousGuidance Guidance => _guidance ??= Core.GetComputerModule<MechJebModuleRendezvousGuidance>();

        public override string LogicModuleName => nameof(MechJebModuleRendezvousGuidance);

        public override string GetName() => Localizer.Format("#MechJeb_RZplan_title"); //"Rendezvous Planner"

        public override string IconName() => "Rendezvous Planner";

        protected override bool IsSpaceCenterUpgradeUnlocked() => Vessel.patchedConicsUnlocked();
    }
}
