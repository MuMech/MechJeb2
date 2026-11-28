/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>A read-only count of icons (PipsModel): rounding, halves, the count, the sentence and no input.</summary>
    public class PipsModelTests
    {
        private static PipFill[] Fills(PipsModel m)
        {
            var f = new PipFill[m.Count];
            for (int i = 0; i < f.Length; i++) f[i] = m.Filled(i);
            return f;
        }

        [Fact]
        public void TheValueIsRoundedToTheNearestWholePipWithoutHalves()
        {
            Assert.Equal(3, new PipsModel(() => 3.4, 5).Value);
            Assert.Equal(4, new PipsModel(() => 3.5, 5).Value);
            Assert.Equal(4, new PipsModel(() => 3.6, 5).Value);
        }

        [Fact]
        public void WithHalvesTheValueIsRoundedToTheNearestHalf()
        {
            Assert.Equal(3.5, new PipsModel(() => 3.4, 5, true).Value);
            Assert.Equal(3.0, new PipsModel(() => 3.2, 5, true).Value);
            Assert.Equal(4.0, new PipsModel(() => 3.8, 5, true).Value);
            Assert.Equal(3.5, new PipsModel(() => 3.25, 5, true).Value);
        }

        [Fact]
        public void FilledSaysFullHalfAndEmptyPipByPip()
        {
            var m = new PipsModel(() => 2.5, 5, true);
            Assert.Equal(new[] { PipFill.Full, PipFill.Full, PipFill.Half, PipFill.Empty, PipFill.Empty }, Fills(m));
            Assert.Equal(PipFill.Empty, m.Filled(-1));
            Assert.Equal(PipFill.Empty, m.Filled(5));
        }

        [Fact]
        public void AValueOutsideTheCountOrNotANumberIsBroughtIn()
        {
            Assert.Equal(5, new PipsModel(() => 9, 5).Value);
            Assert.Equal(0, new PipsModel(() => -2, 5).Value);
            Assert.Equal(0, new PipsModel(() => double.NaN, 5).Value);
            Assert.Equal(0, new PipsModel(() => 1, -3).Count);
        }

        [Fact]
        public void ACountGivenByAFunctionFollowsItAtEachSync()
        {
            int count = 3;
            double value = 2;
            var m = new PipsModel(() => value, () => count);
            Assert.Equal(3, m.Count);
            count = 5;
            Assert.True(m.Sync());
            Assert.Equal(5, m.Count);
            Assert.False(m.Sync());
            value = 4;
            Assert.True(m.Sync());
            Assert.Equal(4, m.Value);
        }

        [Fact]
        public void ASyncThatChangesNothingRoundedSaysSo()
        {
            double v = 2.4;
            var m = new PipsModel(() => v, 5);
            v = 2.45;
            Assert.False(m.Sync());
            v = 2.6;
            Assert.True(m.Sync());
        }

        [Fact]
        public void TheSentenceNamesTheValueAndTheCountAndTheLabel()
        {
            var m = new PipsModel(() => 3.5, 5, true);
            Assert.Equal("3.5 of 5", m.Text);
            m.Label = "Crew";
            Assert.Equal("Crew: 3.5 of 5", m.Text);
            m.OfTemplate = "<<1>>/<<2>>";
            Assert.Equal("Crew: 3.5 of 5", m.Text);
            m.LabelledTemplate = "<<3>> - <<1>>/<<2>>";
            Assert.Equal("Crew - 3.5/5", m.Text);
            m.Label = null;
            Assert.Equal("3.5/5", m.Text);
        }

        [Fact]
        public void TheLabelledSentenceIsATemplateOfItsOwnSoNoSeparatorIsHardCoded()
        {
            var m = new PipsModel(() => 3.5, 5, true) { Label = "人数" };
            m.LabelledTemplate = "<<3>>：<<1>> / <<2>>";
            Assert.Equal("人数：3.5 / 5", m.Text);
            m.LabelledTemplate = null;
            Assert.Equal("人数: 3.5 of 5", m.Text);
        }

        [Fact]
        public void TheSentenceIsInvariantOfTheCulture()
        {
            System.Globalization.CultureInfo old = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
                Assert.Equal("3.5 of 5", new PipsModel(() => 3.5, 5, true).Text);
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = old;
            }
        }

        [Fact]
        public void TurningHalvesOnRereadsTheValue()
        {
            var m = new PipsModel(() => 2.5, 5);
            Assert.Equal(3, m.Value);
            m.Halves = true;
            Assert.Equal(2.5, m.Value);
            Assert.Equal(PipFill.Half, m.Filled(2));
        }

        [Fact]
        public void ItsPipsPartIsAMeterLabelledWithTheSentenceAndItHasNoFlags()
        {
            var m = new PipsModel(() => 3.5, 5, true);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Equal(6, parts.Count);
            Assert.Equal("pips", parts[0].Name);
            Assert.Equal(PartRole.Meter, parts[0].Role);
            Assert.Equal("3.5 of 5", parts[0].Label);
            Assert.Equal(PartFlags.None, parts[0].Flags);
            Assert.Equal(1, m.ItemCount(PipsModel.PipsSlot));
        }

        [Fact]
        public void EachPipIsAPartOfTheRepeatedPipSlotOnWhileFullOrHalfAndMixedWhileHalf()
        {
            var m = new PipsModel(() => 2.5, 5, true);
            Assert.Equal(5, m.ItemCount(PipsModel.PipSlot));
            Assert.True(m.Slot(PipsModel.PipSlot).Repeated);
            Assert.Equal("pip", m.Slot(PipsModel.PipSlot).Name);
            Assert.Equal(new[] { PartFlags.On, PartFlags.On, PartFlags.On | PartFlags.Mixed, PartFlags.None, PartFlags.None },
                new[] { 0, 1, 2, 3, 4 }.Select(i => m.Flags(PipsModel.PipSlot, i)).ToArray());
            Assert.Null(m.LabelOf(PipsModel.PipSlot, 0));
        }

        [Fact]
        public void ThePipSlotFollowsTheCountAndTheValueAndMovesThePartsVersionWithThem()
        {
            int count = 3;
            double v = 1;
            var m = new PipsModel(() => v, () => count, true);
            int version = m.PartsVersion;
            count = 5;
            Assert.True(m.Sync());
            Assert.Equal(5, m.ItemCount(PipsModel.PipSlot));
            Assert.True(m.PartsVersion > version);
            v = 4.5;
            m.Sync();
            Assert.Equal(PartFlags.On | PartFlags.Mixed, m.Flags(PipsModel.PipSlot, 4));
            count = 2;
            m.Sync();
            Assert.Equal(2, m.ItemCount(PipsModel.PipSlot));
            Assert.Equal(PartFlags.On, m.Flags(PipsModel.PipSlot, 1));
        }

        [Fact]
        public void ABinderPaintsThePipsFromTheSlotAndFollowsAGrowingCount()
        {
            int count = 2;
            double v = 1;
            var m = new PipsModel(() => v, () => count);
            var pips = new List<FakePaint>();
            var binder = new PartBinder(m, StyleFlags.On);
            binder.BindRows(PipsModel.PipSlot, i => i < pips.Count ? pips[i] : null);
            // the pool grows when the count does (the view's handler runs before the binder's repaint: here by hand)
            for (int i = 0; i < 4; i++) pips.Add(new FakePaint());
            count = 4;
            v = 3;
            m.Sync();
            Assert.Equal(new[] { true, true, true, false }, pips.Select(p => (p.Flags & StyleFlags.On) != 0).ToArray());
            // fewer pips: the ones past the count are not painted (the view hides them)
            count = 1;
            m.Sync();
            Assert.True((pips[0].Flags & StyleFlags.On) != 0);
        }

        private sealed class FakePaint : IPartPaint
        {
            public StyleFlags Flags;

            public void SetWidgetFlags(StyleFlags set, StyleFlags mask) => Flags = (Flags & ~mask) | (set & mask);
        }

        [Fact]
        public void ItTakesNoPressNoHoverAndNoKey()
        {
            var m = new PipsModel(() => 3.5, 5, true);
            Assert.False(m.Press(0, 0, ChangeSource.Pointer));
            Assert.False(m.Hover(0, 0, true, ChangeSource.Pointer));
            Assert.False(m.Key(0, 0, PartKey.Right, ChangeSource.Keyboard));
            Assert.False(m.Key(0, 0, PartKey.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void ThePartsVersionMovesWithTheValueTheCountAndTheLabelOnly()
        {
            double v = 1;
            var m = new PipsModel(() => v, 3);
            int version = m.PartsVersion;
            m.Sync();
            Assert.Equal(version, m.PartsVersion);
            v = 2;
            m.Sync();
            Assert.True(m.PartsVersion > version);
            version = m.PartsVersion;
            m.Label = "Crew";
            Assert.True(m.PartsVersion > version);
        }

        [Fact]
        public void SyncingAndAskingForAPipAllocateNothingWhenNothingChanged()
        {
            var m = new PipsModel(() => 2.5, 5, true);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++)
                {
                    m.Sync();
                    for (int k = 0; k < 5; k++) m.Filled(k);
                }
            });
        }
    }
}
