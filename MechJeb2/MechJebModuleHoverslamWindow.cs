using KSP.Localization;

namespace MuMech
{
    // The Hoverslam window: its open state and position, and the prediction switch. MechJebModuleHoverslamSimulation predicts and
    // MechJebModuleHoverslamAutopilot flies, with the window open or closed.
    public class MechJebModuleHoverslamWindow : DisplayModule
    {
        private MechJebModuleHoverslamAutopilot _autopilot;

        public MechJebModuleHoverslamWindow(MechJebCore core) : base(core) { }

        public MechJebModuleHoverslamAutopilot Autopilot => _autopilot ??= Core.GetComputerModule<MechJebModuleHoverslamAutopilot>();

        public MechJebModuleHoverslamSimulation Simulation => Core.Hoverslam;

        // gated by the autopilot's part cfg entry (unlockTechs), and on the tracking station as the autopilot is
        public override string LogicModuleName => nameof(MechJebModuleHoverslamAutopilot);

        protected override bool IsSpaceCenterUpgradeUnlocked() => Vessel.patchedConicsUnlocked();

        public override bool IsActive() => Autopilot != null && Autopilot.Enabled;

        public override string GetName() => Localizer.Format("#MechJeb_NewUI_HoverslamTitle"); //"Hoverslam"

        public override string IconName() => "Hoverslam";

        // The prediction switch, as Landing Guidance's "Show landing predictions": on, the window is a user of the simulation; it
        // reads whether the simulation runs, so it shows on while the autopilot (or the Warp Helper, or kOS) keeps it running, and
        // switching it off then leaves those users. The same switch in the window, the Warp Helper and custom windows.
        [ToggleInfoItem("#MechJeb_NewUI_HoverslamShowPrediction", InfoItem.Category.Hoverslam, tooltip = "#MechJeb_NewUI_HoverslamShowPrediction_tooltip")]
        public bool ShowPrediction
        {
            get => Simulation != null && Simulation.Enabled;
            set
            {
                if (Simulation == null) return;
                if (value) Simulation.Users.Add(this);
                else Simulation.Users.Remove(this);
            }
        }
    }
}
