/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     Gives the autopilot what the game would give it: the state, and a model of the aerodynamics.  Stock has an effector
    ///     for each surface.  FAR tells only what a command does to the whole plane, so there it is the table model of the game,
    ///     filled with predictions without a turning rate, as FAR's are.
    /// </summary>
    public sealed class SimulatedAdapter : IPlaneAerodynamics
    {
        private const double SMALL_ACTION = 0.05;

        private readonly PlaneSimulator _simulator;
        private readonly double         _effectError;
        private readonly bool           _perSurface;
        private readonly double[]       _settled;
        private readonly List<int>      _movingSurfaces = new List<int>();
        private readonly TablePlaneModel _table         = new TablePlaneModel(FarLikeAerodynamics.SURFACE_LAG);
        private readonly Effector[]     _wheels         = new Effector[3];

        public List<Effector> Effectors { get; } = new List<Effector>();

        public V3 InverseInertia { get; }

        public bool HasFlaps => _simulator.Plane.HasFlaps;

        /// <summary>The brakes of the simulator are its airbrakes.</summary>
        public Deployment Present => new Deployment(PresentFlaps(), _simulator.Airbrake > 0);

        private FlapPosition PresentFlaps()
        {
            List<Surface> surfaces = _simulator.Plane.Surfaces;
            bool isAnyOut = surfaces.Exists(surface => surface.DeployedWhenOut != 0 && surface.Deployed != 0);
            bool isAnyIn = surfaces.Exists(surface => surface.DeployedWhenOut != 0 && surface.Deployed == 0);
            if (!isAnyOut)
                return FlapPosition.IN;
            return isAnyIn ? FlapPosition.PARTLY_OUT : FlapPosition.OUT;
        }

        /// <summary>FAR predicts for the plane as it is.</summary>
        public bool Knows(Deployment deployment)
        {
            bool isPresent = deployment.Flaps == Present.Flaps && deployment.BrakesOpen == Present.BrakesOpen;
            return _perSurface || isPresent;
        }

        /// <summary>How far the measured side force jumps to each side of the true one, as on a craft that bends [g].</summary>
        public double SideLoadShake { get; set; }

        /// <summary>The lift of the pitch command in the table over the true one.  Only for the FAR form.</summary>
        public double ErrorOfElevatorLift { get; set; } = 1;

        public double StalledShare => _simulator.Aerodynamics.StalledShare;

        /// <param name="simulator"></param>
        /// <param name="effectError">The true effect of the controls over what the model says.</param>
        public SimulatedAdapter(PlaneSimulator simulator, double effectError = 1)
        {
            _simulator     = simulator;
            _effectError   = effectError;
            _perSurface    = simulator.Aerodynamics is StockAerodynamics;
            _settled       = new double[simulator.Plane.Surfaces.Count];
            InverseInertia = V3.Divide(V3.one, simulator.Plane.Inertia);

            if (_perSurface)
                AddSurfaces();
            else
                Effectors.AddRange(_table.Effectors.GetRange(0, 3));
            _table.InverseInertia    = InverseInertia;
            _table.PitchLeverSquared = PitchLeverSquared();
            AddWheels();
        }

        private void AddSurfaces()
        {
            for (int i = 0; i < _simulator.Plane.Surfaces.Count; i++)
            {
                Surface surface = _simulator.Plane.Surfaces[i];
                if (!surface.Moves)
                    continue;
                _movingSurfaces.Add(i);
                Effectors.Add(new SteadyEffector(surface.Speed)
                {
                    Mix = _simulator.Aerodynamics.Mix(surface), Authority = surface.Authority, Deployed = surface.Deployed
                });
            }
        }

        private double PitchLeverSquared()
        {
            double all = 0;
            double sum = 0;
            foreach (Surface surface in _simulator.Plane.Surfaces)
            {
                double lifting = surface.Size * surface.Normal.z * surface.Normal.z;
                all += lifting;
                sum += lifting * surface.Position.x * surface.Position.x;
            }

            return sum / all;
        }

        private void AddWheels()
        {
            for (int axis = 0; axis < 3; axis++)
            {
                V3 torque = V3.Scale(Unit(axis), _simulator.Plane.ReactionWheels);
                _wheels[axis] = new ImmediateEffector { Mix = Unit(axis), Slope = V3.Scale(torque, InverseInertia) / _effectError };
                if (torque.magnitude > 0)
                    Effectors.Add(_wheels[axis]);
            }
        }

        /// <summary>Added to the height of the wheels that the autopilot sees [m].</summary>
        public double WheelHeightError;

        public PlaneState ReadState()
        {
            ReadActions();
            double spool = _simulator.Plane.SpoolUp;
            AirSample air = Atmosphere.At(_simulator.Height);
            RoundWorld? world = _simulator.World;
            var state = new PlaneState
            {
                Time                 = _simulator.Time,
                Step                 = _simulator.Step,
                Height               = _simulator.Height,
                Place                = _simulator.Place,
                PlanetRadius         = world?.Radius ?? double.PositiveInfinity,
                Velocity             = _simulator.Velocity,
                Attitude             = _simulator.Attitude,
                Rate                 = _simulator.MeasuredRate,
                SpecificForce        = _simulator.SpecificForce + SideShake(),
                Mass                 = _simulator.Plane.Mass,
                Gravity              = PlaneSimulator.GRAVITY,
                GravityNearTheGround = PlaneSimulator.GRAVITY,
                Density              = air.Density,
                SpeedOfSound         = air.SpeedOfSound,
                DensityScaleHeight   = Atmosphere.ScaleHeight(_simulator.Height),
                SpeedOfSoundGradient = Atmosphere.SpeedOfSoundGradient(_simulator.Height),
                Thrust               = _simulator.ThrustAt(_simulator.EngineLevel),
                FullThrust           = _simulator.ThrustAt(1),
                SpoolUp              = spool,
                SpoolDown            = _simulator.Plane.SpoolDown
            };
            state.WheelHeight = _simulator.Height;
            if (_simulator.Wheels != null)
            {
                state.WheelHeight      = _simulator.Wheels.LowestHeight + WheelHeightError;
                state.WheelsTouch      = _simulator.Wheels.NoseTouches || _simulator.Wheels.MainTouches;
                state.NoseWheelTouches = _simulator.Wheels.NoseTouches;
            }

            if (world != null)
                GroundFrame.SetPull(ref state, Globe.Latitude(state.Place), world.Pull(state.Height), world.Rotation);
            return state;
        }

        private V3 SideShake()
        {
            const double TIME_ON_ONE_SIDE = 0.1;
            bool toTheRight = (int)Round(_simulator.Time / _simulator.Step) / (int)Round(TIME_ON_ONE_SIDE / _simulator.Step) % 2 == 0;
            double load = toTheRight ? SideLoadShake : -SideLoadShake;
            return new V3(0, load * PlaneSimulator.GRAVITY, 0);
        }

        /// <summary>Puts the effectors where the simulator's controls are.</summary>
        private void ReadActions()
        {
            for (int i = 0; i < _movingSurfaces.Count; i++)
            {
                Effectors[i].Action   = _simulator.Actions[_movingSurfaces[i]];
                Effectors[i].Deployed = _simulator.Plane.Surfaces[_movingSurfaces[i]].Deployed;
            }

            for (int axis = 0; axis < 3; axis++)
                _wheels[axis].Action = _simulator.WheelAction[axis];
        }

        /// <summary>The commands behind FAR's lag.  FAR doesn't tell where its surfaces are per axis, so this is computed.</summary>
        public V3 LaggedCommand => _table.ReachedCommand;

        public void StartLag(V3 command) => _table.StartCommand(command);

        public void FollowLag(V3 command) => _table.FollowCommand(command, _simulator.Step);

        public void SettledLoads(in AirState air, V3 command, Deployment deployment, out V3 force, out V3 moment)
        {
            if (_perSurface)
                LoadsOfTheSimulator(air, command, deployment, out force, out moment);
            else
                _table.SettledLoads(air, command, deployment, out force, out moment);
            moment += V3.Scale(command, _simulator.Plane.ReactionWheels);
        }

        private void LoadsOfTheSimulator(in AirState air, V3 command, Deployment deployment, out V3 force, out V3 moment)
        {
            Deployment present = Present;
            for (int i = 0; i < _settled.Length; i++)
            {
                Surface surface = _simulator.Plane.Surfaces[i];
                double deployed = DeployedAngle(surface, deployment, present);
                _settled[i] = surface.Moves ? _simulator.Aerodynamics.Target(surface, command, deployed) : 0;
            }

            double airbrake = AirbrakeAt(deployment, present);
            _simulator.Aerodynamics.Loads(air.Velocity, air.Rate, Sample(air), _settled, airbrake, out force, out moment);
        }

        private static double DeployedAngle(Surface surface, Deployment deployment, Deployment present)
        {
            bool isFlap = surface.DeployedWhenOut != 0;
            bool movesTheFlaps = deployment.Flaps != present.Flaps && deployment.Flaps != FlapPosition.PARTLY_OUT;
            if (isFlap && movesTheFlaps)
                return deployment.Flaps == FlapPosition.OUT ? surface.DeployedWhenOut : 0;
            return surface.Deployed;
        }

        /// <summary>The present position of the airbrakes is where they stand, on their way included.</summary>
        private double AirbrakeAt(Deployment deployment, Deployment present)
        {
            if (deployment.BrakesOpen == present.BrakesOpen)
                return _simulator.Airbrake;
            return deployment.BrakesOpen ? 1 : 0;
        }

        public void RefreshSlopes(in AirState air)
        {
            if (_perSurface)
                RefreshSurfaces(air);
            else
                RefreshTable(air);
        }

        private void RefreshSurfaces(in AirState air)
        {
            for (int i = 0; i < _movingSurfaces.Count; i++)
            {
                int surface = _movingSurfaces[i];
                Surface shape = _simulator.Plane.Surfaces[surface];
                V3 velocity = air.Velocity + V3.Cross(air.Rate, shape.Position);
                Effectors[i].FindUsefulActions(velocity, shape.Normal, shape.Chord, shape.Range);
                double action = Effectors[i].ActionToMeasure(SMALL_ACTION);
                V3 more = _simulator.Aerodynamics.MomentOfSurface(surface, air.Velocity, air.Rate, Sample(air), action + SMALL_ACTION);
                V3 less = _simulator.Aerodynamics.MomentOfSurface(surface, air.Velocity, air.Rate, Sample(air), action - SMALL_ACTION);
                Effectors[i].SetMeasuredSlope(V3.Scale(more - less, InverseInertia) / (2 * SMALL_ACTION) / _effectError);
            }
        }

        /// <summary>FAR's prediction takes no turning rate.</summary>
        private void RefreshTable(in AirState air)
        {
            double pressure = Max(air.DynamicPressure, 1e-9);
            var still = new AirState(air.Velocity, V3.zero, air.Density, air.SpeedOfSound);
            for (int axis = 0; axis < 3; axis++)
            {
                V3 small = SMALL_ACTION * Unit(axis);
                LoadsOfTheSimulator(still, LaggedCommand + small, Present, out _, out V3 more);
                LoadsOfTheSimulator(still, LaggedCommand - small, Present, out _, out V3 less);
                _table.SetMomentPerCommand(axis, (more - less) / (2 * SMALL_ACTION) / _effectError / pressure);
            }

            double speed = air.Velocity.magnitude;
            for (int angle = 0; angle < TablePlaneModel.ANGLES; angle++)
            {
                var atAngle = new AirState(speed * TablePlaneModel.Direction(angle), V3.zero, air.Density, air.SpeedOfSound);
                LoadsOfTheSimulator(atAngle, V3.zero, Present, out V3 withoutCommand, out _);
                for (int pitchCommand = 0; pitchCommand < TablePlaneModel.PITCH_COMMANDS; pitchCommand++)
                {
                    var command = new V3(0, TablePlaneModel.PitchCommand(pitchCommand), 0);
                    LoadsOfTheSimulator(atAngle, command, Present, out V3 force, out V3 moment);
                    force += (ErrorOfElevatorLift - 1) * (force - withoutCommand);
                    _table.SetLoads(angle, pitchCommand, force / pressure, moment / pressure);
                }
            }

            _table.Present      = Present;
            _table.StalledShare = _simulator.Aerodynamics.StalledShare;
            _table.RefreshSlopes(air);
        }

        private static AirSample Sample(in AirState air) => new AirSample(air.Density, air.SpeedOfSound);

        private static V3 Unit(int axis)
        {
            V3 unit = V3.zero;
            unit[axis] = 1;
            return unit;
        }
    }
}
