/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     A test of the plane autopilot.  All of them together take far too long for every build, so they run only when the
    ///     MECHJEB_PLANE_TESTS environment variable is set to 1: do that before a change to the plane autopilot goes in.
    /// </summary>
    public sealed class PlaneFactAttribute : FactAttribute
    {
        public PlaneFactAttribute()
        {
            Skip = PlaneTests.WhySkipped;
        }
    }

    /// <summary>The same as <see cref="PlaneFactAttribute" />, for a test with several cases.</summary>
    public sealed class PlaneTheoryAttribute : TheoryAttribute
    {
        public PlaneTheoryAttribute()
        {
            Skip = PlaneTests.WhySkipped;
        }
    }

    internal static class PlaneTests
    {
        private static bool AreOn => Environment.GetEnvironmentVariable("MECHJEB_PLANE_TESTS") == "1";

        /// <summary>Null when they run.</summary>
        public static string? WhySkipped => AreOn ? null : "a slow test of the plane autopilot: set MECHJEB_PLANE_TESTS=1 to run it";
    }
}
