/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // the getter and setter a node drawn through KodeWindow.Draw carries for a value widget's factory; the uGUI renderers themselves
    // (SpecRenderers, KodeWindow.Draw) are covered in game (Spike 275)
    public class ValueBindingTests
    {
        [Fact]
        public void ItReadsAndWritesThroughTheDelegatesItWasGiven()
        {
            bool on = false;
            ValueBinding<bool> b = ValueBinding.Of(() => on, v => on = v);
            Assert.False(b.Get());
            b.Set(true);
            Assert.True(on);
            Assert.True(b.Get());
        }

        [Fact]
        public void ItNeedsBothDelegates()
        {
            Assert.Throws<ArgumentNullException>(() => new ValueBinding<string>(null, _ => { }));
            Assert.Throws<ArgumentNullException>(() => new ValueBinding<string>(() => "", null));
        }

        [Fact]
        public void ANodeCarriesItAsItsModel()
        {
            string text = "a";
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add("Field");
            n.Model = ValueBinding.Of(() => text, v => text = v);
            ((ValueBinding<string>)n.Model).Set("b");
            Assert.Equal("b", text);
            Assert.Same(n, spec.Find(n.Model));
        }
    }
}
