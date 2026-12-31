/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>
    ///     What a plane loses to the air in a glide at any height, and the speeds to fly there.  Its owner fills in the loads and the
    ///     air, then calls <see cref="Prepare" />.  Speeds are equivalent airspeeds [m/s] unless they are called true.
    /// </summary>
    public sealed class GlideTable
    {
        private static readonly double[] _machs = { 0.2, 0.35, 0.5, 0.7, 0.8, 0.9, 1, 1.1, 1.2, 1.4, 1.7, 2, 2.5, 3 };

        // close together where a fast plane flies: between them the drag is taken from a straight line [°]
        private static readonly double[] _angles = { -2, -1, 0, 1, 2, 3, 4.5, 6.5, 9, 12, 16, 21, 27 };

        public const int ANGLES  = 13;
        public const int HEIGHTS = 31;

        /// <summary>Between two rows of the air [m].  It depends on the planet: see <see cref="SetTop" />.</summary>
        public double HeightStep { get; private set; } = 1000;

        /// <summary>The height of the last row [m].  Higher up the table goes on with that row.</summary>
        public double Top => (HEIGHTS - 1) * HeightStep;

        private const double OVER_BEST_GLIDE   = 1.2;
        private const double OVER_STALL_AT_SEA = 1.7;
        private const double OVER_STALL        = 1.4;

        private readonly double[,] _lift      = new double[_machs.Length, ANGLES];
        private readonly double[,] _drag      = new double[_machs.Length, ANGLES];
        private readonly double[,] _bodyDrag  = new double[_machs.Length, ANGLES];
        private readonly double[]  _brakeDrag = new double[_machs.Length];

        private readonly double[] _density      = new double[HEIGHTS];
        private readonly double[] _speedOfSound = new double[HEIGHTS];
        private readonly double[] _stallSpeed   = new double[HEIGHTS];
        private readonly double[] _bestSpeed    = new double[HEIGHTS];
        private readonly double[] _glideSpeed   = new double[HEIGHTS];

        private int _rowToPrepare;

        public static int MachCount => _machs.Length;

        /// <summary>The plane's pull towards the ground [m/s²].</summary>
        public double Gravity { get; private set; } = 9.81;

        public double Mass { get; private set; }

        private double Weight => Mass * Gravity;

        public static double Mach(int row) => _machs[row];

        public static double AngleOfAttack(int angle) => Deg2Rad(_angles[angle]);

        /// <summary>Lift and drag [kN] in balance, for a dynamic pressure of 1 kPa.  Past the largest angle the last ones again.</summary>
        public void SetLoads(int machRow, int angle, double lift, double drag)
        {
            _lift[machRow, angle] = lift;
            _drag[machRow, angle] = drag;
        }

        /// <summary>The part of the drag that changes with <see cref="BodyDragFactor" />, for a dynamic pressure of 1 kPa [kN].</summary>
        public void SetBodyDrag(int machRow, int angle, double drag) => _bodyDrag[machRow, angle] = drag;

        /// <summary>By how much the drag of the bodies changes with the density times the speed [kg/m²s].  Null: it doesn't.</summary>
        public Func<double, double>? BodyDragFactor;

        /// <summary>What the open airbrakes add to the drag, for a dynamic pressure of 1 kPa [kN].</summary>
        public void SetBrakeDrag(int machRow, double drag) => _brakeDrag[machRow] = drag;

        /// <summary>Spreads the rows over the air that a glide goes through.  To call before the air is set.</summary>
        /// <param name="height">[m]</param>
        public void SetTop(double height) => HeightStep = height / (HEIGHTS - 1);

        /// <param name="row">Its height is this times <see cref="HeightStep" />.</param>
        /// <param name="density">[kg/m³]</param>
        /// <param name="speedOfSound">[m/s]</param>
        public void SetAir(int row, double density, double speedOfSound)
        {
            _density[row]      = Max(density, 1e-9);
            _speedOfSound[row] = Max(speedOfSound, 1);
        }

        /// <summary>
        ///     The same plane with its flaps out, for a landing that may use them: this one is then the plane with its flaps in.  Set it
        ///     before the loads are filled in.  It is null again afterwards for a plane whose flaps can't be used.
        /// </summary>
        public GlideTable? WithFlaps;

        /// <summary>Where the flaps were for the loads of this table.  Set it with them.</summary>
        public FlapPosition Flaps;

        /// <summary>It has the loads of a plane with its flaps there.</summary>
        public bool IsFor(FlapPosition flaps) => WithFlaps != null || Flaps == flaps;

        /// <summary>Its speeds are right for a mass [t], or will be when all rows are prepared.  Never after new loads.</summary>
        public bool IsPreparedFor(double mass)
        {
            const double MOST_CHANGE = 0.01;
            return Abs(mass - Mass) < MOST_CHANGE * mass;
        }

        /// <summary>The loads were filled in anew: the speeds have to be found again.</summary>
        public void ForgetSpeeds() => Mass = 0;

        /// <summary>
        ///     The loads and the air of another table, all at once.  The speeds stay the old ones until they are found again.  Nobody may
        ///     read this table on another thread meanwhile.
        /// </summary>
        public void TakeLoadsOf(GlideTable other)
        {
            Array.Copy(other._lift, _lift, _lift.Length);
            Array.Copy(other._drag, _drag, _drag.Length);
            Array.Copy(other._bodyDrag, _bodyDrag, _bodyDrag.Length);
            Array.Copy(other._brakeDrag, _brakeDrag, _brakeDrag.Length);
            Array.Copy(other._density, _density, _density.Length);
            Array.Copy(other._speedOfSound, _speedOfSound, _speedOfSound.Length);
            BodyDragFactor = other.BodyDragFactor;
            HeightStep     = other.HeightStep;
            Flaps          = other.Flaps;

            if (other.WithFlaps == null)
            {
                WithFlaps = null;
            }
            else
            {
                WithFlaps ??= new GlideTable();
                WithFlaps.TakeLoadsOf(other.WithFlaps);
            }

            ForgetSpeeds();
        }

        public bool HasAirbrakes => _brakeDrag[0] > 0;

        /// <summary>How many times the speeds were found.  Whoever works with them has old ones when this has changed.</summary>
        public int TimesPrepared { get; private set; }

        /// <summary>Finds the speeds for a mass [t] and a pull [m/s²].</summary>
        public void Prepare(double mass, double gravity)
        {
            StartToPrepare(mass, gravity);
            bool isReady = false;
            while (!isReady)
                isReady = PrepareNextRow();
        }

        /// <summary>
        ///     The same spread over some steps, as all of it takes about 2 ms: <see cref="PrepareNextRow" /> does the work.  Until that
        ///     is done the speeds are those of the last mass.
        /// </summary>
        public void StartToPrepare(double mass, double gravity)
        {
            Mass          = mass;
            Gravity       = gravity;
            _rowToPrepare = 0;
            WithFlaps?.StartToPrepare(mass, gravity);
        }

        /// <summary>The speeds at one more height.  True when they are known at all of them.</summary>
        public bool PrepareNextRow()
        {
            FindSpeeds(_rowToPrepare);
            _rowToPrepare++;
            WithFlaps?.PrepareNextRow();
            if (_rowToPrepare < HEIGHTS)
                return false;

            FindGlideSpeeds();
            TimesPrepared++;
            return true;
        }

        private void FindGlideSpeeds()
        {
            for (int row = 0; row < HEIGHTS; row++)
            {
                double least = Max(OVER_STALL_AT_SEA * _stallSpeed[0], OVER_STALL * _stallSpeed[row]);
                _glideSpeed[row] = Max(OVER_BEST_GLIDE * _bestSpeed[row], least);
            }
        }

        private void FindSpeeds(int row)
        {
            const double SLOWEST = 10;
            const double FASTEST = 400;
            const double STEP    = 1.02;

            double height = row * HeightStep;
            double speed = SLOWEST;
            while (speed < FASTEST && HighestLoad(height, speed) < 1)
                speed *= STEP;
            _stallSpeed[row] = speed;

            // the fastest of the low-drag speeds beyond Mach 1 is no best glide: only the slow side is looked at
            double least = double.PositiveInfinity;
            for (double other = speed; other < 4 * speed; other *= STEP)
            {
                double loss = DragOverWeight(height, other, 1);
                if (loss >= least)
                    continue;
                least           = loss;
                _bestSpeed[row] = other;
            }
        }

        // ---- the air ----

        private double RowOf(double height) => Clamp(height / HeightStep, 0, HEIGHTS - 1.001);

        private double Between(double[] rows, double height)
        {
            double row = RowOf(height);
            int below = (int)row;
            return Lerp(rows[below], rows[below + 1], row - below);
        }

        private double Density(double height)
        {
            double row = RowOf(height);
            int below = (int)row;
            return Exp(Lerp(Log(_density[below]), Log(_density[below + 1]), row - below));
        }

        /// <summary>The height over which the density falls by e [m].</summary>
        public double ScaleHeight(double height)
        {
            int below = (int)RowOf(height);
            return HeightStep / Max(Log(_density[below] / _density[below + 1]), 1e-3);
        }

        public double TrueSpeed(double height, double speed) => speed * Sqrt(AirState.REFERENCE_DENSITY / Density(height));

        public double EquivalentSpeed(double height, double trueSpeed) => trueSpeed * Sqrt(Density(height) / AirState.REFERENCE_DENSITY);

        // ---- the speeds ----

        public double StallSpeed(double height) => Between(_stallSpeed, height);

        /// <summary>The speed that takes the plane farthest.</summary>
        public double BestSpeed(double height) => Max(Between(_bestSpeed, height), OVER_STALL * StallSpeed(height));

        /// <summary>
        ///     A little faster than the best glide: there, more speed means a steeper glide.  On the way to a runway it is
        ///     <see cref="GlideEnergy.GlideSpeed" />, which goes to the speed of the final.
        /// </summary>
        public double GlideSpeed(double height) => Between(_glideSpeed, height);

        // ---- the loads ----

        private static double Pressure(double speed) => 0.5 * AirState.REFERENCE_DENSITY * speed * speed / 1000;

        private double MachRow(double height, double speed)
        {
            double mach = TrueSpeed(height, speed) / Between(_speedOfSound, height);
            int row = 0;
            while (row < _machs.Length - 2 && _machs[row + 1] < mach)
                row++;
            double share = (mach - _machs[row]) / (_machs[row + 1] - _machs[row]);
            return row + Clamp(share, 0, 0.999);
        }

        /// <summary>The largest load factor the wings give.</summary>
        public double HighestLoad(double height, double speed)
        {
            double machRow = MachRow(height, speed);
            int row = (int)machRow;
            double lift = Lerp(LargestLift(row), LargestLift(row + 1), machRow - row);
            return lift * Pressure(speed) / Weight;
        }

        private double LargestLift(int row)
        {
            double largest = 0;
            for (int angle = 0; angle < ANGLES; angle++)
                largest = Max(largest, _lift[row, angle]);
            return largest;
        }

        /// <summary>Drag over weight, with the airbrakes closed.</summary>
        public double DragOverWeight(double height, double speed, double load)
        {
            double pressure = Pressure(speed);
            double lift = load * Weight / pressure;
            double machRow = MachRow(height, speed);
            int row = (int)machRow;
            double bodyFactor = BodyDragFactor?.Invoke(Density(height) * TrueSpeed(height, speed)) ?? 1;
            double drag = Lerp(DragAt(row, lift, bodyFactor), DragAt(row + 1, lift, bodyFactor), machRow - row);
            return drag * pressure / Weight;
        }

        /// <summary>What the open airbrakes add to that.</summary>
        public double BrakesOverWeight(double height, double speed)
        {
            double machRow = MachRow(height, speed);
            int row = (int)machRow;
            double drag = Lerp(_brakeDrag[row], _brakeDrag[row + 1], machRow - row);
            return drag * Pressure(speed) / Weight;
        }

        private double DragOf(int row, int angle, double bodyFactor) => _drag[row, angle] + (bodyFactor - 1) * _bodyDrag[row, angle];

        private double DragAt(int row, double lift, double bodyFactor)
        {
            for (int angle = 1; angle < ANGLES; angle++)
            {
                double below = _lift[row, angle - 1];
                double above = _lift[row, angle];
                if (lift > above || above <= below)
                    continue;
                double share = Clamp01((lift - below) / (above - below));
                return Lerp(DragOf(row, angle - 1, bodyFactor), DragOf(row, angle, bodyFactor), share);
            }

            // more than the wings can give
            double most = LargestLift(row);
            double missing = most > 0 ? lift / most : 1;
            return DragOf(row, ANGLES - 1, bodyFactor) * missing * missing;
        }
    }
}
