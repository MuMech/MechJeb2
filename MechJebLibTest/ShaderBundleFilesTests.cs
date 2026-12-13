/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MuMech;
using Xunit;

namespace MechJebLibTest
{
    public class ShaderBundleFilesTests
    {
        [Theory]
        [InlineData("WindowsPlayer", "shaders_win.bundle")]
        [InlineData("WindowsEditor", "shaders_win.bundle")]
        [InlineData("OSXPlayer", "shaders_osx.bundle")]
        [InlineData("OSXEditor", "shaders_osx.bundle")]
        [InlineData("LinuxPlayer", "shaders_linux.bundle")]
        [InlineData("LinuxEditor", "shaders_linux.bundle")]
        public void DesktopPlayersHaveTheirBundle(string platform, string file) => Assert.Equal(file, ShaderBundleFiles.FileFor(platform));

        [Theory]
        [InlineData("Android")]
        [InlineData("IPhonePlayer")]
        [InlineData("WebGLPlayer")]
        [InlineData("")]
        [InlineData(null)]
        public void OtherPlatformsHaveNone(string? platform) => Assert.Null(ShaderBundleFiles.FileFor(platform));
    }
}
