/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// SharedOff: two mods' copies of KodeKit turning uGUI's navigation off in one game. Each test has two copies, A and B, on one
    /// record and one setting, as the event system holds them.
    /// </summary>
    public class SharedOffTests
    {
        private sealed class Record : ISharedClaims
        {
            public  bool?           SavedValue;
            private readonly HashSet<string> claims = new HashSet<string>();

            public bool TryGetSaved(out bool saved)
            {
                saved = SavedValue ?? false;
                return SavedValue.HasValue;
            }

            public void Save(bool value)          => SavedValue = value;
            public void Claim(string owner)       => claims.Add(owner);
            public void Release(string owner)     => claims.Remove(owner);
            public int  Claims                    => claims.Count;
            public void Clear()                   { SavedValue = null; claims.Clear(); }
        }

        private sealed class Game
        {
            public readonly Record Record = new Record();
            public bool Navigation = true;

            public void Want(SharedOff copy, bool off)
            {
                bool? write = copy.Want(off, Record, Navigation);
                if (write.HasValue) Navigation = write.Value;
            }
        }

        [Fact]
        public void OneCopyTurnsItOffAndPutsItBack()
        {
            var g = new Game();
            var a = new SharedOff("A");
            g.Want(a, true);
            Assert.False(g.Navigation);
            g.Want(a, false);
            Assert.True(g.Navigation);
            Assert.Null(g.Record.SavedValue);
        }

        [Fact]
        public void TheFirstToCloseLeavesItOffWhileTheOtherStillWantsItOff()
        {
            var g = new Game();
            SharedOff a = new SharedOff("A"), b = new SharedOff("B");
            g.Want(a, true);
            g.Want(b, true);
            g.Want(a, false);
            Assert.False(g.Navigation);
        }

        [Fact]
        public void TheLastToCloseRestoresTheValueFoundBeforeTheFirst()
        {
            // the order that left navigation off for good: A off, B off (finding it off), A done, B done
            var g = new Game();
            SharedOff a = new SharedOff("A"), b = new SharedOff("B");
            g.Want(a, true);
            g.Want(b, true);
            g.Want(a, false);
            g.Want(b, false);
            Assert.True(g.Navigation);
            Assert.Null(g.Record.SavedValue);
        }

        [Fact]
        public void EitherCloseOrderRestoresIt()
        {
            var g = new Game();
            SharedOff a = new SharedOff("A"), b = new SharedOff("B");
            g.Want(a, true);
            g.Want(b, true);
            g.Want(b, false);
            Assert.False(g.Navigation);
            g.Want(a, false);
            Assert.True(g.Navigation);
        }

        [Fact]
        public void AnOffSettingStaysOff()
        {
            var g = new Game { Navigation = false };
            SharedOff a = new SharedOff("A"), b = new SharedOff("B");
            g.Want(a, true);
            g.Want(b, true);
            g.Want(a, false);
            g.Want(b, false);
            Assert.False(g.Navigation);
        }

        [Fact]
        public void AskingTwiceChangesNothing()
        {
            var g = new Game();
            var a = new SharedOff("A");
            g.Want(a, true);
            Assert.Null(a.Want(true, g.Record, g.Navigation));
            Assert.Equal(1, g.Record.Claims);
            g.Want(a, false);
            Assert.Null(a.Want(false, g.Record, g.Navigation));
            Assert.True(g.Navigation);
        }

        [Fact]
        public void ACopyWhoseRecordWentHoldsNoClaim()
        {
            var g = new Game();
            var a = new SharedOff("A");
            g.Want(a, true);
            a.Forget();
            Assert.False(a.Claimed);

            // a new scene's event system: a fresh record and setting, which the copy turns off again
            var next = new Game();
            next.Want(a, true);
            Assert.False(next.Navigation);
            next.Want(a, false);
            Assert.True(next.Navigation);
        }
    }
}
