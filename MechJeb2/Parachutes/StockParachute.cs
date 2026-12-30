using System;

namespace MuMech
{
    /// <summary>A stock parachute (ModuleParachute).</summary>
    public sealed class StockParachute : IParachute
    {
        // kPa in one atm, the conversion ModuleParachute uses
        private const double KPA_PER_ATM = 101.325;

        private readonly ModuleParachute _module;

        public StockParachute(ModuleParachute module)
        {
            _module = module;
        }

        public Part Part => _module.part;

        public bool IsEnabled => _module.isEnabled;

        public bool IsStowed => _module.deploymentState == ModuleParachute.deploymentStates.STOWED;

        public bool IsOpen => _module.deploymentState == ModuleParachute.deploymentStates.SEMIDEPLOYED ||
            _module.deploymentState == ModuleParachute.deploymentStates.DEPLOYED;

        public double FullDeployAltitude => _module.deployAltitude;

        public double OpeningDelay => 0;

        public double HighestOpeningAltitude(CelestialBody body) => body.AltitudeForPressure(_module.minAirPressureToOpen * KPA_PER_ATM);

        public bool IsSafeToOpen => _module.deploymentSafeState == ModuleParachute.deploymentSafeStates.SAFE;

        public void Open() => _module.Deploy();

        // Averaged over the six faces as the landing autopilot's average drag averages a part: the DEPLOYED cube's area times its drag
        // coefficient, less what the chute counts for there now. This is not the exact number, but it's good enough for our use
        public double AddedDragArea()
        {
            if (_module.deploymentState == ModuleParachute.deploymentStates.CUT)
                return 0;

            DragCubeList cubes = Part.DragCubes;

            float deployedArea = 0;
            for (int c = 0; c < cubes.Cubes.Count; c++)
            {
                DragCube dragCube = cubes.Cubes[c];
                if (dragCube.Name != "DEPLOYED")
                    continue;

                for (int f = 0; f < 6; f++)
                    deployedArea += dragCube.Area[f] * dragCube.Drag[f];
            }

            float currentArea = 0;
            if (!cubes.None && !Part.ShieldedFromAirstream)
            {
                for (int f = 0; f < 6; f++)
                    currentArea += cubes.WeightedDrag[f] * cubes.AreaOccluded[f];
            }

            return Math.Max(0, deployedArea - currentArea) / 6 * PhysicsGlobals.DragCubeMultiplier;
        }
    }
}
