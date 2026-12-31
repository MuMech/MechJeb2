#nullable enable

using System;
using System.Collections.Generic;
using System.Reflection;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     The wings of a snapshot of FAR 0.17.0.0 to 0.17.0.4, by reflection, to correct what those versions predict of them:
    ///     <list type="bullet">
    ///         <item>it takes the lift below the speed of sound from the angle a wing's neighbours had to the airflow at the snapshot;</item>
    ///         <item>it starts from the stall the wings had at the snapshot, which isn't the one they have later in the entry;</item>
    ///         <item>it has the angle a wing stalls at from the lift slope the wing had at the snapshot;</item>
    ///         <item>it works out the wings once, in their order: one before its neighbour in it takes the stall the neighbour started from;</item>
    ///         <item>it has the force of a wing at its part's origin, where the flight has it at the wing's aerodynamic centre;</item>
    ///         <item>it counts the wings that other parts cover, which have no force in flight;</item>
    ///         <item>it works out the friction with the temperature the vessel had at the snapshot, 4 K in space, whatever the speed.</item>
    ///     </list>
    ///     From 0.17.0.5 on there is none of this to correct, and only <see cref="UseNormalTimeStep" /> is needed. Any thread, but only
    ///     between <see cref="FARTurns.Take" /> and <see cref="FARTurns.End" />.
    /// </summary>
    internal sealed class FARWingStates
    {
        private const BindingFlags INSTANCE = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly ReflectionUtils.AssemblyContext _assembly = ReflectionUtils.Assembly("FerramAerospaceResearch");

        private static readonly ReflectionUtils.ClassContext _snapshot       = _assembly.Class("FerramAerospaceResearch.FARVesselSnapshot");
        private static readonly ReflectionUtils.FieldContext _wings          = _snapshot.OptionalField("Wings", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _wingStates     = _snapshot.OptionalField("WingStates", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _simulatedWings = _snapshot.OptionalField("SimulatedWings", INSTANCE);

        private static readonly ReflectionUtils.FieldContext _externalTemperature = _snapshot.OptionalField("ExternalTemperature", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _snapshotCenter      = _snapshot.OptionalField("CenterOfMass", INSTANCE);

        // what the snapshot has of a wing
        private static readonly ReflectionUtils.ClassContext _state    = _assembly.Class("ferram4.FARWingAerodynamicModel+SnapshotState");
        private static readonly ReflectionUtils.FieldContext _covered  = _state.OptionalField("Shielded", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _velocity = _state.OptionalField("Velocity", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _timeStep = _state.OptionalField("FixedDeltaTime", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _seed     = _state.OptionalField("Seed", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _geometry = _state.OptionalField("Geom", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _position = _assembly.Class("ferram4.FrozenPartTransform").OptionalField("Position", INSTANCE);

        private static readonly ReflectionUtils.ClassContext _wing         = _assembly.Class("ferram4.FARWingAerodynamicModel");
        private static readonly ReflectionUtils.FieldContext _area         = _wing.OptionalField("S", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _scratchSlots = _wing.OptionalField("_scratchSlots", INSTANCE);

        // what only a control surface has: a prediction works out from its deflection whether it is still in its cover
        private static readonly ReflectionUtils.ClassContext _controlSurface = _assembly.Class("ferram4.FARControllableSurface");
        private static readonly ReflectionUtils.FieldContext _controlSlots   = _controlSurface.OptionalField("_ctrlScratchSlots", INSTANCE);
        private static readonly ReflectionUtils.ClassContext _controlScratch = _assembly.Class("ferram4.ControlSurfaceScratch");
        private static readonly ReflectionUtils.FieldContext _staysCovered   = _controlScratch.OptionalField("IsShielded", INSTANCE);

        // what a prediction worked out of a wing, which stays in the slot it ran in
        private static readonly ReflectionUtils.ClassContext _scratch           = _assembly.Class("ferram4.WingScratch");
        private static readonly ReflectionUtils.FieldContext _predictionNumber  = _scratch.OptionalField("CaptureStamp", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _predictedAirflow  = _scratch.OptionalField("CapturedVelocity", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _stall             = _scratch.OptionalField("stall", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _aerodynamicCenter = _scratch.OptionalField("AerodynamicCenter", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _liftDirection     = _scratch.OptionalField("liftDirection", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _liftCoefficient   = _scratch.OptionalField("Cl", INSTANCE);
        private static readonly ReflectionUtils.FieldContext _dragCoefficient   = _scratch.OptionalField("Cd", INSTANCE);

        // what the wings behind it read of a wing, with the stall
        private static readonly ReflectionUtils.FieldContext  _liftSlope  = _scratch.OptionalField("rawLiftSlope", INSTANCE);
        private static readonly ReflectionUtils.FieldContext  _stallAngle = _scratch.OptionalField("rawAoAmax", INSTANCE);
        private static readonly ReflectionUtils.MethodContext _copyFrom   = _scratch.OptionalMethod("CopyFrom", INSTANCE);

        // the lift slope of a wing with what its neighbours do to it: the next prediction has its stall angle from this one
        private static readonly ReflectionUtils.FieldContext _wholeLiftSlope = _scratch.OptionalField("liftslope", INSTANCE);

        private static readonly bool _isNeeded = CanCorrect();

        // once, for the field above
        private static bool CanCorrect()
        {
            // only the versions to correct have it
            if (!_velocity.IsValid)
                return false;

            if (FindRest())
                return true;

            Debug.Log("[MechJeb] this version of FAR lacks a member that MechJeb needs to correct its predictions of the wings: " +
                "they are used uncorrected");
            return false;
        }

        private static bool FindRest()
        {
            bool snapshotFound = _wings.IsValid && _wingStates.IsValid && _simulatedWings.IsValid && _externalTemperature.IsValid;
            bool stateFound = _seed.IsValid && _geometry.IsValid && _position.IsValid;
            bool wingFound = _area.IsValid && _scratchSlots.IsValid;
            bool predictionFound = _predictionNumber.IsValid && _predictedAirflow.IsValid && _stall.IsValid && _aerodynamicCenter.IsValid
                && _liftDirection.IsValid && _liftCoefficient.IsValid && _dragCoefficient.IsValid;
            bool neighbourFound = _liftSlope.IsValid && _stallAngle.IsValid && _copyFrom.IsValid && _wholeLiftSlope.IsValid;
            bool coverFound = _snapshotCenter.IsValid && _covered.IsValid && _controlSlots.IsValid && _staysCovered.IsValid;
            return snapshotFound && stateFound && wingFound && predictionFound && neighbourFound && coverFound;
        }

        /// <summary>A wing whose force is in the predictions.</summary>
        private struct Wing
        {
            // of its part, in the world's axes of the snapshot
            public Vector3d Origin;
            public double   Area;

            // FAR's, one for each prediction it can run at once
            public Array Slots;

            // the same of a control surface; null for another wing
            public Array? ControlSlots;

            // what a prediction starts from: the snapshot's own copy
            public object Seed;

            // a copy of it as the snapshot had it
            public object SeedAtSnapshot;
        }

        private readonly object     _farSnapshot;
        private readonly Array      _states;
        private readonly List<Wing> _wingsWithForce = new List<Wing>();

        // of the vessel, in the world's axes of the snapshot
        private readonly Vector3d _centerOfMass;

        // the airflow the states are for
        private Vector3 _direction;

        private WingsBefore _wingsBefore;

        public bool HasWings => _wingsWithForce.Count > 0;

        /// <summary>In the tick of the snapshot. Null when the snapshot needs no correction.</summary>
        public static FARWingStates? Of(object farSnapshot) => _isNeeded ? new FARWingStates(farSnapshot) : null;

        private FARWingStates(object farSnapshot)
        {
            _farSnapshot  = farSnapshot;
            _states       = _wingStates.GetValue<Array>(farSnapshot);
            _centerOfMass = _snapshotCenter.GetValue<Vector3>(farSnapshot);
            var wings = _wings.GetValue<Array>(farSnapshot);
            Array wingsWithForce = WithoutCovered(_simulatedWings.GetValue<Array>(farSnapshot), wings, _states);
            _simulatedWings.FieldInfo()!.SetValue(farSnapshot, wingsWithForce);

            for (int i = 0; i < wings.Length; i++)
            {
                object wing = wings.GetValue(i);
                object state = _states.GetValue(i);

                if (Array.IndexOf(wingsWithForce, wing) < 0)
                    continue;

                object seed = _seed.GetValue<object>(state);
                object seedAtSnapshot = Activator.CreateInstance(seed.GetType());
                _copyFrom.Invoke(seedAtSnapshot, new[] { seed });

                _wingsWithForce.Add(new Wing
                {
                    Origin         = _position.GetValue<Vector3>(_geometry.GetValue<object>(state)),
                    Area           = _area.GetValue<double>(wing),
                    Slots          = _scratchSlots.GetValue<Array>(wing),
                    ControlSlots   = _controlSurface.IsInstance(wing) ? _controlSlots.GetValue<Array>(wing) : null,
                    Seed           = seed,
                    SeedAtSnapshot = seedAtSnapshot
                });
            }
        }

        // The simulated wings in FAR's order, less those that other parts cover. A covered control surface stays: turned by more than 5
        // degrees it comes out of its cover, which each prediction works out (IsInItsCover).
        private static Array WithoutCovered(Array simulated, Array wings, Array states)
        {
            var kept = new List<object>();
            foreach (object wing in simulated)
            {
                object state = states.GetValue(Array.IndexOf(wings, wing));
                bool isCovered = _covered.GetValue<bool>(state);
                if (!isCovered || _controlSurface.IsInstance(wing))
                    kept.Add(wing);
            }

            var withoutCovered = Array.CreateInstance(simulated.GetType().GetElementType()!, kept.Count);
            for (int i = 0; i < kept.Count; i++)
                withoutCovered.SetValue(kept[i], i);
            return withoutCovered;
        }

        // of the physics at normal speed (TimeWarp.setRate), in s
        private const double NORMAL_TIME_STEP = 0.02;

        /// <summary>
        ///     FAR limits the force of a wing to what stops it in a few steps of the physics. In every version the snapshot has the step of
        ///     its moment, which grows with the time warp on rails: the wings would have next to no force.
        /// </summary>
        public static void UseNormalTimeStep(object farSnapshot)
        {
            if (!_wingStates.IsValid || !_timeStep.IsValid)
                return;

            var states = _wingStates.GetValue<Array>(farSnapshot);
            for (int i = 0; i < states.Length; i++)
            {
                object state = states.GetValue(i);
                _timeStep.FieldInfo()!.SetValue(state, NORMAL_TIME_STEP);
                states.SetValue(state, i);
            }
        }

        /// <summary>
        ///     Before the first prediction of a question: puts the snapshot in the airflow of the question, with the wings it asks for. Nothing
        ///     of an earlier question is left.
        /// </summary>
        public void Prepare(in FARQuestion question)
        {
            _externalTemperature.FieldInfo()!.SetValue(_farSnapshot, question.ExternalTemperature);
            foreach (Wing wing in _wingsWithForce)
                _copyFrom.Invoke(wing.Seed, new[] { wing.SeedAtSnapshot });

            _wingsBefore = question.Wings;
            StartStall();
            PutInAirflow(question.AirVelocity.normalized);
        }

        // gives the wings the stall the question starts from
        private void StartStall()
        {
            foreach (Wing wing in _wingsWithForce)
                SetStall(wing.Seed, StallBefore(wing));
        }

        private double StallBefore(in Wing wing)
        {
            switch (_wingsBefore)
            {
                case WingsBefore.CLEAN:
                    return 0;
                case WingsBefore.STALLED:
                    return 1;
                default:
                    return _stall.GetValue<double>(wing.SeedAtSnapshot);
            }
        }

        private static void SetStall(object scratch, double stall) => _stall.FieldInfo()!.SetValue(scratch, stall);

        // How much a wing can still change by: its stall, which goes from 0 to 1, and the part of its lift slope and of its stall angle
        private const double SETTLED_STALL = 0.01;
        private const double SETTLED_PART  = 0.02;

        /// <summary>
        ///     After a prediction: the next one starts from the wings as this one left them. False when the wings aren't yet as they are in a
        ///     flight that stays in this airflow, and the same prediction is to be made again.
        /// </summary>
        public bool Settle()
        {
            if (!FindSlot(out int slot))
                return true;

            bool stallAnglesSettled = true;
            bool stallSettled = true;
            foreach (Wing wing in _wingsWithForce)
            {
                object predicted = wing.Slots.GetValue(slot);
                bool liftSlopeChanged = HasChanged(_liftSlope, predicted, wing.Seed) || HasChanged(_wholeLiftSlope, predicted, wing.Seed);
                bool stallAngleChanged = HasChanged(_stallAngle, predicted, wing.Seed);
                if (liftSlopeChanged || stallAngleChanged)
                    stallAnglesSettled = false;

                double stallChange = _stall.GetValue<double>(predicted) - _stall.GetValue<double>(wing.Seed);
                if (Math.Abs(stallChange) > SETTLED_STALL)
                    stallSettled = false;

                _copyFrom.Invoke(wing.Seed, new[] { predicted });
            }

            if (stallAnglesSettled)
                return stallSettled;

            // A wing has its stall angle from the lift slope of the prediction before, and one that comes before its neighbour in FAR's order
            // has the neighbour's from there too: this prediction had those of another airflow. A wing that stalled by them would stay
            // stalled, though its own angle can be a few degrees higher.
            StartStall();
            return false;
        }

        private static bool HasChanged(ReflectionUtils.FieldContext field, object predicted, object before)
        {
            double value = field.GetValue<double>(predicted);
            double change = value - field.GetValue<double>(before);
            return Math.Abs(change) > SETTLED_PART * Math.Abs(value);
        }

        // direction: of the velocity through the air, in the world's axes of the snapshot
        private void PutInAirflow(Vector3 direction)
        {
            // not ==, which takes two close directions for the same
            if (direction.Equals(_direction))
                return;

            _direction = direction;
            for (int i = 0; i < _states.Length; i++)
            {
                object state = _states.GetValue(i);
                _velocity.FieldInfo()!.SetValue(state, (Vector3d)direction);
                _states.SetValue(state, i);
            }
        }

        /// <summary>
        ///     After a prediction: takes the control surfaces that are in their cover out of its force (kN) and torque (kN m), and moves the
        ///     force of each other wing to its aerodynamic centre. In the world's axes of the snapshot.
        /// </summary>
        /// <param name="dynamicPressurekPa">Of the prediction</param>
        /// <param name="force">Of the prediction</param>
        /// <param name="torque">Of the prediction, about the vessel's centre of mass</param>
        public void Correct(double dynamicPressurekPa, ref Vector3 force, ref Vector3 torque)
        {
            if (!FindSlot(out int slot))
                return;

            Vector3d correctForce = force;
            Vector3d correctTorque = torque;
            foreach (Wing wing in _wingsWithForce)
            {
                object predicted = wing.Slots.GetValue(slot);
                var center = _aerodynamicCenter.GetValue<Vector3d>(predicted);
                Vector3d lift = _liftCoefficient.GetValue<double>(predicted) * _liftDirection.GetValue<Vector3d>(predicted);
                Vector3d drag = -_dragCoefficient.GetValue<double>(predicted) * (Vector3d)_direction;
                Vector3d wingForce = dynamicPressurekPa * wing.Area * (lift + drag);
                if (IsInItsCover(wing, slot))
                {
                    correctForce  -= wingForce;
                    correctTorque -= Vector3d.Cross(wing.Origin - _centerOfMass, wingForce);
                }
                else
                {
                    correctTorque += Vector3d.Cross(center - wing.Origin, wingForce);
                }
            }

            force  = correctForce;
            torque = correctTorque;
        }

        // a control surface that other parts cover, and that the prediction in this slot didn't turn out of its cover
        private static bool IsInItsCover(in Wing wing, int slot) =>
            wing.ControlSlots != null && _staysCovered.GetValue<bool>(wing.ControlSlots.GetValue(slot));

        // The slot of the last prediction in this airflow. FAR numbers those from a snapshot in order. Its flight has the first slot, and a
        // prediction from the vessel itself (FARAPI.CalculateVesselAeroForces) the main thread's: neither gets a number, so both can be
        // written meanwhile. Another mod can be predicting from a snapshot too. False without wings, or when that mod's prediction already
        // took the slot.
        private bool FindSlot(out int last)
        {
            last = -1;
            if (_wingsWithForce.Count == 0)
                return false;

            Array slots = _wingsWithForce[0].Slots;
            long lastNumber = -1;
            for (int i = 0; i < slots.Length; i++)
            {
                object? slot = slots.GetValue(i);
                if (slot == null || _predictedAirflow.GetValue<Vector3d>(slot) != (Vector3d)_direction)
                    continue;

                long number = _predictionNumber.GetValue<long>(slot);
                if (number <= lastNumber)
                    continue;

                last       = i;
                lastNumber = number;
            }

            return last >= 0;
        }
    }
}
