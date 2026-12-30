using System;
using KSP.Localization;
using MechJebLib.Staging;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    public static class PartExtensions
    {
        public static bool HasModule<T>(this Part part) where T : PartModule => part.FindModuleImplementing<T>() != null;

        public static T GetModule<T>(this Part part) where T : PartModule => part.FindModuleImplementing<T>();

        // the staging controller's questions about a part are answered in MechJebLibBindings.KspPartFacts, which the
        // SimVesselManager also fills the staging rules' SimPart fields with

        public static bool EngineHasFuel(this ModuleEngines me) => KspPartFacts.EngineHasFuel(me);

        /// <summary>
        ///     The part's engine in use: a multi-mode engine's current mode, else an ignited engine module, else the first. The first
        ///     module alone is a multi-mode engine's primary mode, which keeps its flameout after the switch to the secondary.
        /// </summary>
        public static ModuleEngines CurrentEngine(this Part p) => KspPartFacts.CurrentEngine(p);

        public static bool EngineHasFuel(this Part p) => KspPartFacts.EngineHasFuel(p);

        public static bool UnstableUllage(this Part p) => KspPartFacts.UnstableUllage(p);

        public static bool IsDecoupler(this Part p) =>
            p != null && (p.FindModuleImplementing<ModuleDecouplerBase>() != null ||
                p.FindModuleImplementing<ModuleDockingNode>() != null ||
                p.Modules.Contains("ProceduralFairingDecoupler"));

        public static bool IsUnfiredDecoupler(this PartModule m, out Part decoupledPart) => KspPartFacts.IsUnfiredDecoupler(m, out decoupledPart);

        /// <summary>
        ///     Determines if a given part is a ProceduralFairingDecoupler
        /// </summary>
        /// <param name="p">the part to check</param>
        /// <returns>if the part is a procfairing payload decoupler</returns>
        public static bool IsProceduralFairing(this Part p)
        {
            if (!ReflectionUtils.IsLoadedProceduralFairing) return false;
            return p.Modules.Contains("ProceduralFairingDecoupler");
        }

        /// <summary>
        ///     Determines if a given part is a ProceduralFairingDecoupler which is attached to a payload ProceduralFairingBase
        /// </summary>
        [Obsolete("The staging controller's payload fairings are the player's choice now; use ProceduralFairingMode.")]
        public static bool IsProceduralFairingPayloadFairing(this Part p) => p.ProceduralFairingMode() == "Payload";

        /// <summary>
        ///     The mode of the ProceduralFairingBase a Procedural Fairings side hangs from ("Payload", "Adapter" or "Plate"); null
        ///     when the part is no side, or its parent is no base.
        /// </summary>
        public static string ProceduralFairingMode(this Part p)
        {
            if (!p.IsProceduralFairing() || p.parent == null) return null;
            PartModule fairingBase = p.parent.Modules.GetModule("ProceduralFairingBase");
            BaseField mode = fairingBase != null ? fairingBase.Fields["mode"] : null;
            return mode?.GetValue<string>(fairingBase);
        }

        /// <summary>
        ///     Whether a stock fairing is used as an interstage: KSP links its top to the part above it (by craftID, in the editor)
        ///     when the panels close onto that part. A fairing capped with a nose has no such part.
        /// </summary>
        public static bool IsInterstage(this ModuleProceduralFairing fairing) => fairing.interstageCraftID != 0;

        /// <summary>
        ///     Whether a stock fairing closes over a payload: capped with a nose and no interstage, KSP's own test for a closed
        ///     fairing. One left open (an engine shroud) is neither.
        /// </summary>
        public static bool ClosesOverAPayload(this ModuleProceduralFairing fairing) => fairing.isCapped && !fairing.IsInterstage();

        /// <summary>
        ///     Whether a stock fairing base has a fairing built on it. A bare base (an adapter, a cargo plate) has no panels to
        ///     jettison, yet it counts as capped: isCapped is true until a fairing is built.
        /// </summary>
        public static bool HasPanels(this ModuleProceduralFairing fairing) => fairing.xSections != null && fairing.xSections.Count > 0;

        /// <summary>
        ///     Whether a decoupler could be a payload fairing panel, and its kind (PayloadFairings.DecouplerCandidate): one of its
        ///     decouplers releases the part itself and is not omni, and it carries nothing or says "fairing" or "PLF" in its name,
        ///     title or tags.
        /// </summary>
        public static bool IsFairingDecouplerCandidate(this Part p, out FairingKind kind)
        {
            kind = FairingKind.Decoupler;
            AvailablePart info = p.partInfo;
            if (info == null) return false;

            // the decoupler first: the names are read only for a part that could be a panel (most parts have no decoupler)
            bool panel = false;
            for (int i = 0; i < p.Modules.Count && !panel; i++)
                if (p.Modules[i] is ModuleDecouplerBase decoupler)
                    panel = !decoupler.isOmniDecoupler && decoupler.IsUnfiredDecoupler(out Part released) && released == p;
            if (!panel || p.IsLaunchClamp())
                return false;

            // stock parts' tags are a #autoLOC key
            string tags = !string.IsNullOrEmpty(info.tags) && info.tags[0] == '#' ? Localizer.Format(info.tags) : info.tags;
            return PayloadFairings.DecouplerCandidate(false, true, p.Modules.Contains("ProceduralFairingBase"), p.children.Count > 0, info.name,
                info.title, tags, out kind);
        }

        public static bool IsUnfiredDecoupler(this Part p, out Part decoupledPart) => KspPartFacts.IsUnfiredDecoupler(p, out decoupledPart);

        //Any engine that is decoupled in the same stage in
        //which it activates we call a sepratron.
        public static bool IsSepratron(this Part p) => KspPartFacts.IsSepratron(p);

        public static bool IsEngine(this Part p) => KspPartFacts.IsEngine(p);

        public static bool IsThrottleLockedEngine(this Part p) => KspPartFacts.IsThrottleLockedEngine(p);

        public static bool IsParachute(this Part p) => KspPartFacts.IsParachute(p);

        public static bool IsLaunchClamp(this Part p) => KspPartFacts.IsLaunchClamp(p);

        public static bool IsDecoupledInStage(this Part p, int stage) => KspPartFacts.IsDecoupledInStage(p, stage);

        /// <summary>One of the stages from the next one down to <paramref name="stage" /> decouples it.</summary>
        public static bool IsDecoupledByStage(this Part p, int stage)
        {
            int next = p.NextStageThatDecouples();
            return next >= 0 && next >= stage;
        }

        /// <summary>The first of the stages to come that decouples it, alone or with a part it hangs from; -1 when none does.</summary>
        public static int NextStageThatDecouples(this Part p) => KspPartFacts.NextStageThatDecouples(p);

        public static bool IsPhysicallySignificant(this Part p)
        {
            bool physicallySignificant = p.physicalSignificance != Part.PhysicalSignificance.NONE;

            // part.PhysicsSignificance is not initialized in the Editor for all part. but physicallySignificant is useful there.
            if (HighLogic.LoadedSceneIsEditor)
                physicallySignificant &= p.PhysicsSignificance != 1 && !p.IsLaunchClamp();

            return physicallySignificant;
        }

        public struct Vector3Pair
        {
            public Vector3 P1;

            public Vector3 P2;

            public Vector3Pair(Vector3 point1, Vector3 point2)
            {
                P1 = point1;
                P2 = point2;
            }
        }

        // The part's box in the vessel's axes, from the corners of each active mesh's bounds: P1 is the maximum, P2 the minimum.
        // A part without a mesh gives P1 = -infinity and P2 = +infinity, which leaves a union unchanged.
        // sharedMesh, as MeshFilter.mesh would give the filter its own copy of the mesh, and Mesh.vertices copies the vertex array.
        public static Vector3Pair GetBoundingBox(this Part part)
        {
            var minBounds = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            var maxBounds = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            Matrix4x4 toVessel = part.vessel.transform.worldToLocalMatrix;

            foreach (MeshFilter filter in part.FindModelComponents<MeshFilter>())
            {
                if (filter.sharedMesh == null || !filter.gameObject.activeInHierarchy)
                    continue;

                Matrix4x4 matrix = toVessel * filter.transform.localToWorldMatrix;
                Bounds bounds = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var sign = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                    Vector3 v = matrix.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, sign));
                    minBounds = Vector3.Min(minBounds, v);
                    maxBounds = Vector3.Max(maxBounds, v);
                }
            }

            return new Vector3Pair(maxBounds, minBounds);
        }
    }
}
