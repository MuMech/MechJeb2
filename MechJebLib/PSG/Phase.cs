/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Text;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.PSG
{
    public class Phase : IDisposable
    {
        // starting mass of the phase/stage
        public double M0;

        // ending mass of the phase/stage
        public double Mf;

        // minimum mass constraint used by the optimizer, other callers should use Mf vs. MinM
        public double MinM;

        // burntime of the stage
        public double Bt;

        // the least distance from the planet's center the optimizer flies the phase at, 0 for no limit
        // (PhaseCollection.HoldsMinRadius)
        public double MinRadius;

        // minimum coast/burn time of the phase
        public double MinT;

        // maximum coast/burn time of the phase (can be infinite)
        public double MaxT;

        // thrust in a vacuum ignoring backpressure (0 for coast)
        public double VacThrust;

        // exhaust velocity in vacuum (0 for coast, infinite for infinite stage)
        public double VexVacuum;

        // exhaust velocity at current conditions (0 for coast)
        public double VexCurrent;

        // mdot of phase (0 for coast or infinite stage)
        public double Mdot;

        // the optimizer's throttle floor: the engine minimum clamped up to AscentProblem.CLAMPED_MINTHROTTLE (0 for coast)
        public double MinThrottle;

        // assigned in the solution for a stage which needs a precise shutdown.
        // (AllowShutdown stages which the optimizer burns to completion do not get this tag, and coasts never do)
        public bool PreciseShutdown;

        // assigned in the solution for the 'top' of the rocket.
        public bool TerminalStage;

        // assigned in the solution for a burn the optimizer ends with propellant left in the stage (an AllowShutdown burn it
        // shut down early), which guidance then cuts at its planned end rather than letting it burn out
        public bool PropellantLeft;

        // assigned in the solution for a phase guidance never flies: one the optimizer left too short to fly (under
        // SolutionBuilder.SKIP_TIME, such as a coast it shrank to nothing), and the pruned stages after the terminal stage.  The
        // phase stays in the Solution, whose phases line up with the optimizer's for the warm start of the next solve.
        public bool Skip;

        // mass continuity assigned to the last two stages in a burn-coast-burn sequence in the same phase (coast during)
        public bool MassContinuity;

        // false in between two guidedburn-guidedburn phases, true for anything else.
        public bool ControlContinuity;

        // true if the stage is inertially fixed
        public bool Unguided;

        // the vertical rise off the ground at full throttle (VerticalRise), presolved ahead of the optimizer: the first phase of
        // a Solution computed on the ground, of the first stage's burn, but never one of the optimizer's phases and never steered
        public bool Rise;

        // the pitchover of the first stage off the pad (AscentBuilder.PadStart, Ascent.SplitForPitchover): the stage's first
        // phase, for a fixed time, with the thrust turned from the velocity relative to the surface by an angle growing
        // linearly to the kick, towards its heading, from straight up (AscentProblem.PitchoverDirection), which the zero-lift
        // gravity turn after it decays from
        public bool Pitchover;

        // the zero-lift gravity turn of the stage after the pitchover (Problem.ZeroLift), or of a whole stage it is carried on
        // through (Ascent.CarryGravityTurn): thrust at full throttle along the velocity relative to the surface, once the
        // pitchover's turn from it has decayed (AscentProblem.OffsetDirection), with no control of its own, until guidance
        // takes over the rest of a stage past max Q (Problem.QGuidance, Ascent.SplitForGuidance)
        public bool ZeroLift;

        // true if this phase has been converted to normalized units
        public bool Normalized;

        // if this stage is allowed to let the optimizer tune the burntime
        public bool AllowShutdown;

        // the KSP stage of the rocket (KSP stage sequencing number)
        public int KSPStage;

        // the MJ phase of the rocket (index into stage stats)
        public int MJPhase;

        // index into the FlightPlan's Stages of the stage this phase was built from (-1 without a FlightPlan)
        public int FlightPlanIndex = -1;

        public double Tau         => Coast ? double.PositiveInfinity : VexVacuum / VacThrust * M0;
        public bool   Coast       => VacThrust == 0;
        public bool   Infinite    => VacThrust > 0 && Mdot == 0;
        public bool   GuidedCoast => Coast && !Unguided;

        // one thrust direction and throttle for the whole phase, rather than one at each collocation point (the pitchover's
        // is the direction its ramp ends at)
        public bool FixedControl => Unguided || Pitchover;

        // no control decision variables at all
        public bool NoControl => GuidedCoast || ZeroLift;

        private static readonly ObjectPool<Phase> _pool = new ObjectPool<Phase>(New, Clear);

        private Phase()
        {
        }

        private static Phase New() => new Phase();

        private static void Clear(Phase phase)
        {
            phase.M0 = 0;
            phase.Mf = 0;
            phase.MinM = 0;
            phase.MinRadius = 0;
            phase.Bt = 0;
            phase.MaxT = 0;
            phase.MinT = 0;
            phase.VexVacuum = 0;
            phase.VexCurrent = 0;
            phase.Mdot = 0;
            phase.MinThrottle = 0;
            phase.VacThrust = 0;

            phase.PreciseShutdown = false;
            phase.TerminalStage = false;
            phase.PropellantLeft = false;
            phase.Skip = false;
            phase.MassContinuity = false;
            phase.Unguided = false;
            phase.Rise = false;
            phase.Pitchover = false;
            phase.ZeroLift = false;
            phase.Normalized = false;
            phase.AllowShutdown = false;

            phase.KSPStage = 0;
            phase.MJPhase = 0;
            phase.FlightPlanIndex = -1;
        }

        public static Phase Rent() => _pool.Borrow();

        public Phase DeepCopy()
        {
            var newPhase = (Phase)MemberwiseClone();

            return newPhase;
        }

        private void Set(double m0, double vacThrust, double ispVacuum, double mf, double bt, int kspStage, int mjPhase, double ispCurrent = -1)
        {
            KSPStage = kspStage;
            MJPhase = mjPhase;
            M0 = m0;
            Mf = mf;
            MinM = mf;
            Bt = bt;
            VacThrust = vacThrust;
            VexVacuum = ispVacuum * G0;
            VexCurrent = ispCurrent >= 0 ? ispCurrent * G0 : VexVacuum;
            Mdot = VexVacuum == 0 ? 0 : vacThrust / VexVacuum;
        }

        public Phase Rescale(Scale scale)
        {
            var phase = (Phase)MemberwiseClone();

            phase.RescaleInPlace(scale);

            return phase;
        }

        // Rescale without the copy, for a caller that owns a pooled phase and can't allocate one
        public void RescaleInPlace(Scale scale)
        {
            CheckDebug.False(Normalized);

            VexVacuum /= scale.VelocityScale;
            VexCurrent /= scale.VelocityScale;
            VacThrust /= scale.ForceScale;
            Mdot /= scale.MdotScale;
            Bt /= scale.TimeScale;
            MinT /= scale.TimeScale;
            MaxT /= scale.TimeScale;
            M0 /= scale.MassScale;
            Mf /= scale.MassScale;
            MinM /= scale.MassScale;
            MinRadius /= scale.LengthScale;
            Normalized = true;
        }

        // the inverse of Rescale, back to SI units
        public Phase DeNormalize(Scale scale)
        {
            CheckDebug.True(Normalized);

            var phase = (Phase)MemberwiseClone();

            phase.VexVacuum = VexVacuum * scale.VelocityScale;
            phase.VexCurrent = VexCurrent * scale.VelocityScale;
            phase.VacThrust = VacThrust * scale.ForceScale;
            phase.Mdot = Mdot * scale.MdotScale;
            phase.Bt = Bt * scale.TimeScale;
            phase.MinT = MinT * scale.TimeScale;
            phase.MaxT = MaxT * scale.TimeScale;
            phase.M0 = M0 * scale.MassScale;
            phase.Mf = Mf * scale.MassScale;
            phase.MinM = MinM * scale.MassScale;
            phase.MinRadius = MinRadius * scale.LengthScale;
            phase.Normalized = false;

            return phase;
        }

        public static Phase NewInfiniteStage()
        {
            Phase phase = Rent();
            phase.Set(1.0, 2.0, double.PositiveInfinity, 1.0, double.PositiveInfinity, -1, -1, -1);

            phase.AllowShutdown = true;
            phase.MinThrottle = 1.0;
            phase.MinT = 0;
            phase.MaxT = double.PositiveInfinity;
            phase.Unguided = false;
            phase.MassContinuity = false;
            phase.Normalized = true;

            return phase;
        }

        public static Phase NewStage(double m0, double mf, double thrust, double isp, int kspStage, int mjPhase,
            bool unguided = false, bool allowShutdown = true, bool massContinuity = false, double ispCurrent = -1, double minThrottle = 1.0)
        {
            CheckDebug.PositiveFinite(m0);
            CheckDebug.PositiveFinite(thrust);
            CheckDebug.PositiveFinite(mf);
            CheckDebug.PositiveFinite(isp);
            CheckDebug.NonNegativeFinite(minThrottle);
            CheckDebug.True(m0 > mf);

            double mdot = thrust / (isp * G0);
            double bt = (m0 - mf) / mdot;

            CheckDebug.PositiveFinite(mdot);

            Phase phase = Rent();
            phase.Set(m0, thrust, isp, mf, bt, kspStage, mjPhase, ispCurrent);

            phase.AllowShutdown = allowShutdown;
            phase.MinThrottle = Clamp(minThrottle, AscentProblem.CLAMPED_MINTHROTTLE, 1.0);
            phase.MinT = allowShutdown ? 0 : bt;
            phase.MaxT = bt / phase.MinThrottle;
            phase.Unguided = unguided;
            phase.MassContinuity = massContinuity;

            return phase;
        }

        public static Phase NewCoast(double m0, double mf, double minT, double maxT, int kspStage, int mjPhase, bool unguided = false, bool massContinuity = false)
        {
            Phase phase = Rent();
            phase.Set(m0, 0, 0, mf, minT, kspStage, mjPhase);

            phase.AllowShutdown = true;
            phase.MinT = minT;
            phase.MaxT = maxT;
            phase.Unguided = unguided;
            phase.MassContinuity = massContinuity;
            return phase;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append($"stage: {KSPStage} m0: {M0:F4} mf: {Mf:F4} thrust: {VacThrust:F4} bt: {MinT:F4}<={Bt:F4}<={MaxT:F4} ve: {VexVacuum:F4}/{VexCurrent:F4} mdot: {Mdot:F4} minThrottle: {MinThrottle:P1}");
            if (Unguided)
                sb.Append(" (unguided)");
            if (Rise)
                sb.Append(" (rise)");
            if (Pitchover)
                sb.Append(" (pitchover)");
            if (ZeroLift)
                sb.Append(" (zero-lift)");
            sb.Append(!AllowShutdown ? " (no shutdown)" : " (allow shutdown)");
            if (MinRadius > 0)
                sb.Append($" (min radius: {MinRadius:F4})");
            if (MassContinuity)
                sb.Append(" (mass-continuity)");
            if (ControlContinuity)
                sb.Append(" (control-continuity)");
            if (PropellantLeft)
                sb.Append(" (propellant-left)");
            if (Skip)
                sb.Append(" (skip)");
            return sb.ToString();
        }

        public double TauFromMass(double m)           => Mdot == 0 ? double.PositiveInfinity : m / Mdot;
        public double BurnTimeFromMass(double m)           => Mdot == 0 ? double.PositiveInfinity : (m - Mf) / Mdot;
        public double DeltaVFromMass(double m0, double mf) => Coast ? 0 : VexVacuum * Log(m0 / mf);

        public void Dispose() => _pool.Release(this);
    }
}
