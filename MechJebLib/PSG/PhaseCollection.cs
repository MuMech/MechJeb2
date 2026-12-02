/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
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

        public void SetControlContinuity()
        {
            this[0].ControlContinuity = false;

            for (int p = 1; p < Count; p++)
            {
                bool thisUnCollocatedControl = this[p].Unguided || this[p].Coast;
                bool prevUnCollocatedControl = this[p - 1].Unguided || this[p - 1].Coast;
                bool eitherIsCoast = this[p].Coast || this[p - 1].Coast;

                if ((thisUnCollocatedControl || prevUnCollocatedControl) && !eitherIsCoast)
                    this[p].ControlContinuity = true;
                else
                    this[p].ControlContinuity = false;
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
