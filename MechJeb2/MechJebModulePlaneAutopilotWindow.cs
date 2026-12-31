using KSP.Localization;

namespace MuMech
{
    /// <summary>
    ///     The plane autopilot's window: its open state and position.  MechJebModulePlaneAutopilot flies, with the window open or
    ///     closed.
    /// </summary>
    public class MechJebModulePlaneAutopilotWindow : DisplayModule
    {
        public MechJebModulePlaneAutopilotWindow(MechJebCore core) : base(core) { }

        public MechJebModulePlaneAutopilot Autopilot => Core.Plane;

        // gated by the autopilot's part cfg entry (unlockTechs)
        public override string LogicModuleName => nameof(MechJebModulePlaneAutopilot);

        public override bool IsActive() => Autopilot != null && Autopilot.Enabled;

        public override string GetName() => Localizer.Format("#MechJeb_NewUI_PlaneTitle"); //"Plane Autopilot"

        public override string IconName() => "Aircraft_Autopilot";

        internal void Engage() => Autopilot.Engage(this);

        /// <summary>The window says why the autopilot can't be engaged.</summary>
        internal bool ShowsObstacle => !Autopilot.Enabled && Autopilot.Obstacle() != null;
    }
}
