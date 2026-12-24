using System.Collections.Generic;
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
        // The provider lifts only in the air, so from orbit it is taken as lifting, unless it is in the stage being dropped.
        private bool liftTakenByProvider;

        // A part without drag cubes (struts and fuel lines say DRAG_CUBE { none = True }) gets its drag from its drag model, as
        // FlightIntegrator.CalculateDragValue gives it, and no body lift. SetDrag does nothing for it, so the pooled DragCubeList
        // would give the drag and lift of the part it last held.
        private bool noCubes;
        private Part.DragModel dragModel;
        private float minimumDrag;
        private float maximumDrag;
        private Vector3 dragReferenceVector;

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
            foreach (DragCube cube in cubes.Cubes)
            {
                DragCubePool.Instance.Release(cube);
            }

            pool.Release(this);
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
                if (node?.attachedPart == null || !node.attachedPart.IsDecoupledInStage(dropStage))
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
            liftTakenByProvider = p.bodyLiftOnlyUnattachedLiftActual && p.bodyLiftOnlyProvider is PartModule provider && provider.part != null &&
                !(dropStage >= 0 && provider.part.IsDecoupledInStage(dropStage));

            noCubes = p.DragCubes.None;
            dragModel = p.dragModel;
            minimumDrag = p.minimum_drag;
            maximumDrag = p.maximum_drag;
            dragReferenceVector = p.dragReferenceVector;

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

        public virtual Vector3d Drag(Vector3d vesselVelocity, double dragFactor, float mach)
        {
            if (shieldedFromAirstream || noDrag)
                return Vector3d.zero;

            Vector3d dragVectorDirLocal = -(vesselToPart * vesselVelocity).normalized;

            // dragFactor holds the drag cube multiplier, which stock applies to the cubes only
            if (noCubes)
                return PhysicsGlobals.DragCubeMultiplier > 0
                    ? -vesselVelocity.normalized * NoCubesDragValue(dragVectorDirLocal) * dragFactor / PhysicsGlobals.DragCubeMultiplier
                    : Vector3d.zero;

            cubes.SetDrag(dragVectorDirLocal, mach);

            return -vesselVelocity.normalized * cubes.AreaDrag * dragFactor;
        }

        // FlightIntegrator.CalculateDragValue for a part without drag cubes. dragVectorDirLocal is in the part's
        // frame: minus the velocity through the air, as stock's dragVectorDirLocal.
        private double NoCubesDragValue(Vector3d dragVectorDirLocal)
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
                    // NONE, the model of the stock struts and fuel lines; DEFAULT reads the cubes, which hold nothing
                    return 0;
            }
        }

        public virtual Vector3d Lift(Vector3d vesselVelocity, double liftFactor)
        {
            if (shieldedFromAirstream || hasLiftModule || noCubes || liftTakenByProvider)
                return Vector3d.zero;

            // direction of the lift in a vessel centric reference
            Vector3d liftV = partToVessel * ((Vector3d)cubes.LiftForce * bodyLiftMultiplier * liftFactor);

            return liftV.ProjectOnPlane(vesselVelocity);
        }

        public virtual bool SimulateAndRollback(double altATGL, double altASL, double endASL, double pressure, double shockTemp, double mach,
            double density, double time, double semiDeployMultiplier) =>
            false;

        public virtual bool Simulate(double altATGL, double altASL, double endASL, double pressure, double shockTemp, double mach, double density,
            double time, double semiDeployMultiplier) =>
            false;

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

            dest.SetDragWeights();

            for (int i = 0; i < 6; i++)
            {
                dest.WeightedArea[i] = source.WeightedArea[i];
                dest.WeightedDrag[i] = source.WeightedDrag[i];
                dest.AreaOccluded[i] = source.AreaOccluded[i];
                dest.WeightedDepth[i] = source.WeightedDepth[i];
            }

            dest.SetDragWeights();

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
        // which isn't for the simulation's thread. So this writes the weighted faces itself, with no occlusion, as a deployed parachute has.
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
            int count = cubes.Cubes.Count;
            if (count == 0)
            {
                return;
            }

            bool noChange = true;
            for (int i = count - 1; i >= 0; i--)
            {
                if (cubes.Cubes[i].Name == name && cubes.Cubes[i].Weight != newWeight)
                {
                    cubes.Cubes[i].Weight = newWeight;
                    noChange = false;
                }
            }

            if (noChange)
                return;

            cubes.SetDragWeights();
        }
    }
}
