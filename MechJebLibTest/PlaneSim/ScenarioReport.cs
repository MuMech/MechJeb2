/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;
using Xunit.Abstractions;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>How one landing went, for the table of landings.</summary>
    public struct LandingResult
    {
        public Plane Plane;
        public bool  Far;

        /// <summary>A wheel has touched: without it the four numbers below mean nothing.</summary>
        public bool Touched;

        /// <summary>Along the runway from its threshold [m].</summary>
        public double TouchdownAlong;

        /// <summary>[m/s]</summary>
        public double Sink;

        /// <summary>[m/s]</summary>
        public double TouchdownSpeed;

        /// <summary>Along the runway from its threshold, where the flight ended [m].</summary>
        public double StopsAt;

        /// <summary>Null for a procedure that doesn't go around.</summary>
        public int? GoArounds;

        /// <summary>Null for a procedure that doesn't make plans.</summary>
        public int? Plans;
    }

    /// <summary>
    ///     Writes one line for each plane, collects what is outside the limits, and fails at the end with all of it.  When the
    ///     MECHJEB_PLANE_REPORT environment variable names a file, each landing is also added to it as a line of CSV.  The lines are
    ///     added to what the file has: delete it before a run.
    /// </summary>
    public sealed class ScenarioReport
    {
        private const string TABLE_HEADER =
            "test,plane,far,seed,start,touchdown along [m],sink [m/s],speed [m/s],stops at [m],go-arounds,plans";

        /// <summary>For a test process that has to wait for another one to finish its line.</summary>
        private static readonly TimeSpan _longestWaitForTable = TimeSpan.FromSeconds(30);

        private static readonly object _tableLock = new object();

        private readonly ITestOutputHelper _output;
        private readonly List<string>      _failures = new List<string>();
        private readonly string            _title;
        private readonly int?              _seed;

        // of this report: the table's start column, which tells apart the landings of one scenario
        private int _landings;

        /// <param name="output"></param>
        /// <param name="title"></param>
        /// <param name="columns">The names of the columns, when the lines are a table.</param>
        /// <param name="seed">Of the random starts, for a scenario that has them.</param>
        public ScenarioReport(ITestOutputHelper output, string title, string columns = "", int? seed = null)
        {
            _output = output;
            _title  = title;
            _seed   = seed;
            _output.WriteLine(title);
            if (columns.Length > 0)
                _output.WriteLine($" {"",-26}{columns}");
        }

        public void Line(Plane plane, string text) => _output.WriteLine($" {plane.Name,-26}{text}");

        /// <summary>Adds a landing to the table of landings, if one is asked for.</summary>
        public void Landed(in LandingResult landing)
        {
            _landings++;
            string? path = Environment.GetEnvironmentVariable("MECHJEB_PLANE_REPORT");
            if (!string.IsNullOrEmpty(path))
                Append(path!, TableLine(landing));
        }

        private string TableLine(in LandingResult landing)
        {
            CultureInfo invariant = CultureInfo.InvariantCulture;
            string[] columns =
            {
                $"\"{_title}\"",
                $"\"{landing.Plane.Name}\"",
                landing.Far ? "true" : "false",
                _seed?.ToString(invariant) ?? "",
                // padded, so that sorting the lines as text keeps the order of the starts
                _landings.ToString("D3", invariant),
                landing.Touched ? landing.TouchdownAlong.ToString("F1", invariant) : "",
                landing.Touched ? landing.Sink.ToString("F2", invariant) : "",
                landing.Touched ? landing.TouchdownSpeed.ToString("F2", invariant) : "",
                landing.Touched ? landing.StopsAt.ToString("F1", invariant) : "",
                landing.GoArounds?.ToString(invariant) ?? "",
                landing.Plans?.ToString(invariant) ?? ""
            };
            return string.Join(",", columns);
        }

        private static void Append(string path, string line)
        {
            lock (_tableLock)
            {
                using (FileStream file = OpenAlone(path))
                using (var writer = new StreamWriter(file))
                {
                    if (file.Length == 0)
                        writer.Write(TABLE_HEADER + "\n");
                    writer.Write(line + "\n");
                }
            }
        }

        // test processes that run side by side add to one file: only one of them at a time has it open
        private static FileStream OpenAlone(string path)
        {
            DateTime giveUp = DateTime.UtcNow + _longestWaitForTable;
            while (true)
            {
                try
                {
                    return new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.None);
                }
                catch (IOException e) when (!(e is DirectoryNotFoundException) && DateTime.UtcNow < giveUp)
                {
                    Thread.Sleep(5);
                }
            }
        }

        /// <summary>Fails when the value is above the limit or isn't a number.</summary>
        public void AtMost(Plane plane, string what, double value, double limit)
        {
            if (!(value <= limit))
                _failures.Add($"{plane.Name}: {what} {value:F3}, limit {limit:F3}");
        }

        public void IsTrue(Plane plane, string what, bool condition)
        {
            if (!condition)
                _failures.Add($"{plane.Name}: {what}");
        }

        public void AssertAllPassed()
        {
            foreach (string failure in _failures)
                _output.WriteLine($" FAILED {failure}");
            Assert.True(_failures.Count == 0, string.Join("; ", _failures));
        }

        /// <summary>
        ///     The planes for the scenarios.  Two are left out, because nothing can fly them well.  The reversed pair works
        ///     against the rest, so that plane rolls the wrong way for some commands.  In the FAR form the too unstable fighter
        ///     runs away faster than FAR's surface lag lets anything react.
        /// </summary>
        public static IEnumerable<Plane> Planes(bool far)
        {
            return Fleet.All().Where(plane => plane.Name != Fleet.ReversedPair().Name && !(far && IsTooUnstable(plane)));
        }

        public static bool IsTooUnstable(Plane plane) => plane.Name == Fleet.TooUnstable().Name;

        /// <summary>One pair of elevons does both roll and pitch, so nothing is left when one of them is lost.</summary>
        public static bool HasOnlyElevons(Plane plane) => plane.Name == Fleet.Orbiter().Name || plane.Name == Fleet.Tailless().Name;

        /// <summary>
        ///     The planes with an engine that can hold their speed.  In the FAR form the propeller plane has too little power.
        /// </summary>
        public static IEnumerable<Plane> PoweredPlanes(bool far)
        {
            return Planes(far).Where(plane => plane.FullThrust > 0 && !(far && IsProp(plane)));
        }

        /// <summary>The same, and one with flaps, for the scenarios of a landing with an engine.</summary>
        public static IEnumerable<Plane> LandingPlanes(bool far) => PoweredPlanes(far).Append(Fleet.AirlinerWithFlaps());

        public static bool IsProp(Plane plane) => plane.PropellerPower > 0;
    }
}
