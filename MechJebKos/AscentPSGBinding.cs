/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using kOS.Safe.Encapsulation;
using kOS.Safe.Encapsulation.Suffixes;
using kOS.Safe.Exceptions;
using kOS.Safe.Utilities;

namespace MuMech.MechJebKos
{
    // ADDONS:MECHJEB:ASCENT:PSG - the PSG (powered-explicit-guidance) ascent autopilot.
    //
    // Shared ascent settings come from the base; this adds the PSG-only targeting (apoapsis / attach
    // altitude / flight-path-angle / argument-of-periapsis), guidance tuning, and coast/spinup
    // staging, plus the LAN-targeted timed launches (which MechJeb only offers for PSG).
    //
    // NOTE: the PSG unguided/fixed stage *lists* (EditableIntList) are not yet exposed -- they need a
    // kOS list wrapper. The scalar coast/spinup stage settings are here.
    [KOSNomenclature("MechJebAscentPSG")]
    public class AscentPSGBinding : AscentBindingBase<MechJebModulePSGAutopilot>
    {
        private const double DEG2RAD = Math.PI / 180.0;
        private const double RAD2DEG = 180.0 / Math.PI;

        public AscentPSGBinding(Func<MechJebCore?> core) : base(core) { }

        protected override AscentType TargetType => AscentType.PSG;

        protected override void InitializeTypeSuffixes()
        {
            // --- target orbit (PSG) ---
            AddSuffix("PERIAPSISALTITUDE", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.PeriapsisAltitude.Val,
                value => Core.PSGSimulation.PeriapsisAltitude.Val = value, "Target periapsis altitude in meters."));
            AddSuffix("APOAPSISALTITUDE", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.ApoapsisAltitude.Val,
                value => Core.PSGSimulation.ApoapsisAltitude.Val = value, "Target apoapsis altitude in meters."));
            AddSuffix("BURNOUTALTITUDEFLAG", new SetSuffix<BooleanValue>(() => Core.PSGSimulation.BurnoutAltitudeFlag,
                value => Core.PSGSimulation.BurnoutAltitudeFlag = value,
                "Attach the guidance solution at BURNOUTALTITUDE (implied when every stage has a fixed burn time)."));
            AddSuffix("BURNOUTALTITUDE", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.BurnoutAltitude.Val,
                value => Core.PSGSimulation.BurnoutAltitude.Val = value,
                "Altitude (m) at which to attach the guidance solution. Always used (as the burnout altitude) when every stage has a fixed burn time; otherwise only used when BURNOUTALTITUDEFLAG is true."));
            AddSuffix("FPA", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.FPA.Val * RAD2DEG,
                value => Core.PSGSimulation.FPA.Val = value * DEG2RAD, "Target flight path angle at attach altitude in degrees."));
            AddSuffix("INC", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.Inc.Val,
                value => Core.PSGSimulation.Inc.Val = value, "Target orbital inclination in degrees."));
            AddSuffix("LAN", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.LAN.Val,
                value => Core.PSGSimulation.LAN.Val = value, "Target longitude of the ascending node in degrees."));
            AddSuffix("ARGP", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.ArgP.Val * RAD2DEG,
                value => Core.PSGSimulation.ArgP.Val = value * DEG2RAD, "Target argument of periapsis in degrees."));
            AddSuffix("ARGPFLAG", new SetSuffix<BooleanValue>(() => Core.PSGSimulation.ArgPFlag,
                value => Core.PSGSimulation.ArgPFlag = value, "Target a specific argument of periapsis."));

            // --- guidance tuning ---
            AddSuffix("PITCHSTARTHEIGHT", new SetSuffix<ScalarValue>(() => AscentSettings.PitchStartHeight.Val,
                value => AscentSettings.PitchStartHeight.Val = value, "Height (m) of the vertical rise off the pad, before the pitch-over."));
            AddSuffix("CLOSEDLOOPTHRESHOLD", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.ClosedLoopThreshold.Val,
                value => Core.PSGSimulation.ClosedLoopThreshold.Val = value,
                "Dynamic pressure (Pa), past max Q, where closed-loop guidance takes over from the zero-lift gravity turn (100 or more)."));
            AddSuffix("PITCHRATE", new SetSuffix<ScalarValue>(() => AscentSettings.PitchRate.Val,
                value => AscentSettings.PitchRate.Val = value,
                "Unused: PSG plans its own pitch-over, from PITCHSTARTHEIGHT. Kept so older scripts still run."));
            AddSuffix("CD", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.Cd.Val,
                value => Core.PSGSimulation.Cd.Val = value, "Drag coefficient used by the guidance model."));
            AddSuffix("AREF", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.Aref.Val,
                value => Core.PSGSimulation.Aref.Val = value, "Reference area (m^2) used by the guidance model (0 = auto)."));
            AddSuffix("LIMITQA", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.LimitQa.Val,
                value => Core.PSGSimulation.LimitQa.Val = value, "Q-alpha (dynamic-pressure x AoA) limit for the ascent."));

            // --- coast ---
            AddSuffix("MINDELTAV", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.MinDeltaV.Val,
                value => Core.PSGSimulation.MinDeltaV.Val = value, "Minimum stage delta-V (m/s) before PSG will coast."));
            AddSuffix("MAXCOAST", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.MaxCoast.Val,
                value => Core.PSGSimulation.MaxCoast.Val = value, "Maximum coast duration in seconds."));
            AddSuffix("MINCOAST", new SetSuffix<ScalarValue>(() => Core.PSGSimulation.MinCoast.Val,
                value => Core.PSGSimulation.MinCoast.Val = value, "Minimum coast duration in seconds."));

            // --- spinup ---
            AddSuffix("SPINUPLEADTIME", new SetSuffix<ScalarValue>(() => AscentSettings.SpinupLeadTime.Val,
                value => AscentSettings.SpinupLeadTime.Val = value, "Lead time (s) before staging to begin spinup."));
            AddSuffix("SPINUPANGULARVELOCITY", new SetSuffix<ScalarValue>(() => AscentSettings.SpinupAngularVelocity.Val,
                value => AscentSettings.SpinupAngularVelocity.Val = value, "Target spin rate in radians/second."));

            // --- PSG-only timed launches ---
            AddSuffix("LAUNCHTOLAN", new OneArgsSuffix<ScalarValue, ScalarValue>(LaunchToLan,
                "Engage and start a timed launch to the given LAN (degrees). Returns the scheduled launch UT."));
            AddSuffix("LAUNCHTOTARGETLAN", new NoArgsSuffix<ScalarValue>(LaunchToTargetLan,
                "Engage and start a timed launch matching the current target's LAN (requires a target in the same SoI). Returns the scheduled launch UT."));

            // --- guidance solution (read-only) ---
            // PSG can take ~20s to converge an initial solution from a cold start. Staging before there
            // is a solution drops the rocket on the pad, so a launch script that stages itself should wait on HASSOLUTION
            // (e.g. "WAIT UNTIL ADDONS:MECHJEB:ASCENT:PSG:HASSOLUTION") before releasing the clamps. Starting a timed launch
            // clears the solution until the optimizer solves again, and MechJeb holds its own T-0 staging until then.
            AddSuffix("HASSOLUTION", new Suffix<BooleanValue>(() => Core.PSGAutopilot.Solution != null,
                "True once the optimizer has produced a guidance solution; starting a timed launch clears it until the optimizer solves again. Wait on this before staging to launch manually (a timed launch holds its own staging until there is one)."));
            AddSuffix("GUIDANCESTATUS", new Suffix<StringValue>(() => Core.PSGAutopilot.GuidanceStatus,
                "PSG guidance status: ENABLED (no solution yet), INITIALIZED (a solution, holding on the pad for the countdown), BURNING (from ignition on the pad), COASTING, TERMINAL_STAGING (staging off a cut stage), TERMINAL, TERMINAL_RCS or FINISHED. STATE gives the autopilot's own states."));
            AddSuffix("STATE", new Suffix<StringValue>(() => Core.PSGAutopilot.State.ToString(),
                "PSG ascent autopilot state: PRELAUNCH, VERTICAL_ASCENT, PITCHOVER, GRAVITY_TURN, BURNING, JETTISON, COASTING, TERMINAL, TERMINAL_RCS or FINISHED (use HASSOLUTION to wait for a solution)."));
            AddSuffix("VGO", new Suffix<ScalarValue>(() => Core.PSGAutopilot.Vgo,
                "Velocity-to-go of the current guidance solution in m/s."));
            AddSuffix("TGO", new Suffix<ScalarValue>(() => Core.PSGAutopilot.Tgo,
                "Time-to-go (until the end of the burn) of the current guidance solution in seconds."));
            AddSuffix("HEADING", new Suffix<ScalarValue>(() => Core.PSGAutopilot.Heading,
                "Guidance-commanded heading in degrees."));
            AddSuffix("PITCH", new Suffix<ScalarValue>(() => Core.PSGAutopilot.Pitch,
                "Guidance-commanded pitch in degrees."));
            AddSuffix("INFEASIBILITY", new Suffix<ScalarValue>(() => Core.PSGSimulation.LastInfeasibility,
                "Infeasibility (constraint residual norm) of the last optimizer run; near zero is converged."));
            AddSuffix("STALENESS", new Suffix<ScalarValue>(() => Core.PSGSimulation.Staleness,
                "Age in seconds of the most recent optimizer solution."));
            AddSuffix("SUCCESSFULCONVERGES", new Suffix<ScalarValue>(() => Core.PSGSimulation.SuccessfulConverges,
                "Count of successful optimizer convergences since the autopilot was engaged."));
        }

        private ScalarValue LaunchToLan(ScalarValue degrees)
        {
            if (!Core.vessel.LandedOrSplashed)
                throw new KOSException("Launch to LAN requires the vessel to be landed.");

            Engage();
            Core.PSGSimulation.LAN.Val = degrees;
            return Core.LaunchCountdown.StartToLan();
        }

        private ScalarValue LaunchToTargetLan()
        {
            Orbit targetOrbit = Core.Target.TargetOrbit;
            if (!Core.Target.NormalTargetExists || targetOrbit == null || targetOrbit.referenceBody != Core.vessel.mainBody)
                throw new KOSException("Launch to target LAN requires a target in the same sphere of influence.");
            if (!Core.vessel.LandedOrSplashed)
                throw new KOSException("Launch to target LAN requires the vessel to be landed.");

            Engage();
            return Core.LaunchCountdown.StartToTargetLan();
        }
    }
}
