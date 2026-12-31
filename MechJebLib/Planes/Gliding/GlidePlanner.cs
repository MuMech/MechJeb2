/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>
    ///     Finds a path to the runway that uses up the energy of the plane: a first turn, a straight line, rounds on a circle that
    ///     touches the final, and the final.  A plane with too much energy for the straight line flies a dogleg instead.  A search
    ///     can take hundreds of paths, so it is spread over many physics steps.  Which of them is the best depends on whether the plane
    ///     has an engine: see <see cref="IPathRule" />.
    /// </summary>
    public sealed class GlidePlanner
    {
        /// <summary>The use it plans with: some is left in both directions.</summary>
        public const double BEST_USE = 0.45;

        /// <summary>A path that needs a use this near to the best one is as good as one that needs that.</summary>
        internal const double GOOD_ENOUGH = 0.08;

        /// <summary>A path whose use is only a little better than that of the present one isn't worth a change.</summary>
        internal const double WORTH_A_CHANGE = 0.1;

        private const double ARC_STEP       = 250;
        private const double ARC_STEP_ANGLE = 0.05;

        /// <summary>The shortest final [s].</summary>
        private const double FINAL_TIME = 30;

        /// <summary>The smallest circle for rounds [m]: slow planes would fly dozens of small ones.</summary>
        private const double SMALLEST_RADIUS = 1000;

        /// <summary>The line has to be this many turn radii long for a dogleg.</summary>
        private const double ROOM_FOR_DOGLEG = 2;

        /// <summary>The corner of a dogleg is at most this far off the line, over its length.</summary>
        private const double WIDEST_DOGLEG = 0.9;

        /// <summary>The steps down to the corner of a dogleg [m].</summary>
        private const double CORNER_STEP = 1000;

        /// <summary>Without an engine no path is built that needs more than the plane has and this [m].</summary>
        private const double MOST_MISSING = 5000;

        private const int MOST_ROUNDS = 40;

        /// <summary>A physics step tries paths until they have this many points together.</summary>
        private const int POINTS_PER_STEP = 1000;

        // the ones under 1 leave little time to correct: they are for a plane that is nearly there
        private static readonly double[] _finals = { 1, 1.7, 3, 0.7, 0.5 };
        private static readonly double[] _radii  = { 1, 1.4, 2, 3 };

        /// <summary>How far the plane flies straight on first, over how far it gets.</summary>
        private static readonly double[] _straightOn = { 0.1, 0.2, 0.35 };

        /// <summary>The same with an engine, in turn radii: how far it gets says nothing there.</summary>
        private static readonly double[] _straightOnWithEngine = { 1, 2, 4 };

        /// <summary>With an engine, a path that turns by more than this is a detour: there may be a shorter one [rad].</summary>
        private const double MOST_TO_TURN = 1.25 * PI;

        /// <summary>
        ///     A plane is lined up when it is at most a turn radius beside the line of the runway, the turns onto it take at most this share
        ///     of the way to the end, and there is this much time left to get everything right [s].
        /// </summary>
        private const double SHARE_TO_LINE_UP         = 0.25;
        private const double SHORTEST_WAY_STRAIGHT_IN = 10;

        private static readonly double[] _sides = { 1, -1 };

        private readonly PathWithoutEngine _withoutEngine = new PathWithoutEngine();
        private readonly PathWithEngine    _withEngine    = new PathWithEngine();

        /// <summary>Of the last search.</summary>
        private GlideEnergy _glide = null!;

        private readonly FirstTurn  _firstTurn  = new FirstTurn();
        private readonly FirstTurn  _cornerTurn = new FirstTurn();
        private readonly ThreeTurns _threeTurns = new ThreeTurns();

        private GlidePath _best  = new GlidePath();
        private GlidePath _other = new GlidePath();

        private double   _endX;
        private MapPoint _plane;
        private MapPoint _corner;
        private double   _energy;

        /// <summary>
        ///     Paths that need more energy than this aren't built to their start.  How high the plane may be on the circle: a turn needs
        ///     less room lower down [m].
        /// </summary>
        private double _mostEnergy, _highest;

        private double   _lineLength;
        private double   _bestCost;
        private int      _roundsOfBest;
        private int      _pointsTried;

        private IPathRule _rule;

        /// <summary>Tries one more path with each step.</summary>
        private IEnumerator<PathCandidate>? _tries;

        /// <summary>The use that the last path tried needs: minus infinity when it couldn't be built.</summary>
        private double _useOfLastTry;

        public GlidePlanner() => _rule = _withoutEngine;

        /// <summary>The path that the last search found.  The next search changes it.</summary>
        public GlidePath Found => _best;

        /// <summary>The use that the path found needs.  Below 0 no path is in reach.</summary>
        public double Use { get; private set; }

        /// <summary>The last search found a path.</summary>
        public bool HasPath { get; private set; }

        /// <summary>
        ///     A glide couldn't lose its energy even on the straight line from the start of the last search to the end of the path, whatever
        ///     its course.
        /// </summary>
        public bool IsTooHighForTheLine { get; private set; }

        public bool IsSearching => _tries != null;

        /// <summary>Finds the plane on the path that the search found, and what that path needs from there.</summary>
        public PathFit FitFound(in MapPoint plane, double height, double trueSpeed)
        {
            double energy = _glide.Usable(height, trueSpeed, BEST_USE);
            _best.StartToFollow();
            _best.Follow(plane.X, plane.Y);
            Use = _glide.Fit(_best, energy, _best.DistanceToGo);
            return new PathFit(Use, _best.DistanceToGo);
        }

        /// <summary>By the rule of the last search.</summary>
        public bool IsBetter(in PathFit found, in PathFit present) => _rule.IsBetter(found, present);

        /// <summary>Begins to look for the path that fits the energy of the plane best, from here.</summary>
        /// <param name="glide">Prepared for the end of the path.</param>
        /// <param name="endX">Where the pull-out begins, on the map [m].</param>
        /// <param name="plane"></param>
        /// <param name="height">[m]</param>
        /// <param name="trueSpeed">[m/s]</param>
        public void StartSearch(GlideEnergy glide, double endX, in MapPoint plane, double height, double trueSpeed)
        {
            _glide = glide;
            _rule  = _withoutEngine;
            PrepareSearch(endX, plane, height, trueSpeed);
            _mostEnergy = _energy + MOST_MISSING;
            _highest    = double.PositiveInfinity;
            _tries      = TryAll(AllCandidates(height)).GetEnumerator();
        }

        /// <summary>Begins to look for the shortest path on which a plane with an engine gets down, from here.</summary>
        /// <param name="glide">Prepared for the end of the path.</param>
        /// <param name="endX">Where the flare begins, on the map [m].</param>
        /// <param name="final">With its whole level part.</param>
        /// <param name="shortestFinal">With as little of it as there can be [m].</param>
        /// <param name="plane"></param>
        /// <param name="height">[m]</param>
        /// <param name="trueSpeed">[m/s]</param>
        public void StartSearchWithEngine(GlideEnergy glide, double endX, in FinalOnASlope final, double shortestFinal, in MapPoint plane,
            double height, double trueSpeed)
        {
            _glide            = glide;
            _withEngine.Final = final;
            _rule             = _withEngine;
            PrepareSearch(endX, plane, height, trueSpeed);

            // Thrust makes up for any energy that is missing.  A plane too low for a glide doesn't climb for its circle.
            _mostEnergy = double.PositiveInfinity;
            _highest    = Max(height, _glide.EndHeight + final.Rise);
            _tries      = TryAll(AllCandidatesWithEngine(final.Length, shortestFinal, height)).GetEnumerator();
        }

        private void PrepareSearch(double endX, in MapPoint plane, double height, double trueSpeed)
        {
            _endX   = endX;
            _plane  = plane;
            _energy = _glide.Usable(height, trueSpeed, BEST_USE);
            _firstTurn.Plan(_glide, _plane, _energy, trueSpeed, BEST_USE);
            _bestCost = double.PositiveInfinity;
            HasPath   = false;

            double ahead = _endX - _plane.X;
            double lineLength = Max(Sqrt(ahead * ahead + _plane.Y * _plane.Y), 1);
            _other.Start(_endX, lineLength);
            IsTooHighForTheLine = _glide.Fit(_other, _energy, _other.Length) > PathWithoutEngine.MOST_USE;
        }

        /// <summary>
        ///     Makes the way straight in the path that was found, whatever use it needs.  Only for a search without an engine: with one it is
        ///     among the paths that are tried.
        /// </summary>
        /// <param name="height">Of the plane [m].</param>
        /// <returns>The plane was lined up for it when the search began.</returns>
        public bool TakeTheWayStraightIn(double height)
        {
            if (!IsLinedUp(height))
                return false;

            double usualFinal = FINAL_TIME * _glide.TrueGlideSpeed(_glide.EndHeight);
            double straightIn = Min(_endX - _plane.X, usualFinal);
            if (!Build(new PathCandidate { FinalLength = straightIn, IsLinedUp = true }))
                return false;

            HasPath = true;
            GlidePath replaced = _best;
            _best  = _other;
            _other = replaced;
            return true;
        }

        /// <summary>Does the search's work of one physics step.</summary>
        /// <returns>The search has ended.</returns>
        public bool ContinueSearch()
        {
            _pointsTried = 0;
            while (_tries != null && _pointsTried < POINTS_PER_STEP)
            {
                if (!_tries.MoveNext())
                    _tries = null;
            }

            return _tries == null;
        }

        public void StopSearch() => _tries = null;

        private IEnumerable<PathCandidate> TryAll(IEnumerable<PathCandidate> candidates)
        {
            foreach (PathCandidate candidate in candidates)
            {
                foreach (PathCandidate tried in TryShape(candidate))
                    yield return tried;
            }
        }

        /// <summary>
        ///     The candidates, the likely ones first.  Each has to be tried before the next is asked for: how good the best one is by
        ///     then decides which come next.
        /// </summary>
        private IEnumerable<PathCandidate> AllCandidates(double height)
        {
            double shorter = FirstTurn.ShorterSide(_plane.Course, Atan2(-_plane.Y, _endX - _plane.X));
            foreach (PathCandidate candidate in Candidates(shorter, 0))
                yield return candidate;

            if (!_rule.IsGood(_bestCost))
            {
                foreach (PathCandidate candidate in Candidates(-shorter, 0))
                    yield return candidate;
            }

            // where the circles overlap no line touches both: farther away they don't
            double reach = _energy / _glide.Loss(height, 0, BEST_USE);
            foreach (double share in _straightOn)
            {
                if (_rule.IsGood(_bestCost))
                    yield break;
                foreach (PathCandidate candidate in Candidates(shorter, share * reach))
                    yield return candidate;
                foreach (PathCandidate candidate in Candidates(-shorter, share * reach))
                    yield return candidate;
            }
        }

        /// <summary>
        ///     With an engine: all sides of both turns are tried, as only one of them is the shortest.  Without a round, a larger circle
        ///     only makes the path longer.  A path with rounds can be longer than one round less on a larger circle, so then all of them
        ///     are tried.
        /// </summary>
        private IEnumerable<PathCandidate> AllCandidatesWithEngine(double finalLength, double shortestFinal, double height)
        {
            if (IsLinedUp(height))
            {
                double straightIn = Min(_endX - _plane.X, finalLength);
                yield return new PathCandidate { FinalLength = straightIn, IsLinedUp = true };
            }

            foreach (double radius in _radii)
            {
                foreach (PathCandidate candidate in CandidatesWithEngine(finalLength, radius, 0))
                    yield return candidate;
                if (_rule.IsGood(_bestCost) && _roundsOfBest == 0)
                    break;
            }

            if (_rule.IsGood(_bestCost) && _best.Turned() < MOST_TO_TURN)
                yield break;

            // where the circles overlap no line touches both: farther away they don't
            double turnRadius = _glide.TurnRadius(height);
            foreach (double radii in _straightOnWithEngine)
            {
                foreach (PathCandidate candidate in CandidatesWithEngine(finalLength, 1, radii * turnRadius))
                    yield return candidate;
            }

            foreach (double final in new[] { finalLength, shortestFinal })
            {
                foreach (double side in _sides)
                    yield return new PathCandidate { FinalLength = final, FirstSide = side, HasThreeTurns = true };
            }

            foreach (PathCandidate candidate in CandidatesWithEngine(shortestFinal, 1, 0))
                yield return candidate;
        }

        /// <summary>The plane is before the end of the path, and needs little of the way there to get onto the line of the runway.</summary>
        private bool IsLinedUp(double height)
        {
            double toTheEnd = _endX - _plane.X;
            double shortestWay = SHORTEST_WAY_STRAIGHT_IN * _glide.TrueGlideSpeed(_glide.EndHeight);
            if (toTheEnd < shortestWay || Abs(_plane.Course) > PI / 2)
                return false;

            // two turns to come over to the line, and the one for the course
            double turnRadius = _glide.TurnRadius(height);
            if (Abs(_plane.Y) > turnRadius)
                return false;

            double wayForTheOffset = 2 * Sqrt(Abs(_plane.Y) * turnRadius);
            double wayForTheCourse = Abs(_plane.Course) * turnRadius;
            return wayForTheOffset + wayForTheCourse < SHARE_TO_LINE_UP * toTheEnd;
        }

        private static IEnumerable<PathCandidate> CandidatesWithEngine(double finalLength, double radiusShare, double straightOn)
        {
            foreach (double firstSide in _sides)
            {
                foreach (double side in _sides)
                {
                    yield return new PathCandidate
                    {
                        Side        = side,
                        FinalLength = finalLength,
                        RadiusShare = radiusShare,
                        FirstSide   = firstSide,
                        StraightOn  = straightOn
                    };
                }
            }
        }

        private IEnumerable<PathCandidate> Candidates(double firstSide, double straightOn)
        {
            double endSpeed = _glide.TrueGlideSpeed(_glide.EndHeight);
            foreach (double final in _finals)
            {
                foreach (double radius in _radii)
                {
                    var candidate = new PathCandidate
                    {
                        Side           = 1,
                        FinalLength    = final * FINAL_TIME * endSpeed,
                        IsFinalShort   = final < 1,
                        RadiusShare    = radius,
                        SmallestRadius = SMALLEST_RADIUS,
                        FirstSide      = firstSide,
                        StraightOn     = straightOn
                    };
                    yield return candidate;
                    candidate.Side = -1;
                    yield return candidate;
                    if (_bestCost < GOOD_ENOUGH)
                        yield break;
                }
            }
        }

        // ---- one candidate: each step of these enumerators has tried one path, and the search can stop there for this physics step ----

        /// <summary>One circle and final: without a round, with a dogleg, and with as many rounds as fit.</summary>
        private IEnumerable<PathCandidate> TryShape(PathCandidate candidate)
        {
            yield return Try(candidate);

            // the other candidates have the doglegs and rounds of a plane that is lined up or needs three turns
            double use = _useOfLastTry;
            if (use <= BEST_USE || candidate.IsLinedUp || candidate.HasThreeTurns)
                yield break;

            if (candidate.StraightOn <= 0)
            {
                foreach (PathCandidate tried in TryDogleg(candidate))
                    yield return tried;
            }

            IEnumerable<PathCandidate> rounds = _rule.TakesTheFewestRounds ? TryTheFewestRounds(candidate) : TryTheRoundsThatFit(candidate, use);
            foreach (PathCandidate tried in rounds)
                yield return tried;
        }

        /// <summary>One round more each time, until the plane gets down.</summary>
        private IEnumerable<PathCandidate> TryTheFewestRounds(PathCandidate candidate)
        {
            candidate.SmallestRadius = SMALLEST_RADIUS;
            do
            {
                candidate.Rounds++;
                yield return Try(candidate);
            } while (_useOfLastTry > BEST_USE && candidate.Rounds < MOST_ROUNDS);
        }

        /// <param name="candidate"></param>
        /// <param name="use">What it needs without a round.</param>
        private IEnumerable<PathCandidate> TryTheRoundsThatFit(PathCandidate candidate, double use)
        {
            candidate.Rounds = 1;
            yield return Try(candidate);
            double useWithRound = _useOfLastTry;
            if (useWithRound <= BEST_USE)
                yield break;

            double perRound = Max(use - useWithRound, 1e-3);
            candidate.Rounds = (int)Min(1 + (useWithRound - BEST_USE) / perRound, MOST_ROUNDS);
            yield return Try(candidate);
            candidate.Rounds++;
            yield return Try(candidate);
        }

        private IEnumerable<PathCandidate> TryDogleg(PathCandidate candidate)
        {
            double line = _lineLength;
            if (line < ROOM_FOR_DOGLEG * _glide.TurnRadius(_glide.EndHeight))
                yield break;

            // the side the plane points to already comes first
            double toTheEnd = Atan2(-_plane.Y, _endX - _plane.X);
            double side = ClampPi(_plane.Course - toTheEnd) >= 0 ? 1 : -1;
            foreach (PathCandidate tried in TryDogleg(candidate, side, line))
                yield return tried;
            if (_rule.IsGood(_bestCost))
                yield break;
            foreach (PathCandidate tried in TryDogleg(candidate, -side, line))
                yield return tried;
        }

        private IEnumerable<PathCandidate> TryDogleg(PathCandidate candidate, double side, double line)
        {
            double tooNear = 0;
            double tooFar = WIDEST_DOGLEG * line;
            for (int i = 0; i < 6; i++)
            {
                double offset = 0.5 * (tooNear + tooFar);
                candidate.Dogleg = side * offset;
                yield return Try(candidate);
                if (Abs(_useOfLastTry - BEST_USE) < GOOD_ENOUGH)
                    yield break;
                if (_useOfLastTry > BEST_USE)
                    tooNear = offset;
                else
                    tooFar = offset;
            }
        }

        /// <summary>Builds the path of a candidate and keeps it if it is the best.  See <see cref="_useOfLastTry" />.</summary>
        private PathCandidate Try(in PathCandidate candidate)
        {
            _useOfLastTry = double.NegativeInfinity;
            bool isBuilt = Build(candidate);
            _pointsTried += _other.Count;
            if (!isBuilt)
                return candidate;

            double use = _glide.Fit(_other, _energy, _other.Length);
            _useOfLastTry = use;
            double cost = _rule.Cost(candidate, use, _other.Length);
            if (cost >= _bestCost)
                return candidate;

            _bestCost     = cost;
            _roundsOfBest = candidate.Rounds;
            Use           = use;
            HasPath       = true;
            GlidePath replaced = _best;
            _best  = _other;
            _other = replaced;
            return candidate;
        }

        // ---- the path of a candidate, from its end ----

        private bool Build(in PathCandidate candidate)
        {
            _rule.StartTheFinal(_other, _endX, candidate.FinalLength);
            if (candidate.IsLinedUp)
                return AddWayStraightIn();
            if (candidate.HasThreeTurns)
                return AddThreeTurns(candidate.FirstSide);

            _firstTurn.Side = candidate.FirstSide;
            if (candidate.StraightOn > 0)
            {
                PlanStraightOn(candidate);
                return AddCircle(candidate, _cornerTurn) && AddWayFrom(_cornerTurn) && AddFirstLeg(0);
            }

            if (candidate.Dogleg == 0)
                return AddCircle(candidate, _firstTurn) && AddWayFrom(_firstTurn);

            if (!PlanCorner(candidate.Dogleg, out double firstChange))
                return false;
            return AddCircle(candidate, _cornerTurn) && AddWayFrom(_cornerTurn) && AddFirstLeg(firstChange);
        }

        /// <summary>From beside the plane to the start of the final, on the line of the runway.</summary>
        private bool AddWayStraightIn()
        {
            double beforeTheFinal = _endX - _plane.X - _other.FinalLength;
            if (beforeTheFinal > 0)
                _other.AddLine(beforeTheFinal, 0);
            return !_other.IsFull;
        }

        /// <summary>The plane is the highest and the fastest now, so it can fly all of them with the radius of the first one.</summary>
        private bool AddThreeTurns(double side)
        {
            if (!_threeTurns.Plan(_plane, _other.X, _firstTurn.RadiusAtTheStart, side))
                return false;
            _threeTurns.AddTo(_other);
            return !_other.IsFull;
        }

        /// <summary>Goes back round the circle until the line that touches it there comes from the end of a turn.</summary>
        private bool AddCircle(in PathCandidate candidate, FirstTurn turn)
        {
            double use = BEST_USE;
            double energy = _other.EnergyNeeded(_glide, use, _other.Length);
            double height = _glide.HeightOf(energy, use, _glide.EndHeight);
            double leastAngle = TAU * candidate.Rounds;
            double angle = 0;
            double beside = BesideTheLine(turn, out _);
            double change = turn.ChangeTo(_other.Course);
            while (angle < leastAngle + TAU + 0.1 && energy < _mostEnergy && !_other.IsFull)
            {
                double heightHere = Min(height, _highest);
                double radius = Max(candidate.RadiusShare * _glide.TurnRadius(heightHere), candidate.SmallestRadius);
                double step = Min(ARC_STEP, ARC_STEP_ANGLE * radius);
                double curvature = candidate.Side / radius;
                _other.AddStep(step, curvature);

                double besideNow = BesideTheLine(turn, out double before);
                double changeNow = turn.ChangeTo(_other.Course);

                // where the first turn changes from one side to the other, the line jumps
                bool isAJump = Abs(changeNow - change) > PI;
                bool crosses = beside * besideNow <= 0 && !isAJump;
                if (angle >= leastAngle && crosses && before > 0)
                {
                    double share = Abs(beside) / Max(Abs(beside) + Abs(besideNow), 1e-9);
                    _other.RemoveStep();
                    _other.AddStep(share * step, curvature);
                    _other.EndCircle();
                    return true;
                }

                beside =  besideNow;
                change =  changeNow;
                angle  += step / radius;
                energy += _glide.Loss(height, curvature, use) * step;
                height =  _glide.HeightOf(energy, use, height);
            }

            return false;
        }

        /// <summary>How far the end of a turn is to the right of the line that touches the circle here [m].</summary>
        /// <param name="turn"></param>
        /// <param name="before">How far it is before the circle [m].</param>
        private double BesideTheLine(FirstTurn turn, out double before)
        {
            double course = _other.Course;
            MapPoint end = turn.After(turn.ChangeTo(course));
            before = Cos(course) * (_other.X - end.X) + Sin(course) * (_other.Y - end.Y);
            return Cos(course) * (end.Y - _other.Y) - Sin(course) * (end.X - _other.X);
        }

        /// <summary>The line to the circle, and the turn before it.</summary>
        private bool AddWayFrom(FirstTurn turn)
        {
            double change = turn.ChangeTo(_other.Course);
            MapPoint end = turn.After(change);
            double acrossX = _other.X - end.X;
            double acrossY = _other.Y - end.Y;
            _lineLength = Sqrt(acrossX * acrossX + acrossY * acrossY);
            if (_lineLength > 1)
                _other.AddLine(_lineLength, Atan2(acrossY, acrossX));
            turn.AddTo(_other, change);
            return !_other.IsFull;
        }

        /// <summary>Puts the corner of a dogleg beside the middle of the way, and plans the turn there.</summary>
        private bool PlanCorner(double offset, out double firstChange)
        {
            double ahead = _endX - _other.FinalLength - _plane.X;
            double aside = -_plane.Y;
            double course = Atan2(aside, ahead);
            double halfway = 0.5 * Sqrt(ahead * ahead + aside * aside);
            _corner.X = _plane.X + halfway * Cos(course) - offset * Sin(course);
            _corner.Y = _plane.Y + halfway * Sin(course) + offset * Cos(course);

            // the first turn ends on the line to the corner
            _firstTurn.Side = FirstTurn.ShorterSide(_plane.Course, Atan2(_corner.Y - _plane.Y, _corner.X - _plane.X));
            _corner.Course = Atan2(_corner.Y - _plane.Y, _corner.X - _plane.X);
            for (int i = 0; i < 8; i++)
            {
                MapPoint end = _firstTurn.After(_firstTurn.ChangeTo(_corner.Course));
                _corner.Course = Atan2(_corner.Y - end.Y, _corner.X - end.X);
            }

            firstChange = _firstTurn.ChangeTo(_corner.Course);
            MapPoint start = _firstTurn.After(firstChange);
            double length = Cos(_corner.Course) * (_corner.X - start.X) + Sin(_corner.Course) * (_corner.Y - start.Y);
            double miss = Cos(_corner.Course) * (_corner.Y - start.Y) - Sin(_corner.Course) * (_corner.X - start.X);
            if (length <= 0 || Abs(miss) > 0.02 * length)
                return false;

            _cornerTurn.Side = FirstTurn.ShorterSide(_corner.Course, course);
            PlanCornerTurn(_firstTurn.EnergyAfter(firstChange), length);
            return true;
        }

        private void PlanStraightOn(in PathCandidate candidate)
        {
            _corner.X        = _plane.X + candidate.StraightOn * Cos(_plane.Course);
            _corner.Y        = _plane.Y + candidate.StraightOn * Sin(_plane.Course);
            _corner.Course   = _plane.Course;
            _cornerTurn.Side = candidate.FirstSide;
            PlanCornerTurn(_energy, candidate.StraightOn);
        }

        /// <param name="energy">At the start of the line to the corner [m].</param>
        /// <param name="length">Of that line [m].</param>
        private void PlanCornerTurn(double energy, double length)
        {
            double height = _glide.HeightOf(energy, BEST_USE, 10000);
            for (double left = length; left > 0; left -= CORNER_STEP)
            {
                energy = Max(energy - _glide.Loss(height, 0, BEST_USE) * Min(CORNER_STEP, left), _glide.AtTheEnd);
                height = _glide.HeightOf(energy, BEST_USE, height);
            }

            _cornerTurn.Plan(_glide, _corner, energy, _glide.TrueGlideSpeed(height), BEST_USE);
        }

        private bool AddFirstLeg(double firstChange)
        {
            MapPoint start = _firstTurn.After(firstChange);
            double acrossX = _corner.X - start.X;
            double acrossY = _corner.Y - start.Y;
            _other.AddLine(Sqrt(acrossX * acrossX + acrossY * acrossY), _corner.Course);
            _firstTurn.AddTo(_other, firstChange);
            return !_other.IsFull;
        }
    }
}
