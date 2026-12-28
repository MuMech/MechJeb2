/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using kOS.Safe.Encapsulation;
using kOS.Safe.Utilities;
using kOS.Suffixed;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MuMech.MechJebKos
{
    // ADDONS:MJLIB:ASTRO - MechJebLib's Astro functions, by their names there and with their arguments in the same order.
    //
    // Left out are the ones that take or return an angular momentum vector or a rotation, or a vector in a frame other than the
    // raw one, and those with known bugs. A function with several answers returns a result with a name for each.
    [KOSNomenclature("MechJebLibAstro")]
    public class AstroBinding : Structure
    {
        public AstroBinding()
        {
            RegisterInitializer(InitializeSuffixes);
        }

        private void InitializeSuffixes()
        {
            // --- elements and state vectors ---
            Add("KEPLERIANFROMSTATEVECTORS(mu, r, v)", a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r, V3 v) = a.State();
                    return new ElementsBinding(Astro.KeplerianFromStateVectors(mu, r, v));
                },
                "The orbital elements.");
            Add("STATEVECTORSFROMKEPLERIAN(mu, elements | l, ecc, inc, lan, argp, nu)", StateVectorsFromKeplerian,
                "The state vector of an ELEMENTS, or of a semi-latus rectum (m), eccentricity and angles in degrees.");
            Add("STATEVECTORSATTRUEANOMALY(mu, r, v, nu)", a =>
                {
                    (double mu, V3 r, V3 v, double nu) = OrbitAndTrueAnomaly(a);
                    return MathLib.ToRaw(Astro.StateVectorsAtTrueAnomaly(mu, r, v, nu));
                },
                "The state vector of the same orbit at a true anomaly in degrees.");
            Add("STATEVECTORSATDISTANCE(mu, r, v, distance)", a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r, V3 v) = a.State();
                    return MathLib.ToRaw(Astro.StateVectorsAtDistance(mu, r, v, a.Positive("distance")));
                },
                "The state vector further along the orbit, where it is first this far from r in a straight line.");

            OfOrbit("PERIAPSISFROMSTATEVECTORS", Astro.PeriapsisFromStateVectors,
                "Periapsis radius (m).");
            OfOrbit("APOAPSISFROMSTATEVECTORS", Astro.ApoapsisFromStateVectors,
                "Apoapsis radius (m), negative for a hyperbola.");
            OfOrbit("SMAFROMSTATEVECTORS", Astro.SmaFromStateVectors,
                "Semi-major axis (m), negative for a hyperbola.");
            OfOrbit("ECCFROMSTATEVECTORS", Astro.EccFromStateVectors,
                "Eccentricity.");
            OfOrbit("SLRFROMSTATEVECTORS", Astro.SlrFromStateVectors,
                "Semi-latus rectum (m).");
            OfOrbit("PERIODFROMSTATEVECTORS", Astro.PeriodFromStateVectors,
                "Orbital period (s). A hyperbola has none, which is an error.");
            OfOrbit("TRUEANOMALYFROMSTATEVECTORS", (mu, r, v) => Rad2Deg(Astro.TrueAnomalyFromStateVectors(mu, r, v)),
                "True anomaly in degrees, from 0 to 360.");
            Add("ECCVECFROMSTATEVECTORS(mu, r, v)", a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r, V3 v) = a.State();
                    return MathLib.ToRaw(Astro.EccVecFromStateVectors(mu, r, v));
                },
                "The eccentricity vector: towards periapsis, and as long as the eccentricity.");
            Angle("INCFROMSTATEVECTORS(r, v)", a =>
                {
                    (V3 r, V3 v) = a.State();
                    return Astro.IncFromStateVectors(r, v);
                },
                "Inclination in degrees.");

            Number("SMAFROMAPSIDES(peR, apR)", a => Astro.SmaFromApsides(a.Scalar("peR"), a.Scalar("apR")),
                "Semi-major axis (m).");
            Number("ECCFROMAPSIDES(peR, apR)", a => Astro.EccFromApsides(a.Scalar("peR"), a.Scalar("apR")),
                "Eccentricity.");
            Number("PERIAPSISFROMKEPLERIAN(sma, ecc)", a => Astro.PeriapsisFromKeplerian(a.Scalar("sma"), a.NonNegative("ecc")),
                "Periapsis radius (m).");
            Number("APOAPSISFROMKEPLERIAN(sma, ecc)", a => Astro.ApoapsisFromKeplerian(a.Scalar("sma"), a.NonNegative("ecc")),
                "Apoapsis radius (m), negative for a hyperbola.");
            Number("HMAGFROMKEPLERIAN(mu, sma, ecc)",
                a => Astro.HmagFromKeplerian(a.Positive("mu"), a.Scalar("sma"), a.NonNegative("ecc")),
                "Size of the specific angular momentum (m^2/s).");
            Add("EVECFROMKEPLERIAN(ecc, inc, lan, argp)", a => MathLib.ToRaw(Astro.EvecFromKeplerian(a.NonNegative("ecc"), a.Angle("inc"),
                    a.Angle("lan"), a.Angle("argp"))),
                "The eccentricity vector: towards periapsis, and as long as the eccentricity.");

            // --- times ---
            OfOrbit("TIMETONEXTPERIAPSIS", Astro.TimeToNextPeriapsis,
                "Seconds to the next periapsis. A hyperbola past its periapsis has none, which is an error.");
            OfOrbit("TIMETONEXTAPOAPSIS", Astro.TimeToNextApoapsis,
                "Seconds to the next apoapsis. A hyperbola has none, which is an error.");
            Number("TIMETONEXTTRUEANOMALY(mu, r, v, nu)", a =>
                {
                    (double mu, V3 r, V3 v, double nu) = OrbitAndTrueAnomaly(a);
                    return Astro.TimeToNextTrueAnomaly(mu, r, v, nu);
                },
                "Seconds to a true anomaly in degrees, negative on a hyperbola already past it.");
            Number("TIMETOPREVTRUEANOMALY(mu, r, v, nu)", a =>
                {
                    (double mu, V3 r, V3 v, double nu) = OrbitAndTrueAnomaly(a);
                    return Astro.TimeToPrevTrueAnomaly(mu, r, v, nu);
                },
                "Seconds to the last time at a true anomaly in degrees, so negative, or positive on a hyperbola not there yet.");
            Number("TIMETONEXTRADIUS(mu, r, v, radius)", a => TimeToRadius(a, Astro.TimeToNextRadius),
                "Seconds to a radius (m), negative on a hyperbola leaving from beyond it. The orbit has to reach that radius: with one it " +
                "doesn't, this is the time to an apsis.");
            Number("TIMETOLASTRADIUS(mu, r, v, radius)", a => TimeToRadius(a, Astro.TimeToLastRadius),
                "Seconds to the last time at a radius (m), so negative. As TIMETONEXTRADIUS, the orbit has to reach it.");
            Number("SYNODICPERIOD(mu, r1, v1, r2, v2)", a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r1, V3 v1) = a.State("r1", "v1");
                    (V3 r2, V3 v2) = a.State("r2", "v2");
                    return Astro.SynodicPeriod(mu, r1, v1, r2, v2);
                },
                "Synodic period (s) of two orbits.");
            // these two take degrees in MechJebLib too
            Number("TIMETOPLANE(rotationPeriod, latitude, celestialLongitude, lan, inc)", a => Astro.TimeToPlane(a.NonZero("rotationPeriod"),
                    a.Scalar("latitude"), a.Scalar("celestialLongitude"), a.Scalar("lan"), a.Scalar("inc")),
                "Seconds until a launch site turns into an orbital plane, all in degrees. inc is negative to launch south. LONGITUDEFROMBCI " +
                "gives the celestial longitude.");
            Several("MINIMUMTIMETOPLANE(rotationPeriod, latitude, celestialLongitude, lan, inc)", a =>
                {
                    double rotationPeriod = a.NonZero("rotationPeriod");
                    double latitude = a.Scalar("latitude");
                    double celestialLongitude = a.Scalar("celestialLongitude");
                    double lan = a.Scalar("lan");
                    double inc = a.Scalar("inc");
                    return () =>
                    {
                        (double time, double inclination) = Astro.MinimumTimeToPlane(rotationPeriod, latitude, celestialLongitude, lan, inc);
                        return new Structure[] { (ScalarValue)time, (ScalarValue)inclination };
                    };
                },
                "TIMETOPLANE for the sooner of going north and going south.",
                ("TIME", "Seconds until the launch."),
                ("INC", "The inclination in degrees, negative if it is to the south."));

            // --- speeds ---
            Number("ESCAPEVELOCITY(mu, radius)", a => Astro.EscapeVelocity(a.Positive("mu"), a.Positive("radius")),
                "Escape speed (m/s).");
            Number("CIRCULARVELOCITY(mu, radius)", a => Astro.CircularVelocity(a.Positive("mu"), a.Positive("radius")),
                "Speed of a circular orbit (m/s).");
            Number("VMAGFROMVISVIVA(mu, sma, radius)",
                a => Astro.VmagFromVisViva(a.Positive("mu"), a.NonZero("sma"), a.Positive("radius")),
                "Speed (m/s) at a radius.");
            Angle("MEANMOTION(mu, sma)", a => Astro.MeanMotion(a.Positive("mu"), a.NonZero("sma")),
                "Mean motion in degrees per second.");

            // --- directions ---
            Angle("FLIGHTPATHANGLE(r, v)", a =>
                {
                    (V3 r, V3 v) = a.State();
                    return Astro.FlightPathAngle(r, v);
                },
                "Angle of v above the horizontal in degrees.");
            Angle("PITCHANGLE(v, up)", a => Astro.PitchAngle(a.Vector("v"), a.Vector("up")),
                "Angle of v above the plane across up in degrees.");
            Angle("LATITUDEFROMBCI(r)", a => Astro.LatitudeFromBCI(a.Position("r")),
                "Latitude of a position in degrees.");
            Angle("LONGITUDEFROMBCI(r)", a => Astro.LongitudeFromBCI(a.Position("r")),
                "Celestial longitude of a position in degrees: from SOLARPRIMEVECTOR, as LAN is, and not from the body's meridian.");
            Add("RHATFROMLATLNG(latitude, celestialLongitude)",
                a => MathLib.ToRaw(Astro.RhatFromLatLng(a.Angle("latitude"), a.Angle("celestialLongitude"))),
                "The unit vector to a latitude and a celestial longitude in degrees.");
            Angle("HEADINGFORVELOCITY(r, v)", a =>
                {
                    (V3 r, V3 v) = a.State();
                    return Astro.HeadingForVelocity(r, v);
                },
                "Compass heading of v at r in degrees.");
            Several("ECITOPITCHHEADING(r, v)", a =>
                {
                    (V3 r, V3 v) = a.State();
                    return () =>
                    {
                        (double pitch, double heading) = Astro.ECIToPitchHeading(r, v);
                        return new Structure[] { (ScalarValue)Rad2Deg(pitch), (ScalarValue)Rad2Deg(heading) };
                    };
                },
                "The pitch and compass heading of a vector at r.",
                ("PITCH", "Degrees above the horizontal."),
                ("HEADING", "Degrees clockwise from north."));
            Angle("HEADINGFORINCLINATION(inc, r | latitude)", a =>
                {
                    double inc = a.Angle("inc");
                    return a.NextIsVector ? Astro.HeadingForInclination(inc, a.Position("r")) : Astro.HeadingForInclination(inc, a.Angle("latitude"));
                },
                "Compass heading in degrees of the orbital velocity for an inclination in degrees, negative to go south. It doesn't account " +
                "for the body's rotation: see MANEUVERS:LAUNCHINCLINATION. Due east or west for an inclination lower than the latitude.");
            Add("VELOCITYFORHEADING(r, v, heading)", a =>
                {
                    (V3 r, V3 v) = a.State();
                    return MathLib.ToRaw(Astro.VelocityForHeading(r, v, a.Angle("heading")));
                },
                "v turned to a compass heading in degrees.");
            Add("VELOCITYFORINCLINATION(r, v | speed, inc)", VelocityForInclination,
                "v turned to an inclination in degrees, negative to go south, or a horizontal velocity of this speed.");
            Add("ESCAPEVELOCITYFORINCLINATION(mu, r, inc)", a => MathLib.ToRaw(Astro.EscapeVelocityForInclination(a.Positive("mu"),
                    a.Position("r"), a.Angle("inc"))),
                "The horizontal escape velocity at r for an inclination in degrees, negative to go south.");
            Add("VELOCITYFORFPA(r, v, fpa)", a =>
                {
                    (V3 r, V3 v) = a.State();
                    return MathLib.ToRaw(Astro.VelocityForFPA(r, v, a.Angle("fpa")));
                },
                "v turned to a flight path angle in degrees above the horizontal.");
            Several("FPATARGETFROMAPSIDES(peR, apR, radius, mu)", a =>
                {
                    double peR = a.Positive("peR");
                    double apR = a.Scalar("apR");
                    double radius = a.Positive("radius");
                    double mu = a.Positive("mu");
                    return () => SpeedAndAngle(Astro.FPATargetFromApsides(peR, apR, radius, mu));
                },
                "The speed and flight path angle on the way up at a radius of an orbit. A radius the orbit doesn't reach counts as its " +
                "nearest apsis.",
                _fpaTarget);
            Several("FPATARGETFROMKEPLERIAN(sma, ecc, radius, mu)", a =>
                {
                    double sma = a.NonZero("sma");
                    double ecc = a.NonNegative("ecc");
                    double radius = a.Positive("radius");
                    double mu = a.Positive("mu");
                    return () => SpeedAndAngle(Astro.FPATargetFromKeplerian(sma, ecc, radius, mu));
                },
                "The speed and flight path angle on the way up at a radius of an orbit.",
                _fpaTarget);

            // --- anomalies ---
            Angle("TRUEANOMALYFROMMEAN(manom, ecc)", a => TrueFromMean(a.Angle("manom"), a.NonNegative("ecc")),
                "True anomaly in degrees from a mean anomaly: this solves Kepler's equation. From 0 to 360, or from -180 to 180 for an ecc of 1 or more.");
            Angle("MEANANOMALYFROMTRUE(nu, ecc)", a => MeanFromTrue(a.Angle("nu"), a.NonNegative("ecc")),
                "Mean anomaly in degrees from a true anomaly. From 0 to 360 for an ellipse.");
            Angle("TRUEANOMALYFROMECCENTRIC(eanom, ecc)", a => TrueFromEccentric(a.Angle("eanom"), a.NonNegative("ecc")),
                "True anomaly in degrees from an eccentric anomaly, or a hyperbolic or parabolic one.");
            Angle("ECCENTRICANOMALYFROMTRUE(nu, ecc)", a => EccentricFromTrue(a.Angle("nu"), a.NonNegative("ecc")),
                "Eccentric anomaly in degrees from a true anomaly, or the hyperbolic or parabolic one.");
            Number("TIMESINCEPERIAPSISFROMECCENTRICANOMALY(mu, sma, ecc, eanom)",
                a => Astro.TimeSincePeriapsisFromEccentricAnomaly(a.Positive("mu"), a.NonZero("sma"), a.NonNegative("ecc"), a.Angle("eanom")),
                "Seconds since periapsis at an eccentric or hyperbolic anomaly in degrees.");
            Angle("TRUEANOMALYFROMRADIUS(mu, r, v, radius)", a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r, V3 v) = a.State();
                    return Astro.TrueAnomalyFromRadius(mu, r, v, a.Positive("radius"));
                },
                "True anomaly in degrees, from 0 to 180, at which the orbit has this radius on the way up; the way down is at the negative of " +
                "it. The orbit has to reach that radius: with one it doesn't, this is an apsis.");
            Number("RADIUSFROMTRUEANOMALY(mu, r, v, nu)", a =>
                {
                    (double mu, V3 r, V3 v, double nu) = OrbitAndTrueAnomaly(a);
                    // not Astro.RadiusFromTrueAnomaly, which goes through the SMA and is wrong for a parabola
                    (double l, double ecc) = Astro.SlrEccFromStateVectors(mu, r, v);
                    return l / (1 + ecc * Math.Cos(nu));
                },
                "Radius (m) of the orbit at a true anomaly in degrees.");

            // --- transfers and encounters ---
            Several("HOHMANN(mu, radius1, radius2)", a =>
                {
                    double mu = a.Positive("mu");
                    var r1 = new V3(a.Positive("radius1"), 0, 0);
                    var r2 = new V3(a.Positive("radius2"), 0, 0);
                    return () =>
                    {
                        (double dv1, double dv2, double tt, double alpha) = Astro.HohmannTransferParameters(mu, r1, r2);
                        return new Structure[] { (ScalarValue)dv1, (ScalarValue)dv2, (ScalarValue)tt, (ScalarValue)Rad2Deg(alpha) };
                    };
                },
                "The Hohmann transfer between two circular orbits.",
                ("DV1", "The first burn (m/s), negative for retrograde."),
                ("DV2", "The second burn (m/s), negative for retrograde."),
                ("DT", "Transfer time (s)."),
                ("PHASE", "Angle in degrees that the target must be ahead at the first burn."));
            Several("HYPERBOLICBURN(mu, r, v, vInf)", a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r, V3 v) = a.State();
                    V3 vInf = a.Vector("vInf");
                    return () =>
                    {
                        (V3 vNeg, V3 vPos, V3 rBurn, double dt) = Astro.SingleImpulseHyperbolicBurn(mu, r, v, vInf);
                        return new Structure[]
                        {
                            MathLib.ToRaw(vPos - vNeg), (ScalarValue)dt, MathLib.ToRaw((rBurn, vNeg)), MathLib.ToRaw((rBurn, vPos))
                        };
                    };
                },
                "The single burn from an orbit to a hyperbola that leaves with the velocity vInf.",
                ("DV", "The burn (m/s)."),
                ("DT", "Seconds from r, v to the burn."),
                ("BEFORE", "The state vector before the burn."),
                ("AFTER", "The state vector after the burn."));
            Several("MINIMUMSEPARATION(mu, r1, v1, r2, v2, maxDT)", a =>
                {
                    double mu = a.Positive("mu");
                    (V3 r1, V3 v1) = a.State("r1", "v1");
                    (V3 r2, V3 v2) = a.State("r2", "v2");
                    double maxDT = a.NonNegative("maxDT");
                    return () =>
                    {
                        (double dt, double distance) = MinimumSeparation.Solve(mu, r1, v1, r2, v2, maxDT);
                        return new Structure[] { (ScalarValue)dt, (ScalarValue)distance };
                    };
                },
                "The closest that two orbits come within the next maxDT seconds, which can be now or at the end.",
                ("DT", "Seconds to the closest approach."),
                ("DISTANCE", "The distance then (m)."));

            // --- burns; in any units that go together, as kOS's kN and tonnes do ---
            Number("ISPFROMMASSESTHRUSTBURNTIME(m0, mf, thrust, burnTime)", a => Astro.IspFromMassesThrustBurntime(a.Positive("m0"),
                    a.Positive("mf"), a.Positive("thrust"), a.Positive("burnTime")),
                "Specific impulse (s) of a burn from the mass m0 to mf. Tonnes and kN, or kg and N.");
            Number("THRUSTFROMMASSESISPBURNTIME(m0, mf, isp, burnTime)", a => Astro.ThrustFromMassesIspBurntime(a.Positive("m0"),
                    a.Positive("mf"), a.Positive("isp"), a.Positive("burnTime")),
                "Thrust of a burn from the mass m0 to mf, in kN for tonnes, or N for kg.");
            Number("DELTAVFROMMASSTHRUSTISPBURNTIME(m0, thrust, isp, burnTime)", a => Astro.DeltaVFromMassThrustIspBurntime(a.Positive("m0"),
                    a.Positive("thrust"), a.Positive("isp"), a.Scalar("burnTime")),
                "Delta-V (m/s) of a burn. Tonnes and kN, or kg and N.");
            Number("MASSFROMMASSTHRUSTISPBURNTIME(m0, thrust, isp, burnTime)", a => Astro.MassFromMassThrustIspBurntime(a.Positive("m0"),
                    a.Positive("thrust"), a.Positive("isp"), a.Scalar("burnTime")),
                "Mass after a burn. Tonnes and kN, or kg and N.");
        }

        private static readonly (string, string)[] _fpaTarget =
        {
            ("SPEED", "Orbital speed (m/s)."),
            ("FPA", "Flight path angle in degrees.")
        };

        private void Add<T>(string usage, Func<ArgReader, T> function, string description) where T : Structure =>
            AddSuffix(usage.Substring(0, usage.IndexOf('(')), new MathFunctionSuffix<T>(usage, function, description));

        private void Number(string usage, Func<ArgReader, double> function, string description) =>
            Add<ScalarValue>(usage, a => function(a), description);

        // a function whose answer is in radians
        private void Angle(string usage, Func<ArgReader, double> function, string description) =>
            Add<ScalarValue>(usage, a => Rad2Deg(function(a)), description);

        private void OfOrbit(string name, Func<double, V3, V3, double> function, string description) =>
            Number(name + "(mu, r, v)", a =>
            {
                double mu = a.Positive("mu");
                (V3 r, V3 v) = a.State();
                return function(mu, r, v);
            }, description);

        private void Several(string usage, Func<ArgReader, Func<Structure[]>> read, string description, params (string, string)[] values) =>
            Add(usage, a =>
            {
                Func<Structure[]> solve = read(a);
                a.Done();
                return new SolveResultBinding(values, solve);
            }, description);

        private static Structure[] SpeedAndAngle((double speed, double angle) target) =>
            new Structure[] { (ScalarValue)target.speed, (ScalarValue)Rad2Deg(target.angle) };

        // A hyperbola's radius is only positive between its asymptotes. MechJebLib's formulas go on to the other branch.
        private static void CheckBetweenAsymptotes(ArgReader a, double ecc, double nu)
        {
            if (!(1 + ecc * Math.Cos(nu) > 0))
                throw a.Error($"an orbit with an eccentricity of {ecc} never reaches a true anomaly of {Rad2Deg(nu)} degrees.");
        }

        private static (double mu, V3 r, V3 v, double nu) OrbitAndTrueAnomaly(ArgReader a)
        {
            double mu = a.Positive("mu");
            (V3 r, V3 v) = a.State();
            double nu = a.Angle("nu");
            CheckBetweenAsymptotes(a, Astro.EccFromStateVectors(mu, r, v), nu);
            return (mu, r, v, nu);
        }

        private static StateVectorBinding StateVectorsFromKeplerian(ArgReader a)
        {
            double mu = a.Positive("mu");
            ElementsBinding? e = a.OptionalElements();
            (double l, double ecc, double inc, double lan, double argp, double nu) = e != null
                ? (e.L, e.Ecc, e.Inc, e.Lan, e.Argp, e.Nu)
                : (a.Positive("l"), a.NonNegative("ecc"), a.Angle("inc"), a.Angle("lan"), a.Angle("argp"), a.Angle("nu"));
            CheckBetweenAsymptotes(a, ecc, nu);
            return MathLib.ToRaw(Astro.StateVectorsFromKeplerian(mu, l, ecc, inc, lan, argp, nu));
        }

        private static double TimeToRadius(ArgReader a, Func<double, V3, V3, double, double> function)
        {
            double mu = a.Positive("mu");
            (V3 r, V3 v) = a.State();
            return function(mu, r, v, a.Positive("radius"));
        }

        private static Vector VelocityForInclination(ArgReader a)
        {
            if (a.NextIsState)
            {
                (V3 r, V3 v) = a.State();
                return MathLib.ToRaw(Astro.VelocityForInclination(r, v, a.Angle("inc")));
            }

            return MathLib.ToRaw(Astro.VelocityForInclination(a.Position("r"), a.NonNegative("speed"), a.Angle("inc")));
        }

        // Kepler's equation. Not Astro.AnomaliesFromMean, which is wrong for most hyperbolic mean anomalies.
        private static double TrueFromMean(double manom, double ecc)
        {
            if (ecc < 1)
                return Clamp2Pi(Angles.NuFromE(Angles.EFromM(ClampPi(manom), ecc), ecc));
            return ecc > 1 ? Angles.NuFromF(Angles.FFromM(manom, ecc), ecc) : Angles.NuFromD(Angles.DFromM(manom));
        }

        private static double MeanFromTrue(double nu, double ecc)
        {
            double manom = Angles.MFromNu(ClampPi(nu), ecc);
            return ecc < 1 ? Clamp2Pi(manom) : manom;
        }

        private static double TrueFromEccentric(double eanom, double ecc)
        {
            if (ecc < 1)
                return Clamp2Pi(Angles.NuFromE(ClampPi(eanom), ecc));
            return ecc > 1 ? Angles.NuFromF(eanom, ecc) : Angles.NuFromD(eanom);
        }

        private static double EccentricFromTrue(double nu, double ecc)
        {
            nu = ClampPi(nu);
            if (ecc < 1)
                return Clamp2Pi(Angles.EFromNu(nu, ecc));
            return ecc > 1 ? Angles.FFromNu(nu, ecc) : Angles.DFromNu(nu);
        }
    }
}
