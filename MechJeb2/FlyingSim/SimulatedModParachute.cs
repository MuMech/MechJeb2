using MechJebLib.Parachutes;
using Smooth.Pools;

namespace MuMech
{
    /// <summary>
    ///     A parachute part of a mod: a plain part, plus the drag of its canopies, which are not in its drag cubes.
    /// </summary>
    public class SimulatedModParachute : SimulatedPart
    {
        // this simulation's own: the landing autopilot reads the part's into others, on the main thread, while the simulation runs
        private ICanopies canopies;

        private double canopyDragArea;

        // the autopilot opens it below this altitude times its multiplier; 0 when it doesn't open it
        private double autopilotBaseAltitude;

        private static readonly Pool<SimulatedModParachute> pool = new Pool<SimulatedModParachute>(Create, Reset);

        public new static int PoolSize => pool.Size;

        private static SimulatedModParachute Create() => new SimulatedModParachute();

        public override void Release()
        {
            ReleaseCubes();
            pool.Release(this);
        }

        private static void Reset(SimulatedModParachute obj)
        {
        }

        /// <param name="module">A module <see cref="ParachuteModules.IsModParachute" /> accepts</param>
        /// <param name="simCurve">The simulation's copies of stock's curves</param>
        /// <param name="startTime">When the simulation starts: now, for the state of the canopies</param>
        /// <param name="limitChutesStage">The autopilot opens the chutes down to this stage, or -1 when it opens none</param>
        public static SimulatedModParachute Borrow(PartModule module, ReentrySimulation.SimCurves simCurve, double startTime, int limitChutesStage)
        {
            SimulatedModParachute part = pool.Borrow();
            part.Init(module.part, simCurve);
            part.Init(module, startTime, limitChutesStage);
            return part;
        }

        private void Init(PartModule module, double startTime, int limitChutesStage)
        {
            canopies = ParachuteModules.WrapModParachute(module).CanopiesAt(startTime);

            bool willDeploy = limitChutesStage != -1 && module.part.inverseStage >= limitChutesStage;
            autopilotBaseAltitude = willDeploy ? canopies.FullDeployAltitude : 0;
            canopyDragArea        = canopies.DragArea(startTime);
        }

        public override double CanopyDragArea => canopyDragArea;

        public override bool SimulateAndRollback(in ChuteConditions air, double time, double semiDeployMultiplier)
        {
            canopies.AutopilotAltitude = semiDeployMultiplier * autopilotBaseAltitude;
            return canopies.WouldChange(air);
        }

        public override bool Simulate(in ChuteConditions air, double time, double semiDeployMultiplier)
        {
            canopies.AutopilotAltitude = semiDeployMultiplier * autopilotBaseAltitude;
            bool opening = canopies.Step(air, time);
            canopyDragArea = canopies.DragArea(time);
            return opening;
        }
    }
}
