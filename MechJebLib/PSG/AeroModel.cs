/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.PSG
{
    /// <summary>
    ///     The atmosphere a Problem was solved with: the exponential atmosphere of AscentProblem.NormalizedDensity and the
    ///     planet's rotation.  A Solution keeps the model in its own units.
    /// </summary>
    public readonly struct AeroModel
    {
        public readonly double RBody;

        // the scale height, zero without an atmosphere
        public readonly double H0;

        // the planet's angular velocity
        public readonly V3 W;

        // the density at the surface, for the dynamic pressure (zero when it isn't known)
        public readonly double Rho0;

        public AeroModel(double rBody, double h0, V3 w, double rho0 = 0)
        {
            RBody = rBody;
            H0 = h0;
            W = w;
            Rho0 = rho0;
        }

        public static AeroModel From(Problem problem) => new AeroModel(problem.RBody, problem.H0, problem.W, problem.Rho0);

        // the same model in SI units, for a model in the units of scale
        public AeroModel DeNormalize(Scale scale) =>
            new AeroModel(RBody * scale.LengthScale, H0 * scale.LengthScale, W / scale.TimeScale, Rho0 * scale.DensityScale);

        public bool Atmosphere => H0 > 0;

        // the velocity relative to the planet's surface
        public V3 SurfaceVelocity(V3 r, V3 v) => v - V3.Cross(W, r);

        // the density over the density at the surface, zero without an atmosphere
        public double RelativeDensity(V3 r) => Atmosphere ? AscentProblem.NormalizedDensity(r.magnitude, RBody, H0).M : 0;

        // the angle between the thrust direction u and the velocity relative to the surface, in radians, zero at rest
        public double AngleOfAttack(V3 r, V3 v, V3 u)
        {
            V3 vr = SurfaceVelocity(r, v);
            if (vr.sqrMagnitude <= 0 || u.sqrMagnitude <= 0)
                return 0;
            return Atan2(V3.Cross(vr, u).magnitude, V3.Dot(vr, u));
        }

        // the dynamic pressure, from the velocity relative to the surface (in Pa in SI units), zero without an atmosphere
        public double DynamicPressure(V3 r, V3 v) => 0.5 * Rho0 * RelativeDensity(r) * SurfaceVelocity(r, v).sqrMagnitude;
    }
}
