/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Procedures;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>
    ///     The energy of a glide, as a height: the plane's own plus V²/2g.  Counted backwards from the end of a path, it says how much
    ///     a plane needs at any place before.  How much it loses on purpose is one number, the use: from 0 as little as it can, to
    ///     1 as much as it can.  First the airbrakes open, then it flies faster.
    /// </summary>
    public sealed class GlideEnergy
    {
        /// <summary>The use at which the airbrakes are open.</summary>
        private const double USE_OF_BRAKES = 0.7;

        /// <summary>The share of the airbrakes that a path is planned with.</summary>
        public const double PLANNED_BRAKES = GlidePlanner.BEST_USE / USE_OF_BRAKES;

        /// <summary>The highest speed, over the usual one.</summary>
        private const double FASTEST = 1.3;

        /// <summary>The turns are planned with this share of the largest bank and of the largest load.</summary>
        private const double BANK_SHARE = 0.75;
        private const double LOAD_SHARE = 0.85;

        /// <summary>The way down on which the speed goes to that of the final [m].</summary>
        private const double HEIGHT_TO_SLOW_DOWN = 3000;

        private static readonly double _steepest = Deg2Rad(50);

        public readonly GlideTable Table;

        /// <summary>What the plane was measured to lose, over what the table says.</summary>
        public double Factor = 1;

        /// <summary>The largest bank [rad].</summary>
        public double LargestBank = Deg2Rad(45);

        /// <summary>The height at the end of the path [m].</summary>
        public double EndHeight;

        /// <summary>What the plane should have left at the end of the path, over what the plan needs there [m].</summary>
        public double Reserve;

        // at the end of the path, an equivalent airspeed [m/s].  0: no final is known yet
        private double _finalSpeed;
        private double _finalHeight;

        /// <summary>
        ///     The plane flies the last turns not much faster than its approach, where the autopilot allows less than the largest bank.  A
        ///     glide is much faster.
        /// </summary>
        private bool _hasEngine;

        public GlideEnergy(GlideTable table)
        {
            Table = table;
        }

        /// <summary>Up to this use the plane flies at its usual speed.</summary>
        public double UseOfBrakes => Table.HasAirbrakes ? USE_OF_BRAKES : 0;

        public double Airbrakes(double use) => Table.HasAirbrakes ? Clamp01(use / USE_OF_BRAKES) : 0;

        /// <summary>How far the speed is from the usual one to the highest: 0 to 1.</summary>
        private double Faster(double use) => Clamp01((use - UseOfBrakes) / (1 - UseOfBrakes));

        /// <summary>
        ///     The usual equivalent airspeed: that of the table, and on the last part of the way down it goes to the speed of the final.
        /// </summary>
        public double GlideSpeed(double height)
        {
            double high = Table.GlideSpeed(height);
            if (_finalSpeed <= 0)
                return high;
            double share = Clamp01((height - _finalHeight) / HEIGHT_TO_SLOW_DOWN);
            return Lerp(_finalSpeed, high, share);
        }

        /// <summary>The equivalent airspeed to have at a height near the ground.  To call before <see cref="Prepare" />.</summary>
        public void SetFinalSpeed(double height, double speed)
        {
            _finalHeight = height;
            _finalSpeed  = speed;
        }

        /// <summary>The equivalent airspeed to fly at for a use.</summary>
        public double Speed(double height, double use) => (1 + Faster(use) * (FastestShare(height) - 1)) * GlideSpeed(height);

        /// <summary>
        ///     The highest speed over the usual one.  Below the speed of the best glide more speed loses less, so there it stays the
        ///     usual one.
        /// </summary>
        private double FastestShare(double height)
        {
            const double WELL_OVER_BEST = 0.1;

            double overBest = GlideSpeed(height) / Table.BestSpeed(height) - 1;
            return 1 + Clamp01(overBest / WELL_OVER_BEST) * (FASTEST - 1);
        }

        /// <summary>
        ///     The path ends where the pull-out of a plane without an engine begins, at its speed there.  The gear and the flaps, which go
        ///     out on the last part of the final, are paid for in advance.
        /// </summary>
        /// <param name="final"></param>
        /// <param name="tableForLanding">For the flaps as they are at the touchdown.</param>
        /// <param name="ground">The height of the centre of mass of a plane that stands on the runway [m].</param>
        public void EndAtThePullOut(in FinalShape final, GlideTable tableForLanding, double ground)
        {
            // A plane that arrives low has lost its speed by the flare, and can't stop its sink.  One that could glide this much farther
            // only touches down a little later [m].
            const double DISTANCE_TO_SPARE = 100;

            _hasEngine = false;
            EndHeight  = final.EndHeight;
            SetFinalSpeed(EndHeight, final.EndSpeed);
            double wayWithGear = TouchdownPredictor.GEAR_TIME * Table.TrueSpeed(ground, final.EndSpeed);
            double lossPerMetre = Table.DragOverWeight(ground, final.EndSpeed, 1);
            double lossWithFlaps = tableForLanding.DragOverWeight(ground, final.EndSpeed, 1);
            double lostToGear = TouchdownPredictor.GEAR_DRAG * lossPerMetre * wayWithGear;
            double lostToFlaps = (lossWithFlaps - lossPerMetre) * wayWithGear;
            double kept = lossPerMetre * DISTANCE_TO_SPARE;
            Reserve = kept + lostToGear + lostToFlaps;
            Prepare();
        }

        /// <summary>
        ///     The path ends where the flare of a plane with an engine begins.  Thrust makes up for what is missing there.  The speed is
        ///     the one up to the start of the final: on the slope the plane slows down to its approach speed.
        /// </summary>
        public void EndAtTheFlare(in FinalShape final)
        {
            _hasEngine = true;
            EndHeight  = final.EndHeight;
            SetFinalSpeed(EndHeight, FinalWithEngine.SPEED_BEFORE_FINAL * final.ApproachSpeed);
            Reserve = 0;
            Prepare();
        }

        /// <summary>Plans with what the plane was measured to lose, over what the table says.</summary>
        public void PlanWithTheMeasuredLoss(double measured)
        {
            // a plane that loses less than the table says high up often doesn't near the ground: only a part of that is planned with
            const double SHARE_OF_SAVING = 0.75;

            bool losesLess = measured < 1;
            Factor = losesLess ? 1 + SHARE_OF_SAVING * (measured - 1) : measured;
        }

        private const int ROWS = 121;

        /// <summary>Between two rows of the height [m].</summary>
        private double RowHeight => Table.Top / (ROWS - 1);

        private static readonly double[] _loads = { 0.6, 0.8, 1, 1.05, 1.15, 1.35, 1.7, 2.3, 3.5 };

        // by height, at the usual glide speed and at the highest one
        private readonly Speeds _usual   = new Speeds();
        private readonly Speeds _fastest = new Speeds();

        private readonly double[] _scaleHeight = new double[ROWS];
        private readonly double[] _turnRadius  = new double[ROWS];
        private readonly double[] _highestLoad = new double[ROWS];

        private sealed class Speeds
        {
            public readonly double[]  TrueSpeed = new double[ROWS];
            public readonly double[]  Brakes    = new double[ROWS];
            public readonly double[,] Drag      = new double[ROWS, _loads.Length];
        }

        /// <summary>Works out everything that depends on the height alone.  Needed after a change of the table or of the largest bank.</summary>
        public void Prepare()
        {
            double plannedFaster = Faster(GlidePlanner.BEST_USE);
            for (int row = 0; row < ROWS; row++)
            {
                double height = row * RowHeight;
                double glideSpeed = GlideSpeed(height);
                Fill(_usual, row, height, glideSpeed);
                Fill(_fastest, row, height, FastestShare(height) * glideSpeed);
                _scaleHeight[row] = Table.ScaleHeight(height);
                _turnRadius[row]  = TurnRadius(height, Lerp(_usual.TrueSpeed[row], _fastest.TrueSpeed[row], plannedFaster));
                _highestLoad[row] = Max(Table.HighestLoad(height, glideSpeed), 1);
            }
        }

        private void Fill(Speeds speeds, int row, double height, double speed)
        {
            speeds.TrueSpeed[row] = Table.TrueSpeed(height, speed);
            speeds.Brakes[row]    = Table.BrakesOverWeight(height, speed);
            for (int load = 0; load < _loads.Length; load++)
                speeds.Drag[row, load] = Table.DragOverWeight(height, speed, _loads[load]);
        }

        private double RowOf(double height) => Clamp(height / RowHeight, 0, ROWS - 1.001);

        private static double At(double[] rows, double row)
        {
            int below = (int)row;
            return Lerp(rows[below], rows[below + 1], row - below);
        }

        private static double DragAt(Speeds speeds, double row, double load)
        {
            int next = 1;
            while (next < _loads.Length - 1 && _loads[next] < load)
                next++;
            double share = (load - _loads[next - 1]) / (_loads[next] - _loads[next - 1]);
            int below = (int)row;
            double lower = Lerp(speeds.Drag[below, next - 1], speeds.Drag[below, next], share);
            double upper = Lerp(speeds.Drag[below + 1, next - 1], speeds.Drag[below + 1, next], share);
            return Lerp(lower, upper, row - below);
        }

        public double Of(double height, double trueSpeed) => height + trueSpeed * trueSpeed / (2 * Table.Gravity);

        /// <summary>
        ///     The energy that a plane can glide with.  Speed over the planned one counts for less than its V²/2g: until the plane has
        ///     slowed down, it loses more on each metre than the plan says.
        /// </summary>
        /// <param name="height">[m]</param>
        /// <param name="trueSpeed">[m/s]</param>
        /// <param name="use">The one that the planned speed belongs to.</param>
        public double Usable(double height, double trueSpeed, double use)
        {
            const int STEPS = 8;

            double planned = Table.TrueSpeed(height, Speed(height, use));
            if (trueSpeed <= planned)
                return Of(height, trueSpeed);

            double plannedLoss = Table.DragOverWeight(height, Table.EquivalentSpeed(height, planned), 1);
            double speedStep = (trueSpeed - planned) / STEPS;
            double usable = Of(height, planned);
            for (int i = 0; i < STEPS; i++)
            {
                double speed = planned + (i + 0.5) * speedStep;
                double loss = Table.DragOverWeight(height, Table.EquivalentSpeed(height, speed), 1);
                double energyOfStep = speed * speedStep / Table.Gravity;
                usable += energyOfStep * Min(plannedLoss / loss, 1);
            }

            return usable;
        }

        /// <summary>Of a plane at the end of the path, at its glide speed and with the reserve.</summary>
        public double AtTheEnd => Of(EndHeight, At(_usual.TrueSpeed, RowOf(EndHeight))) + Reserve;

        /// <summary>The height at which a plane at the speed for this use has this energy.</summary>
        /// <param name="energy">[m]</param>
        /// <param name="use"></param>
        /// <param name="near">A height near to it, from the step before [m].</param>
        public double HeightOf(double energy, double use, double near)
        {
            double faster = Faster(use);
            int row = (int)RowOf(near);
            while (row < ROWS - 2 && EnergyOfRow(row + 1, faster) < energy)
                row++;
            while (row > 0 && EnergyOfRow(row, faster) > energy)
                row--;

            double below = EnergyOfRow(row, faster);
            double above = EnergyOfRow(row + 1, faster);
            return RowHeight * (row + Clamp01((energy - below) / Max(above - below, 1)));
        }

        private double EnergyOfRow(int row, double faster) =>
            Of(row * RowHeight, Lerp(_usual.TrueSpeed[row], _fastest.TrueSpeed[row], faster));

        /// <summary>The energy lost per metre over the ground.</summary>
        /// <param name="height">[m]</param>
        /// <param name="curvature">Of the path [1/m].</param>
        /// <param name="use"></param>
        public double Loss(double height, double curvature, double use)
        {
            double row = RowOf(height);
            double faster = Faster(use);
            double trueSpeed = Lerp(At(_usual.TrueSpeed, row), At(_fastest.TrueSpeed, row), faster);
            double sideways = trueSpeed * trueSpeed * curvature / Table.Gravity;

            // a path that is too tight at this height is flown wider, not with more load
            double load = Min(Sqrt(1 + sideways * sideways), At(_highestLoad, row));

            double brakes = Airbrakes(use) * Lerp(At(_usual.Brakes, row), At(_fastest.Brakes, row), faster);
            double gliding = 1 + trueSpeed * trueSpeed / (2 * Table.Gravity * At(_scaleHeight, row));

            // on a steep way down the wings carry less than the weight, and that costs less drag
            double levelLoss = Factor * DragAt(row, load, faster) + brakes;
            double levelAngle = Min(SafeAsin(levelLoss / gliding), _steepest);
            double loss = Factor * DragAt(row, load * Cos(levelAngle), faster) + brakes;
            double angle = Min(SafeAsin(loss / gliding), _steepest);
            return loss / Cos(angle);
        }

        private double DragAt(double row, double load, double faster)
        {
            double drag = DragAt(_usual, row, load);
            return faster > 0 ? Lerp(drag, DragAt(_fastest, row, load), faster) : drag;
        }

        /// <summary>The tightest turn that is planned at a height and a speed [m].</summary>
        public double TurnRadius(double height, double trueSpeed)
        {
            double equivalentSpeed = Table.EquivalentSpeed(height, trueSpeed);
            double highestLoad = LOAD_SHARE * Table.HighestLoad(height, equivalentSpeed);
            double bankForLoad = SafeAcos(1 / Max(highestLoad, 1.02));
            double largestBank = LargestBank;
            if (_hasEngine)
                largestBank = Min(LargestBank, BankAllowedAt(height, equivalentSpeed));
            double bank = Min(BANK_SHARE * largestBank, bankForLoad);
            return trueSpeed * trueSpeed / (Table.Gravity * Tan(bank));
        }

        /// <summary>By the autopilot, on the way to the final [rad].</summary>
        private double BankAllowedAt(double height, double equivalentSpeed)
        {
            PlaneLimits limits = PlaneLimits.Default;
            double overStall = equivalentSpeed / Table.StallSpeed(height);
            double overSafeSpeed = overStall / (PathLoops.SPEED_RESERVE * limits.LowestOverStall);
            return PathLoops.BankLimitFor(overSafeSpeed, limits.LoadFactor);
        }

        public double TrueGlideSpeed(double height) => At(_usual.TrueSpeed, RowOf(height));

        /// <summary>The same at the speed that is planned.</summary>
        public double TurnRadius(double height) => At(_turnRadius, RowOf(height));

        /// <summary>The use that fits the energy of the plane to a path: below 0 it is out of reach, above 1 it is too near.</summary>
        /// <param name="path"></param>
        /// <param name="energy">[m]</param>
        /// <param name="distanceToGo">On the path [m].</param>
        public double Fit(GlidePath path, double energy, double distanceToGo)
        {
            // a use of -1 stands for this share of the energy missing, and near the end for this much of it [m]
            const double RANGE_BELOW    = 0.3;
            const double SMALLEST_BELOW = 400;

            double least = path.EnergyNeeded(this, 0, distanceToGo);
            if (energy < least)
                return (energy - least) / Max(RANGE_BELOW * least, SMALLEST_BELOW);

            double withBrakes = NeededWithBrakes(path, least, distanceToGo);
            double range = RangeOfUse(path, least, withBrakes, distanceToGo);
            double use = (energy - least) / range;
            if (!Table.HasAirbrakes || use > 1)
                return use;

            double lostByBrakes = withBrakes - least;
            if (energy < withBrakes)
                return USE_OF_BRAKES * (energy - least) / lostByBrakes;
            return USE_OF_BRAKES + (1 - USE_OF_BRAKES) * (energy - withBrakes) / (range - lostByBrakes);
        }

        /// <summary>
        ///     The other way round: the energy of a plane with this use.  Near the ground it is more than the path costs, as the plane
        ///     can't lose all of it there, and touches down fast.
        /// </summary>
        /// <param name="path"></param>
        /// <param name="use">From 0 on.</param>
        /// <param name="distanceToGo">On the path [m].</param>
        /// <returns>[m]</returns>
        public double EnergyFor(GlidePath path, double use, double distanceToGo)
        {
            double least = path.EnergyNeeded(this, 0, distanceToGo);
            double withBrakes = NeededWithBrakes(path, least, distanceToGo);
            double range = RangeOfUse(path, least, withBrakes, distanceToGo);
            if (!Table.HasAirbrakes || use > 1)
                return least + use * range;

            if (use <= USE_OF_BRAKES)
                return Lerp(least, withBrakes, use / USE_OF_BRAKES);

            double lostBySpeed = range - (withBrakes - least);
            return withBrakes + (use - USE_OF_BRAKES) / (1 - USE_OF_BRAKES) * lostBySpeed;
        }

        /// <summary>What a use needs that takes all of the airbrakes, and no more speed than usual.  Without them the least [m].</summary>
        private double NeededWithBrakes(GlidePath path, double least, double distanceToGo) =>
            Table.HasAirbrakes ? path.EnergyNeeded(this, USE_OF_BRAKES, distanceToGo) : least;

        /// <summary>The energy between a use of 0 and one of 1 [m].</summary>
        /// <param name="path"></param>
        /// <param name="least">What a use of 0 needs [m].</param>
        /// <param name="withBrakes">See <see cref="NeededWithBrakes" />.</param>
        /// <param name="distanceToGo">On the path [m].</param>
        private double RangeOfUse(GlidePath path, double least, double withBrakes, double distanceToGo)
        {
            // near the ground more speed may lose nothing more than the airbrakes do: a use over theirs still stands for a little [m]
            const double LEAST_LOST_BY_SPEED = 1;

            // where the use changes next to nothing, a small error of the energy would ask for a huge one: near the ground the plane
            // would burn what it needs later
            const double SMALLEST_RANGE = 0.15;

            // a plane without airbrakes can't lose near the ground what is left over, and touches down fast: that share is at most
            // this much [m]
            const double LARGEST_SMALLEST_RANGE = 120;

            double most = path.EnergyNeeded(this, 1, distanceToGo);
            double smallestRange = Min(SMALLEST_RANGE * least, LARGEST_SMALLEST_RANGE);
            double rangeOfTheBrakes = withBrakes - least + LEAST_LOST_BY_SPEED;
            return Max(Max(most - least, smallestRange), rangeOfTheBrakes);
        }
    }
}
