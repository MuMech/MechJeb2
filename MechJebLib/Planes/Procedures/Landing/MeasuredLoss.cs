/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>What a gliding plane really loses, over what the table says: it goes to <see cref="LandingContext.LossFactor" />.</summary>
    public sealed class MeasuredLoss
    {
        /// <summary>The error of the table is measured over this time, and believed between two shares [s].</summary>
        private const double FACTOR_TIME  = 10;
        private const double LEAST_FACTOR = 0.7;
        private const double MOST_FACTOR  = 1.4;

        /// <summary>It isn't measured in a hard pull or push.</summary>
        private const double HIGHEST_LOAD = 2.5;
        private const double LEAST_LOAD   = 0.5;

        /// <summary>
        ///     Airbrakes and split rudders, as the landing asks for them: before the flare they are asked for alike.  The Brakes key and
        ///     the heat aren't known here: while the key is on, or the heat keeps an airbrake shut, the measured loss is wrong by the
        ///     drag of those brakes.
        /// </summary>
        private readonly TwoPositionBrakes _brakes = new TwoPositionBrakes();

        /// <summary>What the table said in the last step, over the weight.  0 when nothing was measured then.</summary>
        private double _lossFromTable;

        /// <summary>Of the table that it is from.</summary>
        private int _timesPrepared;

        /// <summary>The brakes turn towards where they were sent.  To call each step.</summary>
        public void FollowTheBrakes(in PlaneState state, LandingContext landing)
        {
            _brakes.Follow(landing.Configuration.Airbrakes, false);
            _brakes.Turn(state.Step);
        }

        /// <summary>
        ///     For a plane with an engine, before each step.  How wrong the table is stays known for the next glide.  What was lost in the
        ///     last step doesn't: by then the plane can have another weight and speed.
        /// </summary>
        public void ForgetTheLastStep() => _lossFromTable = 0;

        /// <summary>For a plane that glides through the air, not in the flare.  What a weak engine still gives is no smaller loss.</summary>
        public void Measure(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            if (flight.LoadFactor > HIGHEST_LOAD || flight.LoadFactor < LEAST_LOAD)
                return;

            // the engine pulls along the nose: it pushes the plane on, and carries a part of the weight
            double thrustOverWeight = state.Thrust / (state.Mass * state.Gravity);
            double gainFromThrust = thrustOverWeight * flight.BodyVelocity.x / flight.Speed;
            double carriedByThrust = thrustOverWeight * flight.BodyVelocity.z / flight.Speed;
            double loadOfTheWings = flight.LoadFactor - carriedByThrust;

            GlideTable table = landing.Table;
            double weightHere = WeightHereOverTheTables(state, table);
            double speed = table.EquivalentSpeed(state.Height, flight.Speed);
            double expected = landing.TableNow.DragOverWeight(state.Height, speed, weightHere * loadOfTheWings);
            double lossOfTheBrakes = _brakes.Position * table.BrakesOverWeight(state.Height, speed);
            double measured = weightHere * (gainFromThrust - flight.Excess) - lossOfTheBrakes;
            double ratio = Clamp(measured / expected, LEAST_FACTOR, MOST_FACTOR);
            landing.LossFactor += (ratio - landing.LossFactor) * state.Step / FACTOR_TIME;
            _lossFromTable     =  expected;
        }

        /// <summary>
        ///     To call each step before <see cref="Measure" />.  When the table was filled in anew, what was measured says something else
        ///     about this one.
        /// </summary>
        public void KeepForANewTable(in PlaneState state, LandingContext landing)
        {
            bool isTheSameTable = landing.Table.TimesPrepared == _timesPrepared;
            _timesPrepared = landing.Table.TimesPrepared;

            // one from long ago was at another speed
            double lossInTheLastStep = _lossFromTable;
            _lossFromTable = 0;
            if (isTheSameTable || lossInTheLastStep <= 0)
                return;

            var flight = new FlightAngles(state);
            double measuredLoss = landing.LossFactor * lossInTheLastStep;
            double speed = landing.Table.EquivalentSpeed(state.Height, flight.Speed);
            double load = WeightHereOverTheTables(state, landing.Table) * flight.LoadFactor;
            double lossNow = landing.TableNow.DragOverWeight(state.Height, speed, load);
            landing.LossFactor = Clamp(measuredLoss / lossNow, LEAST_FACTOR, MOST_FACTOR);
        }

        /// <summary>
        ///     The table counts drag and lift in weights near the ground.  A fast plane over a round world weighs less, so what is
        ///     measured in its present weight is less in those of the table.
        /// </summary>
        private static double WeightHereOverTheTables(in PlaneState state, GlideTable table) => state.Gravity / table.Gravity;
    }
}
