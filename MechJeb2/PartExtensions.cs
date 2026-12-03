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

        public static bool EngineHasFuel(this ModuleEngines me) => !me.getFlameoutState && !me.engineShutdown;

        /// <summary>
        ///     The part's engine in use: a multi-mode engine's current mode, else an ignited engine module, else the first. The first
        ///     module alone is a multi-mode engine's primary mode, which keeps its flameout after the switch to the secondary.
        /// </summary>
        public static ModuleEngines CurrentEngine(this Part p)
        {
            MultiModeEngine multiMode = p.FindModuleImplementing<MultiModeEngine>();
            if (multiMode != null)
            {
                ModuleEngines mode = multiMode.runningPrimary ? multiMode.PrimaryEngine : multiMode.SecondaryEngine;
                if (mode != null)
                    return mode;
            }

            ModuleEngines first = null;
            for (int i = 0; i < p.Modules.Count; i++)
            {
                if (!(p.Modules[i] is ModuleEngines engine))
                    continue;
                if (engine.EngineIgnited)
                    return engine;
                first ??= engine;
            }

            return first;
        }

        public static bool EngineHasFuel(this Part p)
        {
            ModuleEngines eng = p.CurrentEngine();
            return eng != null && eng.EngineHasFuel();
        }

        public static bool UnstableUllage(this Part p)
        {
            if (!VesselState.IsRealFuelsCorrectlyInitialized) // stock doesn't have this concept
                return false;

            ModuleEngines eng = p.CurrentEngine();

            if (eng is null) // this case probably doesn't make any sense
                return false;

            if (eng.finalThrust > 0 || eng.requestedThrottle > 0 || eng.getFlameoutState || eng.EngineIgnited)
                return false;

            if (!VesselState.RFModuleEnginesRFType.IsInstance(eng))
                return false;
            if (VesselState.RFignitedField.GetValue<bool>(eng))
                return false;
            if (VesselState.RFignitionsField.GetValue<int>(eng) is 0)
                return false;
            if (!VesselState.RFullageField.GetValue<bool>(eng))
                return false;
            object ullageSet = VesselState.RFullageSetField.GetValue<object>(eng);
            double propellantStability = (double)VesselState.RFGetUllageStabilityMethod.Invoke(ullageSet, Array.Empty<object>());

            return propellantStability < 0.996;
        }

        public static bool IsDecoupler(this Part p) =>
            p != null && (p.FindModuleImplementing<ModuleDecouplerBase>() != null ||
                p.FindModuleImplementing<ModuleDockingNode>() != null ||
                p.Modules.Contains("ProceduralFairingDecoupler"));

        private static bool IsUnfiredDecoupler(this ModuleDecouplerBase decoupler, out Part decoupledPart)
        {
            if (!decoupler.isDecoupled && decoupler.stagingEnabled && decoupler.part.stagingOn)
            {
                // KSP leaves the node null (and logs it) when explosiveNodeID names no node of the part: it releases nothing, as
                // does a node with nothing on it (the root's parent is null too, which is no part to release)
                decoupledPart = decoupler.ExplosiveNode?.attachedPart;
                if (decoupledPart != null && decoupledPart == decoupler.part.parent)
                    decoupledPart = decoupler.part;
                // but an omni decoupler releases every child, whatever its node holds: at the root, it releases the whole stack
                else if (decoupledPart == null && decoupler.isOmniDecoupler && decoupler.part.parent == null)
                    decoupledPart = decoupler.part;
                return true;
            }

            decoupledPart = null;
            return false;
        }

        private static bool IsUnfiredDecoupler(this ModuleDockingNode mDockingNode, out Part decoupledPart)
        {
            if (mDockingNode.staged && mDockingNode.stagingEnabled && mDockingNode.part.stagingOn)
            {
                decoupledPart = mDockingNode.referenceNode?.attachedPart;
                if (decoupledPart != null && decoupledPart == mDockingNode.part.parent)
                    decoupledPart = mDockingNode.part;
                return true;
            }

            decoupledPart = null;
            return false;
        }

        private static bool IsUnfiredProceduralFairingDecoupler(this PartModule decoupler, out Part decoupledPart)
        {
            if (ReflectionUtils.IsLoadedProceduralFairing && decoupler.moduleName == "ProceduralFairingDecoupler")
            {
                if (!decoupler.Fields["decoupled"].GetValue<bool>(decoupler) && decoupler.part.stagingOn)
                {
                    // ProceduralFairingDecoupler always decouple from their parents
                    decoupledPart = decoupler.part;
                    return true;
                }
            }

            decoupledPart = null;
            return false;
        }

        public static bool IsUnfiredDecoupler(this PartModule m, out Part decoupledPart)
        {
            if (m is ModuleDecouplerBase @base && @base.IsUnfiredDecoupler(out decoupledPart)) return true;
            if (m is ModuleDockingNode node && node.IsUnfiredDecoupler(out decoupledPart)) return true;
            if (ReflectionUtils.IsLoadedProceduralFairing && m.moduleName == "ProceduralFairingDecoupler" &&
                m.IsUnfiredProceduralFairingDecoupler(out decoupledPart)) return true;
            decoupledPart = null;
            return false;
        }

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

        public static bool IsUnfiredDecoupler(this Part p, out Part decoupledPart)
        {
            foreach (PartModule m in p.Modules)
                if (m.IsUnfiredDecoupler(out decoupledPart))
                    return true;
            decoupledPart = null;
            return false;
        }

        //Any engine that is decoupled in the same stage in
        //which it activates we call a sepratron.
        public static bool IsSepratron(this Part p) =>
            p.ActivatesEvenIfDisconnected
            && p.IsThrottleLockedEngine()
            && p.IsDecoupledInStage(p.inverseStage)
            && p.isControlSource == Vessel.ControlLevel.NONE;

        public static bool IsEngine(this Part p) => p.FindModuleImplementing<ModuleEngines>() != null;

        public static bool IsThrottleLockedEngine(this Part p)
        {
            ModuleEngines me = p.CurrentEngine();
            return me != null && me.throttleLocked;
        }

        public static bool IsParachute(this Part p) => p.FindModuleImplementing<ModuleParachute>() != null;

        public static bool IsLaunchClamp(this Part p) => p.FindModuleImplementing<LaunchClamp>() != null;

        public static bool IsDecoupledInStage(this Part p, int stage)
        {
            if (((p.IsUnfiredDecoupler(out Part decoupledPart) && p == decoupledPart) || p.IsLaunchClamp()) && p.inverseStage == stage) return true;
            if (p.parent is null) return false;
            if (p.parent.IsUnfiredDecoupler(out decoupledPart) && p == decoupledPart && p.parent.inverseStage == stage) return true;
            return p.parent.IsDecoupledInStage(stage);
        }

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
