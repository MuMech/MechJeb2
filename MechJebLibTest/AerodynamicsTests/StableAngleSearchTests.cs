using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.Aerodynamics;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class StableAngleSearchTests
    {
        // flies one path after the other until the search is over; holds: (angle of the path, angle asked about)
        private static StableAngleSearch Run(double wanted, Func<double, double, bool> holds, out int paths)
        {
            List<double> angles = StableAngleSearch.AnglesByCloseness(wanted);
            var search = new StableAngleSearch(wanted);
            for (paths = 0; !search.Done; paths++)
                search.Record(angles.Where(angle => holds(search.Angle, angle)).ToList());
            return search;
        }

        [Fact]
        public void ThePlayersAngleWhenItHolds()
        {
            StableAngleSearch search = Run(15, (path, angle) => true, out int paths);
            Assert.True(search.Found);
            Assert.Equal(15, search.Angle);
            Assert.Equal(1, paths);
        }

        [Fact]
        public void TheClosestThatHolds()
        {
            StableAngleSearch search = Run(40, (path, angle) => angle <= 25, out int paths);
            Assert.True(search.Found);
            Assert.Equal(25, search.Angle);
            Assert.Equal(2, paths);
        }

        [Fact]
        public void AnAngleMustHoldOnItsOwnPath()
        {
            // flown lower, the path is faster and holds less: 30 on the path at 40, 25 on the one at 30, then 25 holds
            StableAngleSearch search = Run(40, (path, angle) => angle <= (path > 35 ? 30 : 25), out int paths);
            Assert.True(search.Found);
            Assert.Equal(25, search.Angle);
            Assert.Equal(3, paths);
        }

        [Fact]
        public void NoAngleHolds()
        {
            StableAngleSearch search = Run(0, (path, angle) => false, out int paths);
            Assert.False(search.Found);
            Assert.Equal(1, paths);
        }

        [Fact]
        public void AnAngleThatFailedIsNotTriedAgain()
        {
            // the path at 10 says 20 holds, the one at 20 says 10 does
            StableAngleSearch search = Run(10, (path, angle) => angle == (path == 10 ? 20 : 10), out int paths);
            Assert.False(search.Found);
            Assert.Equal(2, paths);
        }

        [Fact]
        public void ItGivesUpWhenEveryPathNamesAnotherAngle()
        {
            StableAngleSearch search = Run(40, (path, angle) => angle < path, out int paths);
            Assert.False(search.Found);
            Assert.Equal(10, paths);
        }

        [Fact]
        public void TheClosestAnglesComeFirstAndTheSmallerOfTwo() =>
            Assert.Equal(new[] { 30.5, 29.5, 31.5, 28.5 }, StableAngleSearch.AnglesByCloseness(30.5).Take(4).ToArray());

        [Fact]
        public void TheAnglesGoFromTheAirflowTo90DegreesFromIt()
        {
            List<double> angles = StableAngleSearch.AnglesByCloseness(40);
            Assert.Equal(91, angles.Count);
            Assert.Equal(0, angles.Min());
            Assert.Equal(90, angles.Max());
        }

        [Fact]
        public void TheAnglesStayOnTheSameSide()
        {
            List<double> angles = StableAngleSearch.AnglesByCloseness(-40);
            Assert.Equal(new double[] { -40, -39, -41 }, angles.Take(3).ToArray());
            Assert.Equal(-90, angles.Min());
            Assert.Equal(0, angles.Max());
        }
    }
}
