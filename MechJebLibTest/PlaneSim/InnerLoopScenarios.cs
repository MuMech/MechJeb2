/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>What a bank step of 30° looks like.</summary>
    public readonly struct BankStepResult
    {
        public readonly bool   Flown;
        public readonly double Overshoot, RiseTime, Sideslip, Activity, BankError, ClimbError, SpeedError, LowestGain, HighestAngle;
        public readonly double LowestRateGain, LateRate;

        public BankStepResult(TestFlight flight, double climb)
        {
            List<FlightSample> record = flight.Record;
            Flown = !flight.Lost;
            List<FlightSample> turning = record.Where(s => s.Time >= BankStep.START && s.Time < BankStep.BACK).ToList();
            List<FlightSample> end = record.Where(s => s.Time > record[record.Count - 1].Time - 2).ToList();
            List<FlightSample> late = record.Where(s => s.Time > record[record.Count - 1].Time - 4).ToList();

            Overshoot    = turning.Count > 0 ? turning.Max(s => s.Bank) - BankStep.BANK : double.NaN;
            FlightSample risen = turning.FirstOrDefault(s => s.Bank > 0.9 * BankStep.BANK);
            RiseTime     = risen.Time > 0 ? risen.Time - BankStep.START : double.PositiveInfinity;
            Sideslip     = record.Max(s => Abs(s.Sideslip));
            HighestAngle = record.Max(s => s.AngleOfAttack);
            BankError    = end.Average(s => s.Bank);
            ClimbError   = end.Average(s => s.ClimbAngle) - climb;
            SpeedError   = end.Average(s => s.Speed) - flight.StartSpeed;
            LowestGain   = record.Min(s => s.Gain);

            LowestRateGain = record.Min(s => s.RateGain);
            LateRate       = late.Max(s => s.Rate.magnitude);

            double sum = 0;
            for (int i = 1; i < late.Count; i++)
            {
                V3 move = late[i].Controls - late[i - 1].Controls;
                sum += Max(Abs(move.x), Max(Abs(move.y), Abs(move.z)));
            }

            Activity = sum / Max(late.Count - 1, 1);
        }

        public override string ToString() =>
            $"{(Flown ? "yes" : "LOST"),-5}{Overshoot,8:F1}{RiseTime,7:F1}{Sideslip,7:F1}{HighestAngle,7:F1}{BankError,8:F2}{ClimbError,8:F2}{SpeedError,8:F1}{Activity,9:F4}{LowestGain,7:F2}{LowestRateGain,7:F2}{LateRate,7:F1}";

        public const string HEADER = "flown    over   rise   slip  alpha    bank   climb   speed activity   gain  rateK   rate";
    }

    public static class BankStep
    {
        public const double START = 5, BACK = 15, CLIMB = 22, END = 32, BANK = 30;

        /// <summary>Banks 30°, comes back, then climbs at 5°; or climbs through all of it.</summary>
        public static BankStepResult Fly(Plane plane, FlightSetup setup, bool climbInTurn = false)
        {
            var flight = new TestFlight(plane, setup);
            flight.FlyUntil(END, time =>
            {
                bool turning = time >= START && time < BACK;
                bool climbing = time >= CLIMB || climbInTurn && turning;
                flight.Targets.Bank       = turning ? Deg2Rad(BANK) : 0;
                flight.Targets.ClimbAngle = climbing ? Deg2Rad(5) : 0;
            });
            return new BankStepResult(flight, plane.FullThrust > 0 ? 5 : double.NaN);
        }
    }
}
