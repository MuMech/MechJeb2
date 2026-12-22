/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.PSG
{
    public class PhaseCollection : List<Phase>
    {
        public int LastShutdownStage = -1;

        public PhaseCollection DeepCopy()
        {
            var dup = new PhaseCollection();

            foreach (Phase phase in this)
                dup.Add(phase.DeepCopy());

            dup.LastShutdownStage = LastShutdownStage;

            return dup;
        }

        // the coast in a burn-coast-burn (coast-during) sequence
        public bool IsDuringCoast(int p) =>
            p > 0 && this[p].Coast && this[p].MassContinuity && !this[p - 1].Coast && this[p - 1].AllowShutdown;

        /// <summary>
        ///     Burn p is a part of a stage that the next phase burns on from, with mass continuity, rather than the end of it:
        ///     the pitchover (Ascent.SplitForPitchover), and the zero-lift gravity turn that hands over to guidance
        ///     (Ascent.SplitForGuidance).  The stage's end, its staging and its end mass are the last part's.  The burn before a
        ///     coast-during is not one: a coast follows it.
        /// </summary>
        public static bool ContinuesStage(IList<Phase> phases, int p) =>
            p + 1 < phases.Count && !phases[p].Coast && !phases[p + 1].Coast && phases[p + 1].MassContinuity;

        public bool ContinuesStage(int p) => ContinuesStage(this, p);

        // the zero-lift gravity turn ends where guidance takes over the rest of its stage, at the handover's dynamic pressure
        public bool HandsOverToGuidance(int p) => this[p].ZeroLift && ContinuesStage(p);

        /// <summary>
        ///     Phase p's MinRadius is a constraint at its grid point k: at its collocation points, as the throttle's are, and at
        ///     its start when the phase before it isn't held as high, whose end it is.  The first collocation point is a fifth
        ///     of the way into the first node, half a minute into a long coast, so without its start the phase could begin
        ///     kilometers under the limit on its way up.  The other ends of the nodes have none: a phase's end is the next one's
        ///     start, or the terminal constraints', and two active limits on one point would be linearly dependent (LICQ).  The
        ///     first phase starts at the problem's initial position, which nothing can move.  The path can dip under the limit
        ///     between these points, so it needs a margin.  This is the only place that decides: the rows (AscentProblem.
        ///     MinRadiusConstraints), their count (VariableProxy) and their bounds (Optimizer) all ask it.
        /// </summary>
        public bool HoldsMinRadius(int p, int k) =>
            this[p].MinRadius > 0 && (k % 3 != 0 || (k == 0 && p > 0 && this[p].MinRadius > this[p - 1].MinRadius));

        // A burn next to a burn with a fixed control has its control tied to that one at the boundary: a burn after the
        // pitchover starts at the thrust the pitchover ends at.  A zero-lift gravity turn has no control of its own, but carries
        // on the pitch program's turn from the pitchover, or from the gravity turn of the stage before it (AscentProblem.
        // ContinuityConstraints), so it always follows one of them.  Nothing ties guidance to the gravity turn it takes over
        // from.
        public void SetControlContinuity()
        {
            Check.False(this[0].ZeroLift, "a zero-lift gravity turn follows the pitchover");
            this[0].ControlContinuity = false;

            for (int p = 1; p < Count; p++)
            {
                Phase prev = this[p - 1];
                Phase phase = this[p];

                if (phase.ZeroLift)
                {
                    Check.True(prev.Pitchover || prev.ZeroLift, "a zero-lift gravity turn follows the pitchover or another one");
                    phase.ControlContinuity = true;
                }
                else if (prev.ZeroLift || prev.Coast || phase.Coast)
                    phase.ControlContinuity = false;
                else
                    phase.ControlContinuity = prev.FixedControl || phase.FixedControl;
            }
        }

        public void FixLastShutdownStage()
        {
            LastShutdownStage = -1;
            for (int i = Count - 1; i >= 0; i--)
            {
                if (!this[i].AllowShutdown || this[i].Coast)
                    continue;

                LastShutdownStage = i;
                break;
            }

            if (LastShutdownStage < 0)
                return;

            Phase phase = this[LastShutdownStage];
            double maxt = phase.Tau / phase.MinThrottle;
            phase.MaxT = maxt;
            phase.MinM = Sqrt(EPS);
            this[LastShutdownStage] = phase;

            if (LastShutdownStage > 0 && phase.MassContinuity)
            {
                // this is the coast before the massContinuity burn
                phase = this[LastShutdownStage - 1];
                if (!phase.Coast || !phase.MassContinuity)
                    throw new Exception("PSG internal error: phase before masscontinuity burn should be masscontinuity coast");
                phase.MinM = Sqrt(EPS);
                this[LastShutdownStage - 1] = phase;

                if (LastShutdownStage > 1)
                {
                    // this is the burn before the massContinuity coast
                    phase = this[LastShutdownStage - 2];
                    if (phase.Coast || phase.MassContinuity)
                        throw new Exception("PSG internal error: phase before masscontinuity coast should be normal burn");
                    phase.MaxT = maxt;
                    phase.MinM = Sqrt(EPS);
                    this[LastShutdownStage - 2] = phase;
                }
            }
        }

        public bool IsLastShutdownStage(Phase phase)
        {
            return LastShutdownStage >= 0 && this[LastShutdownStage] == phase;
        }
    }
}
