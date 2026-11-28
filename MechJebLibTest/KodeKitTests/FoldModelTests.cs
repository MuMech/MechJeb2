/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The folding section (<see cref="FoldModel"/>) and the build-on-first-show rule (<see cref="LazyBuild"/>).</summary>
    public class FoldModelTests
    {
        private static Disclosure<string> Memory() => new Disclosure<string>(remembersClosed: true);

        [Fact]
        public void ASectionNeverTouchedStartsAsItsDefault()
        {
            Disclosure<string> d = Memory();
            Assert.True(new FoldModel(d, "w/a", true).IsOpen);
            Assert.False(new FoldModel(d, "w/b", false).IsOpen);
        }

        [Fact]
        public void ANewLabelMovesThePartsVersionAndTheSameLabelDoesNot()
        {
            var f = new FoldModel(Memory(), "w/a", true) { Label = "Orbit" };
            int raised = 0;
            f.PartsChanged += () => raised++;
            int v = f.PartsVersion;
            f.Label = "Orbit";
            Assert.Equal(v, f.PartsVersion);
            f.Label = "Órbita";
            Assert.NotEqual(v, f.PartsVersion);
            Assert.Equal(1, raised);
            Assert.Equal("Órbita", f.LabelOf(0, 0));
        }

        [Fact]
        public void ASectionFoldedOnceStaysFoldedInTheNextWindowWhateverItsDefault()
        {
            Disclosure<string> d = Memory();
            new FoldModel(d, "w/a", true).Close(ChangeSource.Pointer);
            Assert.False(new FoldModel(d, "w/a", true).IsOpen);
            new FoldModel(d, "w/b", false).Open(ChangeSource.Pointer);
            Assert.True(new FoldModel(d, "w/b", false).IsOpen);
        }

        [Fact]
        public void ATogglePutsTheStateInTheDisclosureWithItsSourceAndRaisesChangedOnce()
        {
            Disclosure<string> d = Memory();
            var m = new FoldModel(d, "w/a", false);
            var seen = new List<string>();
            m.Changed += (o, s) => seen.Add(o + "/" + s);
            var heard = new List<ChangeSource>();
            d.Changed += (k, c) => heard.Add(c.Source);
            Assert.True(m.Toggle(ChangeSource.Agent));
            Assert.True(m.IsOpen);
            Assert.True(d.IsOpen("w/a"));
            Assert.Equal(new[] { "True/Agent" }, seen);
            Assert.Equal(new[] { ChangeSource.Agent }, heard.ToArray());
            Assert.Equal(ChangeSource.Agent, m.LastSource);
        }

        [Fact]
        public void TheFirstCloseOfADefaultOpenKeyIsRememberedButTheDisclosureNotesNoSourceForIt()
        {
            Disclosure<string> d = Memory();
            var m = new FoldModel(d, "w/a", true);
            var seen = new List<ChangeSource>();
            m.Changed += (o, s) => seen.Add(s);
            int heard = 0;
            d.Changed += (k, c) => heard++;
            Assert.True(m.Close(ChangeSource.Pointer));
            Assert.Equal(new[] { ChangeSource.Pointer }, seen.ToArray());
            Assert.Equal(ChangeSource.Pointer, m.LastSource);
            Assert.Equal(0, heard);
            Assert.Equal(ChangeSource.Program, d.LastSource);
            Assert.False(d.IsOpen("w/a", true));
        }

        [Fact]
        public void SettingTheStateItHasDoesNothing()
        {
            var m = new FoldModel(Memory(), "w/a", true);
            int n = 0;
            m.Changed += (o, s) => n++;
            Assert.False(m.Open(ChangeSource.Pointer));
            Assert.Equal(0, n);
            Assert.True(m.Close(ChangeSource.Pointer));
            Assert.False(m.Close(ChangeSource.Pointer));
            Assert.Equal(1, n);
        }

        [Fact]
        public void TwoSectionsOfOneKeyKeepTheirOwnStateUntilTheyAreMadeAgain()
        {
            Disclosure<string> d = Memory();
            var a = new FoldModel(d, "w/a", true);
            var b = new FoldModel(d, "w/a", true);
            a.Close(ChangeSource.Pointer);
            Assert.True(b.IsOpen);
            Assert.False(new FoldModel(d, "w/a", true).IsOpen);
        }

        [Fact]
        public void TheHeaderIsExpandedWhileOpenAndThePanelIsThereOnlyThen()
        {
            var m = new FoldModel(Memory(), "w/a", true) { Label = "Orbit" };
            Assert.Equal(PartFlags.Expanded, m.Flags(0, 0));
            Assert.Equal(1, m.ItemCount(FoldModel.PanelSlot));
            m.Close(ChangeSource.Pointer);
            Assert.Equal(PartFlags.None, m.Flags(0, 0));
            Assert.Equal(0, m.ItemCount(FoldModel.PanelSlot));
            Assert.Equal(1, m.ItemCount(0));
            Assert.Equal(PartRole.Button, m.Slot(0).Role);
            Assert.Equal(PartRole.Region, m.Slot(FoldModel.PanelSlot).Role);
        }

        [Fact]
        public void APressOnTheHeaderTogglesAndAPressOnThePanelDoesNothing()
        {
            var m = new FoldModel(Memory(), "w/a", false) { Label = "Orbit" };
            Assert.False(m.Press(FoldModel.PanelSlot, 0, ChangeSource.Pointer));
            Assert.False(m.IsOpen);
            Assert.True(m.Press(0, 0, ChangeSource.Pointer));
            Assert.True(m.IsOpen);
            Assert.False(m.Press(0, 1, ChangeSource.Pointer));
        }

        [Fact]
        public void TheDescribedPartsMoveWithTheState()
        {
            var m = new FoldModel(Memory(), "w/a", true) { Label = "Orbit" };
            int version = m.PartsVersion;
            int fired = 0;
            m.PartsChanged += () => fired++;
            m.Toggle(ChangeSource.Pointer);
            Assert.NotEqual(version, m.PartsVersion);
            Assert.Equal(1, fired);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Single(parts);
            Assert.Equal("header", parts[0].Name);
            Assert.Equal("Orbit", parts[0].Label);
        }

        [Fact]
        public void AFoldModelAskedForNothingIsRefused()
        {
            Assert.Throws<System.ArgumentNullException>(() => new FoldModel(null, "k", true));
            Assert.Throws<System.ArgumentNullException>(() => new FoldModel(Memory(), null, true));
        }

        [Fact]
        public void ALazyPanelIsBuiltTheFirstTimeItIsShownAndNeverAgain()
        {
            var l = new LazyBuild();
            Assert.False(l.Take(false));
            Assert.False(l.Built);
            Assert.True(l.Take(true));
            Assert.True(l.Built);
            Assert.False(l.Take(true));
            Assert.False(l.Take(false));
        }
    }
}
