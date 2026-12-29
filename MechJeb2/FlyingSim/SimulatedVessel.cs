using System.Collections.Generic;
using MechJebLib.Parachutes;
using Smooth.Pools;

namespace MuMech
{
    public class SimulatedVessel
    {
        public readonly List<SimulatedPart> parts = new List<SimulatedPart>();
        private int count;

        public double totalMass;

        private ReentrySimulation.SimCurves simCurves;

        /// <summary>FAR's, or stock's.</summary>
        public IAerodynamics Aerodynamics { get; private set; }

        private static readonly Pool<SimulatedVessel> pool = new Pool<SimulatedVessel>(Create, Reset);

        public static int PoolSize => pool.Size;

        private static SimulatedVessel Create() => new SimulatedVessel();

        public void Release() => pool.Release(this);

        private static void Reset(SimulatedVessel obj)
        {
            SimulatedPart.Release(obj.parts);
            obj.parts.Clear();
            obj.Aerodynamics = null;
        }

        // dropStage: simulate what's left once the stages down to that one are activated, or -1 for the whole vessel
        // farShape: the whole vessel's shape in FAR, or null for stock's aerodynamics
        public static SimulatedVessel Borrow(Vessel v, ReentrySimulation.SimCurves simCurves, double startTime, int limitChutesStage, int dropStage = -1,
            FARShape farShape = null)
        {
            SimulatedVessel vessel = pool.Borrow();
            vessel.Init(v, simCurves, startTime, limitChutesStage, dropStage, farShape);
            return vessel;
        }

        private void Init(Vessel v, ReentrySimulation.SimCurves _simCurves, double startTime, int limitChutesStage, int dropStage, FARShape farShape)
        {
            totalMass = 0;

            List<Part> oParts = v.Parts;
            count = oParts.Count;

            simCurves = _simCurves;

            if (parts.Capacity < count)
                parts.Capacity = count;

            for (int i = 0; i < count; i++)
            {
                if (dropStage >= 0 && oParts[i].IsDecoupledByStage(dropStage))
                    continue;

                SimulatedPart simulatedPart = null;
                for (int j = 0; j < oParts[i].Modules.Count; j++)
                {
                    // the chutes are simulated for the body of the reentry, which can differ from the vessel's current body
                    if (!simCurves.Body.atmosphere)
                        break;

                    PartModule module = oParts[i].Modules[j];
                    if (module is ModuleParachute mp)
                        simulatedPart = SimulatedParachute.Borrow(mp, simCurves, startTime, limitChutesStage);
                    else if (ParachuteModules.IsModParachute(module))
                        simulatedPart = SimulatedModParachute.Borrow(module, simCurves, startTime, limitChutesStage);
                }

                if (simulatedPart == null)
                    simulatedPart = SimulatedPart.Borrow(oParts[i], simCurves, dropStage);

                parts.Add(simulatedPart);
                totalMass += simulatedPart.totalMass;
            }

            count = parts.Count;
            UpdateCanopyDragArea();

            Vector3d centerOfMass = CenterOfMass();
            if (farShape != null)
            {
                var noParts = new List<SimulatedPart>();
                var leftToStock = new StockAerodynamics(v, noParts, simCurves, centerOfMass, dropStage);
                Aerodynamics = new FARAerodynamics(farShape, centerOfMass, leftToStock);
            }
            else
            {
                Aerodynamics = new StockAerodynamics(v, parts, simCurves, centerOfMass, dropStage);
            }
        }

        // of what is simulated (after a dropped stage, what lands), in the vessel's frame
        private Vector3d CenterOfMass()
        {
            Vector3d centerOfMass = Vector3d.zero;
            for (int i = 0; i < count; i++)
                centerOfMass += parts[i].totalMass * parts[i].MassPoint;
            return totalMass > 0 ? centerOfMass / totalMass : centerOfMass;
        }

        /// <summary>
        ///     The area times the drag coefficient of the open canopies that are not in the parts' drag cubes, in m². Their drag is this
        ///     times the dynamic pressure, with none of stock's drag curves.
        /// </summary>
        public double CanopyDragArea { get; private set; }

        private void UpdateCanopyDragArea()
        {
            CanopyDragArea = 0;
            for (int i = 0; i < count; i++)
                CanopyDragArea += parts[i].CanopyDragArea;
        }

        public bool WillChutesDeploy(in ChuteConditions air, double time, double semiDeployMultiplier)
        {
            for (int i = 0; i < count; i++)
            {
                if (parts[i].SimulateAndRollback(air, time, semiDeployMultiplier))
                {
                    return true;
                }
            }

            return false;
        }

        public bool Simulate(in ChuteConditions air, double time, double semiDeployMultiplier)
        {
            bool deploying = false;
            for (int i = 0; i < count; i++)
            {
                deploying |= parts[i].Simulate(air, time, semiDeployMultiplier);
            }

            UpdateCanopyDragArea();

            return deploying;
        }
    }
}
