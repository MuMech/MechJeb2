/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using kOS.Safe.Encapsulation;
using kOS.Safe.Utilities;
using MechJebLib.Functions;
using MechJebLib.Maneuvers;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MuMech.MechJebKos
{
    // ADDONS:MJLIB:MANEUVERS - MechJebLib's maneuver calculators.
    //
    // They work on any state vector, real or not, and only calculate: ADDONS:MECHJEB:MANEUVERPLANNER plans for the vessel and makes
    // the nodes. Each returns a result with the burn DV and the time DT to it from the given state. Check its SUCCESS first.
    //
    // TWOIMPULSE, MOONRETURN and COURSECORRECTION run an optimizer, and the game waits for it.
    [KOSNomenclature("MechJebLibManeuvers")]
    public class ManeuversBinding : Structure
    {
        private static readonly (string, string)[] _burn =
        {
            ("DV", "The burn (m/s)."),
            ("DT", "Seconds from the given state to the burn.")
        };

        private static readonly (string, string)[] _launch =
        {
            ("DV", "The velocity still to gain (m/s)."),
            ("HEADING", "The compass heading of DV in degrees.")
        };

        private static readonly (string, string)[] _twoBurns =
        {
            ("DV", "The first burn (m/s)."),
            ("DT", "Seconds from the given states to the first burn."),
            ("DV2", "The second burn (m/s), which matches the target's velocity."),
            ("DT2", "Seconds from the given states to the second burn.")
        };

        private static readonly (string, string)[] _correction =
        {
            ("DV", "The burn (m/s)."),
            ("DT", "Seconds from the given states to the burn."),
            ("COAST", "Seconds from the burn to the sphere of influence.")
        };

        public ManeuversBinding()
        {
            RegisterInitializer(InitializeSuffixes);
        }

        private void InitializeSuffixes()
        {
            // --- burns at the given state ---
            BurnNow("CIRCULARIZE(mu, r, v)", _ => Simple.DeltaVToCircularize,
                "Circularize here.");
            BurnNow("ELLIPTICIZE(mu, r, v, peR, apR)", Ellipticize,
                "Change both apsides here. They must be either side of r, or apR negative for a hyperbola.");
            BurnNow("CHANGEPERIAPSIS(mu, r, v, peR)", a =>
                {
                    double peR = a.NonNegative("peR");
                    return (mu, r, v) => ChangeOrbitalElement.ChangePeriapsis(mu, r, v, Snap(peR, r));
                },
                "The cheapest burn here to a periapsis, no higher than r.");
            BurnNow("CHANGEAPOAPSIS(mu, r, v, apR)", a =>
                {
                    double apR = a.Scalar("apR");
                    return (mu, r, v) => ChangeOrbitalElement.ChangeApoapsis(mu, r, v, Snap(apR, r));
                },
                "The cheapest burn here to an apoapsis, no lower than r, or negative for a hyperbola.");
            BurnNow("CHANGEAPSIS(mu, r, v, apsisR)", a =>
                {
                    double apsisR = a.Scalar("apsisR");
                    return (mu, r, v) => ChangeOrbitalElement.ChangeApsis(mu, r, v, Snap(apsisR, r));
                },
                "CHANGEPERIAPSIS for an apsis up to r, and CHANGEAPOAPSIS for any other.");
            BurnNow("CHANGESMA(mu, r, v, sma)", a =>
                {
                    double sma = a.NonZero("sma");
                    return (mu, r, v) => ChangeOrbitalElement.ChangeSMA(mu, r, v, sma);
                },
                "The cheapest burn here to a semi-major axis, negative for a hyperbola.");
            BurnNow("CHANGEECC(mu, r, v, ecc)", a =>
                {
                    double ecc = a.NonNegative("ecc");
                    return (mu, r, v) => ChangeOrbitalElement.ChangeECC(mu, r, v, ecc);
                },
                "The cheapest burn here to an eccentricity.");
            BurnNow("CHANGEAPOAPSISPROGRADE(mu, r, v, apR)", a =>
                {
                    double apR = a.Positive("apR");
                    return (mu, r, v) => Simple.DeltaVToChangeApoapsisPrograde(mu, r, v, apR);
                },
                "The burn along v to an apoapsis; zero if apR is no higher than r.");
            Add("CHANGEINCLINATION(r, v, inc)", _burn, a =>
                {
                    (V3 r, V3 v) = a.State();
                    // the sign picks the burn, so 200 degrees must be -160
                    double inc = Deg2Rad(Clamp180(a.Scalar("inc")));
                    return () => Burn(Simple.DeltaVToChangeInclination(r, v, inc), 0);
                },
                "Turn the horizontal velocity to an inclination in degrees, going north for a positive one and south for a negative one. " +
                "An inclination lower than the latitude can't be reached from here: the burn is then to due east or west.");
            Add("CHANGEFPA(r, v, fpa)", _burn, a =>
                {
                    (V3 r, V3 v) = a.State();
                    double fpa = a.Angle("fpa");
                    return () => Burn(Simple.DeltaVToChangeFPA(r, v, fpa), 0);
                },
                "Turn the velocity to a flight path angle in degrees above the horizontal, keeping its size and heading.");

            // --- burns further on ---
            BurnLater("CIRCULARIZEAFTER(mu, r, v, dt)", a =>
                {
                    double dt = a.Scalar("dt");
                    return (mu, r, v) => (Simple.DeltaVToCircularizeAfterTime(mu, r, v, dt), dt);
                },
                "Circularize dt seconds from now.");
            BurnLater("CIRCULARIZEATPERIAPSIS(mu, r, v)", _ => (mu, r, v) =>
                {
                    if (!IsFinite(Astro.TimeToNextPeriapsis(mu, r, v)))
                        throw new InvalidOperationException("The orbit has no periapsis ahead.");
                    return Simple.ManeuverToCircularizeAtPeriapsis(mu, r, v);
                },
                "Circularize at the next periapsis.");
            BurnLater("CIRCULARIZEATAPOAPSIS(mu, r, v)", _ => (mu, r, v) =>
                {
                    if (!IsFinite(Astro.TimeToNextApoapsis(mu, r, v)))
                        throw new InvalidOperationException("The orbit has no apoapsis.");
                    return Simple.ManeuverToCircularizeAtApoapsis(mu, r, v);
                },
                "Circularize at the next apoapsis.");

            // --- launch ---
            Add("LAUNCHINCLINATION(mu, r, v, inc, rotationPeriod, apR)", _launch, a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r, V3 v) = a.State();
                    double inc = a.Angle("inc");
                    double rotFreq = TAU / a.NonZero("rotationPeriod");
                    double apR = a.Positive("apR");
                    return () =>
                    {
                        V3 dv = Simple.DeltaVForLaunchInclination(mu, r, v, inc, rotFreq, apR);
                        return new Structure[] { MathLib.ToRaw(dv), (ScalarValue)Rad2Deg(Astro.HeadingForVelocity(r, dv)) };
                    };
                },
                "The velocity to gain, and its heading, to launch into an inclination in degrees (negative to go south) and an apoapsis. " +
                "v is the orbital velocity, which includes the body's rotation, and rotationPeriod is BODY:ROTATIONPERIOD.");

            // --- optimizers ---
            Add("TWOIMPULSE(mu, r1, v1, r2, v2, [options])", _twoBurns, TwoImpulse,
                "The next cheap transfer from orbit 1 to the target orbit 2. options is a LEXICON of any of: RENDEZVOUS (default TRUE: " +
                "arrive where the target is; FALSE: anywhere on its orbit), CAPTURE (TRUE: count the second burn in the cost), COPLANAR " +
                "(TRUE: turn the target's orbit into the plane of orbit 1 first), LAGTIME (arrive at the point of the target's orbit it " +
                "passed this many seconds before), FIXEDTIME (FALSE; TRUE: burn now).");
            Add("MOONRETURN(planetMu, moonMu, moonR, moonV, moonSOI, r, v, peR, [inc])", _burn, MoonReturn,
                "The burn from an orbit around a moon back to a periapsis at its planet, and to an inclination in degrees if there is one. " +
                "moonR and moonV are from the center of the planet, and r and v from the center of the moon.");
            Add("COURSECORRECTION(mu, r, v, targetMu, targetR, targetV, targetSOI, coast, peR, [options])", _correction, CourseCorrection,
                "The cheapest burn on the way to a body, for a periapsis there. coast is the seconds until the orbit reaches the body's " +
                "sphere of influence, a guess for one that misses it. All positions are from the center of the body both orbit. options " +
                "is a LEXICON of any of: MAXDT (burn at most this many seconds from now) and INC (inclination there in degrees).");
        }

        private void Add(string usage, (string, string)[] values, Func<ArgReader, Func<Structure[]>> read, string description) =>
            AddSuffix(usage.Substring(0, usage.IndexOf('(')), new MathFunctionSuffix<SolveResultBinding>(usage, a =>
            {
                Func<Structure[]> solve = read(a);
                a.Done();
                return new SolveResultBinding(values, solve);
            }, description));

        // the calculators of mu, r and v, after which come the arguments that read takes
        private void BurnLater(string usage, Func<ArgReader, Func<double, V3, V3, (V3 dv, double dt)>> read, string description) =>
            Add(usage, _burn, a =>
            {
                double mu = a.Positive("mu");
                (V3 r, V3 v) = a.State();
                Func<double, V3, V3, (V3 dv, double dt)> solve = read(a);
                return () =>
                {
                    (V3 dv, double dt) = solve(mu, r, v);
                    return Burn(dv, dt);
                };
            }, description);

        private void BurnNow(string usage, Func<ArgReader, Func<double, V3, V3, V3>> read, string description) =>
            BurnLater(usage, a =>
            {
                Func<double, V3, V3, V3> solve = read(a);
                return (mu, r, v) => (solve(mu, r, v), 0);
            }, description);

        private static Structure[] Burn(V3 dv, double dt) => new Structure[] { MathLib.ToRaw(dv), (ScalarValue)dt };

        // An apsis at r itself, which a script takes from the raw r, can be an ulp to the wrong side of the converted one.
        private static double Snap(double apsisR, V3 r)
        {
            double radius = r.magnitude;
            return Math.Abs(apsisR - radius) <= 1e-12 * radius ? radius : apsisR;
        }

        private static Func<double, V3, V3, V3> Ellipticize(ArgReader a)
        {
            double peR = a.Positive("peR");
            double apR = a.Scalar("apR");
            return (mu, r, v) =>
            {
                // the calculator doesn't notice, and returns a burn to some other orbit
                double radius = r.magnitude;
                peR = Snap(peR, r);
                apR = Snap(apR, r);
                if (peR > radius || (apR >= 0 && apR < radius) || (apR < 0 && peR + apR >= 0))
                    throw new ArgumentException($"No orbit through a radius of {radius} has a periapsis of {peR} and an apoapsis of {apR}.");
                return Simple.DeltaVToEllipticize(mu, r, v, peR, apR);
            };
        }

        private static Func<Structure[]> TwoImpulse(ArgReader a)
        {
            double mu = a.Positive("mu");
            (V3 r1, V3 v1) = a.State("r1", "v1");
            (V3 r2, V3 v2) = a.State("r2", "v2");
            ArgReader.Options options = a.OptionalOptions("RENDEZVOUS", "CAPTURE", "COPLANAR", "LAGTIME", "FIXEDTIME");
            bool rendezvous = options.Bool("RENDEZVOUS", true);
            bool capture = options.Bool("CAPTURE", true);
            bool coplanar = options.Bool("COPLANAR", true);
            bool fixedTime = options.Bool("FIXEDTIME", false);
            double lagTime = options.Scalar("LAGTIME");

            return () =>
            {
                (V3 dv1, double dt1, V3 dv2, double dt2) = TwoImpulseTransfer.NextManeuver(mu, r1, v1, r2, v2, lagTime: lagTime,
                    coplanar: coplanar, rendezvous: rendezvous, capture: capture, fixedTime: fixedTime);
                return new Structure[] { MathLib.ToRaw(dv1), (ScalarValue)dt1, MathLib.ToRaw(dv2), (ScalarValue)dt2 };
            };
        }

        private static Func<Structure[]> MoonReturn(ArgReader a)
        {
            double planetMu = a.Positive("planetMu");
            double moonMu = a.Positive("moonMu");
            (V3 moonR, V3 moonV) = a.State("moonR", "moonV");
            double moonSOI = a.Positive("moonSOI");
            (V3 r, V3 v) = a.State();
            double peR = a.Positive("peR");
            double inc = a.HasMore ? a.Angle("inc") : double.NaN;

            return () =>
            {
                (V3 dv, double dt) = new ReturnFromMoon().NextManeuver(planetMu, moonMu, moonR, moonV, moonSOI, r, v, peR, inc);
                return Burn(dv, dt);
            };
        }

        private static Func<Structure[]> CourseCorrection(ArgReader a)
        {
            double mu = a.Positive("mu");
            (V3 r, V3 v) = a.State();
            double targetMu = a.Positive("targetMu");
            (V3 targetR, V3 targetV) = a.State("targetR", "targetV");
            double targetSOI = a.Positive("targetSOI");
            double coast = a.Positive("coast");
            double peR = a.NonNegative("peR");
            ArgReader.Options options = a.OptionalOptions("MAXDT", "INC");
            double maxDT = options.Scalar("MAXDT");
            double inc = Deg2Rad(options.Scalar("INC"));
            if (maxDT < 0)
                throw a.Error("option MAXDT must not be negative.");

            return () =>
            {
                (V3 dv, double dt1, double dt2) = new FineTuneClosestApproachToCelestial().Maneuver(mu, r, v, targetMu, targetR, targetV,
                    targetSOI, coast, peR, maxDT, inc);
                return new Structure[] { MathLib.ToRaw(dv), (ScalarValue)dt1, (ScalarValue)dt2 };
            };
        }
    }
}
