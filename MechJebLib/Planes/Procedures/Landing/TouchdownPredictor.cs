/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>Where a plane is on its way down to a runway.</summary>
    public struct FinalState
    {
        /// <summary>From the start of the runway [m].</summary>
        public double Along;

        /// <summary>Of the centre of mass [m].</summary>
        public double Height;

        /// <summary>True airspeed [m/s].</summary>
        public double Speed;

        /// <summary>[m/s]</summary>
        public double Sink;

        /// <summary>
        ///     How far the airbrakes are open: 0 when shut, 1 when open.  They take seconds to shut in the flare.  Who predicts from a
        ///     flight without an engine sets it from the measured position.  With an engine they stay shut, and it isn't used.
        /// </summary>
        public double AirbrakePosition;
    }

    /// <summary>The last straight way down that a plane flies, and how it is set for the touchdown.</summary>
    public struct FinalShape
    {
        /// <summary>Where the flare or the pull-out begins: from the start of the runway, and the height of the centre of mass [m].</summary>
        public double EndAlong, EndHeight;

        /// <summary>How steeply the way goes down [rad].</summary>
        public double Slope;

        /// <summary>The equivalent airspeed at the end [m/s].</summary>
        public double EndSpeed;

        /// <summary>
        ///     With an engine: the equivalent airspeed that it holds higher up, and slows down from to the one of the end: see
        ///     <see cref="SpeedsWithEngine.OnTheFinal(double,double,double)" /> [m/s].
        /// </summary>
        public double ApproachSpeed;

        /// <summary>For the touchdown.  Without an engine the airbrakes also open for the aim, whatever this says.</summary>
        public Deployment Deployment;

        /// <summary>Its thrust holds the speed down to the end, and the one of the touchdown in the flare.</summary>
        public bool HasEngine;

        /// <summary>
        ///     The equivalent airspeed to touch down with [m/s].  Below it the thrust comes back in the flare; without an engine the
        ///     airbrakes slow the plane down to it.
        /// </summary>
        public double TouchdownSpeed;

        /// <summary>
        ///     The lowest equivalent airspeed at which this touchdown can carry the plane, with as much of the elevator as it may use
        ///     [m/s].  0: the stall speed of the table.
        /// </summary>
        public double StallSpeed;
    }

    /// <summary>How a landing will end.</summary>
    public readonly struct TouchdownPrediction
    {
        /// <summary>
        ///     The runway has to go on past the predicted stop for as far as the plane gets in this time at its touchdown speed [s].  A
        ///     bounce off the runway costs about 2.2 s before the brakes are on, and the prediction can't know of one.  Without a bounce
        ///     planes that brake as hard as they may stop up to 0.8 s later than predicted, in stock air and with FAR.
        /// </summary>
        private const double TIME_TO_SPARE = 2.5;

        /// <summary>Where the wheels touch, from the start of the runway [m].</summary>
        public readonly double Along;

        /// <summary>True airspeed at the touchdown [m/s].</summary>
        public readonly double Speed;

        /// <summary>
        ///     Where the plane stops with the brakes as hard as they may go, from the start of the runway [m].  Infinity without brakes.
        ///     With more room it brakes more gently and stops later: see <see cref="Rollout.LengthToStop" />.
        /// </summary>
        public readonly double StopsAt;

        /// <summary>The plane is slower than its stall speed before the wheels touch.</summary>
        public readonly bool Stalls;

        /// <summary>
        ///     False when the plane comes to the end of its final much too fast, floats far past the aim, touches down with its airbrakes
        ///     fully open for the aim, or stalls: the others are only a guess then.  Also when no end of the landing was found: they
        ///     aren't numbers then.
        /// </summary>
        public readonly bool IsReliable;

        public TouchdownPrediction(double along, double speed, double stopsAt, bool stalls, bool isReliable)
        {
            Along      = along;
            Speed      = speed;
            StopsAt    = stopsAt;
            Stalls     = stalls;
            IsReliable = isReliable;
        }

        /// <summary>No end of the landing was found.</summary>
        public static readonly TouchdownPrediction None =
            new TouchdownPrediction(double.NaN, double.NaN, double.NaN, false, false);

        /// <summary>False for <see cref="None" />.</summary>
        public bool HasAnEnd => !double.IsNaN(Along);

        /// <summary>With the margin that such a prediction needs.</summary>
        /// <param name="runwayLength">[m]</param>
        public bool StopsOn(double runwayLength) => StopsAt + StopMargin(Speed) <= runwayLength;

        /// <summary>How far the runway has to go on past the predicted stop [m].</summary>
        /// <param name="touchdownSpeed">Over the ground [m/s].</param>
        public static double StopMargin(double touchdownSpeed) => TIME_TO_SPARE * touchdownSpeed;
    }

    /// <summary>
    ///     Says where a plane touches down, how fast, and where it stops: it follows the final and the flare in small steps, with the
    ///     laws that the landing flies by.  It looks along the runway only.  It doesn't predict how hard the touchdown is.
    ///     With an engine it takes any thrust that the plane needs as given, at once and without a limit: a plane that is too slow
    ///     or too low gets back to its speed and its path here, whatever its engine can do.  Look at that apart.
    /// </summary>
    public sealed class TouchdownPredictor
    {
        /// <summary>Between two steps of the way down [s].</summary>
        private const double STEP = 0.05;

        /// <summary>What the gear adds to the drag once it is down, as a share of the rest.  Measured: 0.05 to 0.12.</summary>
        public const double GEAR_DRAG = 0.1;

        /// <summary>Without an engine the gear goes down this long before the end of the final [s].</summary>
        public const double GEAR_TIME = 10;

        /// <summary>A plane that has to pull out from higher than this dives, and doesn't glide [m].</summary>
        private const double HIGHEST_PULL_OUT = 1000;

        /// <summary>The plane pulls a little more than it has to.</summary>
        private const double SHARE_OF_ALLOWED_SINK = 0.9;

        /// <summary>How hard the plane bends its path on the final, up or down [g].</summary>
        private const double BENDING_LOAD = 0.3;

        /// <summary>In the plan of a glide: a plane that sinks faster than this share of its speed still pulls out.</summary>
        private const double STEEP_SINK = 0.1;

        /// <summary>Without an engine the plane doesn't get slower than this on the final, over the planned speed and over the stall.</summary>
        private const double SLOWEST_OVER_PLANNED = 0.95;
        private const double SLOWEST_OVER_STALL   = 1.4;

        /// <summary>This long before the end of the final the plane keeps its angle [s].</summary>
        public const double ANGLE_KEPT_TIME = 3;

        /// <summary>No final takes longer: what is still in the air then has no end that can be found [s].</summary>
        private const double LONGEST = 300;

        /// <summary>Slower than this share of its stall speed a plane falls more than it flies.</summary>
        private const double SLOWEST_THAT_FLIES = 0.3;

        /// <summary>
        ///     Faster than this at the end of its final, over the planned speed, a plane has a fifth more energy than planned to lose
        ///     above the runway.  How far it floats then depends on small things.
        /// </summary>
        private const double FASTEST_OVER_PLANNED = 1.1;

        /// <summary>
        ///     A plane without an engine that touches down farther than this past the aim has floated just above the runway: there a metre
        ///     of height is more than a hundred metres of runway [m].
        /// </summary>
        private const double LONGEST_FLOAT = 1000;

        /// <summary>
        ///     Where to touch down: a share of the runway past its start, between two distances.  A plane that aims nearer than that may
        ///     touch the ground before the runway [m].
        /// </summary>
        private const double AIM_SHARE    = 0.15;
        private const double NEAREST_AIM  = 100;
        private const double FARTHEST_AIM = 400;

        /// <summary>Of a final without an engine [rad].</summary>
        public static readonly double SteepestFinal   = Deg2Rad(40);
        public static readonly double ShallowestFinal = Deg2Rad(1);

        /// <summary>The airbrakes, which take a moment to turn.</summary>
        private readonly TwoPositionBrakes _brakes = new TwoPositionBrakes();

        private readonly Runway     _runway;
        private readonly GlideTable _table;

        /// <param name="runway"></param>
        /// <param name="table">Filled in and prepared, for the plane as it will land.</param>
        public TouchdownPredictor(Runway runway, GlideTable table)
        {
            _runway = runway;
            _table  = table;
        }

        /// <summary>
        ///     Where the wheels should touch, from the start of the runway [m].  With an engine the plane may come nearer to the start of a
        ///     short runway.
        /// </summary>
        public double Aim => Clamp(AIM_SHARE * _runway.Length, NEAREST_AIM, FARTHEST_AIM);

        /// <summary>The one with flaps is for all of them out.</summary>
        private GlideTable TableFor(Deployment deployment) => deployment.Flaps == FlapPosition.OUT ? _table.WithFlaps! : _table;

        /// <summary>Flies the rest of the final and the flare from where the plane is, and brakes.</summary>
        public TouchdownPrediction From(in FinalState start, in FinalShape shape, in Undercarriage wheels) =>
            Fly(start, shape, wheels, false);

        /// <summary>How hard the plane may pull out of its final [m/s²].</summary>
        private double HardestPull(in FinalShape shape)
        {
            GlideTable table = TableFor(shape.Deployment);
            return Flare.PullOut(table.HighestLoad(shape.EndHeight, shape.EndSpeed), table.Gravity);
        }

        /// <summary>
        ///     How hard it pulls in flight [m/s²].  It flies along a share of the allowed sink, and that takes the square of that share.
        /// </summary>
        private double FlownPull(in FinalShape shape) => SHARE_OF_ALLOWED_SINK * SHARE_OF_ALLOWED_SINK * HardestPull(shape);

        /// <param name="start"></param>
        /// <param name="shape"></param>
        /// <param name="wheels"></param>
        /// <param name="isThePlan">
        ///     Of a glide, before it is flown: <see cref="LoadOfThePlan" /> leaves speed in reserve, and so do the airbrakes, which stay
        ///     shut in its flare.  They open in the one that is flown when the plane is too fast for the aim.
        /// </param>
        private TouchdownPrediction Fly(in FinalState start, in FinalShape shape, in Undercarriage wheels, bool isThePlan)
        {
            GlideTable table = TableFor(shape.Deployment);
            double pullOut = HardestPull(shape);
            double slope = SafeAsin(start.Sink / Max(start.Speed, 1));
            _brakes.StartFrom(start.AirbrakePosition);

            FinalState now = start;
            bool isFlaring = false;
            bool stalls = false;
            bool isMuchTooFast = false;
            double time = 0;
            double wheelHeight = WheelHeight(now, wheels);
            while (wheelHeight > 0)
            {
                double equivalentSpeed = table.EquivalentSpeed(now.Height, now.Speed);
                bool flies = equivalentSpeed > SLOWEST_THAT_FLIES * table.StallSpeed(now.Height);
                if (!flies || time > LONGEST)
                    return TouchdownPrediction.None;

                // so near to the end the direction says nothing any more
                double toTheEnd = shape.EndAlong - now.Along;
                if (toTheEnd > ANGLE_KEPT_TIME * now.Speed)
                    slope = SlopeToTheEnd(now, shape, toTheEnd);

                // one that was too low flew level up to here
                if (shape.HasEngine && toTheEnd < 0)
                    slope = shape.Slope;

                double groundRise = GroundRise(now);
                if (!isFlaring && MustFlare(now, shape, wheelHeight, groundRise, pullOut))
                {
                    isFlaring     = true;
                    isMuchTooFast = equivalentSpeed > FASTEST_OVER_PLANNED * shape.EndSpeed;
                }

                if (isFlaring)
                    StepOfTheFlare(table, shape, wheelHeight, groundRise, pullOut, isThePlan, ref now);
                else
                    StepOfTheFinal(table, shape, slope, wheelHeight, ref now);

                now.Along   += Sqrt(Max(now.Speed * now.Speed - now.Sink * now.Sink, 0)) * STEP;
                now.Height  -= now.Sink * STEP;
                stalls      |= HighestLoad(table, shape, now) < 1;
                wheelHeight =  WheelHeight(now, wheels);
                time        += STEP;
            }

            double toStop = Rollout.LengthToStop(now.Speed, now.Height, _runway.Slope, table, wheels);
            double stopsAt = now.Along + toStop;
            bool floatsFar = !shape.HasEngine && now.Along - Aim > LONGEST_FLOAT;

            // with the airbrakes fully open to the end there is nothing left that brings the speed down to the planned one
            bool hasNoBrakesLeft = !shape.HasEngine && _brakes.Position >= 1;
            bool isReliable = !isMuchTooFast && !floatsFar && !hasNoBrakesLeft && !stalls;
            return new TouchdownPrediction(now.Along, now.Speed, stopsAt, stalls, isReliable);
        }

        /// <summary>The largest load factor that the plane can have.</summary>
        private static double HighestLoad(GlideTable table, in FinalShape shape, in FinalState now)
        {
            double equivalentSpeed = table.EquivalentSpeed(now.Height, now.Speed);
            if (shape.StallSpeed <= 0)
                return table.HighestLoad(now.Height, equivalentSpeed);

            double overTheStall = equivalentSpeed / shape.StallSpeed;
            return overTheStall * overTheStall;
        }

        private double WheelHeight(in FinalState now, in Undercarriage wheels) =>
            now.Height - _runway.SurfaceHeight(now.Along) - wheels.StandingHeight;

        /// <summary>How fast the runway comes up below the plane [m/s].  Past its end the ground is taken as level.</summary>
        private double GroundRise(in FinalState now)
        {
            bool isPastTheEnd = now.Along > _runway.Length;
            return isPastTheEnd ? 0 : now.Speed * _runway.SlopeAt(now.Along);
        }

        /// <summary>The plane aims at the end of the final, as steeply as it may [rad].</summary>
        private static double SlopeToTheEnd(in FinalState now, in FinalShape shape, double toTheEnd)
        {
            double slope = Atan2(now.Height - shape.EndHeight, toTheEnd);
            double steepest = shape.HasEngine ? shape.Slope + SpeedsWithEngine.SteepestCorrection : SteepestFinal;
            double shallowest = shape.HasEngine ? 0 : ShallowestFinal;
            return Clamp(slope, shallowest, steepest);
        }

        private static bool MustFlare(in FinalState now, in FinalShape shape, double wheelHeight, double groundRise, double pullOut)
        {
            double sink = now.Sink + groundRise;
            if (shape.HasEngine)
                return sink > Flare.AllowedSink(wheelHeight, sink);
            return sink > Flare.AllowedSinkWithoutEngine(wheelHeight, 0, pullOut);
        }

        private void StepOfTheFinal(GlideTable table, in FinalShape shape, double slope, double wheelHeight, ref FinalState now)
        {
            double equivalentSpeed = table.EquivalentSpeed(now.Height, now.Speed);
            double highestLoad = HighestLoad(table, shape, now);
            bool gearIsDown = shape.HasEngine || shape.EndAlong - now.Along < GEAR_TIME * now.Speed;
            double gearDrag = gearIsDown ? GEAR_DRAG : 0;
            double loss = (1 + gearDrag) * table.DragOverWeight(now.Height, equivalentSpeed, Min(Cos(slope), highestLoad));
            bool isTooFast = equivalentSpeed > shape.EndSpeed;
            if (isTooFast && !shape.HasEngine)
                loss += table.BrakesOverWeight(now.Height, equivalentSpeed);

            // they are on their way out or in when the pull-out begins
            _brakes.Follow(isTooFast ? 1 : 0, false);
            _brakes.Turn(STEP);

            // without an engine it leaves the line when it gets too slow, and dives to get its speed back
            double slowest = SlowestOnFinal(shape.EndSpeed, table.StallSpeed(now.Height));
            if (equivalentSpeed < slowest && !shape.HasEngine)
            {
                double missing = table.TrueSpeed(now.Height, slowest) - now.Speed;
                double dive = SafeAsin(loss + PathLoops.ClosingAcceleration(missing, table.Gravity));
                slope = Clamp(dive, ShallowestFinal, SteepestFinal);
            }

            double angle = BendTowards(slope, now, table.Gravity, highestLoad);
            double withoutThrust = Sin(angle) - loss;
            double acceleration = shape.HasEngine ? Max(withoutThrust, AccelerationHeld(table, shape, wheelHeight, now)) : withoutThrust;
            now.Speed += acceleration * table.Gravity * STEP;
            now.Sink  =  now.Speed * Sin(angle);
        }

        /// <summary>
        ///     With an engine: how the thrust brings the speed to the one that is held [g].  A plane that is too fast slows down no
        ///     faster than this, as the thrust makes up for a part of its drag.
        /// </summary>
        private static double AccelerationHeld(GlideTable table, in FinalShape shape, double wheelHeight, in FinalState now)
        {
            double held = SpeedsWithEngine.OnTheFinal(wheelHeight, shape.ApproachSpeed, shape.EndSpeed);
            return PathLoops.ClosingAcceleration(table.TrueSpeed(now.Height, held) - now.Speed, table.Gravity);
        }

        /// <summary>
        ///     The equivalent airspeed below which a plane without an engine leaves its final to get faster.  A draggy one comes in fast
        ///     because its pull-out costs much speed: much slower than planned it can't stop its sink [m/s].
        /// </summary>
        /// <param name="planned">Equivalent airspeed [m/s].</param>
        /// <param name="stallSpeed">Equivalent airspeed [m/s].</param>
        public static double SlowestOnFinal(double planned, double stallSpeed)
        {
            double forThePullOut = SLOWEST_OVER_PLANNED * planned;
            double overTheStall = Min(SLOWEST_OVER_STALL * stallSpeed, planned);
            return Max(forThePullOut, overTheStall);
        }

        /// <summary>
        ///     The angle of the path after a step [rad].  The plane takes a moment to get to another one, and falls to a steeper one when
        ///     its wings don't carry it.
        /// </summary>
        private static double BendTowards(double slope, in FinalState now, double gravity, double highestLoad)
        {
            double present = SafeAsin(now.Sink / now.Speed);
            double loadToSpare = Min(BENDING_LOAD, highestLoad - Cos(present));
            double turnOfOneG = gravity * STEP / now.Speed;
            double mostSteeper = BENDING_LOAD * turnOfOneG;
            double mostShallower = loadToSpare * turnOfOneG;
            return present + Max(Min(slope - present, mostSteeper), -mostShallower);
        }

        private void StepOfTheFlare(GlideTable table, in FinalShape shape, double wheelHeight, double groundRise, double pullOut,
            bool isThePlan, ref FinalState now)
        {
            double equivalentSpeed = table.EquivalentSpeed(now.Height, now.Speed);
            double sink = now.Sink + groundRise;
            double allowed = shape.HasEngine
                ? Flare.AllowedSink(wheelHeight, sink)
                : SHARE_OF_ALLOWED_SINK * Flare.AllowedSinkWithoutEngine(wheelHeight, sink, pullOut);
            double newSink = allowed - groundRise;
            double load = isThePlan
                ? LoadOfThePlan(sink, now.Speed, pullOut, table.Gravity)
                : LoadThatIsFlown(now.Sink, newSink, FlownPull(shape), table.Gravity);

            // too slow for the wings to carry the plane: it falls faster and faster
            double highestLoad = HighestLoad(table, shape, now);
            bool isStalled = highestLoad < 1;
            if (isStalled)
            {
                newSink = Min(now.Sink + (1 - highestLoad) * table.Gravity * STEP, now.Speed);
                load    = highestLoad;
            }

            double loss = (1 + GEAR_DRAG) * table.DragOverWeight(now.Height, equivalentSpeed, load);
            double brakes = table.BrakesOverWeight(now.Height, equivalentSpeed);
            if (shape.Deployment.BrakesOpen)
            {
                loss += brakes;
            }
            else if (!shape.HasEngine && !isThePlan)
            {
                _brakes.Follow(BrakesForTheAim(table, now, Aim - now.Along, shape.TouchdownSpeed, loss), false);
                _brakes.Turn(STEP);
                loss += _brakes.Position * brakes;
            }

            now.Sink  =  newSink;
            now.Speed += (now.Sink / now.Speed - loss) * table.Gravity * STEP;
            if (shape.HasEngine)
                now.Speed = Max(now.Speed, table.TrueSpeed(now.Height, shape.TouchdownSpeed));
        }

        /// <summary>The wings carry the weight, and bend the path to the new sink.  They don't pull harder than the landing does.</summary>
        private static double LoadThatIsFlown(double sink, double newSink, double flownPull, double gravity)
        {
            double bending = Clamp((sink - newSink) / STEP, 0, flownPull);
            return 1 + bending / gravity;
        }

        /// <summary>
        ///     The hardest pull as long as the plane comes down steeply.  That leaves speed in reserve: with the flown one a draggy plane
        ///     touches down hard.
        /// </summary>
        private static double LoadOfThePlan(double sink, double speed, double hardestPull, double gravity)
        {
            bool isSteep = sink > STEEP_SINK * speed;
            return isSteep ? 1 + hardestPull / gravity : 1;
        }

        /// <summary>The share of the airbrakes that brings the speed down to that of the touchdown at the aim, 0..1.</summary>
        /// <param name="table"></param>
        /// <param name="now"></param>
        /// <param name="toTheAim">[m]</param>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        /// <param name="loss">What the plane loses with them shut, over its weight.</param>
        public static double BrakesForTheAim(GlideTable table, in FinalState now, double toTheAim, double touchdownSpeed, double loss)
        {
            const double SHORTEST = 50;

            double effect = table.BrakesOverWeight(now.Height, table.EquivalentSpeed(now.Height, now.Speed));
            if (effect <= 0)
                return 0;

            double left = Max(toTheAim, SHORTEST);
            double touchdown = table.TrueSpeed(now.Height, touchdownSpeed);
            double slowingDown = (now.Speed * now.Speed - touchdown * touchdown) / (2 * table.Gravity * left);
            double wantedLoss = slowingDown + now.Sink / now.Speed;
            return Clamp01((wantedLoss - loss) / effect);
        }

        /// <summary>
        ///     Finds the speed on the final of a plane without an engine and the place where its pull-out begins, so that it is at the
        ///     aim with the speed of a touchdown.  One with much drag has to come in fast.
        /// </summary>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        /// <param name="deployment">For the touchdown.</param>
        /// <param name="wheels"></param>
        /// <param name="isTooSteep">
        ///     The plane stalls before it is level, it would dive, or no end of the landing was found: it can't land without an engine.
        /// </param>
        public FinalShape PullOutFor(double touchdownSpeed, Deployment deployment, in Undercarriage wheels, out bool isTooSteep)
        {
            // of the speed on the final over the stall speed
            const double SLOWEST       = 1.45;
            const double FASTEST       = 3;
            const double STEP_OF_SHARE = 0.05;

            double ground = _runway.HeightAt(Aim) + wheels.StandingHeight;
            double stallSpeed = TableFor(deployment).StallSpeed(ground);

            // the flaps go out near the end of the final: until then the plane needs the speed of one without them
            double share = SLOWEST * _table.StallSpeed(ground) / stallSpeed;

            // the first one only finds how far the pull-out goes
            FinalShape shape = PullOutAt(share * stallSpeed, touchdownSpeed, deployment, wheels, Aim, out _);
            shape = PullOutAt(share * stallSpeed, touchdownSpeed, deployment, wheels, shape.EndAlong, out TouchdownPrediction touchdown);
            double endSpeed = _table.EquivalentSpeed(ground, touchdown.Speed);
            while ((endSpeed < touchdownSpeed || !IsFlownToTheEnd(touchdown)) && share + STEP_OF_SHARE < FASTEST)
            {
                share += STEP_OF_SHARE;
                FinalShape faster = PullOutAt(share * stallSpeed, touchdownSpeed, deployment, wheels, shape.EndAlong, out TouchdownPrediction next);
                double fasterEnd = _table.EquivalentSpeed(ground, next.Speed);

                // a steep glide at a high speed needs a pull-out that loses more than the speed gives
                bool isNoBetter = !next.HasAnEnd || fasterEnd <= endSpeed;
                if (isNoBetter && IsFlownToTheEnd(touchdown))
                    break;
                shape     = faster;
                touchdown = next;
                endSpeed  = fasterEnd;
            }

            isTooSteep = !IsFlownToTheEnd(touchdown) || shape.EndHeight - ground > HIGHEST_PULL_OUT;
            return shape;
        }

        private static bool IsFlownToTheEnd(in TouchdownPrediction touchdown) => touchdown.HasAnEnd && !touchdown.Stalls;

        /// <summary>The pull-out from a speed on the final.</summary>
        /// <param name="speed">An equivalent airspeed [m/s].</param>
        /// <param name="touchdownSpeed">The one to come to, an equivalent airspeed [m/s].</param>
        /// <param name="deployment"></param>
        /// <param name="wheels"></param>
        /// <param name="endAlong">About where it begins, from the start of the runway [m].</param>
        /// <param name="touchdown"></param>
        private FinalShape PullOutAt(double speed, double touchdownSpeed, Deployment deployment, in Undercarriage wheels,
            double endAlong, out TouchdownPrediction touchdown)
        {
            const double TIME_TO_ACT = 1;

            GlideTable table = TableFor(deployment);
            double ground = _runway.HeightAt(Aim) + wheels.StandingHeight;
            double trueSpeed = table.TrueSpeed(ground, speed);
            double slope = SlopeOfGlide(table, ground, speed);
            double sink = trueSpeed * Sin(slope);
            double pullOut = Flare.PullOut(table.HighestLoad(ground, speed), table.Gravity);

            double height = 0;
            while (Flare.AllowedSinkWithoutEngine(height, 0, pullOut) < sink && height < HIGHEST_PULL_OUT)
                height += 1;

            // the lift comes late, so the pull-out has to begin a little earlier
            height += TIME_TO_ACT * sink;

            var shape = new FinalShape
            {
                EndAlong   = endAlong,
                EndHeight  = ground + height,
                Slope      = slope,
                EndSpeed   = speed,
                Deployment = deployment,
                HasEngine  = false,

                TouchdownSpeed = touchdownSpeed
            };
            var start = new FinalState { Along = shape.EndAlong, Height = shape.EndHeight, Speed = trueSpeed, Sink = sink };

            touchdown = Fly(start, shape, wheels, true);
            if (touchdown.HasAnEnd)
                shape.EndAlong += Aim - touchdown.Along;
            return shape;
        }

        /// <summary>How steeply the plane glides at a steady speed, with as much of the brakes as is planned with.</summary>
        private static double SlopeOfGlide(GlideTable table, double height, double speed)
        {
            double brakes = GlideEnergy.PLANNED_BRAKES * table.BrakesOverWeight(height, speed);

            // on a steep way down the wings carry less than the weight
            double levelLoss = table.DragOverWeight(height, speed, 1);
            double levelAngle = Min(SafeAsin(levelLoss + brakes), SteepestFinal);
            double loss = table.DragOverWeight(height, speed, Cos(levelAngle));
            return Min(SafeAsin(loss + brakes), SteepestFinal);
        }
    }
}
