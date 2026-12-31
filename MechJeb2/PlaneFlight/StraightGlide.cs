#nullable enable

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;

namespace MuMech
{
    /// <summary>Whether a plane near the ground that has no path to the runway touches down on it if it glides straight on.</summary>
    internal static class StraightGlide
    {
        /// <param name="state"></param>
        /// <param name="runway"></param>
        /// <param name="table">Filled in and prepared.</param>
        /// <param name="lossFactor">The measured loss over the one of the table.</param>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        public static bool EndsOnTheRunway(in PlaneState state, Runway runway, GlideTable table, double lossFactor, double touchdownSpeed)
        {
            double toTheStart = Math.Max(-runway.Along(state.Place), 0);
            double range = Range(state, runway.StartHeight, table, lossFactor, touchdownSpeed);

            V3 atTheStart = PlaceAfter(toTheStart, state);
            V3 atTheEnd = PlaceAfter(Math.Max(range, 0), state);

            double alongAtTheEnd = runway.Along(atTheEnd);
            bool endsBetweenTheEnds = alongAtTheEnd >= 0 && alongAtTheEnd <= runway.Length;

            // it may come down earlier than at the end of its range, so it has to be between the edges from the start on
            return endsBetweenTheEnds && IsBetweenTheEdges(atTheStart, runway) && IsBetweenTheEdges(atTheEnd, runway);
        }

        /// <summary>
        ///     How far the plane glides at its best speed until it is at the height of the runway, at its touchdown speed [m].  Without a
        ///     turn, and over ground that is no higher than the runway.
        /// </summary>
        private static double Range(in PlaneState state, double runwayHeight, GlideTable table, double lossFactor, double touchdownSpeed)
        {
            const int STEPS = 8;

            double heightOfStep = (state.Height - runwayHeight) / STEPS;
            double sumOfLosses = 0;
            for (int i = 0; i < STEPS; i++)
            {
                double height = runwayHeight + (i + 0.5) * heightOfStep;
                sumOfLosses += lossFactor * table.DragOverWeight(height, table.BestSpeed(height), 1);
            }

            double speed = state.Velocity.magnitude;
            double speedAtTheEnd = table.TrueSpeed(runwayHeight, touchdownSpeed);
            double heightFromSpeed = (speed * speed - speedAtTheEnd * speedAtTheEnd) / (2 * state.Gravity);
            double energy = state.Height - runwayHeight + heightFromSpeed;
            double lossPerMetre = sumOfLosses / STEPS;
            return energy / lossPerMetre;
        }

        /// <summary>Where the plane is when it has flown straight on for this far [m].</summary>
        private static V3 PlaceAfter(double distance, in PlaneState state)
        {
            V3 direction = Globe.Direction(state.Place, new FlightAngles(state).Course);
            return Globe.Move(state.Place, direction, distance / state.PlanetRadius);
        }

        private static bool IsBetweenTheEdges(V3 place, Runway runway) => Math.Abs(runway.Across(place)) <= runway.Width / 2;
    }
}
