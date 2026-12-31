/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Fills in the glide table of a plane of the simulator.</summary>
    public static class SimulatedGlideTable
    {
        /// <param name="plane"></param>
        /// <param name="far"></param>
        /// <param name="error">The drag of the table over the true one.</param>
        /// <param name="liftError">The same for the lift.</param>
        public static GlideTable For(Plane plane, bool far, double error, double liftError = 1)
        {
            var table = new GlideTable();
            Fill(table, plane, far, error, liftError);
            return table;
        }

        public static void Fill(GlideTable table, Plane plane, bool far, double error, double liftError = 1)
        {
            Aerodynamics aerodynamics = far ? (Aerodynamics)new FarLikeAerodynamics(plane) : new StockAerodynamics(plane);
            var analysis = new PlaneAnalysis(plane, aerodynamics) { PitchShare = 0.8, HighestAngle = far ? 13.5 : 27 };
            AirSample atSea = Atmosphere.At(0);
            for (int row = 0; row < GlideTable.MachCount; row++)
            {
                double speed = GlideTable.Mach(row) * atSea.SpeedOfSound;
                double pressure = 0.5 * atSea.Density * speed * speed / 1000;
                double highest = analysis.LargestHeldAngle(speed);
                for (int angle = 0; angle < GlideTable.ANGLES; angle++)
                {
                    double angleOfAttack = Min(GlideTable.AngleOfAttack(angle), highest);
                    analysis.TrimmedLoads(speed, angleOfAttack, out double lift, out double drag);
                    table.SetLoads(row, angle, liftError * lift / pressure, error * drag / pressure);
                }

                table.SetBrakeDrag(row, error * 0.8 * plane.AirbrakeArea);
            }

            for (int row = 0; row < GlideTable.HEIGHTS; row++)
            {
                AirSample air = Atmosphere.At(row * table.HeightStep);
                table.SetAir(row, air.Density, air.SpeedOfSound);
            }

            table.Flaps = plane.FlapsOut ? FlapPosition.OUT : FlapPosition.IN;
            table.ForgetSpeeds();
        }

        /// <summary>For a plane whose flaps the landing may use.</summary>
        public static GlideTable ForFlaps(Plane plane)
        {
            GlideTable table = For(plane, false, 1);
            plane.FlapsOut  = true;
            table.WithFlaps = For(plane, false, 1);
            plane.FlapsOut  = false;
            return table;
        }
    }
}
