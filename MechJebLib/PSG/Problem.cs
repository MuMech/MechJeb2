/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Interpolants;
using MechJebLib.Primitives;
using MechJebLib.PSG.Terminal;
using MechJebLib.Utils;

namespace MechJebLib.PSG
{
    public readonly struct Problem
    {
        public readonly Scale Scale;
        public readonly ITerminal Terminal;
        public readonly V3 R0;
        public readonly V3 V0;
        public readonly double M0;
        public readonly double T0; // MET (time since liftoff)
        public readonly V3 U0;
        public readonly double Mu;
        public readonly double RBody;
        public readonly double Rho0CdAref;
        public readonly double H0;
        public readonly V3 W;

        /// <summary>
        ///     The vertical rise off the ground presolved ahead of this problem (VerticalRise), normalized, from the MET on the
        ///     ground to T0, or null.  It is not one of the optimizer's phases: each Solution for the problem starts with its own
        ///     copy of it, as its first phase (RisePhase), and it is never evaluated here.
        /// </summary>
        public readonly VecInterpolant? Rise;

        /// <summary>The Phase the vertical rise (Rise) was flown in, flagged Phase.Rise, or null without a rise.</summary>
        public readonly Phase? RisePhase;

        /// <summary>
        ///     The rocket starts on the ground (AscentBuilder.PadStart): from the top of the vertical rise when there is one
        ///     (Rise), and the first stage starts with the pitchover (Ascent.SplitForPitchover).
        /// </summary>
        public readonly bool PadStart;

        /// <summary>The rest of the first stage after the pitchover of a pad start flies the zero-lift gravity turn.</summary>
        public readonly bool ZeroLift;

        /// <summary>The density of the atmosphere at the surface, for its dynamic pressure (0 without an atmosphere).</summary>
        public readonly double Rho0;

        /// <summary>
        ///     The dynamic pressure, past max Q, at which the zero-lift gravity turn hands the rest of its stage over to guidance
        ///     (Ascent.SplitForGuidance), negative when it isn't given.
        /// </summary>
        public readonly double QGuidance;

        // in SI units (rho0 in kg/m³, qGuidance in Pa), normalized here
        public Problem(V3 r0, V3 v0, V3 u0, double m0, double t0, double mu, double rbody, double h0, double rho0CdAref, V3 w, ITerminal terminal,
            bool padStart = false, bool zeroLift = false, double rho0 = 0, double qGuidance = -1)
        {
            Rise = null;
            RisePhase = null;
            PadStart = padStart;
            ZeroLift = zeroLift;
            Scale = Scale.Create(mu, r0.magnitude, m0);
            Mu = mu;
            R0 = r0 / Scale.LengthScale;
            V0 = v0 / Scale.VelocityScale;
            M0 = m0 / Scale.MassScale;
            U0 = u0;
            RBody = rbody / Scale.LengthScale;
            H0 = h0 / Scale.LengthScale;
            Rho0CdAref = rho0CdAref / Scale.MassScale * Scale.LengthScale;
            Rho0 = rho0 / Scale.DensityScale;
            QGuidance = qGuidance >= 0 ? qGuidance / Scale.PressureScale : -1;
            Terminal = terminal.Rescale(Scale);
            T0 = t0 / Scale.TimeScale;
            W = w * Scale.TimeScale;
        }

        public Problem(Scale scale, V3 r0, V3 v0, V3 u0, double m0, double t0, double mu, double rbody, double h0, double rho0CdAref, V3 w, ITerminal terminal,
            VecInterpolant? rise = null, Phase? risePhase = null, bool padStart = false, bool zeroLift = false, double rho0 = 0,
            double qGuidance = -1)
        {
            Check.True((rise == null) == (risePhase == null), "a vertical rise comes with the Phase it was flown in");

            Rise = rise;
            RisePhase = risePhase;
            PadStart = padStart;
            ZeroLift = zeroLift;
            Scale = scale;
            Mu = mu;
            R0 = r0;
            V0 = v0;
            M0 = m0;
            U0 = u0;
            RBody = rbody;
            H0 = h0;
            Rho0CdAref = rho0CdAref;
            Rho0 = rho0;
            QGuidance = qGuidance;
            Terminal = terminal;
            T0 = t0;
            W = w;
        }
    }
}
