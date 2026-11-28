/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;
using K = KodeKit.Headless.ShortcutKeys;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The keys bound to an action as hint text (ShortcutMap.HintOf), on menu entries, palette commands and tooltips.</summary>
    public class ShortcutHintTests
    {
        private static ShortcutMap Map(out ActionRegistry actions)
        {
            actions = new ActionRegistry();
            actions.Add(new UiAction("window:Ascent", UiActionKind.ToggleWindow, () => "Ascent Guidance", () => { }));
            actions.Add(new UiAction("window:DeltaV", UiActionKind.ToggleWindow, () => "Delta-V Stats", () => { }));
            var m = new ShortcutMap(actions, null, null);
            m.SetReserved(new[] { new ReservedKeys("THROTTLE_UP", K.LeftShift) });
            return m;
        }

        private static int F3 => K.F1 + 2;

        [Fact]
        public void AnUnboundActionHasAnEmptyHint()
        {
            ShortcutMap m = Map(out _);
            Assert.Equal("", m.HintOf("window:Ascent"));
            Assert.Equal("", m.HintOf("window:Nothing"));
            Assert.Equal("", m.HintOf(null));
            Assert.Equal("", m.HintOf(""));
        }

        [Fact]
        public void NoActionIsBoundByDefault()
        {
            ShortcutMap m = Map(out ActionRegistry actions);
            foreach (UiAction a in actions.All) Assert.Equal("", m.HintOf(a.Id));
            Assert.Equal(0, m.Count);
        }

        [Fact]
        public void ABoundActionsHintIsItsModifiersThenItsKeyInShortNames()
        {
            ShortcutMap m = Map(out _);
            Assert.True(m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightShift)).Ok);
            Assert.Equal("RShift+F3", m.HintOf("window:Ascent"));
            Assert.True(m.Bind("window:DeltaV", new Chord(K.Y, ShortcutMods.RightControl | ShortcutMods.RightShift)).Ok);
            Assert.Equal("RShift+RCtrl+Y", m.HintOf("window:DeltaV"));
            Assert.True(m.Bind("window:DeltaV", new Chord(F3 + 1)).Ok);
            Assert.Equal("F4", m.HintOf("window:DeltaV"));
        }

        [Fact]
        public void AHostsKeyNamesNameEveryKeyTheModifiersToo()
        {
            ShortcutMap m = Map(out _);
            m.Bind("window:Ascent", new Chord(K.PageUp, ShortcutMods.RightShift));
            Func<int, string> names = k => "<" + k + ">";
            Assert.Equal("<" + K.RightShift + ">+<" + K.PageUp + ">", m.HintOf("window:Ascent", names));
            Assert.Equal("RShift+PgUp", m.HintOf("window:Ascent"));
        }

        [Fact]
        public void EachKeyNameFunctionKeepsItsOwnTableSoCallersWithDifferentOnesDoNotClearEachOther()
        {
            ShortcutMap m = Map(out _);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightControl));
            Func<int, string> a = k => "a" + k, b = k => "b" + k;
            string first = m.HintOf("window:Ascent", a);
            string second = m.HintOf("window:Ascent", b);
            string plain = m.HintOf("window:Ascent");
            Assert.NotEqual(first, second);
            // alternating asks hand back the strings made first: nothing was cleared and made again
            Assert.Same(first, m.HintOf("window:Ascent", a));
            Assert.Same(second, m.HintOf("window:Ascent", b));
            Assert.Same(plain, m.HintOf("window:Ascent"));
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    m.HintOf("window:Ascent", a);
                    m.HintOf("window:Ascent", b);
                    m.HintOf("window:Ascent");
                }
            });
        }

        [Fact]
        public void ANewBindingVersionMakesEveryFunctionsHintAgain()
        {
            ShortcutMap m = Map(out _);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightControl));
            Func<int, string> a = k => "a" + k;
            Assert.Equal("RCtrl+F3", m.HintOf("window:Ascent"));
            Assert.Equal("a" + K.RightControl + "+a" + F3, m.HintOf("window:Ascent", a));
            m.Bind("window:Ascent", new Chord(F3 + 1, ShortcutMods.RightControl));
            Assert.Equal("RCtrl+F4", m.HintOf("window:Ascent"));
            Assert.Equal("a" + K.RightControl + "+a" + (F3 + 1), m.HintOf("window:Ascent", a));
        }

        [Fact]
        public void TheHintIsMadeOncePerBindingVersionAndKeptAsTheSameString()
        {
            ShortcutMap m = Map(out _);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightShift));
            string first = m.HintOf("window:Ascent");
            Assert.Same(first, m.HintOf("window:Ascent"));
            Func<int, string> names = k => "x";
            string named = m.HintOf("window:Ascent", names);
            Assert.Same(named, m.HintOf("window:Ascent", names));
        }

        [Fact]
        public void AskingAgainAllocatesNothing()
        {
            ShortcutMap m = Map(out _);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightShift));
            Func<int, string> names = ShortcutKeys.ShortName;
            m.HintOf("window:Ascent", names);
            m.HintOf("window:DeltaV", names);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    m.HintOf("window:Ascent", names);
                    m.HintOf("window:DeltaV", names);
                }
            });
        }

        [Fact]
        public void TheHintMovesWithTheBindingsVersion()
        {
            ShortcutMap m = Map(out _);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightShift));
            Assert.Equal("RShift+F3", m.HintOf("window:Ascent"));
            m.Bind("window:Ascent", new Chord(F3 + 2, ShortcutMods.RightControl));
            Assert.Equal("RCtrl+F5", m.HintOf("window:Ascent"));
            m.Clear("window:Ascent");
            Assert.Equal("", m.HintOf("window:Ascent"));
        }

        [Fact]
        public void ABindingThatKspReadsNowHasNoHintBecauseItDoesNotFire()
        {
            ShortcutMap m = Map(out _);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightShift));
            Assert.Equal("RShift+F3", m.HintOf("window:Ascent"));
            m.SetReserved(new[] { new ReservedKeys("QUICKSAVE", F3) });
            Assert.Equal("", m.HintOf("window:Ascent"));
            m.SetReserved(new ReservedKeys[0]);
            Assert.Equal("RShift+F3", m.HintOf("window:Ascent"));
        }

        [Fact]
        public void ShortNamesCoverLettersDigitsFunctionKeysAndTheCommonKeys()
        {
            Assert.Equal("A", ShortcutKeys.ShortName(K.A));
            Assert.Equal("Z", ShortcutKeys.ShortName(K.Z));
            Assert.Equal("5", ShortcutKeys.ShortName(K.Alpha0 + 5));
            Assert.Equal("F1", ShortcutKeys.ShortName(K.F1));
            Assert.Equal("F12", ShortcutKeys.ShortName(K.F12));
            Assert.Equal("Space", ShortcutKeys.ShortName(K.Space));
            Assert.Equal("LShift", ShortcutKeys.ShortName(K.LeftShift));
            Assert.Equal("RCtrl", ShortcutKeys.ShortName(K.RightControl));
            Assert.Equal("#999", ShortcutKeys.ShortName(999));
        }

        [Fact]
        public void AMenuEntryReadsItsHintFromTheMapEachTimeItIsAsked()
        {
            ShortcutMap m = Map(out _);
            MenuEntry e = MenuEntry.Item("Ascent", s => { }).Hinted(m, "window:Ascent");
            Assert.Equal("", e.Hint);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightShift));
            Assert.Equal("RShift+F3", e.Hint);
            Assert.Equal("fixed", MenuEntry.Item("x", s => { }).Hinted(() => "fixed").Hint);
            Assert.Equal("", MenuEntry.Item("x", s => { }).Hinted(() => null).Hint);
        }

        [Fact]
        public void APaletteCommandReadsItsHintTheSameWay()
        {
            ShortcutMap m = Map(out _);
            var c = new PaletteCommand("window:Ascent", () => "Ascent Guidance", null, s => { }).Hinted(m, "window:Ascent");
            Assert.Equal("", c.Hint);
            m.Bind("window:Ascent", new Chord(F3, ShortcutMods.RightShift));
            Assert.Equal("RShift+F3", c.Hint);
            Assert.Equal("", new PaletteCommand("x", () => "x", null, s => { }).Hint);
        }

        [Fact]
        public void ATooltipsHintIsASecondLineAndAbsentWhenThereIsNone()
        {
            Assert.Equal("Open the window\nRShift+F3", TooltipTarget.WithHint("Open the window", "RShift+F3"));
            Assert.Equal("Open the window", TooltipTarget.WithHint("Open the window", ""));
            Assert.Equal("Open the window", TooltipTarget.WithHint("Open the window", null));
            Assert.Equal("", TooltipTarget.WithHint("", "RShift+F3"));
            Assert.Null(TooltipTarget.WithHint(null, "RShift+F3"));
            Assert.Null(new TooltipTarget().Hint);
        }
    }
}
