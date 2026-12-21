/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Functions;
using MechJebLib.Primitives;
using static MechJebLib.Utils.AutoDiff;
using static System.Math;

namespace MechJebLib.PSG.Terminal
{
    public readonly struct Kepler4 : ITerminal
    {
        private readonly double _smaT;
        private readonly double _eccT;
        private readonly double _incT;
        private readonly double _lanT;
        private readonly V3 _hT;

        // nearly circular targets insert at the periapsis with these rows instead, see CircularTargets
        private readonly FlightPathAngle5? _periapsis;

        public Kepler4(double smaT, double eccT, double incT, double lanT)
        {
            _smaT = smaT;
            _eccT = eccT;
            _incT = incT;
            _lanT = lanT;
            _hT = Astro.HvecFromKeplerian(1.0, _smaT, _eccT, Abs(_incT), _lanT);

            if (CircularTargets.IsCircular(eccT))
            {
                double rT = Astro.PeriapsisFromKeplerian(smaT, eccT);
                _periapsis = new FlightPathAngle5(0, rT, Astro.VelocityFromRadiusSMA(1.0, rT, smaT), incT, lanT);
                NumConstraints = _periapsis.Value.NumConstraints;
            }
            else
            {
                _periapsis = null;
                NumConstraints = 4;
            }
        }

        public ITerminal Rescale(Scale scale)  => new Kepler4(_smaT / scale.LengthScale, _eccT, _incT, _lanT);
        public double    TargetOrbitalEnergy() => -1.0 / (2.0 * _smaT);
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

            V3 hT = _hT;
            double eccT = _eccT;

            var rf = V3.CopyFromIndices(x, ri);
            var vf = V3.CopyFromIndices(x, vi);

            ci = ApplyScalarConstraintV3(f, j, ci, EccVecMagnitudeConstraint, new[] { rf, vf }, new[] { ri, vi });
            ci = ApplyVectorConstraintV3(f, j, ci, AngularMomentumConstraint, new[] { rf, vf }, new[] { ri, vi });

            return;

            Dual EccVecMagnitudeConstraint(DualV3[] p) => (DualV3.Cross(p[1], DualV3.Cross(p[0], p[1])) - p[0].normalized).magnitude - eccT;

            DualV3 AngularMomentumConstraint(DualV3[] p) => DualV3.Cross(p[0], p[1]) - hT;
        }
    }
}
