extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using MechJebLib.Control;
using MechJebLib.Primitives;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     Editor only. Stock clamps a gimbal on its own two axes, so an engine turned about its thrust axis (radial symmetry
    ///     turns each one by its place) loses pitch and yaw torque when both are asked together. This lists each gimbaled
    ///     engine with how far it is turned from the vessel's pitch and yaw axes, says how much of that torque each stage keeps,
    ///     and turns the engines about their attach node so their gimbals line up. Turning a part is stock craft data: nothing of
    ///     this runs in flight, and the craft flies the same without MechJeb. Engines the player excludes are left as they are;
    ///     the list is saved with the vessel.
    /// </summary>
    public class MechJebModuleGimbalAlignment : DisplayModule
    {
        // a gimbal's normal may be this far off a vessel axis, and its attach node's axis this far off the normal
        private const double AXIS_TOLERANCE_DEG = 1;

        // an engine this close to lined up counts as lined up, and Align leaves it
        internal const double ALIGNED_DEG = 0.05;

        private const float REFRESH_SECONDS = 0.25f;

        internal enum EngineState { Aligned, Turned, Excluded, Canted, SurfaceAttached, PartsAttached, NotModelled }

        internal sealed class EngineRow
        {
            public Part Part;
            public int Stage;
            public EngineState State;
            public bool Included;

            // the turn that lines it up, in degrees (-45..45); NaN when it can't be
            public double AlignDeg;

            // seen from the nose down the vessel's long axis: the position in metres (x pitch axis, y yaw axis), the nozzle's
            // radius, and the angle of the gimbal's x axis from the pitch axis, counter-clockwise
            public float MapX, MapY, Radius, SquareDeg;

            // "LV-T45 at 30°", made again only when the place changes
            public string Label;
            private int _labelAngle = int.MinValue;

            internal void SetLabel()
            {
                bool centre = MapX * MapX + MapY * MapY < 0.01f;
                int angle = centre ? int.MaxValue : Mathf.RoundToInt(Mathf.Atan2(MapY, MapX) * Mathf.Rad2Deg);
                if (angle == _labelAngle && Label != null) return;
                _labelAngle = angle;
                string title = Part.partInfo != null ? Part.partInfo.title : Part.name;
                Label = centre ? title : Localizer.Format("#MechJeb_NewUI_GimbalAlign_EngineAt", title, angle);
            }
        }

        internal sealed class StageRow
        {
            public int Stage;

            // pitch and yaw torque asked together against each alone (GimbalSquare.PitchYawFraction)
            public double Fraction;
        }

        // the excluded engines' persistentIds, saved with the vessel
        [UsedImplicitly, Persistent(pass = (int)Pass.LOCAL)]
        public string excludedParts = "";

        internal readonly List<EngineRow> Engines = new List<EngineRow>();
        internal readonly List<StageRow> Stages = new List<StageRow>();

        /// <summary>Changes whenever what the window shows changes (a turn, a state, a place, a stage's torque).</summary>
        internal int Version { get; private set; }

        /// <summary>
        ///     Changes whenever the editor's parts are made again (another craft loaded, a new one, the editor's own undo): the
        ///     rotations Align's undo took are of parts that are gone.
        /// </summary>
        internal int CraftVersion { get; private set; }

        private Part _root;

        private readonly Dictionary<Part, EngineRow> _rows = new Dictionary<Part, EngineRow>();
        private readonly HashSet<uint> _excluded = new HashSet<uint>();
        private string _excludedParsed;
        private readonly List<GimbalSquareInput> _inputs = new List<GimbalSquareInput>();
        private readonly List<int> _inputStages = new List<int>();
        private readonly List<GimbalSquareInput> _stageInputs = new List<GimbalSquareInput>();
        private float _nextRefresh;

        public MechJebModuleGimbalAlignment(MechJebCore core) : base(core)
        {
            showInEditor = true;
            showInFlight = false;
        }

        public override string GetName() => Localizer.Format("#MechJeb_NewUI_GimbalAlign_Title"); //"Gimbal Alignment"

        public override string IconName() => "Gimbal Alignment";

        /// <summary>How many engines of an ignition stage Align would turn.</summary>
        internal int TurnedCount(int stage)
        {
            int n = 0;
            foreach (EngineRow e in Engines)
                if (e.Stage == stage && e.State == EngineState.Turned)
                    n++;
            return n;
        }

        /// <summary>The pitch and yaw torque a stage keeps (NaN: no such stage).</summary>
        internal double FractionOf(int stage)
        {
            foreach (StageRow s in Stages)
                if (s.Stage == stage)
                    return s.Fraction;
            return double.NaN;
        }

        internal bool IsIncluded(Part p)
        {
            ParseExcluded();
            return !_excluded.Contains(p.persistentId);
        }

        /// <summary>Includes or excludes an engine from Align; saved with the vessel.</summary>
        internal void SetIncluded(Part p, bool included)
        {
            ParseExcluded();
            if (included ? !_excluded.Remove(p.persistentId) : !_excluded.Add(p.persistentId)) return;
            var ids = new List<string>();
            foreach (uint id in _excluded) ids.Add(id.ToString());
            ids.Sort(string.CompareOrdinal);
            excludedParts = _excludedParsed = string.Join(" ", ids);
            Dirty = true;
            Refresh(true);
        }

        private void ParseExcluded()
        {
            if (ReferenceEquals(_excludedParsed, excludedParts)) return;
            _excludedParsed = excludedParts;
            _excluded.Clear();
            foreach (string s in (excludedParts ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
                if (uint.TryParse(s, out uint id))
                    _excluded.Add(id);
        }

        /// <summary>Reads the ship again, at most every quarter second unless forced. Nothing outside the editor.</summary>
        internal void Refresh(bool force = false)
        {
            // a craft loaded, a new one, or the editor's own undo: the parts are made again from the root up
            Part root = HighLogic.LoadedSceneIsEditor ? EditorLogic.RootPart : null;
            if (root != _root)
            {
                _root = root;
                CraftVersion++;
            }

            if (!force && Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + REFRESH_SECONDS;

            Engines.Clear();
            Stages.Clear();
            _inputs.Clear();
            _inputStages.Clear();

            ShipConstruct ship = HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null ? EditorLogic.fetch.ship : null;
            Transform reference = ship != null && ship.parts.Count > 0 ? ReferenceTransform(ship) : null;
            if (reference == null)
            {
                _rows.Clear();
                Bump(0);
                return;
            }

            Vector3 com = reference.InverseTransformPoint(CenterOfMass(ship));
            int hash = 17;

            foreach (Part p in ship.parts)
            {
                ModuleGimbal gimbal = p.FindModuleImplementing<ModuleGimbal>();
                if (gimbal == null) continue;
                Transform[] transforms = p.FindModelTransforms(gimbal.gimbalTransformName);
                if (transforms.Length == 0) continue;

                if (!_rows.TryGetValue(p, out EngineRow row)) _rows[p] = row = new EngineRow { Part = p };
                Engines.Add(row);
                row.Stage = p.inverseStage;
                row.AlignDeg = double.NaN;
                row.Included = IsIncluded(p);
                Transform t = transforms[0];
                Vector3 at = reference.InverseTransformPoint(t.position);
                row.MapX = at.x;
                row.MapY = at.z;
                row.Radius = NozzleRadius(p);
                Vector3 x = reference.InverseTransformDirection(t.right);
                row.SquareDeg = Mathf.Atan2(x.z, x.x) * Mathf.Rad2Deg;
                row.SetLabel();
                row.State = State(p, gimbal, transforms, reference, com, row);

                hash = hash * 31 + row.Stage;
                hash = hash * 31 + (int)row.State;
                hash = hash * 31 + Mathf.RoundToInt(row.SquareDeg * 10);
                hash = hash * 31 + Mathf.RoundToInt(row.MapX * 20) + 7 * Mathf.RoundToInt(row.MapY * 20);
            }

            // forget the rows of parts taken off the ship
            if (_rows.Count > Engines.Count)
            {
                _rows.Clear();
                foreach (EngineRow e in Engines) _rows[e.Part] = e;
            }

            Engines.Sort((a, b) => b.Stage != a.Stage ? b.Stage.CompareTo(a.Stage) : string.CompareOrdinal(a.Label, b.Label));

            // the engines lit in each stage, the first lit first
            for (int i = 0; i < _inputStages.Count; i++)
            {
                int stage = _inputStages[i];
                if (!double.IsNaN(FractionOf(stage))) continue;
                _stageInputs.Clear();
                for (int j = 0; j < _inputStages.Count; j++)
                    if (_inputStages[j] == stage)
                        _stageInputs.Add(_inputs[j]);
                double f = GimbalSquare.PitchYawFraction(_stageInputs, Vec(com));
                if (double.IsNaN(f)) continue;
                Stages.Add(new StageRow { Stage = stage, Fraction = f });
                hash = hash * 31 + Mathf.RoundToInt((float)f * 1000);
            }

            Stages.Sort((a, b) => b.Stage.CompareTo(a.Stage));
            Bump(hash);
        }

        private int _hash = int.MinValue;

        private void Bump(int hash)
        {
            if (hash == _hash) return;
            _hash = hash;
            Version++;
        }

        // the engine's state, and its gimbals added to the torque inputs
        private EngineState State(Part p, ModuleGimbal gimbal, Transform[] transforms, Transform reference, Vector3 com, EngineRow row)
        {
            // several transforms (the bells of a part's variants) are handled when they all point alike: one turn lines them all up
            if (gimbal.flipYZ || !SameFrame(transforms)) return EngineState.NotModelled;

            foreach (Transform each in transforms)
            {
                GimbalSquareInput one = Input(gimbal, p, each, reference);
                one.Thrust /= transforms.Length;
                _inputs.Add(one);
                _inputStages.Add(p.inverseStage);
            }

            GimbalSquareInput input = Input(gimbal, p, transforms[0], reference);
            // an engine canted outward (its tank tilted): the turn that keeps the most pitch and yaw torque together
            if (!GimbalSquare.AlignAngle(input.X, input.Z, AXIS_TOLERANCE_DEG, out double angle))
                angle = GimbalSquare.BestTurn(input, Vec(com));

            row.AlignDeg = angle;
            if (Math.Abs(angle) < ALIGNED_DEG) return EngineState.Aligned;
            if (!row.Included) return EngineState.Excluded;
            if (p.parent != null && p.attachMode == AttachModes.SRF_ATTACH) return EngineState.SurfaceAttached;
            if (p.children.Count > 0) return EngineState.PartsAttached;
            if (!NodeAxis(p, transforms[0], out _, out _)) return EngineState.Canted;
            return EngineState.Turned;
        }

        /// <summary>
        ///     Turns every turned engine of an ignition stage that is included, about its attach node's axis, by the smallest turn that lines its gimbal
        ///     up with the vessel's pitch and yaw. Each engine of a symmetry group is turned on its own: the stock rotate tool can't,
        ///     since it turns them all alike. Engines with parts attached to them, surface-attached, canted or excluded are left.
        ///     One editor undo step. Returns how many were turned.
        /// </summary>
        internal int AlignAll(int stage)
        {
            Refresh(true);
            int turned = 0;
            foreach (EngineRow e in Engines)
            {
                if (e.Stage != stage || e.State != EngineState.Turned) continue;
                ModuleGimbal gimbal = e.Part.FindModuleImplementing<ModuleGimbal>();
                Transform t = e.Part.FindModelTransforms(gimbal.gimbalTransformName)[0];
                if (!NodeAxis(e.Part, t, out Vector3 pivot, out Vector3 axis)) continue;

                // AlignDeg is about the gimbal's z; the node's axis is that axis or its opposite
                float deg = (float)e.AlignDeg * Mathf.Sign(Vector3.Dot(axis, t.forward));
                Turn(e.Part, pivot, Quaternion.AngleAxis(deg, axis));
                turned++;
            }

            if (turned > 0) ShipChanged();
            return turned;
        }

        /// <summary>
        ///     The place of every gimbaled engine, for an undo of Align: their transforms relative to their parents and their attach
        ///     rotations. States compare by value.
        /// </summary>
        internal object TakeRotations()
        {
            Refresh(true);
            var shot = new RotationShot(Engines.Count);
            foreach (EngineRow e in Engines)
            {
                Transform t = e.Part.transform;
                shot.Add(e.Part, t.localPosition, t.localRotation, e.Part.attRotation, e.Part.attRotation0);
            }

            return shot;
        }

        /// <summary>Puts the engines back as <see cref="TakeRotations" /> took them. False, with nothing changed, when one is gone.</summary>
        internal bool RestoreRotations(object state)
        {
            if (!(state is RotationShot shot) || EditorLogic.fetch == null || EditorLogic.fetch.ship == null) return false;
            List<Part> parts = EditorLogic.fetch.ship.parts;
            foreach (Part p in shot.Parts)
                if (p == null || !parts.Contains(p))
                    return false;

            for (int i = 0; i < shot.Parts.Count; i++)
            {
                Part p = shot.Parts[i];
                p.transform.localPosition = shot.Positions[i];
                p.transform.localRotation = shot.Rotations[i];
                p.attRotation = shot.AttRotations[i];
                p.attRotation0 = shot.AttRotations0[i];
            }

            ShipChanged();
            return true;
        }

        private sealed class RotationShot
        {
            public readonly List<Part> Parts;
            public readonly List<Vector3> Positions;
            public readonly List<Quaternion> Rotations, AttRotations, AttRotations0;

            public RotationShot(int n)
            {
                Parts = new List<Part>(n);
                Positions = new List<Vector3>(n);
                Rotations = new List<Quaternion>(n);
                AttRotations = new List<Quaternion>(n);
                AttRotations0 = new List<Quaternion>(n);
            }

            public void Add(Part p, Vector3 pos, Quaternion rot, Quaternion att, Quaternion att0)
            {
                Parts.Add(p);
                Positions.Add(pos);
                Rotations.Add(rot);
                AttRotations.Add(att);
                AttRotations0.Add(att0);
            }

            public override bool Equals(object o)
            {
                if (!(o is RotationShot s) || s.Parts.Count != Parts.Count) return false;
                for (int i = 0; i < Parts.Count; i++)
                    if (!ReferenceEquals(s.Parts[i], Parts[i]) || s.Positions[i] != Positions[i] || s.Rotations[i] != Rotations[i] ||
                        s.AttRotations[i] != AttRotations[i] || s.AttRotations0[i] != AttRotations0[i])
                        return false;
                return true;
            }

            public override int GetHashCode() => Parts.Count;
        }

        private void ShipChanged()
        {
            EditorLogic.fetch.SetBackup();
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            Refresh(true);
        }

        // the part turned by q about the pivot, its attach rotations kept as the rotate tool keeps them
        private static void Turn(Part p, Vector3 pivot, Quaternion q)
        {
            p.transform.position = pivot + q * (p.transform.position - pivot);
            p.transform.rotation = q * p.transform.rotation;
            p.attRotation = p.attRotation * Quaternion.Inverse(p.attRotation0) * p.transform.localRotation;
            p.attRotation0 = p.transform.localRotation;
        }

        // The axis and point to turn the part about: its node to its parent (or its own centre for the root), when that axis is
        // the gimbal's normal.
        private static bool NodeAxis(Part p, Transform gimbal, out Vector3 pivot, out Vector3 axis)
        {
            pivot = p.transform.position;
            axis = gimbal.forward;
            if (p.parent == null) return true;
            AttachNode node = p.FindAttachNodeByPart(p.parent);
            if (node == null) return false;
            pivot = p.transform.TransformPoint(node.position);
            axis = p.transform.TransformDirection(node.orientation).normalized;
            return Mathf.Abs(Vector3.Dot(axis, gimbal.forward)) >= Mathf.Cos((float)(AXIS_TOLERANCE_DEG * Math.PI / 180));
        }

        // the nozzle's radius in metres, from its stack node's size (0: 0.625 m across, 1: 1.25 m, 2: 2.5 m...)
        private static float NozzleRadius(Part p)
        {
            AttachNode node = p.parent != null ? p.FindAttachNodeByPart(p.parent) : null;
            int size = node?.size ?? 1;
            return size <= 0 ? 0.3125f : size * 0.625f;
        }

        private static bool SameFrame(Transform[] transforms)
        {
            float cos = Mathf.Cos((float)(AXIS_TOLERANCE_DEG * Math.PI / 180));
            for (int i = 1; i < transforms.Length; i++)
                if (Vector3.Dot(transforms[i].forward, transforms[0].forward) < cos || Vector3.Dot(transforms[i].right, transforms[0].right) < cos)
                    return false;
            return true;
        }

        private static GimbalSquareInput Input(ModuleGimbal g, Part p, Transform t, Transform reference)
        {
            ModuleEngines engine = p.FindModuleImplementing<ModuleEngines>();
            Vector3 thrustDir = engine != null && engine.thrustTransforms.Count > 0 ? -engine.thrustTransforms[0].forward : -t.forward;
            double thrust = engine != null ? engine.maxThrust * engine.thrustPercentage * 0.01 : 1;
            double limit = g.gimbalLimiter * 0.01;
            return new GimbalSquareInput
            {
                Position = Vec(reference.InverseTransformPoint(t.position)),
                X = Vec(reference.InverseTransformDirection(t.right)),
                Y = Vec(reference.InverseTransformDirection(t.up)),
                Z = Vec(reference.InverseTransformDirection(t.forward)),
                ThrustDirection = Vec(reference.InverseTransformDirection(thrustDir)),
                Thrust = thrust > 0 ? thrust : 1,
                RangeXP = Range(g.gimbalRangeXP, g.gimbalRange) * limit,
                RangeXN = Range(g.gimbalRangeXN, g.gimbalRange) * limit,
                RangeYP = Range(g.gimbalRangeYP, g.gimbalRange) * limit,
                RangeYN = Range(g.gimbalRangeYN, g.gimbalRange) * limit,
                XMult = g.xMult,
                YMult = g.yMult,
                EnablePitch = g.enablePitch,
                EnableYaw = g.enableYaw,
                EnableRoll = g.enableRoll,
                MinRollOffset = g.minRollOffset
            };
        }

        private static double Range(float specific, float range) => specific >= 0 ? specific : range;

        private static V3 Vec(Vector3 v) => new V3(v.x, v.y, v.z);

        // The part whose transform the vessel will steer from at launch, as ShipConstruction.AssembleForLaunch picks it: the root
        // when it is a control source, else the first part with crew room, else the first control source, else the root.
        private static Transform ReferenceTransform(ShipConstruct ship)
        {
            Part root = ship.parts[0].localRoot;
            if (root == null) root = ship.parts[0];
            if (root.FindModuleImplementing<ModuleCommand>() != null) return root.GetReferenceTransform();
            foreach (Part p in ship.parts)
                if (p.CrewCapacity > 0)
                    return p.GetReferenceTransform();
            foreach (Part p in ship.parts)
                if (p.FindModuleImplementing<ModuleCommand>() != null)
                    return p.GetReferenceTransform();
            return root.GetReferenceTransform();
        }

        private static Vector3 CenterOfMass(ShipConstruct ship)
        {
            Vector3 sum = Vector3.zero;
            float mass = 0;
            foreach (Part p in ship.parts)
            {
                if (p.physicalSignificance == Part.PhysicalSignificance.NONE && p.parent != null) continue;
                float m = p.mass + p.GetResourceMass();
                sum += m * p.transform.TransformPoint(p.CoMOffset);
                mass += m;
            }

            return mass > 0 ? sum / mass : ship.parts[0].transform.position;
        }
    }
}
