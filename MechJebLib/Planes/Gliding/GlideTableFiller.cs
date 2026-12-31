/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>Fills the loads of a <see cref="GlideTable" /> from the model of a craft, in balance at each angle of attack.</summary>
    public sealed class GlideTableFiller
    {
        private const double SPEED_OF_SOUND = 340;

        private readonly CraftModel _craft = new CraftModel();

        /// <param name="table"></param>
        /// <param name="machRow"></param>
        /// <param name="aerodynamics">The craft at the Mach number of the row, with its airbrakes shut.</param>
        /// <param name="deployment">Of the flaps and brakes in this table.</param>
        /// <param name="mass">[t]</param>
        /// <param name="gravity">[m/s²]</param>
        public void FillRow(GlideTable table, int machRow, IPlaneAerodynamics aerodynamics, Deployment deployment, double mass,
            double gravity)
        {
            double speed = GlideTable.Mach(machRow) * SPEED_OF_SOUND;
            var state = new PlaneState
            {
                Velocity     = speed * V3.forward,
                Attitude     = Q3.identity,
                Mass         = mass,
                Gravity      = gravity,
                Density      = AirState.REFERENCE_DENSITY,
                SpeedOfSound = SPEED_OF_SOUND
            };
            double pressure = new AirState(state.Velocity, V3.zero, state.Density, state.SpeedOfSound).DynamicPressure;
            _craft.Refresh(aerodynamics, state, new FlightAngles(state), V3.zero, deployment);

            for (int angle = 0; angle < GlideTable.ANGLES; angle++)
            {
                double angleOfAttack = Min(GlideTable.AngleOfAttack(angle), _craft.HighestAngle);
                CraftModel.HeldLoads(aerodynamics, deployment, state, speed, angleOfAttack, out double lift, out double drag);
                table.SetLoads(machRow, angle, lift / pressure, drag / pressure);
            }
        }
    }
}
