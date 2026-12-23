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
    /// <summary>
    ///     A target orbit with a fixed argument of periapsis and a free LAN, such as a Molniya orbit.  With h and the
    ///     inclination fixed, the last two rows are the components of the eccentricity vector across and along the ascending
    ///     node: e sin(argp) and e cos(argp).  Together they fix both the eccentricity and the argument of periapsis, without
    ///     the 180 degree ambiguity of a single row for the angle.  Both components come with a factor of sin(inc), which is
    ///     divided out by the target's: undivided the rows shrink with it and solves for low inclinations crawl (see
    ///     InclinationConstraints), and the state's own sin(inc) would be singular on the way through the equator.
    /// </summary>
    public readonly struct Kepler4Argp : ITerminal
    {
        private readonly double _smaT;
        private readonly double _eccT;
        private readonly double _incT;
        private readonly double _argpT;
        private readonly double _hTm;
        private readonly double _sinIncT;

        // The argument of periapsis means nothing without a node or a periapsis, so equatorial targets (InclinationConstraints)
        // and nearly circular ones (CircularTargets) leave it free.  The rows need that for the equatorial ones, which it costs
        // nothing: the free LAN already leaves the longitude of periapsis free.  They are regular on a circular orbit, that is
        // only what Kepler5 does as well.
        private readonly Kepler3? _freeArgp;

        public Kepler4Argp(double smaT, double eccT, double incT, double argpT)
        {
            _smaT = smaT;
            _eccT = eccT;
            _incT = incT;
            _argpT = argpT;

            _hTm = Astro.HmagFromKeplerian(1.0, _smaT, _eccT);

            // a negative inclination is a launch to the south, the orbit's is its magnitude
            _sinIncT = Sin(Abs(_incT));

            if (InclinationConstraints.IsEquatorial(incT) || CircularTargets.IsCircular(eccT))
            {
                _freeArgp = new Kepler3(smaT, eccT, incT);
                NumConstraints = _freeArgp.Value.NumConstraints;
            }
            else
            {
                _freeArgp = null;
                NumConstraints = 3 + InclinationConstraints.NumConstraints(incT);
            }
        }

        public ITerminal Rescale(Scale scale)  => new Kepler4Argp(_smaT / scale.LengthScale, _eccT, _incT, _argpT);
        public double    TargetOrbitalEnergy() => -1.0 / (2.0 * _smaT);
        public double    IncT()                => _incT;
        public double    GuessRadius()         => Astro.PeriapsisFromKeplerian(_smaT, _eccT);
        public double    GuessVelocity()       => Astro.VelocityFromRadiusSMA(1.0,  GuessRadius(), _smaT);
        public double    GuessFPA()            => 0;

        public int NumConstraints { get; }

        public void Constraints(double[] x, (int, int, int) ri, (int, int, int) vi, double[] f, alglib.sparsematrix j, ref int ci)
        {
            if (_freeArgp is { } freeArgp)
            {
                freeArgp.Constraints(x, ri, vi, f, j, ref ci);
                return;
            }

            double hTm = _hTm;
            double sinIncT = _sinIncT;
            double eSinArgpT = _eccT * Sin(_argpT);
            double eCosArgpT = _eccT * Cos(_argpT);

            var rf = V3.CopyFromIndices(x, ri);
            var vf = V3.CopyFromIndices(x, vi);

            ci = ApplyScalarConstraintV3(f, j, ci, AngularMomentumMagnitudeConstraint, new[] { rf, vf }, new[] { ri, vi });
            ci = InclinationConstraints.Apply(_incT, rf, vf, ri, vi, f, j, ci);
            ci = ApplyScalarConstraintV3(f, j, ci, EccVecAcrossNodeConstraint, new[] { rf, vf }, new[] { ri, vi });
            ci = ApplyScalarConstraintV3(f, j, ci, EccVecAlongNodeConstraint, new[] { rf, vf }, new[] { ri, vi });

            return;

            Dual AngularMomentumMagnitudeConstraint(DualV3[] p) => DualV3.Cross(p[0], p[1]).sqrMagnitude / (hTm * hTm) - 1.0;

            // e_z = e sin(inc) sin(argp)
            Dual EccVecAcrossNodeConstraint(DualV3[] p) => EccVec(p).z / sinIncT - eSinArgpT;

            // (h x e)_z = (zhat x h) . e = |h| e sin(inc) cos(argp), with zhat x h pointing at the ascending node
            Dual EccVecAlongNodeConstraint(DualV3[] p) => DualV3.Cross(DualV3.Cross(p[0], p[1]), EccVec(p)).z / (hTm * sinIncT) - eCosArgpT;

            static DualV3 EccVec(DualV3[] p) => DualV3.Cross(p[1], DualV3.Cross(p[0], p[1])) - p[0].normalized;
        }
    }
}
