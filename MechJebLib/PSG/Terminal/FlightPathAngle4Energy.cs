/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using static System.Math;
using static MechJebLib.Utils.AutoDiff;

namespace MechJebLib.PSG.Terminal
{
    public readonly struct FlightPathAngle4Energy : ITerminal
    {
        private readonly double _rT;
        private readonly double _gammaT;
        private readonly double _incT;
        private readonly double _lanT;

        private readonly V3 _iHT;

        public FlightPathAngle4Energy(double gammaT, double rT, double incT, double lanT)
        {
            // rT is the user's burnout altitude, which is not clamped for fixed burntime rockets
            Check.Finite(gammaT, nameof(gammaT));
            Check.PositiveFinite(rT, nameof(rT));
            Check.Finite(incT, nameof(incT));
            Check.Finite(lanT, nameof(lanT));

            NumConstraints = 4;
            _rT = rT;
            _incT = incT;
            _lanT = lanT;
            _gammaT = gammaT;
            _iHT = Astro.HunitFromKeplerian(Abs(_incT), _lanT);
        }

        public ITerminal Rescale(Scale scale)  => new FlightPathAngle4Energy(_gammaT, _rT / scale.LengthScale, _incT, _lanT);
        public double    TargetOrbitalEnergy() => double.PositiveInfinity;
        public double    IncT()                => _incT;
        public double    GuessRadius()         => _rT;
        public double    GuessVelocity()       => -1;
        public double    GuessFPA()            => _gammaT;

        public int NumConstraints { get; }

        public void Constraints(double[] x, (int, int, int) ri, (int, int, int) vi, double[] f, alglib.sparsematrix j, ref int ci)
        {
            double gammaT = _gammaT;
            double rT = _rT;
            V3 iHT = _iHT;

            var rf = V3.CopyFromIndices(x, ri);
            var vf = V3.CopyFromIndices(x, vi);

            ci = ApplyScalarConstraintV3(f, j, ci, FlightPathAngleConstraint, new[] { rf, vf }, new[] { ri, vi });
            ci = ApplyScalarConstraintV3(f, j, ci, RadiusConstraint, new[] { rf }, new[] { ri });
            ci = ApplyScalarConstraintV3(f, j, ci, RadiusOrthogonalityConstraint, new[] { rf }, new[] { ri });
            ci = ApplyScalarConstraintV3(f, j, ci, VelocityOrthogonalityConstraint, new[] { vf }, new[] { vi });

            return;

            Dual FlightPathAngleConstraint(DualV3[] p) => DualV3.Dot(p[0], p[1]) / (rT * p[1].magnitude) - Sin(gammaT);

            Dual RadiusConstraint(DualV3[] p) => DualV3.Dot(p[0], p[0]) / (rT * rT) - 1.0;

            Dual RadiusOrthogonalityConstraint(DualV3[] p) => DualV3.Dot(p[0], iHT);

            Dual VelocityOrthogonalityConstraint(DualV3[] p) => DualV3.Dot(p[0], iHT);
        }

        public ITerminal GetFPA() => this;

        public bool IsFPA() => true;
    }
}
