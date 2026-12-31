#nullable enable

using System;
using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Primitives;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>
    ///     Fills the library's model of a plane from a vessel in stock air.  The formulas are the library's; this reads where the
    ///     surfaces are, how they answer to the commands, and what the other parts give.
    /// </summary>
    internal sealed class StockPlaneAerodynamics : PlaneAerodynamics
    {
        /// <summary>Physics steps between two looks at where the surfaces are on the craft: it flexes, and burns its fuel.</summary>
        private const int STEPS_BETWEEN_PLACES = 10;

        /// <summary>Time between two copies of the parts' drag [s].</summary>
        private const double TIME_BETWEEN_COPIES = 5;

        /// <summary>Where it is looked at whether the brakes can be used.</summary>
        private const double MACH_OF_LANDING = 0.3;

        /// <summary>The model takes pressures in kPa, KSP's multipliers are for Pa.</summary>
        private const double PA_PER_KPA = 1000;

        private static readonly Func<ModuleLiftingSurface, Transform> _baseTransform =
            VesselState.FieldGetter<ModuleLiftingSurface, Transform>("baseTransform");

        private static readonly Func<ModuleLiftingSurface, AttachNode?> _attachNode =
            VesselState.FieldGetter<ModuleLiftingSurface, AttachNode?>("attachNode");

        private static readonly Func<ModuleControlSurface, float> _deflection =
            VesselState.FieldGetter<ModuleControlSurface, float>("deflection");

        private static readonly Func<ModuleControlSurface, float> _deflectionDirection =
            VesselState.FieldGetter<ModuleControlSurface, float>("deflectionDirection");

        /// <summary>A surface of the vessel and what the model knows about it.</summary>
        private sealed class Surface
        {
            public readonly ModuleLiftingSurface  Module;
            public readonly ModuleControlSurface? Moving;
            public readonly Transform             Transform;
            public readonly StockWing             Wing;

            public Surface(ModuleLiftingSurface module, StockWing wing)
            {
                Module    = module;
                Moving    = module as ModuleControlSurface;
                Transform = _baseTransform(module);
                Wing      = wing;
            }
        }

        private readonly StockPlaneModel                         _model    = new StockPlaneModel();
        private readonly List<Surface>                           _surfaces = new List<Surface>();
        private readonly Dictionary<FloatCurve, HermiteCurve>    _curves   = new Dictionary<FloatCurve, HermiteCurve>();
        private readonly Dictionary<HermiteCurve, StockWingCurves> _sets   = new Dictionary<HermiteCurve, StockWingCurves>();

        /// <summary>The flaps that were moved, with the Deploy setting the player had.</summary>
        private readonly Dictionary<ModuleControlSurface, bool> _playersFlaps = new Dictionary<ModuleControlSurface, bool>();

        /// <summary>The same for the split rudders and the spoilers.</summary>
        private readonly Dictionary<ModuleControlSurface, bool> _playersBrakes = new Dictionary<ModuleControlSurface, bool>();

        private SimulatedVessel?                  _copy;
        private ReentrySimulation.SimCurves?      _copyCurves;
        private double                            _timeOfCopy;
        private int                               _nextBodyEntry;
        private int                               _stepsToPlaces;

        private GlideTableFiller _filler = new GlideTableFiller();
        private GlideTable?      _tableToFill;
        private bool _isFlapTable;
        private int              _rowToFill;

        public StockPlaneAerodynamics(MechJebCore core, double? altitudeAhead = null) : base(core, altitudeAhead) { }

        public override IPlaneAerodynamics Model => _model;

        public override bool IsReady => true;

        public override void Rebuild(V3 command)
        {
            _tableToFill = null;
            _model.Clear();
            _surfaces.Clear();
            FindWheels();

            foreach (Part part in Vessel.parts)
            {
                foreach (PartModule module in part.Modules)
                {
                    if (module is ModuleLiftingSurface surface)
                        AddSurface(surface);
                }
            }

            ReadPlaces();
            // the airbrakes too, so that they stand where the deployment says
            ReadActions();
            ReadDeployment();
            CopyParts();
            for (int i = 0; i < BodyLoads.COUNT; i++)
                ReadBodyEntry(i, Vessel.mach);
        }

        /// <summary>By their Deploy switch alone: the angle, the direction and the authority limiter are the player's.</summary>
        public override void MoveFlaps(bool areOut)
        {
            foreach (Surface surface in _surfaces)
            {
                bool isFlap = surface.Wing.Control != null && surface.Wing.Control.IsFlap;
                if (!isFlap)
                    continue;

                ModuleControlSurface flap = surface.Moving!;
                if (!_playersFlaps.ContainsKey(flap))
                    _playersFlaps[flap] = flap.deploy;
                flap.deploy = areOut;
            }
        }

        public override void GiveFlapsBack()
        {
            bool isOnTheGround = Vessel != null && Vessel.LandedOrSplashed;
            foreach (KeyValuePair<ModuleControlSurface, bool> flap in _playersFlaps)
            {
                bool stillExists = flap.Key != null;
                if (stillExists && isOnTheGround)
                    flap.Key!.deploy = flap.Value;
            }

            _playersFlaps.Clear();
        }

        public override void MoveTwoPositionBrakes(bool areOpen)
        {
            bool canBrake = _model.DragOfBrakes(MACH_OF_LANDING) > 0;
            if (areOpen && !canBrake)
                return;

            foreach (Surface surface in _surfaces)
            {
                bool isBrake = surface.Wing.Control != null && surface.Wing.Control.IsBrake;
                if (!isBrake)
                    continue;

                ModuleControlSurface brake = surface.Moving!;
                if (!_playersBrakes.ContainsKey(brake))
                    _playersBrakes[brake] = brake.deploy;
                brake.deploy = areOpen;
            }
        }

        public override void GiveTwoPositionBrakesBack(bool brakesKey)
        {
            foreach (KeyValuePair<ModuleControlSurface, bool> brake in _playersBrakes)
            {
                bool stillExists = brake.Key != null;
                if (stillExists)
                    brake.Key!.deploy = brakesKey || brake.Value;
            }

            _playersBrakes.Clear();
        }

        protected override double DragOfTwoPositionBrakes(double mach) => _model.DragOfBrakes(Math.Max(mach, MACH_OF_LANDING));

        /// <summary>The deployed angles with them, so that the surfaces stand as the model is told.</summary>
        private void ReadDeployment()
        {
            for (int i = 0; i < _surfaces.Count; i++)
            {
                ModuleControlSurface? moving = _surfaces[i].Moving;
                Effector? control = _surfaces[i].Wing.Control;
                if (moving == null || control == null)
                    continue;

                control.Deployed = DeployedNow(moving, control);
            }

            _model.Present = new Deployment(PresentFlaps(), AreBrakesOpen());
        }

        /// <summary>A flap or a brake that is on its way counts as there [ranges].</summary>
        private double DeployedNow(ModuleControlSurface moving, Effector control)
        {
            // currentDeployAngle keeps its last value once the surface is retracted
            if (!moving.deploy)
                return 0;
            if (control.IsFlap || control.IsBrake)
                return control.DeployedWhenOut;
            return _deflectionDirection(moving) * moving.currentDeployAngle / RangeOf(moving);
        }

        private FlapPosition PresentFlaps()
        {
            bool isAnyOut = false;
            bool isAnyIn = false;
            for (int i = 0; i < _surfaces.Count; i++)
            {
                Effector? control = _surfaces[i].Wing.Control;
                if (control == null || !control.IsFlap)
                    continue;

                if (_surfaces[i].Moving!.deploy)
                    isAnyOut = true;
                else
                    isAnyIn = true;
            }

            if (!isAnyOut)
                return FlapPosition.IN;
            return isAnyIn ? FlapPosition.PARTLY_OUT : FlapPosition.OUT;
        }

        /// <summary>The airbrakes, the split rudders and the spoilers.</summary>
        private bool AreBrakesOpen()
        {
            for (int i = 0; i < _surfaces.Count; i++)
            {
                StockWing wing = _surfaces[i].Wing;
                bool isBrake = wing.Control != null && wing.Control.IsBrake;
                if ((isBrake || wing.IsAirbrake) && _surfaces[i].Moving!.deploy)
                    return true;
            }

            return false;
        }

        /// <summary>Lets the copy of the parts go back to its pool.</summary>
        public override void Release()
        {
            _copy?.Release();
            _copyCurves?.Release();
            _copy       = null;
            _copyCurves = null;
        }

        private void AddSurface(ModuleLiftingSurface module)
        {
            var moving = module as ModuleControlSurface;

            // a rotor blade turns with its rotor, and has a rule of its own
            if (moving != null && moving.displaceVelocity)
                return;

            var wing = new StockWing(CurvesOf(module), EffectorOf(moving))
            {
                LiftSize          = PA_PER_KPA * PhysicsGlobals.LiftMultiplier * module.deflectionLiftCoeff,
                DragSize          = module.useInternalDragModel ? PA_PER_KPA * PhysicsGlobals.LiftDragMultiplier * module.deflectionLiftCoeff : 0,
                OneSided          = !module.omnidirectional,
                PerpendicularOnly = module.perpendicularOnly,
                MovingShare       = moving != null ? moving.ctrlSurfaceArea : 0,
                Range             = moving != null ? Deg2Rad(RangeOf(moving)) : 0,
                IsAirbrake        = moving is ModuleAeroSurface
            };
            _model.Add(wing);
            _surfaces.Add(new Surface(module, wing));
        }

        /// <summary>
        ///     Null for a fixed wing, and for an airbrake: it opens for a command and never turns the other way, which no slope
        ///     describes.
        /// </summary>
        private static Effector? EffectorOf(ModuleControlSurface? moving)
        {
            if (moving == null || moving is ModuleAeroSurface)
                return null;
            if (moving.useExponentialSpeed)
                return new LaggingEffector(1 / moving.actuatorSpeed);
            return new SteadyEffector(moving.actuatorSpeed / RangeOf(moving));
        }

        private static double RangeOf(ModuleControlSurface moving) => Math.Max(Math.Abs(moving.ctrlSurfaceRange), 0.01);

        private StockWingCurves CurvesOf(ModuleLiftingSurface module)
        {
            HermiteCurve lift = CurveOf(module.liftCurve);
            if (!_sets.TryGetValue(lift, out StockWingCurves set))
            {
                set         = new StockWingCurves(lift, CurveOf(module.liftMachCurve), CurveOf(module.dragCurve), CurveOf(module.dragMachCurve));
                _sets[lift] = set;
            }

            return set;
        }

        private HermiteCurve CurveOf(FloatCurve curve)
        {
            if (_curves.TryGetValue(curve, out HermiteCurve known))
                return known;

            var keys = new List<HermiteCurve.Key>();
            foreach (Keyframe key in curve.Curve.keys)
                keys.Add(new HermiteCurve.Key(key.time, key.value, key.inTangent, key.outTangent));
            if (keys.Count == 0)
                keys.Add(new HermiteCurve.Key(0, 0, 0, 0));

            var copy = new HermiteCurve(keys);
            _curves[curve] = copy;
            return copy;
        }

        public override void ReadStep(V3 lastCommand)
        {
            ReadActions();
            ReadDeployment();
            _model.Airless.SetAction(lastCommand);

            _stepsToPlaces--;
            if (_stepsToPlaces <= 0)
                ReadPlaces();

            if (_nextBodyEntry == 0 && VesselState.Time - _timeOfCopy > TIME_BETWEEN_COPIES)
                CopyParts();
            ReadBodyEntry(_nextBodyEntry, Vessel.mach);
            _nextBodyEntry = (_nextBodyEntry + 1) % BodyLoads.COUNT;
        }

        private void ReadActions()
        {
            for (int i = 0; i < _surfaces.Count; i++)
            {
                Surface surface = _surfaces[i];
                if (surface.Moving is null)
                    continue;

                double action = _deflection(surface.Moving) / RangeOf(surface.Moving);
                if (surface.Wing.Control != null)
                    surface.Wing.Control.Action = action;
                else
                    surface.Wing.FixedAction = action;
            }
        }

        private void ReadPlaces()
        {
            _stepsToPlaces = STEPS_BETWEEN_PLACES;

            Transform reference = Vessel.ReferenceTransform;
            Quaternion toLocal = Quaternion.Inverse(reference.rotation);
            Vector3 com = Vessel.CurrentCoM;
            for (int i = 0; i < _surfaces.Count; i++)
            {
                Surface surface = _surfaces[i];
                Part part = surface.Module.part;
                StockWing wing = surface.Wing;

                wing.Position  = PlaneAxes.ToBody(toLocal * (surface.Transform.position - com));
                wing.LiftPoint = PlaneAxes.ToBody(toLocal * (part.partTransform.TransformPoint(part.CoLOffset) - com));
                wing.DragPoint = PlaneAxes.ToBody(toLocal * (part.partTransform.TransformPoint(part.CoPOffset) - com));
                wing.Normal    = PlaneAxes.ToBody(toLocal * NormalOf(surface));
                wing.Hinge     = PlaneAxes.ToBody(toLocal * surface.Transform.right);
                wing.Shielded  = part.ShieldedFromAirstream || part.Rigidbody == null || TakenByNode(surface.Module);

                if (surface.Moving is ModuleAeroSurface airbrake)
                    wing.ActionWhenOpen = ActionWhenOpen(airbrake);

                if (surface.Moving != null && wing.Control != null)
                {
                    ReadMix(surface.Moving, surface.Transform, wing.Control);
                    wing.Control.DeployedWhenOut = DeployedWhenOut(surface.Moving);
                    bool turns = Math.Abs(wing.Control.DeployedWhenOut) > 0;
                    bool steersNothing = SteersNothing(surface.Moving);
                    bool isFlap = steersNothing && wing.LiftsMoreWhenTurned(wing.Control.DeployedWhenOut);
                    wing.Control.IsFlap  = turns && isFlap;
                    wing.Control.IsBrake = turns && !isFlap && (steersNothing || IsSplitRudder(surface.Moving));
                }
            }

            _model.InverseInertia = InverseInertia();
            _model.Airless.Torque = AirlessTorque();
        }

        private static Vector3 NormalOf(Surface surface)
        {
            Vector3 axis = surface.Transform.right;
            if (surface.Module.transformDir == ModuleLiftingSurface.TransformDir.Z)
                axis = surface.Transform.forward;
            else if (surface.Module.transformDir == ModuleLiftingSurface.TransformDir.Y)
                axis = surface.Transform.up;
            return axis * surface.Module.transformSign;
        }

        /// <summary>A surface that lifts only while its node is free, with a part on the node.</summary>
        private static bool TakenByNode(ModuleLiftingSurface module) =>
            module.nodeEnabled && _attachNode(module)?.attachedPart != null;

        /// <summary>How much of each command a surface takes, by ModuleControlSurface.FixedCtrlSurfaceUpdate.</summary>
        private void ReadMix(ModuleControlSurface moving, Transform hinge, Effector control)
        {
            Transform reference = Vessel.ReferenceTransform;
            Vector3 com = hinge.InverseTransformPoint(Vessel.CurrentCoM);
            float side = com.y < 0 ? -1 : 1;

            double pitch = moving.ignorePitch ? 0 : side * Vector3.Dot(reference.right, hinge.right);
            double yaw = moving.ignoreYaw ? 0 : side * Vector3.Dot(reference.forward, hinge.right);
            double roll = moving.ignoreRoll ? 0 : -RollShare(moving, hinge, com);

            control.Mix       = new V3(roll, pitch, yaw);
            control.Authority = 0.01 * moving.authorityLimiter * Math.Sign(moving.ctrlSurfaceRange);
        }

        /// <summary>
        ///     The player's angle, by ModuleAeroSurface.CtrlSurfaceUpdate, which turns it no further than 1.5 times its range
        ///     [ranges].
        /// </summary>
        private static double ActionWhenOpen(ModuleAeroSurface airbrake)
        {
            double direction = airbrake.deployInvert ? -1 : 1;
            double action = direction * airbrake.aeroDeployAngle / RangeOf(airbrake);
            return Clamp(action, -1.5, 1.5);
        }

        private static bool SteersNothing(ModuleControlSurface moving) => moving.ignorePitch && moving.ignoreRoll && moving.ignoreYaw;

        /// <summary>
        ///     It steers in yaw alone, and the player put its Deploy switch in an action group.  Fins that nobody set up like that are left
        ///     alone.
        /// </summary>
        private static bool IsSplitRudder(ModuleControlSurface moving)
        {
            bool steersInYawAlone = !moving.ignoreYaw && moving.ignorePitch && moving.ignoreRoll;
            if (!steersInYawAlone)
                return false;

            foreach (BaseAction action in moving.Actions)
            {
                bool deploys = action.name == nameof(ModuleControlSurface.ActionToggle) || action.name == nameof(ModuleControlSurface.ActionExtend);
                if (deploys && action.actionGroup != KSPActionGroup.None)
                    return true;
            }

            return false;
        }

        /// <summary>
        ///     The angle, in ranges, that the Deploy switch gives, by ModuleControlSurface.FixedCtrlSurfaceUpdate.  KSP works it out only
        ///     once the switch is on.
        /// </summary>
        private double DeployedWhenOut(ModuleControlSurface moving)
        {
            Vector3 fromCom = _baseTransform(moving).position - Vessel.CurrentCoM;
            float sideOfPlane = Mathf.Sign((Quaternion.Inverse(Vessel.ReferenceTransform.rotation) * fromCom).x);
            float ofPart = (moving.partDeployInvert ? -1 : 1) * (moving.mirrorDeploy ? -1 : 1);
            float side = moving.usesMirrorDeploy ? ofPart : sideOfPlane;
            float direction = moving.deployInvert ? -side : side;
            float angle = -direction * moving.deployAngle;
            return _deflectionDirection(moving) * angle / RangeOf(moving);
        }

        private double RollShare(ModuleControlSurface moving, Transform hinge, Vector3 com)
        {
            Vector3 nose = Vessel.ReferenceTransform.up;
            var comAcross = new Vector3(com.x, 0, com.z);
            float slant = Mathf.Abs(Vector3.Dot(comAcross.normalized, hinge.InverseTransformDirection(nose)));
            float sideways = 0.5f - 0.5f * slant;
            float facing = Mathf.Sign(Vector3.Dot(hinge.up, nose));
            return com.x * sideways * facing * Mathf.Sign(moving.ctrlSurfaceRange);
        }

        private void CopyParts()
        {
            Release();
            _copyCurves = ReentrySimulation.SimCurves.Borrow(Vessel.mainBody);
            _copy       = SimulatedVessel.Borrow(Vessel, _copyCurves, VesselState.Time, 0);
            _timeOfCopy = VesselState.Time;
        }

        /// <summary>One Mach number per call: all of them take some tens of milliseconds.</summary>
        public override bool FillGlideLoads(GlideTable table)
        {
            bool isAnotherTable = _tableToFill != table;
            if (isAnotherTable && !_model.HasFlaps)
                table.WithFlaps = null;

            // a craft without a table of its flaps out is flown with them as they are: when they move, the rows begin again
            FlapPosition flaps = table.WithFlaps == null ? _model.Present.Flaps : FlapPosition.IN;
            if (isAnotherTable || table.Flaps != flaps)
            {
                StartToFill(table, flaps);
                _tableToFill = table;
                _isFlapTable = false;
            }

            GlideTable filled = _isFlapTable ? table.WithFlaps! : table;
            FillRow(filled, _rowToFill, filled.Flaps);

            _rowToFill++;
            if (_rowToFill < GlideTable.MachCount)
                return false;

            if (table.WithFlaps != null && !_isFlapTable)
            {
                StartToFill(table.WithFlaps, FlapPosition.OUT);
                _isFlapTable = true;
                return false;
            }

            _tableToFill = null;
            table.ForgetSpeeds();
            return true;
        }

        private void StartToFill(GlideTable table, FlapPosition flaps)
        {
            table.Flaps = flaps;

            // a copy: the table may be read on another thread, while the game evaluates its own curve
            HermiteCurve byFlow = CurveOf(PhysicsGlobals.DragCurvePseudoReynolds);
            table.BodyDragFactor = byFlow.Evaluate;
            FillAirAndBrakes(table);
            _filler    = new GlideTableFiller();
            _rowToFill = 0;
        }

        /// <summary>The model shows the Mach number of the row meanwhile, and is put back at the end.</summary>
        private void FillRow(GlideTable table, int row, FlapPosition flaps)
        {
            foreach (Surface surface in _surfaces)
                surface.Wing.FixedAction = 0;
            for (int i = 0; i < BodyLoads.COUNT; i++)
                ReadBodyEntry(i, GlideTable.Mach(row));

            // shut: the drag of the open brakes is added to the table's, in FillAirAndBrakes
            var deployment = new Deployment(flaps, false);
            _filler.FillRow(table, row, _model, deployment, VesselState.Mass, GlideGravity());
            FillBodyDrag(table, row);

            for (int i = 0; i < BodyLoads.COUNT; i++)
                ReadBodyEntry(i, Vessel.mach);
            ReadActions();
        }

        /// <summary>The game changes the drag of the bodies, and not that of the wings, with the density times the speed.</summary>
        private void FillBodyDrag(GlideTable table, int row)
        {
            for (int angle = 0; angle < GlideTable.ANGLES; angle++)
            {
                double angleOfAttack = GlideTable.AngleOfAttack(angle);
                var local = new Vector3d(0, Math.Cos(angleOfAttack), Math.Sin(angleOfAttack));
                _copy!.Loads(local, 1, (float)GlideTable.Mach(row), out _, out _, out Vector3d drag);
                table.SetBodyDrag(row, angle, -Vector3d.Dot(drag, local));
            }
        }

        private void ReadBodyEntry(int index, double mach)
        {
            V3 direction = BodyLoads.Direction(index);
            var local = new Vector3d(direction.y, direction.x, direction.z);
            _copy!.Loads(local, 1, (float)mach, out Vector3d force, out Vector3d moment);
            _model.Body.Set(index, PlaneAxes.ToBody(force), PlaneAxes.TurnToBody(moment));
        }

        public override double ShareLiftingUp()
        {
            double all = 0;
            double upward = 0;
            for (int i = 0; i < _surfaces.Count; i++)
            {
                StockWing wing = _surfaces[i].Wing;
                all    += wing.LiftSize;
                upward += wing.LiftSize * wing.Normal.z * wing.Normal.z;
            }

            return all > 0 ? upward / all : 0;
        }
    }
}
