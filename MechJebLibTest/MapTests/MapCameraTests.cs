/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MuMech;
using Xunit;

namespace MechJebLibTest.MapTests
{
    /// <summary>The Map window camera's near plane, which Vectrosity's lines need: Unity turns screen points back into world points with it.</summary>
    public class MapCameraTests
    {
        [Fact]
        public void NearPlane_IsStocksClose()
        {
            Assert.Equal(0.3f, MapCamera.NearPlane(200), 3);
        }

        [Fact]
        public void NearPlane_GrowsWithTheDistanceToTheFocus()
        {
            Assert.Equal(290f, MapCamera.NearPlane(290000), 3);
        }

        [Fact]
        public void NearPlane_LeavesTheClosestViewOfASmallMoon()
        {
            // the closest view of a body is 1.2 of its radii from its centre: of Pol (23.5 scaled units in the 3.2x system), 4.7 from its
            // surface; the plane must stay in front of that
            double radius = 23.5;
            Assert.True(MapCamera.NearPlane(1.2 * radius) < 0.2 * radius);
        }

        [Fact]
        public void FarPlane_IsStocksCloseIn()
        {
            Assert.Equal(1e7f, MapCamera.FarPlane(MapCamera.NearPlane(200)));
        }

        [Fact]
        public void FarPlane_ReachesPastAFittedEscape()
        {
            // a fitted view of an escape to a solar orbit: 4.7e7 units from Kerbin, everything clipped at a far plane of 1e7
            double distance = 4.7e7;
            Assert.True(MapCamera.FarPlane(MapCamera.NearPlane(distance)) > 3 * distance);
        }

        // an orbit's normal in the focus body's axes: (along the yaw's zero, along yaw 90, north)

        [Fact]
        public void LookDown_PolarOrbitIsSeenFromItsSide()
        {
            Assert.True(MapCamera.LookDown(0, 1, 0, 12, out double yaw, out double pitch));
            Assert.Equal(90, yaw, 6);
            Assert.Equal(0, pitch, 6);
        }

        [Fact]
        public void LookDown_InclinedOrbitIsSeenAlongItsNormal()
        {
            // 30° inclination, ascending node such that the normal leans toward yaw 0
            Assert.True(MapCamera.LookDown(0.5, 0, 0.8660254, 12, out double yaw, out double pitch));
            Assert.Equal(0, yaw, 6);
            Assert.Equal(60, pitch, 5);
        }

        [Fact]
        public void LookDown_RetrogradeOrbitIsSeenFromTheNorthToo()
        {
            // the inclined orbit's plane flown the other way: the same view, the orbit turning clockwise in it
            Assert.True(MapCamera.LookDown(-0.5, 0, -0.8660254, 12, out double yaw, out double pitch));
            Assert.Equal(0, yaw, 6);
            Assert.Equal(60, pitch, 5);
        }

        [Fact]
        public void LookDown_EquatorialOrbitKeepsTheYaw()
        {
            Assert.True(MapCamera.LookDown(0, 0, -1, 12, out double yaw, out double pitch));
            Assert.Equal(12, yaw, 6);
            Assert.Equal(90, pitch, 6);
        }

        [Fact]
        public void LookDown_NoNormalIsRefused()
        {
            Assert.False(MapCamera.LookDown(0, 0, 0, 12, out _, out _));
            Assert.False(MapCamera.LookDown(double.NaN, 0, 1, 12, out _, out _));
        }

        [Fact]
        public void FitDistance_FramesASphereInTheNarrowerAngle()
        {
            // 60° vertical in a 4:3 picture: the vertical half-angle (30°) is the narrower one
            Assert.Equal(1000 / Math.Sin(Math.PI / 6) * MapCamera.FIT_MARGIN, MapCamera.FitDistance(1000, 60, 4.0 / 3), 6);
        }

        [Fact]
        public void FitDistance_TallPictureUsesTheHorizontalAngle()
        {
            double half = Math.Atan(Math.Tan(Math.PI / 6) * 0.5);
            Assert.Equal(1000 / Math.Sin(half) * MapCamera.FIT_MARGIN, MapCamera.FitDistance(1000, 60, 0.5), 6);
        }
    }
}
