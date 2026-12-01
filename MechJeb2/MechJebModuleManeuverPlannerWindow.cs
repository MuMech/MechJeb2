extern alias JetBrainsAnnotations;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using MechJebLibBindings;

namespace MuMech
{
    // The Maneuver Planner window: its open state and position, the "Create a maneuver" fold and the hovered operation's preview on
    // the map. MechJebModuleManeuverPlanner plans and places the nodes, with the window open or closed.
    public class MechJebModuleManeuverPlannerWindow : DisplayModule
    {
        private MechJebModuleManeuverPlanner _planner;

        public MechJebModuleManeuverPlannerWindow(MechJebCore core) : base(core) { }

        public MechJebModuleManeuverPlanner Planner => _planner ??= Core.GetComputerModule<MechJebModuleManeuverPlanner>();

        public override string LogicModuleName => nameof(MechJebModuleManeuverPlanner);

        // the new UI's "Create a maneuver" fold: open, except under Principia, which plans its own maneuvers
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public bool showCreation = !ReflectionUtils.IsLoadedPrincipia;

        private ManeuverPreview _preview;

        /// <summary>The preview of an operation hovered in the new UI's list: a dashed ghost orbit on the map, no node (off by default).</summary>
        internal ManeuverPreview Preview => _preview ??= new ManeuverPreview(this, Planner);

        public override void OnStart(PartModule.StartState state)
        {
            base.OnStart(state);
            if (state == PartModule.StartState.None || state == PartModule.StartState.Editor) return;
            Core.AddToPostDrawQueue(Preview.Draw);
            GameEvents.onVesselChange.Add(OnVesselChange);
            GameEvents.onGameSceneLoadRequested.Add(OnSceneLoadRequested);
        }

        public override void OnDestroy()
        {
            GameEvents.onVesselChange.Remove(OnVesselChange);
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneLoadRequested);
            _preview?.Clear();
            base.OnDestroy();
        }

        // the ghost belongs to the vessel and the scene it was computed in
        private void OnVesselChange(Vessel v) => _preview?.Clear();

        private void OnSceneLoadRequested(GameScenes scene) => _preview?.Clear();

        // the node executor flying a node
        protected override bool AutopilotEngaged => Core.Node != null && Core.Node.Enabled;

        public override string GetName() => Localizer.Format("#MechJeb_Maneuver_Planner_title"); //Maneuver Planner

        public override string IconName() => "Maneuver Planner";

        protected override bool IsSpaceCenterUpgradeUnlocked() => Vessel.patchedConicsUnlocked();
    }
}
