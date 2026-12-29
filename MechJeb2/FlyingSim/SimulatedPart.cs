using System.Collections.Generic;
using MechJebLib.Parachutes;
using Smooth.Pools;
using UnityEngine;

namespace MuMech
{
    public class SimulatedPart
    {
        protected readonly DragCubeList cubes = new DragCubeList();

        public double totalMass;
        public bool shieldedFromAirstream;
        public bool noDrag;
        public bool hasLiftModule;
        private double bodyLiftMultiplier;

        // where the part's mass, drag and lift act, in the vessel's frame (FlightIntegrator.ApplyAeroDrag / ApplyAeroLift: a part
        // without a rigidbody has its forces applied at its parent's centre of mass); for the pitching moment of an entry attitude
        public Vector3d MassPoint, DragPoint, LiftPoint;

        // Stock gives no body lift to a part whose lift is only for when a node is free (a pod's, bodyLiftOnlyUnattachedLift) while
        // the part on that node lifts (Part.CheckBodyLiftAttachment, FlightIntegrator.UpdateAerodynamics): a pod on its heat shield.
        // Null without such a part, or when it can't lift: a heat shield with a stage still on it, or in the stage being dropped.
        private SimulatedLiftingSurface? liftProvider;

        // A part without drag cubes (struts and fuel lines say DRAG_CUBE { none = True }) has no body lift. SetDrag does nothing for it,
        // so the pooled DragCubeList would give the drag and lift of the part it last held.
        private bool noCubes;

        // Only the drag models CUBE and DEFAULT read the cubes. The stock wings have some, with the drag model NONE: their drag is
        // their lifting surface's. The other parts get their drag as FlightIntegrator.CalculateDragValue gives it.
        private bool dragFromCubes;

        // working out the cubes for an airflow is the costly part of a simulation: a wing gets neither drag nor lift from them
        private bool needsCubes;
        private Part.DragModel dragModel;
        private float minimumDrag;
        private float maximumDrag;
        private Vector3 dragReferenceVector;

        // 0 with FAR installed
        private double stockDragCubeMultiplier;

        private ReentrySimulation.SimCurves simCurves;

        protected QuaternionD vesselToPart;
        private QuaternionD partToVessel;

        // The cube list's own curve containers. Stock DragCubeList.SetPart points the list at the global ones
        // (PhysicsGlobals.BodyLiftCurve, PhysicsGlobals.SurfaceCurves), and SimCurves.CopyTo writes the simulation's curve copies into
        // what the list holds: into the globals, KSP's own physics then evaluated the same AnimationCurves on the main thread as the
        // simulation on its thread, and both read garbage, often 0 (no body lift in half the predictions).
        private readonly PhysicsGlobals.LiftingSurfaceCurve ownBodyLiftCurve = new PhysicsGlobals.LiftingSurfaceCurve();
        private readonly PhysicsGlobals.SurfaceCurvesList ownSurfaceCurves = new PhysicsGlobals.SurfaceCurvesList();

        private static readonly Pool<SimulatedPart> pool = new Pool<SimulatedPart>(Create, Reset);

        public static int PoolSize => pool.Size;

        private static SimulatedPart Create() => new SimulatedPart();

        public virtual void Release()
        {
            ReleaseCubes();
            pool.Release(this);
        }

        protected void ReleaseCubes()
        {
            foreach (DragCube cube in cubes.Cubes)
            {
                DragCubePool.Instance.Release(cube);
            }
        }

        public static void Release(List<SimulatedPart> objList)
        {
            for (int i = 0; i < objList.Count; ++i)
            {
                objList[i].Release();
            }
        }

        private static void Reset(SimulatedPart obj)
        {
        }

        public static SimulatedPart Borrow(Part p, ReentrySimulation.SimCurves simCurve, int dropStage = -1)
        {
            SimulatedPart part = pool.Borrow();
            part.Init(p, simCurve, dropStage);
            return part;
        }

        // What DragCubeList.SetPartOcclusion does once a neighbour has gone: the part's faces towards it are in the air again.
        private void ExposeFacesTowardsDroppedParts(Part p, int dropStage)
        {
            foreach (AttachNode node in p.attachNodes)
            {
                if (node?.attachedPart == null || !node.attachedPart.IsDecoupledByStage(dropStage))
                    continue;

                Vector3 direction = node.orientation.normalized;
                for (int i = 0; i < 6; i++)
                {
                    float dot = Mathf.Clamp01(Vector3.Dot(direction, FaceDirections[i]));
                    if (dot <= 0)
                        continue;

                    float dragOriginal = 0, weight = 0;
                    foreach (DragCube cube in cubes.Cubes)
                    {
                        dragOriginal += cube.Drag[i] * cube.Weight;
                        weight += cube.Weight;
                    }

                    if (weight > 0)
                        dragOriginal /= weight;

                    float area = cubes.WeightedArea[i];
                    float exposed = Mathf.Min(area, cubes.AreaOccluded[i] + node.contactArea * dot);
                    cubes.AreaOccluded[i] = exposed;
                    if (exposed > 0)
                        cubes.WeightedDrag[i] = Mathf.Max(0f, (dragOriginal * area - (area - exposed)) / exposed);
                }
            }
        }

        // the order of DragCube.DragFace
        private static readonly Vector3[] FaceDirections = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        protected void Init(Part p, ReentrySimulation.SimCurves _simCurves, int dropStage = -1)
        {
            Rigidbody rigidbody = p.rb;

            totalMass = rigidbody == null ? 0 : rigidbody.mass; // TODO : check if we need to use this or the one without the childMass

            Transform vesselTransform = p.vessel.GetTransform();
            Part host = p;
            while (host.rb == null && host.parent != null) host = host.parent;
            bool atHost = rigidbody == null && host.rb != null && PhysicsGlobals.ApplyDragToNonPhysicsPartsAtParentCoM;
            MassPoint = vesselTransform.InverseTransformPoint(rigidbody != null ? rigidbody.worldCenterOfMass : p.transform.position);
            DragPoint = vesselTransform.InverseTransformPoint(atHost ? host.rb.worldCenterOfMass : p.partTransform.TransformPoint(p.CoPOffset));
            LiftPoint = vesselTransform.InverseTransformPoint(atHost ? host.rb.worldCenterOfMass : p.partTransform.TransformPoint(p.CoLOffset));
            shieldedFromAirstream = p.ShieldedFromAirstream;

            noDrag = rigidbody == null && !PhysicsGlobals.ApplyDragToNonPhysicsParts;
            hasLiftModule = p.hasLiftModule;
            bodyLiftMultiplier = p.bodyLiftMultiplier * PhysicsGlobals.BodyLiftMultiplier;
            liftProvider = LiftProviderOf(p, _simCurves, dropStage);

            noCubes = p.DragCubes.None;
            dragModel = p.dragModel;
            bool modelReadsCubes = dragModel == Part.DragModel.CUBE || dragModel == Part.DragModel.DEFAULT;
            // An estimate with FAR installed has no lifting surface to read on a wing, which FAR took stock's module off: its cubes are
            // all there is. An airbrake keeps the module, and StockAerodynamics counts its drag from that.
            bool onlyCubesKnown = FARMod.IsInstalled && dragModel == Part.DragModel.NONE &&
                p.FindModuleImplementing<ModuleLiftingSurface>() == null;
            dragFromCubes = !noCubes && (modelReadsCubes || onlyCubesKnown);
            bool hasBodyLift = !noCubes && !hasLiftModule;
            needsCubes = dragFromCubes || hasBodyLift;
            minimumDrag = p.minimum_drag;
            maximumDrag = p.maximum_drag;
            dragReferenceVector = p.dragReferenceVector;
            stockDragCubeMultiplier = PhysicsGlobals.DragCubeMultiplier;

            simCurves = _simCurves;

            // the copy keeps the live part's weighted and occluded areas; ForceUpdate would flag the live neighbours for an occlusion
            // recompute, as the copy's part is the live part
            CopyDragCubesList(p.DragCubes, cubes);
            if (dropStage >= 0) ExposeFacesTowardsDroppedParts(p, dropStage);

            // Rotation to convert the vessel space vesselVelocity to the part space vesselVelocity
            // QuaternionD.LookRotation is not working...
            partToVessel = Quaternion.LookRotation(p.vessel.GetTransform().InverseTransformDirection(p.transform.forward),
                p.vessel.GetTransform().InverseTransformDirection(p.transform.up));
            vesselToPart = Quaternion.Inverse(partToVessel);
        }

        /// <summary>The drag and the body lift, in kN, in the vessel's frame, without the lifting surfaces' (<see cref="SimulatedLiftingSurface" />).</summary>
        /// <param name="flight">The direction of the vessel's velocity through the air, in its frame</param>
        /// <param name="dragFactor">The dynamic pressure times stock's drag and drag cube multipliers</param>
        /// <param name="liftFactor">The dynamic pressure times stock's body lift at this Mach number</param>
        /// <param name="mach">The Mach number</param>
        /// <param name="drag">Along the airflow</param>
        /// <param name="lift">Across it</param>
        public void Forces(Vector3d flight, double dragFactor, double liftFactor, float mach, out Vector3d drag, out Vector3d lift)
        {
            if (shieldedFromAirstream || noDrag)
            {
                drag = Vector3d.zero;
                lift = Vector3d.zero;
                return;
            }

            drag = Drag(flight, dragFactor, mach);
            lift = Lift(flight, liftFactor);
        }

        // Works out the cubes for this airflow, which Lift reads. Only Forces calls the two.
        protected virtual Vector3d Drag(Vector3d flight, double dragFactor, float mach)
        {
            Vector3d dragVectorDirLocal = -(vesselToPart * flight).normalized;

            if (needsCubes)
                cubes.SetDrag(dragVectorDirLocal, mach);

            if (dragFromCubes)
                return -flight * cubes.AreaDrag * dragFactor;

            // dragFactor holds the drag cube multiplier, which stock applies to the cubes only
            return stockDragCubeMultiplier > 0
                ? -flight * DragWithoutCubes(dragVectorDirLocal) * dragFactor / stockDragCubeMultiplier
                : Vector3d.zero;
        }

        // FlightIntegrator.CalculateDragValue for a part whose drag isn't its cubes'. dragVectorDirLocal is in the part's
        // frame: minus the velocity through the air, as stock's dragVectorDirLocal.
        private double DragWithoutCubes(Vector3d dragVectorDirLocal)
        {
            switch (dragModel)
            {
                case Part.DragModel.CUBE:
                case Part.DragModel.SPHERICAL:
                    return maximumDrag;
                case Part.DragModel.CYLINDRICAL:
                    return Mathf.Lerp(minimumDrag, maximumDrag, Mathf.Abs(Vector3.Dot(dragReferenceVector, -(Vector3)dragVectorDirLocal)));
                case Part.DragModel.CONIC:
                    return Mathf.Lerp(minimumDrag, maximumDrag, Vector3.Angle(dragReferenceVector, -(Vector3)dragVectorDirLocal) / 180f);
                default:
                    // NONE, the model of the stock wings, struts and fuel lines; DEFAULT reads the cubes, which hold nothing
                    return 0;
            }
        }

        private static SimulatedLiftingSurface? LiftProviderOf(Part p, ReentrySimulation.SimCurves curves, int dropStage)
        {
            if (!curves.Body.atmosphere || !p.bodyLiftOnlyUnattachedLiftActual)
                return null;
            if (!(p.bodyLiftOnlyProvider is ModuleLiftingSurface module) || module.part == null)
                return null;
            if (dropStage >= 0 && module.part.IsDecoupledByStage(dropStage))
                return null;

            // the centre of mass only matters for a control surface
            bool canLift = SimulatedLiftingSurface.TryMake(module, curves, Vector3d.zero, dropStage, out SimulatedLiftingSurface surface);
            return canLift ? surface : (SimulatedLiftingSurface?)null;
        }

        private Vector3d Lift(Vector3d flight, double liftFactor)
        {
            if (hasLiftModule || noCubes)
                return Vector3d.zero;

            bool providerLifts = liftProvider.HasValue && liftProvider.Value.LiftsIn(flight);
            if (providerLifts)
                return Vector3d.zero;

            // direction of the lift in a vessel centric reference
            Vector3d liftV = partToVessel * ((Vector3d)cubes.LiftForce * bodyLiftMultiplier * liftFactor);

            return liftV.ProjectOnPlane(flight);
        }

        /// <summary>What it adds to <see cref="SimulatedVessel.CanopyDragArea" />.</summary>
        public virtual double CanopyDragArea => 0;

        /// <summary>Whether a parachute would open, open fully or be cut in these conditions. Changes nothing.</summary>
        /// <param name="air">What it reacts to</param>
        /// <param name="time">In s</param>
        /// <param name="semiDeployMultiplier">The autopilot opens it below its full deploy altitude times this</param>
        public virtual bool SimulateAndRollback(in ChuteConditions air, double time, double semiDeployMultiplier) => false;

        /// <summary>
        ///     Opens, opens fully or cuts a parachute as these conditions make it. True while it is opening. The parameters are those of
        ///     <see cref="SimulateAndRollback" />.
        /// </summary>
        public virtual bool Simulate(in ChuteConditions air, double time, double semiDeployMultiplier) => false;

        public static class DragCubePool
        {
            public static Pool<DragCube> Instance { get; } = new Pool<DragCube>(
                () => new DragCube(), cube => { });
        }

        protected void CopyDragCubesList(DragCubeList source, DragCubeList dest)
        {
            dest.ClearCubes();

            dest.SetPart(source.Part);
            dest.BodyLiftCurve = ownBodyLiftCurve; // not stock's global ones, which SetPart just gave it
            dest.SurfaceCurves = ownSurfaceCurves;

            dest.None = source.None;

            // Procedural need access to part so things gets bad quick.
            dest.Procedural = false;

            for (int i = 0; i < source.Cubes.Count; i++)
            {
                DragCube c = DragCubePool.Instance.Borrow();
                CopyDragCube(source.Cubes[i], c);
                dest.Cubes.Add(c);
            }

            for (int i = 0; i < 6; i++)
            {
                dest.WeightedArea[i] = source.WeightedArea[i];
                dest.WeightedDrag[i] = source.WeightedDrag[i];
                dest.AreaOccluded[i] = source.AreaOccluded[i];
                dest.WeightedDepth[i] = source.WeightedDepth[i];
            }

            // the cube list is pooled: a simulated parachute that opened leaves its canopy's rotation behind, and the next part to
            // borrow the list would read its cube turned. Take the real part's.
            if (source.RotateDragVector)
                dest.SetDragVectorRotation(source.DragVectorRotation);
            else
                dest.SetDragVectorRotation(false);

            simCurves.CopyTo(dest);
        }

        protected static void CopyDragCube(DragCube source, DragCube dest)
        {
            dest.Name = source.Name;
            dest.Weight = source.Weight;
            dest.Center = source.Center;
            dest.Size = source.Size;
            for (int i = 0; i < source.Drag.Length; i++)
            {
                dest.Drag[i] = source.Drag[i];
                dest.Area[i] = source.Area[i];
                dest.Depth[i] = source.Depth[i];
                dest.DragModifiers[i] = source.DragModifiers[i];
            }
        }

        // DragCubeList.SetDragWeights does nothing after its first run unless ForceUpdate asks, and ForceUpdate flags the live neighbours,
        // which isn't for the simulation's thread. So the simulation never calls it, and this writes the weighted faces
        // itself, with no occlusion, as a deployed parachute has.
        protected void ApplyCubeWeightsWithoutOcclusion()
        {
            for (int i = 0; i < 6; i++)
            {
                float area = 0, drag = 0, depth = 0, weight = 0;
                foreach (DragCube cube in cubes.Cubes)
                {
                    area += cube.Area[i] * cube.Weight;
                    drag += cube.Drag[i] * cube.Weight;
                    depth += cube.Depth[i] * cube.Weight;
                    weight += cube.Weight;
                }

                if (weight <= 0)
                    continue;

                cubes.WeightedArea[i] = area / weight;
                cubes.WeightedDrag[i] = drag / weight;
                cubes.WeightedDepth[i] = depth / weight;
                cubes.AreaOccluded[i] = area / weight;
            }
        }

        protected void SetCubeWeight(string name, float newWeight)
        {
            foreach (DragCube cube in cubes.Cubes)
                if (cube.Name == name)
                    cube.Weight = newWeight;
        }
    }
}
