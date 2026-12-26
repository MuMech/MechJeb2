/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Staging
{
    /// <summary>What the staging controller's host does on a tick.</summary>
    public struct StagingCommand
    {
        /// <summary>The rules ask for the next stage and the timer lets it fire now.</summary>
        public bool StageNow;

        /// <summary>The RCS group is held on for this tick, to settle the next stage's propellant.</summary>
        public bool UllageRcs;

        /// <summary>The launch clamps hold: the attitude controller is reset against integral windup.</summary>
        public bool ResetAttitude;
    }

    /// <summary>
    ///     The staging controller: each tick the rules (<see cref="StagingDecision" />) decide, and a stage they ask for goes
    ///     through the <see cref="Timer" />. The host tells the timer <see cref="StageTimer.DecouplerStaged" /> before it fires
    ///     a stage that fires a decoupler, and <see cref="StageTimer.Fired" /> after it fired the stage: a stage the game
    ///     refuses before either (its staging cooldown) leaves the countdown running.
    /// </summary>
    public sealed class StagingController
    {
        /// <summary>The stage limits, the post delay and the pre-delay; other callers' stage requests go through it too.</summary>
        public StageTimer Timer { get; } = new StageTimer();

        public StagingCommand Step<T>(ref T predicates, in StagingInputs inputs, in StagingRuleSettings rules, double time, double dt)
            where T : struct, IStagingPredicates
        {
            var command = new StagingCommand();

            switch (StagingDecision.Decide(ref predicates, in inputs, in rules))
            {
                case StagingAction.STAGE:
                    command.StageNow = Timer.Request(time, dt, inputs.CurrentStage, in rules);
                    break;
                case StagingAction.HOLD_FOR_ULLAGE_RCS:
                    command.UllageRcs = true;
                    break;
                case StagingAction.HOLD_CLAMPS:
                    command.ResetAttitude = true;
                    break;
            }

            return command;
        }
    }
}
