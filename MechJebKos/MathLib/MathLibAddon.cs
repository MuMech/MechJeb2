/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using JetBrains.Annotations;
using kOS;
using kOS.AddOns;
using kOS.Safe.Encapsulation;
using kOS.Safe.Encapsulation.Suffixes;
using kOS.Safe.Exceptions;
using kOS.Safe.Utilities;
using kOS.Suffixed;
using MechJebLib.Lambert;
using MechJebLib.Primitives;
using MechJebLib.TwoBody;

namespace MuMech.MechJebKos
{
    // ADDONS:MJLIB - MechJeb's math for scripts: a Lambert solver, a Kepler solver, maneuver calculators and orbital mechanics
    // functions. Unlike ADDONS:MECHJEB it controls nothing and needs no MechJeb on the vessel. See the README for how to use it.
    //
    // There is one Lambert solver and one Kepler solver, the best MechJebLib has, rather than a choice of them: which one that is
    // can change.
    //
    // Everything is in SI units and degrees, with apsides as radii from the center of the body. Vectors are kOS's raw vectors
    // (see MathLib), and positions are from the center of the body: -BODY:POSITION for this vessel.
    [kOSAddon("MJLIB"), KOSNomenclature("MechJebLibAddon"), UsedImplicitly]
    public class MathLibAddon : kOS.Suffixed.Addon
    {
        public MathLibAddon(SharedObjects shared) : base(shared)
        {
            RegisterInitializer(InitializeSuffixes);
        }

        public override BooleanValue Available() => true;

        private void InitializeSuffixes()
        {
            var maneuvers = new ManeuversBinding();
            var astro = new AstroBinding();

            AddSuffix("MANEUVERS", new NoArgsSuffix<ManeuversBinding>(() => maneuvers,
                "The maneuver calculators: the burns for a new orbit, a transfer, a return from a moon, ..."));
            AddSuffix("ASTRO", new NoArgsSuffix<AstroBinding>(() => astro,
                "Orbital mechanics functions: elements, times, headings, anomalies, ..."));

            AddSuffix("LAMBERT", new MathFunctionSuffix<SolveResultBinding>("LAMBERT(mu, r1, v1, r2, dt, [direction], [nrev])", Lambert,
                "The velocities V1 at r1 and V2 at r2 of the orbit that takes dt seconds between them. direction is PROGRADE (the " +
                "default) or RETROGRADE, the way round that goes with or against v1, or SHORTWAY or LONGWAY, a transfer angle under or " +
                "over 180 degrees. v1 also gives the plane of a transfer of exactly 180 degrees, and otherwise doesn't matter. nrev is " +
                "the number of full revolutions, positive for the long-period solution and negative for the short-period one."));
            AddSuffix("KEPLER", new MathFunctionSuffix<StateVectorBinding>("KEPLER(mu, dt, r, v)", Kepler,
                "The state vector dt seconds after r, v (or before, if dt is negative)."));

            AddSuffix("STATEVECTOR", new MathFunctionSuffix<StateVectorBinding>("STATEVECTOR(r, v)", a => new StateVectorBinding(a.RawVector("r"), a.RawVector("v")),
                "A position and a velocity as one value, which every function takes in place of the two."));
            AddSuffix("STATEVECTORAT", new MathFunctionSuffix<StateVectorBinding>("STATEVECTORAT(orbit, ut)", StateVectorAt,
                "The state vector at a time of an ORBIT, or of a vessel (following its predicted patches and maneuver nodes) or a body, " +
                "from the center of the body it orbits then."));
            AddSuffix("ELEMENTS", new MathFunctionSuffix<ElementsBinding>("ELEMENTS(sma, ecc, inc, lan, argp, nu)", Elements,
                "Orbital elements as one value, for ASTRO:STATEVECTORSFROMKEPLERIAN."));

            AddSuffix("TOINERTIAL", new MathFunctionSuffix<Vector>("TOINERTIAL(raw)", ToInertial,
                "A raw vector in axes that don't turn: right-handed, with SOLARPRIMEVECTOR as x and north as z. Raw axes turn with the " +
                "body while the vessel is low, so keep a vector in these to use it in a later physics tick."));
            AddSuffix("FROMINERTIAL", new MathFunctionSuffix<Vector>("FROMINERTIAL(inertial)", FromInertial,
                "The raw vector, as of now, of one from TOINERTIAL."));
        }

        private static SolveResultBinding Lambert(ArgReader a)
        {
            double mu = a.Positive("mu");
            (V3 r1, V3 v1) = a.State("r1", "v1");
            V3 r2 = a.Position("r2");
            double dt = a.Scalar("dt");
            TransferGeometry direction = a.HasMore ? a.Enum<TransferGeometry>("direction") : TransferGeometry.Prograde;
            int nrev = a.HasMore ? a.Int("nrev") : 0;
            a.Done();

            return new SolveResultBinding(_lambertValues, () =>
            {
                V3 h = V3.Cross(r1, v1);
                bool hasPlane = h != V3.zero;
                if (!hasPlane && (direction == TransferGeometry.Prograde || direction == TransferGeometry.Retrograde))
                    throw new KOSException("v1 is parallel to r1, so it doesn't tell prograde from retrograde. Use SHORTWAY or LONGWAY.");

                (V3 vi, V3 vf) = Russell.Solve(mu, r1, r2, dt, direction, nrev, hasPlane ? h : (V3?)null);
                return new Structure[] { MathLib.ToRaw(vi), MathLib.ToRaw(vf) };
            });
        }

        private static readonly (string, string)[] _lambertValues =
        {
            ("V1", "Velocity at r1 on the transfer (m/s): the burn there is V1 less the velocity before it."),
            ("V2", "Velocity at r2 on the transfer (m/s).")
        };

        private static StateVectorBinding Kepler(ArgReader a)
        {
            double mu = a.Positive("mu");
            double dt = a.Scalar("dt");
            (V3 r, V3 v) = a.State();
            return MathLib.ToRaw(RussellKepler.Solve(mu, dt, r, v));
        }

        private static ElementsBinding Elements(ArgReader a)
        {
            double sma = a.Scalar("sma");
            double ecc = a.NonNegative("ecc");
            double l = sma * (1 - ecc * ecc);
            if (!(l > 0))
                throw a.Error("sma must be positive for an ecc under 1, and negative for one over 1. For a parabola, pass the " +
                    "semi-latus rectum to ASTRO:STATEVECTORSFROMKEPLERIAN instead.");
            return new ElementsBinding((sma, ecc, a.Angle("inc"), a.Angle("lan"), a.Angle("argp"), a.Angle("nu"), l));
        }

        private StateVectorBinding StateVectorAt(ArgReader a)
        {
            Structure target = a.Any("orbit");
            double ut = a.Scalar("ut");

            switch (target)
            {
                case Orbitable orbitable:
                    Orbit patch = orbitable.GetOrbitAtUT(ut) ?? throw a.Error($"{target} doesn't orbit anything.");
                    return new StateVectorBinding(new Vector(patch.WorldBCIPositionAtUT(ut)), new Vector(patch.WorldOrbitalVelocityAtUT(ut)));

                case OrbitInfo orbit:
                    // the KSP orbit in here is private, and the position it gives is from the vessel's center of mass
                    var time = new TimeStamp(ut);
                    CelestialBody body = ((BodyTarget)orbit.GetSuffix("BODY").Value).Body;
                    Vector3d position = orbit.GetPositionAtUT(time).ToVector3D() + shared.Vessel.CoMD - body.position;
                    return new StateVectorBinding(new Vector(position), orbit.GetVelocityAtUT(time).Orbital);

                default:
                    throw a.Error($"needs an orbit, a vessel or a body, not a {target.KOSName}.");
            }
        }

        private static Vector ToInertial(ArgReader a)
        {
            V3 v = a.Vector("raw");
            return new Vector(v.x, v.y, v.z);
        }

        private static Vector FromInertial(ArgReader a) => MathLib.ToRaw(a.Unconverted("inertial"));
    }
}
