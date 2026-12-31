#nullable enable

using System;
using System.Collections.Generic;
using MechJebLib.Planes;
using ModuleWheels;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>The wheels of a plane: how it stands on them, and whether they touch.</summary>
    internal sealed class PlaneWheels
    {
        // what is taken as long as the wheels aren't down, and for a craft without any
        private const double USUAL_WHEELBASE  = 5;
        private const double USUAL_HEIGHT     = 1.5;
        private const double USUAL_TAIL_ANGLE = 12;

        /// <summary>The angle at which the tail touches is kept between these [°].</summary>
        private const double SMALLEST_TAIL_ANGLE = 4;
        private const double LARGEST_TAIL_ANGLE  = 30;

        private const int   SCENERY_LAYER = 1 << 15;
        private const float RAY_LENGTH    = 2000;

        private sealed class Wheel
        {
            private readonly ModuleWheelBase        _base;
            private readonly ModuleWheelDeployment? _deployment;
            private readonly ModuleWheelSteering?   _steering;
            private readonly ModuleWheelBrakes?     _brakes;

            public Wheel(ModuleWheelBase wheelBase)
            {
                _base       = wheelBase;
                _deployment = wheelBase.part.FindModuleImplementing<ModuleWheelDeployment>();
                _steering   = wheelBase.part.FindModuleImplementing<ModuleWheelSteering>();
                _brakes     = wheelBase.part.FindModuleImplementing<ModuleWheelBrakes>();
            }

            public Part Part => _base.part;

            public bool Touches => _base.isGrounded;

            /// <summary>
            ///     With the brake fully on, as long as the tyre holds [kN].  A setting over 100 % gives no more: it locks the wheel.
            /// </summary>
            public double BrakingForce
            {
                get
                {
                    if (_brakes == null || _base.radius <= 0)
                        return 0;
                    double setting = Math.Min(_brakes.brakeTweakable / 100, 1);
                    return setting * _brakes.maxBrakeTorque / _base.radius;
                }
            }

            /// <summary>Down and locked.</summary>
            public bool IsDown
            {
                get
                {
                    if (_base.Wheel == null || _base.Wheel.wheelCollider == null)
                        return false;
                    return _deployment == null || (_deployment.fsm != null && _deployment.fsm.CurrentState == _deployment.st_deployed);
                }
            }

            /// <summary>The lowest point of the tyre with nothing on it.</summary>
            public Vector3 Bottom
            {
                get
                {
                    VehiclePhysics.VPWheelCollider wheel = _base.Wheel.wheelCollider;
                    Vector3 up = wheel.cachedTransform.up;
                    Vector3 top = wheel.cachedTransform.TransformPoint(wheel.center) + up * wheel.suspensionDistance * (1 - wheel.suspensionAnchor);
                    return top - up * (wheel.suspensionDistance + wheel.radius);
                }
            }

            private bool Steers => _steering != null && _steering.steeringEnabled;

            /// <summary>How far it turns for a command of 1 when the plane hardly moves [°].</summary>
            public double SteeringRange => Steers ? _steering!.steeringRange : 0;

            /// <summary>The most that it turns at this speed [°].</summary>
            public double LargestSteeringAngle => Steers ? _base.Wheel.maxSteerAngle : 0;
        }

        private readonly MechJebCore _core;
        private readonly List<Wheel> _noseWheels = new List<Wheel>();
        private readonly List<Wheel> _mainWheels = new List<Wheel>();

        private bool   _wereDown;
        private double _tailAngle;

        public PlaneWheels(MechJebCore core)
        {
            _core = core;
        }

        public Undercarriage Shape { get; private set; }

        /// <summary>Looks at the vessel anew.</summary>
        public void Rebuild()
        {
            _noseWheels.Clear();
            _mainWheels.Clear();
            _wereDown = false;

            Transform reference = _core.vessel.ReferenceTransform;
            Vector3d centre = _core.VesselState.CoM;
            foreach (Part part in _core.vessel.parts)
            foreach (PartModule module in part.Modules)
            {
                if (!(module is ModuleWheelBase wheel) || wheel.wheelType == WheelType.LEG)
                    continue;

                bool isAhead = Vector3d.Dot(part.transform.position - centre, reference.up) > 0;
                (isAhead ? _noseWheels : _mainWheels).Add(new Wheel(wheel));
            }
        }

        /// <summary>Fills in where the wheels are over the ground, and finds the shape anew.</summary>
        public void Read(ref PlaneState state)
        {
            bool areDown = AreDown(_mainWheels) && AreDown(_noseWheels) && _mainWheels.Count > 0;
            if (areDown && !_wereDown)
                _tailAngle = FindTailAngle();
            _wereDown = areDown;

            Undercarriage shape = areDown ? FindShape() : UsualShape();
            shape.MainBrakingForce = BrakingForce(_mainWheels);
            shape.NoseBrakingForce = BrakingForce(_noseWheels);
            Shape              = shape;

            bool noseTouches = AnyTouches(_noseWheels);
            bool mainTouches = AnyTouches(_mainWheels);
            state.WheelsTouch = noseTouches || mainTouches;

            // without a nose wheel there is nothing to wait for
            state.NoseWheelTouches = noseTouches || (mainTouches && _noseWheels.Count == 0);
            state.WheelHeight      = HeightOverGround(state) - (areDown ? LowestWheel() : USUAL_HEIGHT);
        }

        private static double BrakingForce(List<Wheel> wheels)
        {
            double sum = 0;
            for (int i = 0; i < wheels.Count; i++)
                sum += wheels[i].BrakingForce;
            return sum;
        }

        private static bool AreDown(List<Wheel> wheels)
        {
            for (int i = 0; i < wheels.Count; i++)
                if (!wheels[i].IsDown)
                    return false;
            return true;
        }

        private static bool AnyTouches(List<Wheel> wheels)
        {
            for (int i = 0; i < wheels.Count; i++)
                if (wheels[i].Touches)
                    return true;
            return false;
        }

        /// <summary>How far below the centre of mass the lowest wheel is [m].</summary>
        private double LowestWheel()
        {
            double lowest = double.NegativeInfinity;
            for (int i = 0; i < _noseWheels.Count; i++)
                lowest = Math.Max(lowest, BelowCentre(_noseWheels[i].Bottom));
            for (int i = 0; i < _mainWheels.Count; i++)
                lowest = Math.Max(lowest, BelowCentre(_mainWheels[i].Bottom));
            return lowest;
        }

        private double BelowCentre(Vector3d place) => -Vector3d.Dot(place - _core.VesselState.CoM, _core.VesselState.Up);

        /// <summary>Of the centre of mass over the ground, a building or the sea below [m].</summary>
        private double HeightOverGround(in PlaneState state)
        {
            Vector3 down = -(Vector3)_core.VesselState.Up;
            double overTheSea = _core.vessel.mainBody.ocean ? state.Height : double.PositiveInfinity;
            double overLand = Physics.Raycast(_core.VesselState.CoM, down, out RaycastHit hit, RAY_LENGTH, SCENERY_LAYER)
                ? hit.distance
                : _core.VesselState.AltitudeTrue;
            return Math.Min(overTheSea, overLand);
        }

        // ---- the shape ----

        private static Undercarriage UsualShape() => new Undercarriage
        {
            Wheelbase = USUAL_WHEELBASE, StandingHeight = USUAL_HEIGHT, TailAngle = Deg2Rad(USUAL_TAIL_ANGLE)
        };

        private Undercarriage FindShape()
        {
            Transform reference = _core.vessel.ReferenceTransform;
            Vector3 main = MeanBottom(_mainWheels);
            Vector3 nose = _noseWheels.Count > 0 ? MeanBottom(_noseWheels) : main;
            double steeringRange = 0;
            double largestAngle = 0;
            for (int i = 0; i < _noseWheels.Count; i++)
            {
                steeringRange = Math.Max(steeringRange, _noseWheels[i].SteeringRange);
                largestAngle  = Math.Max(largestAngle, _noseWheels[i].LargestSteeringAngle);
            }

            double wheelbase = Vector3.Dot(nose - main, reference.up);
            double noseWheelIsLower = Vector3.Dot(nose - main, reference.forward);
            return new Undercarriage
            {
                Wheelbase            = wheelbase,
                SteeringRange        = Deg2Rad(steeringRange),
                LargestSteeringAngle = Deg2Rad(largestAngle),
                StandingHeight       = Vector3.Dot(main - (Vector3)_core.VesselState.CoM, reference.forward),
                StandingAngle        = Math.Atan2(noseWheelIsLower, wheelbase),
                TailAngle            = _tailAngle
            };
        }

        private static Vector3 MeanBottom(List<Wheel> wheels)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < wheels.Count; i++)
                sum += wheels[i].Bottom;
            return sum / wheels.Count;
        }

        /// <summary>
        ///     How far the nose can go up before something behind the main wheels touches the ground [rad].  Each collider that
        ///     touches at the smallest angle so far makes that angle smaller.
        /// </summary>
        private double FindTailAngle()
        {
            Transform reference = _core.vessel.ReferenceTransform;
            Vector3 main = MeanBottom(_mainWheels);
            float smallest = (float)LARGEST_TAIL_ANGLE;
            foreach (Part part in _core.vessel.parts)
            {
                if (IsWheel(part))
                    continue;

                foreach (Collider collider in part.FindModelComponents<Collider>())
                    if (IsSolid(collider) && Touches(collider, main, smallest, reference))
                        smallest = AngleOfTouch(collider, main, smallest, reference);
            }

            return Deg2Rad(Math.Max(smallest, SMALLEST_TAIL_ANGLE));
        }

        private bool IsWheel(Part part)
        {
            for (int i = 0; i < _noseWheels.Count; i++)
                if (_noseWheels[i].Part == part)
                    return true;
            for (int i = 0; i < _mainWheels.Count; i++)
                if (_mainWheels[i].Part == part)
                    return true;
            return false;
        }

        /// <summary>
        ///     A shape that Unity can find the nearest point of.  Of a hidden one, such as the shroud of an engine that isn't there,
        ///     it gives the point it was asked about.
        /// </summary>
        private static bool IsSolid(Collider collider)
        {
            if (!collider.enabled || !collider.gameObject.activeInHierarchy || collider.isTrigger || collider is WheelCollider)
                return false;
            return !(collider is MeshCollider mesh) || mesh.convex;
        }

        private static float AngleOfTouch(Collider collider, Vector3 main, float touching, Transform reference)
        {
            const float PRECISION = 0.25f;
            float free = 0;
            while (touching - free > PRECISION)
            {
                float middle = 0.5f * (free + touching);
                if (Touches(collider, main, middle, reference))
                    touching = middle;
                else
                    free = middle;
            }

            return free;
        }

        /// <summary>The collider reaches below the ground when the plane stands on its main wheels with the nose up by an angle [°].</summary>
        private static bool Touches(Collider collider, Vector3 main, float noseUp, Transform reference)
        {
            const float FAR_BELOW = 500;
            float angle = noseUp * Mathf.Deg2Rad;
            Vector3 down = Mathf.Cos(angle) * reference.forward - Mathf.Sin(angle) * reference.up;
            Vector3 lowest = collider.ClosestPoint(main + FAR_BELOW * down);
            return Vector3.Dot(lowest - main, down) > 0;
        }
    }
}
