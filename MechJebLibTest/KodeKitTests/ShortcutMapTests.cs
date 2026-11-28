/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;
using K = KodeKit.Headless.ShortcutKeys;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The keyboard shortcuts (<see cref="ShortcutMap"/>, <see cref="ActionRegistry"/>): opt-in window toggles kept off KSP's keys.</summary>
    public class ShortcutMapTests
    {
        private const int Q = 113, E = 101, G = 103, KeyK = 107, Alpha1 = 49, Semicolon = 59, Mouse1 = 324, Joystick1 = 330;

        // KSP's default flight bindings that matter here, as the host reads them from GameSettings: MODIFIER_KEY (Left Alt, Right Alt)
        // is not one, KSP reads it only with other keys (KspHardCoded's MODIFIER_KEY+L, +X, +F12, and its own bindings)
        private static List<ReservedKeys> Defaults() => new List<ReservedKeys>
        {
            new ReservedKeys("PITCH_DOWN", K.W), new ReservedKeys("YAW_LEFT", K.A), new ReservedKeys("PITCH_UP", K.S),
            new ReservedKeys("YAW_RIGHT", K.D), new ReservedKeys("ROLL_LEFT", Q), new ReservedKeys("ROLL_RIGHT", E),
            new ReservedKeys("THROTTLE_UP", K.LeftShift), new ReservedKeys("THROTTLE_DOWN", K.LeftControl),
            new ReservedKeys("THROTTLE_CUTOFF", K.X), new ReservedKeys("THROTTLE_FULL", K.Z), new ReservedKeys("LANDING_GEAR", G),
            new ReservedKeys("CustomActionGroup1", Alpha1), new ReservedKeys("PAUSE", K.Escape), new ReservedKeys("LAUNCH_STAGES", K.Space)
        };

        private sealed class Keys : IShortcutKeys
        {
            public readonly HashSet<int> DownNow = new HashSet<int>();
            public readonly HashSet<int> HeldNow = new HashSet<int>();
            public readonly List<int>    Read    = new List<int>();

            public bool Down(int key)
            {
                Read.Add(key);
                return DownNow.Contains(key);
            }

            public bool Held(int key)
            {
                Read.Add(key);
                return HeldNow.Contains(key) || DownNow.Contains(key);
            }

            public void Press(Chord c)
            {
                DownNow.Clear();
                HeldNow.Clear();
                DownNow.Add(c.Key);
                HoldMods(c.Mods);
            }

            // the chord still held, on a later frame: no key goes down
            public void Hold(Chord c)
            {
                DownNow.Clear();
                HeldNow.Clear();
                HeldNow.Add(c.Key);
                HoldMods(c.Mods);
            }

            // the modifier keys of a chord held (without Chord.Keys, which makes a list: the allocation facts press keys too)
            private void HoldMods(ShortcutMods mods)
            {
                for (int i = 0; i < K.Modifiers.Length; i++)
                    if ((mods & (ShortcutMods)(1 << i)) != 0) HeldNow.Add(K.Modifiers[i]);
            }

            public void Release()
            {
                DownNow.Clear();
                HeldNow.Clear();
            }
        }

        private sealed class Rig
        {
            public readonly ActionRegistry Actions = new ActionRegistry();
            public readonly ShortcutMap    Map;
            public readonly Keys           Keys = new Keys();
            public bool Busy, Layer, AscentShown, DeltaVShown, AscentAvailable = true;
            public int AscentRuns;
            public double Now;

            public Rig(bool defaults = true)
            {
                Actions.Add(new UiAction("window:Ascent", UiActionKind.ToggleWindow, () => "Ascent Guidance", () =>
                {
                    AscentShown = !AscentShown;
                    AscentRuns++;
                }, () => AscentAvailable));
                Actions.Add(new UiAction("window:DeltaV", UiActionKind.ToggleWindow, () => "Delta-V Stats", () => DeltaVShown = !DeltaVShown));
                Map = new ShortcutMap(Actions, () => Busy, () => Layer) { Clock = () => Now };
                if (defaults) Map.SetReserved(Defaults().Concat(ShortcutMap.KspHardCoded(new[] { K.LeftAlt, K.RightAlt })));
            }

            public ShortcutResult Press(Chord c)
            {
                Keys.Press(c);
                return Map.Poll(Keys);
            }

            public ShortcutResult Hold(Chord c)
            {
                Keys.Hold(c);
                return Map.Poll(Keys);
            }

            public ShortcutResult Release()
            {
                Keys.Release();
                return Map.Poll(Keys);
            }

            // a flight command: runs counted, its availability and second press as given
            public UiAction Command(string id, SecondPress twice, bool repeatable = false, Func<bool> can = null)
            {
                var a = new UiAction(id, UiActionKind.Command, () => id, () => Runs[id] = Runs.TryGetValue(id, out int n) ? n + 1 : 1)
                    .Previewing(() => "does " + id);
                if (can != null) a.When(can, () => "can't");
                if (twice != SecondPress.Never) a.PressedTwice(twice == SecondPress.OnByDefault);
                if (repeatable) a.RepeatsWhileHeld();
                Actions.Add(a);
                return a;
            }

            public readonly Dictionary<string, int> Runs = new Dictionary<string, int>();

            public int RunsOf(string id) => Runs.TryGetValue(id, out int n) ? n : 0;
        }

        private static readonly Chord RCtrlY = new Chord(K.Y, ShortcutMods.RightControl);

        // ---- the registry ----

        [Fact]
        public void AnActionAddedWithAnIdAlreadyThereReplacesItInItsPlace()
        {
            var r = new ActionRegistry();
            r.Add(new UiAction("a", UiActionKind.ToggleWindow, () => "A1", null));
            r.Add(new UiAction("b", UiActionKind.ToggleWindow, () => "B", null));
            r.Add(new UiAction("a", UiActionKind.ToggleWindow, () => "A2", null));
            Assert.Equal(new[] { "A2", "B" }, r.All.Select(a => a.Label));
        }

        [Fact]
        public void AnActionThatCantRunNowDoesNotRun()
        {
            int runs = 0;
            var a = new UiAction("a", UiActionKind.ToggleWindow, null, () => runs++, () => false);
            Assert.False(a.Run());
            Assert.Equal(0, runs);
        }

        [Fact]
        public void AnActionWithoutALabelShowsItsId() =>
            Assert.Equal("window:X", new UiAction("window:X", UiActionKind.ToggleWindow, () => null, null).Label);

        [Fact]
        public void EveryChangeOfTheRegistryRaisesChangedAndMovesTheVersion()
        {
            var r = new ActionRegistry();
            int changed = 0;
            r.Changed += () => changed++;
            r.Add(new UiAction("a", UiActionKind.ToggleWindow, null, null));
            r.Remove("a");
            Assert.False(r.Remove("a"));
            Assert.Equal(2, changed);
            Assert.Equal(2, r.Version);
        }

        [Fact]
        public void RemovingAKindRemovesOnlyItsActions()
        {
            var r = new ActionRegistry();
            r.Add(new UiAction("a", UiActionKind.ToggleWindow, null, null));
            r.RemoveAll(UiActionKind.ToggleWindow);
            Assert.Equal(0, r.Count);
            Assert.Null(r.Find("a"));
        }

        // ---- a command's conditions ----

        [Fact]
        public void ACommandThatIsNotListedCantRunAndSaysWhy()
        {
            int runs = 0;
            var a = new UiAction("c", UiActionKind.Command, () => "C", () => runs++).ListedWhen(() => false, () => "not engaged");
            Assert.False(a.Listed);
            Assert.False(a.Available);
            Assert.False(a.Run());
            Assert.Equal(0, runs);
            Assert.Equal("not engaged", a.Reason);
        }

        [Fact]
        public void ACommandWhoseConditionFailsCantRunAndSaysWhy()
        {
            bool can = false;
            var a = new UiAction("c", UiActionKind.Command, () => "C", null).When(() => can, () => "no node");
            Assert.True(a.Listed);
            Assert.False(a.Available);
            Assert.Equal("no node", a.Reason);
            can = true;
            Assert.True(a.Available);
            Assert.Null(a.Reason);
        }

        [Fact]
        public void TheConstructorsConditionFailingGivesNoReason()
        {
            var a = new UiAction("c", UiActionKind.Command, null, null, () => false).When(() => false, () => "never shown");
            Assert.False(a.Available);
            Assert.Null(a.Reason);
        }

        [Fact]
        public void ACommandWithAPreviewChangesTheFlight()
        {
            var plain = new UiAction("a", UiActionKind.Command, null, null);
            var flight = new UiAction("b", UiActionKind.Command, null, null).Previewing(() => "Engages it.");
            Assert.False(plain.ChangesFlight);
            Assert.Null(plain.Preview);
            Assert.True(flight.ChangesFlight);
            Assert.Equal("Engages it.", flight.Preview);
        }

        [Fact]
        public void AGroupAndASearchKeyAreKept()
        {
            UiAction a = new UiAction("smartass:prograde", UiActionKind.Command, null, null).InGroup("smartass", "Smart ASS Prograde").Tagged(() => "Active");
            Assert.Equal("smartass", a.Group);
            Assert.Equal("Smart ASS Prograde", a.SearchKey);
            Assert.Equal("Active", a.Tag);
            Assert.Null(new UiAction("w", UiActionKind.ToggleWindow, null, null).Group);
        }

        [Fact]
        public void AKeyForACommandThatCantRunNowIsUnavailable()
        {
            var rig = new Rig();
            int runs = 0;
            rig.Actions.Add(new UiAction("node:abort", UiActionKind.Command, () => "Abort", () => runs++).ListedWhen(() => false, () => "no node running"));
            Assert.True(rig.Map.Bind("node:abort", RCtrlY).Ok);
            ShortcutResult r = rig.Press(RCtrlY);
            Assert.Equal(ShortcutOutcome.Unavailable, r.Outcome);
            Assert.Equal("node:abort", r.ActionId);
            Assert.Equal(0, runs);
        }

        // ---- Left Alt ----

        private static readonly Chord AltK = new Chord(KeyK, ShortcutMods.LeftAlt);

        [Fact]
        public void ALeftAltChordOnAKeyKspLeavesAloneBinds() => Assert.True(new Rig().Map.Bind("window:Ascent", AltK).Ok);

        [Fact]
        public void LeftAltWithAKeyKspReadsWithItsModifierIsRefused()
        {
            var t = new Rig();
            foreach (int k in new[] { K.L, K.X, K.F12 })
                Assert.Equal(ChordProblem.Reserved, t.Map.Check(new Chord(k, ShortcutMods.LeftAlt), "window:Ascent").Problem);
        }

        [Fact]
        public void LeftAltWithAKeyKspBindsIsRefusedByThatBinding() =>
            Assert.Equal("PITCH_DOWN", new Rig().Map.Check(new Chord(K.W, ShortcutMods.LeftAlt), "window:Ascent").Source);

        [Fact]
        public void AltF4IsRefusedAsTheSystems()
        {
            ChordCheck k = new Rig().Map.Check(new Chord(K.F4, ShortcutMods.LeftAlt), "window:Ascent");
            Assert.Equal(ChordProblem.Reserved, k.Problem);
            Assert.StartsWith("the system", k.Source);
        }

        [Fact]
        public void TheModifiersHardCodedKeysFollowItWhenRebound()
        {
            var t = new Rig(false);
            t.Map.SetReserved(ShortcutMap.KspHardCoded(new[] { K.RightControl }));
            Assert.Equal(ChordProblem.Reserved, t.Map.Check(new Chord(K.L, ShortcutMods.RightControl), "a").Problem);
            Assert.True(t.Map.Check(new Chord(K.L, ShortcutMods.LeftAlt), "a").Ok);
        }

        // ---- a second press ----

        [Fact]
        public void AChordThatAsksTwiceArmsOnTheFirstPressAndRunsOnTheSecond()
        {
            var t = new Rig();
            t.Command("ascent:engage", SecondPress.OnByDefault);
            t.Map.Bind("ascent:engage", AltK);
            Assert.Equal(ShortcutOutcome.Armed, t.Press(AltK).Outcome);
            Assert.Equal("ascent:engage", t.Map.Armed);
            Assert.Equal(0, t.RunsOf("ascent:engage"));
            t.Now = 1.5;
            Assert.Equal(ShortcutOutcome.Fired, t.Press(AltK).Outcome);
            Assert.Equal(1, t.RunsOf("ascent:engage"));
            Assert.Null(t.Map.Armed);
        }

        [Fact]
        public void ASecondPressTooLateArmsAgain()
        {
            var t = new Rig();
            t.Command("c", SecondPress.OnByDefault);
            t.Map.Bind("c", AltK);
            t.Press(AltK);
            t.Now = ShortcutMap.SecondPressWindow + 0.01;
            Assert.Equal(ShortcutOutcome.Armed, t.Press(AltK).Outcome);
            Assert.Equal(0, t.RunsOf("c"));
        }

        [Fact]
        public void TheTimeRunningOutDisarmsWithoutAPress()
        {
            var t = new Rig();
            t.Command("c", SecondPress.OnByDefault);
            t.Map.Bind("c", AltK);
            t.Press(AltK);
            t.Now = ShortcutMap.SecondPressWindow + 0.01;
            t.Release();
            Assert.Null(t.Map.Armed);
        }

        [Fact]
        public void AnotherChordDisarms()
        {
            var t = new Rig();
            t.Command("c", SecondPress.OnByDefault);
            t.Map.Bind("c", AltK);
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Press(AltK);
            t.Press(RCtrlY);
            Assert.Null(t.Map.Armed);
            Assert.Equal(ShortcutOutcome.Armed, t.Press(AltK).Outcome);
        }

        [Fact]
        public void DisarmForgetsTheFirstPress()
        {
            var t = new Rig();
            t.Command("c", SecondPress.OnByDefault);
            t.Map.Bind("c", AltK);
            t.Press(AltK);
            t.Map.Disarm();
            Assert.Equal(ShortcutOutcome.Armed, t.Press(AltK).Outcome);
            Assert.Equal(0, t.RunsOf("c"));
        }

        [Fact]
        public void ACommandThatCantRunNeverArms()
        {
            var t = new Rig();
            t.Command("c", SecondPress.OnByDefault, can: () => false);
            t.Map.Bind("c", AltK);
            Assert.Equal(ShortcutOutcome.Unavailable, t.Press(AltK).Outcome);
            Assert.Null(t.Map.Armed);
        }

        [Fact]
        public void TheSecondPressChecksAgainThatItCanRun()
        {
            var t = new Rig();
            bool can = true;
            t.Command("c", SecondPress.OnByDefault, can: () => can);
            t.Map.Bind("c", AltK);
            t.Press(AltK);
            can = false;
            Assert.Equal(ShortcutOutcome.Unavailable, t.Press(AltK).Outcome);
            Assert.Equal(0, t.RunsOf("c"));
            Assert.Null(t.Map.Armed);
        }

        [Fact]
        public void AnActionThatNeverAsksTwiceRunsAtOnceAndCantBeMadeTo()
        {
            var t = new Rig();
            t.Command("node:abort", SecondPress.Never);
            t.Map.Bind("node:abort", AltK);
            Assert.False(t.Map.SetTwice("node:abort", true));
            Assert.Equal(ShortcutOutcome.Fired, t.Press(AltK).Outcome);
            Assert.Equal(1, t.RunsOf("node:abort"));
        }

        [Fact]
        public void ThePlayerTurnsTheSecondPressOffOrOnPerKey()
        {
            var t = new Rig();
            t.Command("on", SecondPress.OnByDefault);
            t.Command("off", SecondPress.OffByDefault);
            t.Map.Bind("on", AltK);
            t.Map.Bind("off", RCtrlY);
            Assert.True(t.Map.SetTwice("on", false));
            Assert.True(t.Map.SetTwice("off", true));
            Assert.Equal(ShortcutOutcome.Fired, t.Press(AltK).Outcome);
            Assert.Equal(ShortcutOutcome.Armed, t.Press(RCtrlY).Outcome);
            Assert.True(t.Map.SetTwice("on", null));
            Assert.True(t.Map.AsksTwice(t.Map.Find("on")));
        }

        [Fact]
        public void AWindowToggleNeverAsksTwice() =>
            Assert.False(new Rig().Map.AsksTwice(new Rig().Map.Find("window:Ascent")));

        // ---- repeat while held ----

        [Fact]
        public void AHeldRepeatingChordRunsAgainAfterTheDelayThenAtEachInterval()
        {
            var t = new Rig();
            t.Command("translatron:speed-up", SecondPress.OffByDefault, repeatable: true);
            t.Map.Bind("translatron:speed-up", AltK);
            t.Map.SetRepeat("translatron:speed-up", true);
            Assert.Equal(ShortcutOutcome.Fired, t.Press(AltK).Outcome);
            t.Now = ShortcutMap.RepeatDelay - 0.01;
            Assert.Equal(ShortcutOutcome.None, t.Hold(AltK).Outcome);
            t.Now = ShortcutMap.RepeatDelay;
            Assert.Equal(ShortcutOutcome.Repeated, t.Hold(AltK).Outcome);
            t.Now += ShortcutMap.RepeatInterval / 2;
            Assert.Equal(ShortcutOutcome.None, t.Hold(AltK).Outcome);
            t.Now = ShortcutMap.RepeatDelay + ShortcutMap.RepeatInterval;
            Assert.Equal(ShortcutOutcome.Repeated, t.Hold(AltK).Outcome);
            Assert.Equal(3, t.RunsOf("translatron:speed-up"));
        }

        [Fact]
        public void LettingGoOrAnotherModifierStopsTheRepeat()
        {
            var t = new Rig();
            t.Command("r", SecondPress.OffByDefault, repeatable: true);
            t.Map.Bind("r", AltK);
            t.Map.SetRepeat("r", true);
            t.Press(AltK);
            t.Release();
            t.Now = 5;
            Assert.Equal(ShortcutOutcome.None, t.Hold(AltK).Outcome);
            t.Press(AltK);
            t.Now = 10;
            Assert.Equal(ShortcutOutcome.None, t.Hold(new Chord(KeyK, ShortcutMods.LeftAlt | ShortcutMods.RightControl)).Outcome);
            Assert.Equal(2, t.RunsOf("r"));
        }

        [Fact]
        public void AKeyboardScopeStopsTheRepeat()
        {
            var t = new Rig();
            t.Command("r", SecondPress.OffByDefault, repeatable: true);
            t.Map.Bind("r", AltK);
            t.Map.SetRepeat("r", true);
            t.Press(AltK);
            t.Busy = true;
            t.Now = 1;
            t.Hold(AltK);
            t.Busy = false;
            t.Now = 2;
            Assert.Equal(ShortcutOutcome.None, t.Hold(AltK).Outcome);
            Assert.Equal(1, t.RunsOf("r"));
        }

        [Fact]
        public void OnlyARepeatableActionRepeatsAndOnlyWhenThePlayerAsked()
        {
            var t = new Rig();
            t.Command("plain", SecondPress.OffByDefault);
            t.Command("r", SecondPress.OffByDefault, repeatable: true);
            t.Map.Bind("plain", AltK);
            t.Map.Bind("r", RCtrlY);
            Assert.False(t.Map.SetRepeat("plain", true));
            Assert.False(t.Map.Repeats(t.Map.Find("r")));
            t.Press(RCtrlY);
            t.Now = 1;
            Assert.Equal(ShortcutOutcome.None, t.Hold(RCtrlY).Outcome);
        }

        [Fact]
        public void AKeyThatAsksTwiceDoesntRepeat()
        {
            var t = new Rig();
            t.Command("r", SecondPress.OffByDefault, repeatable: true);
            t.Map.Bind("r", AltK);
            t.Map.SetRepeat("r", true);
            t.Map.SetTwice("r", true);
            Assert.False(t.Map.Repeats(t.Map.Find("r")));
        }

        [Fact]
        public void ASecondPressAndARepeatAllocateNothing()
        {
            var t = new Rig();
            t.Command("a", SecondPress.OnByDefault);
            t.Command("r", SecondPress.OffByDefault, repeatable: true);
            t.Map.Bind("a", AltK);
            t.Map.Bind("r", RCtrlY);
            t.Map.SetRepeat("r", true);
            t.Keys.Read.Capacity = 100000;
            t.Runs["a"] = 0;
            t.Runs["r"] = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    t.Press(AltK);
                    t.Press(AltK);
                    t.Press(RCtrlY);
                    t.Now += 1;
                    t.Hold(RCtrlY);
                    t.Release();
                    t.Keys.Read.Clear();
                }
            });
        }

        // ---- a key's own way ----

        [Fact]
        public void AKeyRunsTheActionsByKeyWayWhenItHasOne()
        {
            var t = new Rig();
            int asked = 0;
            t.Command("node:remove-all", SecondPress.Never).ByKey(() => asked++);
            t.Map.Bind("node:remove-all", AltK);
            t.Press(AltK);
            Assert.Equal(1, asked);
            Assert.Equal(0, t.RunsOf("node:remove-all"));
        }

        // ---- the options saved ----

        [Fact]
        public void TheOptionsAreSavedAfterTheChordAndLoadedBack()
        {
            var t = new Rig();
            t.Command("a", SecondPress.OnByDefault);
            t.Command("r", SecondPress.OffByDefault, repeatable: true);
            t.Map.Bind("a", AltK);
            t.Map.Bind("r", RCtrlY);
            t.Map.SetTwice("a", false);
            t.Map.SetRepeat("r", true);
            string text = t.Map.Save(k => k == KeyK ? "K" : k == K.LeftAlt ? "LeftAlt" : k == K.Y ? "Y" : "RightControl");
            Assert.Equal("a=LeftAlt+K,once;r=RightControl+Y,repeat", text);
            var u = new Rig();
            u.Command("a", SecondPress.OnByDefault);
            u.Command("r", SecondPress.OffByDefault, repeatable: true);
            u.Map.Load(text, Code);
            Assert.False(u.Map.AsksTwice(u.Map.Find("a")));
            Assert.True(u.Map.Repeats(u.Map.Find("r")));
        }

        [Fact]
        public void ChangingAnOptionIsAChangeOfTheBindings()
        {
            var t = new Rig();
            t.Command("a", SecondPress.OnByDefault);
            t.Map.Bind("a", AltK);
            int changed = 0;
            t.Map.Changed += () => changed++;
            t.Map.SetTwice("a", false);
            t.Map.SetTwice("a", false);
            Assert.Equal(1, changed);
        }

        // ---- binding rules ----

        [Fact]
        public void NothingIsBoundByDefault() => Assert.Equal(0, new Rig().Map.Count);

        [Fact]
        public void AFreeChordWithTheRightControlBinds()
        {
            var t = new Rig();
            Assert.True(t.Map.Bind("window:Ascent", RCtrlY).Ok);
            Assert.Equal(RCtrlY, t.Map.ChordOf("window:Ascent"));
        }

        [Fact]
        public void AKeyKspBindsIsRefusedWithTheBindingsName()
        {
            ChordCheck c = new Rig().Map.Bind("window:Ascent", new Chord(K.W));
            Assert.Equal(ChordProblem.Reserved, c.Problem);
            Assert.Equal("PITCH_DOWN", c.Source);
            Assert.Equal(K.W, c.Key);
        }

        [Fact]
        public void AChordWithAFreeModifierAndABoundKeyIsRefused() =>
            Assert.Equal(ChordProblem.Reserved, new Rig().Map.Check(new Chord(K.W, ShortcutMods.RightShift), "window:Ascent").Problem);

        [Fact]
        public void LeftShiftAndLeftControlAreRefusedAsKspsThrottleKeys()
        {
            var t = new Rig();
            ChordCheck shift = t.Map.Check(new Chord(K.Y, ShortcutMods.LeftShift), "window:Ascent");
            ChordCheck ctrl = t.Map.Check(new Chord(K.Y, ShortcutMods.LeftControl), "window:Ascent");
            Assert.Equal("THROTTLE_UP", shift.Source);
            Assert.Equal("THROTTLE_DOWN", ctrl.Source);
        }

        [Fact]
        public void RightShiftAndRightControlAreAllowedWhileKspLeavesThemFree()
        {
            var t = new Rig();
            Assert.True(t.Map.Check(new Chord(K.Y, ShortcutMods.RightShift), "window:Ascent").Ok);
            Assert.True(t.Map.Check(new Chord(K.Y, ShortcutMods.RightControl | ShortcutMods.RightShift), "window:Ascent").Ok);
        }

        [Fact]
        public void AModifierThePlayerBoundInKspIsRefused()
        {
            var t = new Rig();
            t.Map.SetReserved(Defaults().Append(new ReservedKeys("PRECISION_CTRL", K.RightControl)));
            Assert.Equal("PRECISION_CTRL", t.Map.Check(RCtrlY, "window:Ascent").Source);
        }

        [Fact]
        public void RightAltAndAltGrChordsAreRefusedWhateverKspBinds()
        {
            var t = new Rig(false);
            Assert.Equal(ChordProblem.AltChord, t.Map.Check(new Chord(K.Y, ShortcutMods.RightAlt), "window:Ascent").Problem);
            Assert.Equal(ChordProblem.AltChord, t.Map.Check(new Chord(K.Y, ShortcutMods.AltGr), "window:Ascent").Problem);
        }

        [Fact]
        public void CommandAndWindowsChordsAreRefusedAsTheSystems()
        {
            var t = new Rig(false);
            Assert.Equal(ChordProblem.SystemChord, t.Map.Check(new Chord(K.Y, ShortcutMods.LeftCommand), "window:Ascent").Problem);
            Assert.Equal(ChordProblem.SystemChord, t.Map.Check(new Chord(K.Y, ShortcutMods.RightWindows), "window:Ascent").Problem);
        }

        [Fact]
        public void TabEscapeAndEnterAreRefusedAsKeysTheWindowsRead()
        {
            var t = new Rig(false);
            foreach (int k in new[] { K.Tab, K.Escape, K.Return, K.KeypadEnter })
                Assert.Equal(ChordProblem.UiKey, t.Map.Check(new Chord(k, ShortcutMods.RightControl), "window:Ascent").Problem);
        }

        [Fact]
        public void AModifierAloneAMouseOrJoystickButtonOrALockKeyIsNoKey()
        {
            var t = new Rig(false);
            foreach (int k in new[] { K.RightControl, Mouse1, Joystick1, K.CapsLock, K.ScrollLock })
                Assert.Equal(ChordProblem.NotAKey, t.Map.Check(new Chord(k), "window:Ascent").Problem);
            Assert.Equal(ChordProblem.NoKey, t.Map.Check(Chord.Empty, "window:Ascent").Problem);
        }

        [Fact]
        public void KspsHardCodedKeysAreRefusedWithTheirFileAndLine()
        {
            var t = new Rig(false);
            t.Map.SetReserved(ShortcutMap.KspHardCoded(new[] { K.LeftAlt }));
            Assert.StartsWith("EditorLogic.cs", t.Map.Check(new Chord(K.Z, ShortcutMods.LeftControl), "a").Source);
            Assert.StartsWith("CraftBrowserDialog.cs:430", t.Map.Check(new Chord(K.BackQuote), "a").Source);
        }

        [Fact]
        public void AHardCodedChordIsRefusedOnlyWhenAllItsKeysArePressed()
        {
            var t = new Rig(false);
            t.Map.SetReserved(ShortcutMap.KspHardCoded(null));
            Assert.True(t.Map.Check(new Chord(K.Z, ShortcutMods.RightControl), "a").Ok);
        }

        [Fact]
        public void TheSpaceCentreAndMissionBuilderKeysAreRefused()
        {
            var t = new Rig(false);
            t.Map.SetReserved(ShortcutMap.KspHardCoded(null));
            Assert.StartsWith("SpaceCenterCamera2.cs:199", t.Map.Check(new Chord(K.Alpha0), "a").Source);
            Assert.Equal(ChordProblem.Reserved, t.Map.Check(new Chord(K.C, ShortcutMods.RightControl), "a").Problem); // C alone is the space centre camera's
            Assert.StartsWith("MissionEditorLogic.cs:2119", t.Map.Check(new Chord(K.V, ShortcutMods.RightControl), "a").Source);
            Assert.True(t.Map.Check(new Chord(K.Y, ShortcutMods.RightControl), "a").Ok);
        }

        [Fact]
        public void AnOrphanBindingStillHoldsItsChordAndClearsLikeAnyOther()
        {
            var t = new Rig();
            // a custom window renamed or deleted: its saved binding loads with no action behind it
            t.Map.Load("window:custom:Foo=RightControl+Y", Code);
            ShortcutBinding b = t.Map.Find("window:custom:Foo");
            Assert.True(t.Map.IsOrphan(b));
            Assert.False(t.Map.IsOrphan(t.Map.Find("nothing")));
            Assert.Equal(ChordProblem.Taken, t.Map.Bind("window:Ascent", RCtrlY).Problem);
            Assert.Equal(ShortcutOutcome.Unavailable, t.Press(RCtrlY).Outcome);
            Assert.True(t.Map.Clear("window:custom:Foo"));
            Assert.True(t.Map.Bind("window:Ascent", RCtrlY).Ok);
        }

        [Fact]
        public void TheStageLockFollowsWhateverKeyIsKspsModifier()
        {
            var t = new Rig(false);
            t.Map.SetReserved(ShortcutMap.KspHardCoded(new[] { K.RightControl }));
            Assert.StartsWith("FlightInputHandler.cs:196", t.Map.Check(new Chord(K.L, ShortcutMods.RightControl), "a").Source);
        }

        [Fact]
        public void TheDebugToolbarsF12IsReservedWithKspsModifier()
        {
            // MODIFIER_KEY is Right Shift on Linux: RightShift+F12 opens KSP's debug toolbar there
            var t = new Rig(false);
            t.Map.SetReserved(ShortcutMap.KspHardCoded(new[] { K.RightShift }));
            Assert.StartsWith("DebugToolbar.cs:276", t.Map.Check(new Chord(K.F12, ShortcutMods.RightShift), "a").Source);
        }

        [Fact]
        public void TwoActionsOnOneChordIsAnErrorAtBindTime()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            ChordCheck c = t.Map.Bind("window:DeltaV", RCtrlY);
            Assert.Equal(ChordProblem.Taken, c.Problem);
            Assert.Equal("window:Ascent", c.Other);
            Assert.True(t.Map.ChordOf("window:DeltaV").IsEmpty);
        }

        [Fact]
        public void BindingAnotherChordReplacesTheActionsChord()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Map.Bind("window:Ascent", new Chord(K.F8));
            Assert.Equal(1, t.Map.Count);
            Assert.Equal(new Chord(K.F8), t.Map.ChordOf("window:Ascent"));
        }

        [Fact]
        public void ARefusedBindChangesNothing()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Map.Bind("window:Ascent", new Chord(K.W));
            Assert.Equal(RCtrlY, t.Map.ChordOf("window:Ascent"));
        }

        [Fact]
        public void ClearingRemovesTheChord()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            Assert.True(t.Map.Clear("window:Ascent"));
            Assert.False(t.Map.Clear("window:Ascent"));
            Assert.Equal(ShortcutOutcome.None, t.Press(RCtrlY).Outcome);
        }

        // ---- firing ----

        [Fact]
        public void ABoundChordRunsItsAction()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            ShortcutResult r = t.Press(RCtrlY);
            Assert.Equal(ShortcutOutcome.Fired, r.Outcome);
            Assert.Equal("window:Ascent", r.ActionId);
            Assert.True(t.AscentShown);
        }

        [Fact]
        public void AChordFiresOnlyWithExactlyItsModifiers()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            Assert.Equal(ShortcutOutcome.None, t.Press(new Chord(K.Y)).Outcome);
            Assert.Equal(ShortcutOutcome.None, t.Press(new Chord(K.Y, ShortcutMods.RightControl | ShortcutMods.RightShift)).Outcome);
            // Left Shift held for the throttle doesn't turn a plain key into a shortcut
            t.Map.Bind("window:DeltaV", new Chord(K.F8));
            Assert.Equal(ShortcutOutcome.None, t.Press(new Chord(K.F8, ShortcutMods.LeftShift)).Outcome);
            Assert.Equal(0, t.AscentRuns);
        }

        [Fact]
        public void NothingFiresWhileAKeyboardScopeHasTheKeys()
        {
            var t = new Rig { Busy = true };
            t.Map.Bind("window:Ascent", RCtrlY);
            Assert.Equal(ShortcutOutcome.KeyboardBusy, t.Press(RCtrlY).Outcome);
            Assert.Equal(0, t.AscentRuns);
        }

        [Fact]
        public void ABlockingLayerPausesTheShortcuts()
        {
            var t = new Rig { Layer = true };
            t.Map.Bind("window:Ascent", RCtrlY);
            Assert.Equal(ShortcutOutcome.Layer, t.Press(RCtrlY).Outcome);
            t.Layer = false;
            Assert.Equal(ShortcutOutcome.Fired, t.Press(RCtrlY).Outcome);
        }

        [Fact]
        public void AnActionThatCantRunNowIsUnavailable()
        {
            var t = new Rig { AscentAvailable = false };
            t.Map.Bind("window:Ascent", RCtrlY);
            Assert.Equal(ShortcutOutcome.Unavailable, t.Press(RCtrlY).Outcome);
            Assert.Equal(0, t.AscentRuns);
        }

        [Fact]
        public void ABindingWhoseActionIsGoneIsUnavailable()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Actions.Remove("window:Ascent");
            Assert.Equal(ShortcutOutcome.Unavailable, t.Press(RCtrlY).Outcome);
        }

        [Fact]
        public void AKspKeyReboundOntoABoundChordShowsTheConflictAndStopsItFiring()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Map.SetReserved(Defaults().Append(new ReservedKeys("SAS_TOGGLE", K.Y)));
            ShortcutBinding b = t.Map.Find("window:Ascent");
            Assert.Equal(ChordProblem.Reserved, b.Live.Problem);
            Assert.Equal("SAS_TOGGLE", b.Live.Source);
            Assert.Equal(ShortcutOutcome.Conflict, t.Press(RCtrlY).Outcome);
            Assert.Equal(0, t.AscentRuns);
            // the player moves KSP's key away again: it fires again
            t.Map.SetReserved(Defaults());
            Assert.Equal(ShortcutOutcome.Fired, t.Press(RCtrlY).Outcome);
        }

        [Fact]
        public void AtMostOneActionRunsPerFrame()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Map.Bind("window:DeltaV", new Chord(Semicolon, ShortcutMods.RightControl));
            t.Keys.DownNow.Add(K.Y);
            t.Keys.DownNow.Add(Semicolon);
            t.Keys.HeldNow.Add(K.RightControl);
            t.Map.Poll(t.Keys);
            Assert.True(t.AscentShown ^ t.DeltaVShown);
        }

        [Fact]
        public void APollWithNoBindingReadsNoKey()
        {
            var t = new Rig();
            t.Map.Poll(t.Keys);
            Assert.Empty(t.Keys.Read);
        }

        [Fact]
        public void APollReadsOnlyTheBoundKeysUntilOneGoesDown()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Map.Bind("window:DeltaV", new Chord(K.F8));
            t.Map.Poll(t.Keys);
            Assert.Equal(new[] { K.Y, K.F8 }, t.Keys.Read);
        }

        // ---- capture ----

        [Fact]
        public void ACaptureWaitsThroughModifiersAndBindsTheChord()
        {
            var t = new Rig();
            t.Map.BeginCapture("window:Ascent");
            Assert.False(t.Map.CaptureKey(K.RightControl, ShortcutMods.RightControl));
            Assert.True(t.Map.CaptureKey(K.Y, ShortcutMods.RightControl));
            Assert.Null(t.Map.Capturing);
            Assert.Equal(RCtrlY, t.Map.ChordOf("window:Ascent"));
        }

        [Fact]
        public void ACapturedKspKeyIsRefusedAndSaysWhy()
        {
            var t = new Rig();
            t.Map.BeginCapture("window:Ascent");
            t.Map.CaptureKey(K.W, ShortcutMods.None);
            Assert.Equal("PITCH_DOWN", t.Map.LastCapture.Source);
            Assert.Equal(new Chord(K.W), t.Map.LastCaptured);
            Assert.Equal(0, t.Map.Count);
        }

        [Fact]
        public void EscapeCancelsACapture()
        {
            var t = new Rig();
            t.Map.BeginCapture("window:Ascent");
            Assert.True(t.Map.CaptureKey(K.Escape, ShortcutMods.None));
            Assert.Null(t.Map.Capturing);
            Assert.True(t.Map.LastCapture.Ok);
            Assert.Equal(0, t.Map.Count);
        }

        [Fact]
        public void NothingFiresWhileACaptureIsOn()
        {
            var t = new Rig();
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Map.BeginCapture("window:DeltaV");
            Assert.Equal(ShortcutOutcome.None, t.Press(RCtrlY).Outcome);
            Assert.Empty(t.Keys.Read);
        }

        // ---- text ----

        private static string Name(int k) => k == K.RightControl ? "RightControl" : k == K.Y ? "Y" : k == K.F8 ? "F8" : k == K.W ? "W" : k.ToString();

        private static int Code(string s) =>
            s == "RightControl" ? K.RightControl : s == "Y" ? K.Y : s == "F8" ? K.F8 : s == "W" ? K.W : s == "LeftAlt" ? K.LeftAlt : s == "RightAlt" ? K.RightAlt : s == "K" ? KeyK : -1;

        [Fact]
        public void AChordReadsAsItsKeyNamesModifiersFirst() => Assert.Equal("RightControl+Y", RCtrlY.Format(Name));

        [Fact]
        public void SavedBindingsLoadBackWithIdsThatHoldTheSeparators()
        {
            var t = new Rig();
            t.Map.Bind("window:custom:a;b=c%", RCtrlY);
            t.Map.Bind("window:DeltaV", new Chord(K.F8));
            string saved = t.Map.Save(Name);
            var u = new Rig();
            u.Map.Load(saved, Code);
            Assert.Equal(RCtrlY, u.Map.ChordOf("window:custom:a;b=c%"));
            Assert.Equal(new Chord(K.F8), u.Map.ChordOf("window:DeltaV"));
        }

        [Fact]
        public void ALoadedChordThatKspReadsNowStaysBoundAndShowsTheConflict()
        {
            var t = new Rig();
            t.Map.Load("window:Ascent=W;window:DeltaV=RightControl+Y", Code);
            Assert.Equal(ChordProblem.Reserved, t.Map.Find("window:Ascent").Live.Problem);
            Assert.True(t.Map.Find("window:DeltaV").Live.Ok);
        }

        [Fact]
        public void ALoadedEntryTheFixedRulesRefuseOrThatDoesntParseIsDropped()
        {
            var t = new Rig();
            t.Map.Load("window:Ascent=RightAlt+Y;window:DeltaV=Nope+Y;x=;=Y", Code);
            Assert.Equal(0, t.Map.Count);
        }

        [Fact]
        public void EveryChangeOfTheBindingsRaisesChanged()
        {
            var t = new Rig();
            int changed = 0;
            t.Map.Changed += () => changed++;
            t.Map.Bind("window:Ascent", RCtrlY);
            t.Map.Bind("window:Ascent", new Chord(K.W)); // refused: no change
            t.Map.Clear("window:Ascent");
            t.Map.SetReserved(Defaults());
            Assert.Equal(3, changed);
        }
    }
}
