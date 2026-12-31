/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Density [kg/m³] and speed of sound [m/s] of still air.</summary>
    public readonly struct AirSample
    {
        public readonly double Density, SpeedOfSound;

        public AirSample(double density, double speedOfSound)
        {
            Density      = density;
            SpeedOfSound = speedOfSound;
        }
    }

    /// <summary>
    ///     Kerbin's atmosphere in the 3.2x system, as measured in the game above the runway in daylight.  Between two rows the
    ///     density falls exponentially and the speed of sound follows a straight line.
    /// </summary>
    public static class Atmosphere
    {
        private const double SHORT_CLIMB = 100;

        private readonly struct Row
        {
            public readonly double Height, Density, SpeedOfSound;

            public Row(double height, double density, double speedOfSound)
            {
                Height       = height;
                Density      = density;
                SpeedOfSound = speedOfSound;
            }
        }

        private static readonly Row[] _rows =
        {
            new Row(0, 1.225, 340.3),
            new Row(1000, 1.099, 336.0),
            new Row(2000, 0.98326, 331.6),
            new Row(3000, 0.8771, 327.2),
            new Row(4000, 0.77999, 322.7),
            new Row(5000, 0.69135, 318.2),
            new Row(6000, 0.61065, 313.6),
            new Row(7000, 0.53738, 308.9),
            new Row(8000, 0.47107, 304.2),
            new Row(9000, 0.41122, 299.3),
            new Row(10000, 0.35589, 295.1),
            new Row(11000, 0.29865, 295.1),
            new Row(12000, 0.25064, 295.1),
            new Row(13000, 0.21035, 295.1),
            new Row(14000, 0.17655, 295.1),
            new Row(15000, 0.1482, 295.1),
            new Row(16000, 0.12435, 295.1),
            new Row(17000, 0.10438, 295.1),
            new Row(18000, 0.087655, 295.1),
            new Row(19000, 0.07324, 295.8),
            new Row(20000, 0.0612, 296.6),
            new Row(22000, 0.042938, 298.1),
            new Row(24000, 0.030283, 299.6),
            new Row(26000, 0.021324, 301.1),
            new Row(28000, 0.015125, 302.5),
            new Row(30000, 0.010724, 305.6),
            new Row(32000, 0.0075502, 309.6),
            new Row(34000, 0.005364, 313.6),
            new Row(36000, 0.0038755, 317.5),
            new Row(38000, 0.0028232, 321.4),
            new Row(40000, 0.0020511, 325.2),
            new Row(45000, 0.00098952, 329.8),
            new Row(50000, 0.00051472, 322.3),
            new Row(55000, 0.00026012, 312.6),
            new Row(60000, 0.00012469, 302.6),
            new Row(65000, 5.7291e-05, 292.7),
            new Row(70000, 2.4571e-05, 285.1),
            new Row(75000, 1.0552e-05, 277.4),
            new Row(80000, 4.3283e-06, 274.1),
            new Row(85000, 1.6702e-06, 274.1),
            new Row(90000, 5.8042e-07, 274.1),
            new Row(95000, 1.3127e-07, 274.1)
        };

        /// <summary>The air at a height.  Below the first row and above the last one it stays as it is there.</summary>
        public static AirSample At(double height)
        {
            height = Clamp(height, _rows[0].Height, _rows[_rows.Length - 1].Height);
            int next = 1;
            while (_rows[next].Height < height)
                next++;

            Row below = _rows[next - 1];
            Row above = _rows[next];
            double share = (height - below.Height) / (above.Height - below.Height);
            double density = Exp(Lerp(Log(below.Density), Log(above.Density), share));
            return new AirSample(density, Lerp(below.SpeedOfSound, above.SpeedOfSound, share));
        }

        /// <summary>The height over which the density falls by e, from here up [m].</summary>
        public static double ScaleHeight(double height) =>
            SHORT_CLIMB / Log(At(height).Density / At(height + SHORT_CLIMB).Density);

        /// <summary>Change of the speed of sound with height, from here up [1/s].</summary>
        public static double SpeedOfSoundGradient(double height) =>
            (At(height + SHORT_CLIMB).SpeedOfSound - At(height).SpeedOfSound) / SHORT_CLIMB;
    }
}
