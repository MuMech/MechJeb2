/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>A state shown by a colour (<see cref="StatusModel"/>): the tone, when it is drawn again, and its part.</summary>
    public class StatusModelTests
    {
        private sealed class Source
        {
            public StatusTone Tone;
            public int Reads;

            public StatusTone Read()
            {
                Reads++;
                return Tone;
            }
        }

        private static List<PartDescription> Parts(StatusModel m)
        {
            var l = new List<PartDescription>();
            m.Describe(l);
            return l;
        }

        [Fact]
        public void TheToneIsReadWhenTheModelIsMade()
        {
            var s = new Source { Tone = StatusTone.Warn };
            var m = new StatusModel(s.Read);
            Assert.Equal(StatusTone.Warn, m.Tone);
            Assert.Equal(1, s.Reads);
        }

        [Fact]
        public void ASyncThatSeesTheSameToneChangesNothingAndRaisesNothing()
        {
            var s = new Source { Tone = StatusTone.Good };
            var m = new StatusModel(s.Read);
            int changes = 0, parts = 0;
            m.Changed += _ => changes++;
            m.PartsChanged += () => parts++;
            int version = m.PartsVersion;
            Assert.False(m.Sync());
            Assert.Equal(0, changes);
            Assert.Equal(0, parts);
            Assert.Equal(version, m.PartsVersion);
        }

        [Fact]
        public void ASyncThatSeesANewToneKeepsItAndRaisesChangedOnce()
        {
            var s = new Source { Tone = StatusTone.Normal };
            var m = new StatusModel(s.Read);
            var seen = new List<StatusTone>();
            m.Changed += seen.Add;
            s.Tone = StatusTone.Bad;
            Assert.True(m.Sync());
            Assert.False(m.Sync());
            Assert.Equal(StatusTone.Bad, m.Tone);
            Assert.Equal(new[] { StatusTone.Bad }, seen.ToArray());
        }

        [Fact]
        public void TheToneIsOnlyRereadBySync()
        {
            var s = new Source { Tone = StatusTone.Normal };
            var m = new StatusModel(s.Read);
            s.Tone = StatusTone.Caution;
            Assert.Equal(StatusTone.Normal, m.Tone);
            m.Sync();
            Assert.Equal(StatusTone.Caution, m.Tone);
        }

        [Fact]
        public void ThePartsVersionMovesWithTheToneAndPartsChangedFires()
        {
            var s = new Source();
            var m = new StatusModel(s.Read);
            int parts = 0;
            m.PartsChanged += () => parts++;
            int v = m.PartsVersion;
            s.Tone = StatusTone.Dim;
            m.Sync();
            Assert.NotEqual(v, m.PartsVersion);
            Assert.Equal(1, parts);
        }

        [Fact]
        public void ThereIsOneStatusPartLabelledAndInvalidOnlyWhileTheToneIsBad()
        {
            var s = new Source { Tone = StatusTone.Warn };
            var m = new StatusModel(s.Read) { Label = "Guidance" };
            PartDescription p = Assert.Single(Parts(m));
            Assert.Equal("status", p.Name);
            Assert.Equal(PartRole.Status, p.Role);
            Assert.Equal("Guidance", p.Label);
            Assert.Equal(PartFlags.None, p.Flags);
            Assert.False(p.Focusable);
            s.Tone = StatusTone.Bad;
            m.Sync();
            Assert.Equal(PartFlags.Invalid, Parts(m)[0].Flags);
        }

        [Fact]
        public void TheLabelFunctionNamesTheStatusAndTheLabelSetIsUsedWhileItGivesNoText()
        {
            string? shown = "Guidance OK";
            var m = new StatusModel(() => StatusTone.Normal, () => shown) { Label = "Status" };
            Assert.Equal("Guidance OK", m.Label);
            Assert.Equal("Guidance OK", Parts(m)[0].Label);
            shown = "";
            Assert.Equal("Status", m.Label);
            shown = null;
            Assert.Equal("Status", Parts(m)[0].Label);
            Assert.Empty(Patterns.Check(m));
        }

        [Fact]
        public void AStatusMadeWithAToneTakesALabelFunctionToo()
        {
            var m = new StatusModel(StatusTone.Warn, () => "Problems");
            Assert.Equal("Problems", m.Label);
            Assert.Null(new StatusModel(StatusTone.Warn).Label);
        }

        [Fact]
        public void SyncNeverReadsTheLabel()
        {
            int reads = 0;
            var s = new Source { Tone = StatusTone.Normal };
            var m = new StatusModel(s.Read, () =>
            {
                reads++;
                return "Status";
            });
            for (int i = 0; i < 10; i++)
            {
                s.Tone = i % 2 == 0 ? StatusTone.Bad : StatusTone.Good;
                m.Sync();
                m.Sync(StatusTone.Warn);
            }
            Assert.Equal(0, reads);
        }

        [Fact]
        public void AStatusHasNothingToPressHoverOrTypeInto()
        {
            var m = new StatusModel(() => StatusTone.Normal);
            Assert.False(m.Press(0, 0, ChangeSource.Agent));
            Assert.False(m.Hover(0, 0, true, ChangeSource.Pointer));
            Assert.False(m.Key(0, 0, PartKey.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void ANullToneDelegateIsRefused()
        {
            Assert.Throws<ArgumentNullException>(() => new StatusModel(null));
        }

        [Fact]
        public void AModelMadeWithAToneTakesItsToneFromSyncOfATone()
        {
            var m = new StatusModel(StatusTone.Good);
            var seen = new List<StatusTone>();
            m.Changed += seen.Add;
            Assert.Equal(StatusTone.Good, m.Tone);
            Assert.False(m.Sync());
            Assert.False(m.Sync(StatusTone.Good));
            Assert.True(m.Sync(StatusTone.Dim));
            Assert.Equal(StatusTone.Dim, m.Tone);
            Assert.Equal(new[] { StatusTone.Dim }, seen.ToArray());
            var quiet = new StatusModel(StatusTone.Normal);
            quiet.Sync(StatusTone.Warn);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 1000; i++) quiet.Sync((StatusTone)(i % 6));
            });
        }

        [Fact]
        public void TheTonesKeepTheOrderOfTheViewsEnum()
        {
            Assert.Equal(new[] { "Normal", "Good", "Warn", "Bad", "Dim", "Caution" }, Enum.GetNames(typeof(StatusTone)));
        }

        [Fact]
        public void SyncAllocatesNothingWhetherOrNotTheToneChanges()
        {
            var s = new Source();
            var m = new StatusModel(s.Read);
            int n = 0;
            m.Changed += _ => n++;
            m.Sync();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 1000; i++)
                {
                    s.Tone = (StatusTone)(i % 6);
                    m.Sync();
                    m.Sync();
                }
            });
            Assert.True(n > 0);
        }
    }
}
