/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Functions;
using MechJebLib.Primitives;
using static MechJebLib.Utils.AutoDiff;

namespace MechJebLib.PSG.Terminal
{
    public readonly struct Kepler3 : ITerminal
    {
        private readonly double _smaT;
        private readonly double _eccT;
        private readonly double _incT;
        private readonly double _hTm;
        private readonly double _energyT;

        // nearly circular targets insert at the periapsis with these rows instead, see CircularTargets
        private readonly FlightPathAngle4? _periapsis;

        public Kepler3(double smaT, double eccT, double incT)
        {
            _smaT = smaT;
            _eccT = eccT;
            _incT = incT;
            _hTm = Astro.HmagFromKeplerian(1.0, _smaT, _eccT);
            _energyT = -1.0 / (2.0 * _smaT);

            if (CircularTargets.IsCircular(eccT))
            {
                double rT = Astro.PeriapsisFromKeplerian(smaT, eccT);
                _periapsis = new FlightPathAngle4(0, rT, Astro.VelocityFromRadiusSMA(1.0, rT, smaT), incT);
                NumConstraints = _periapsis.Value.NumConstraints;
            }
            else
            {
                _periapsis = null;
                NumConstraints = 2 + InclinationConstraints.NumConstraints(incT);
            }
        }

        public ITerminal Rescale(Scale scale)  => new Kepler3(_smaT / scale.LengthScale, _eccT, _incT);
        public double    TargetOrbitalEnergy() => _energyT;
        public double    IncT()                => _incT;
        public double    GuessRadius()         => Astro.PeriapsisFromKeplerian(_smaT, _eccT);
        public double    GuessVelocity()       => Astro.VelocityFromRadiusSMA(1.0,  GuessRadius(), _smaT);
        public double    GuessFPA()            => 0;

        public int NumConstraints { get; }

        public void Constraints(double[] x, (int, int, int) ri, (int, int, int) vi, double[] f, alglib.sparsematrix j, ref int ci)
        {
            if (_periapsis is { } periapsis)
            {
                periapsis.Constraints(x, ri, vi, f, j, ref ci);
                return;
            }

            double hTm = _hTm;
            double energyT = _energyT;

            var rf = V3.CopyFromIndices(x, ri);
            var vf = V3.CopyFromIndices(x, vi);

            // angular momentum / semiparameter
            // energy / sma (problematic because you can't square it + infinite sma for parabolic)
            // periapsis and/or apoapsis
            // eccvec magnitude / eccentricity

            ci = ApplyScalarConstraintV3(f, j, ci, AngularVelocityMagnitudeConstraint, new[] { rf, vf }, new[] { ri, vi });
            ci = ApplyScalarConstraintV3(f, j, ci, OrbitalEnergyConstraint, new[] { rf, vf }, new[] { ri, vi });
            ci = InclinationConstraints.Apply(_incT, rf, vf, ri, vi, f, j, ci);

            return;

            Dual AngularVelocityMagnitudeConstraint(DualV3[] p) => DualV3.Cross(p[0], p[1]).sqrMagnitude / (hTm * hTm) - 1.0;

            Dual OrbitalEnergyConstraint(DualV3[] p) => 0.5 * DualV3.Dot(p[1], p[1]) - 1.0 / p[0].magnitude - energyT;
        }
    }
}
