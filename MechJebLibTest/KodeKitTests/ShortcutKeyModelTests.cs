/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;
using K = KodeKit.Headless.ShortcutKeys;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>A shortcut's key in a window with no key capture (<see cref="ShortcutKeyModel"/>): set by its key names, cleared, refused by the map's rules.</summary>
    public class ShortcutKeyModelTests
    {
        private const int Y = 121;

        private static readonly Dictionary<string, int> codes = new Dictionary<string, int>
        {
            { "RightControl", K.RightControl }, { "LeftControl", K.LeftControl }, { "Y", Y }, { "W", K.W }
        };

        private static string NameOf(int key)
        {
            foreach (KeyValuePair<string, int> kv in codes)
                if (kv.Value == key) return kv.Key;
            return key.ToString();
        }

        private static int CodeOf(string name) => codes.TryGetValue(name, out int k) ? k : -1;

        private static (ShortcutMap map, ShortcutKeyModel key) Make()
        {
            var actions = new ActionRegistry();
            actions.Add(new UiAction("window:Ascent", UiActionKind.ToggleWindow, () => "Ascent Guidance", () => { }));
            actions.Add(new UiAction("window:DeltaV", UiActionKind.ToggleWindow, () => "Delta-V Stats", () => { }));
            var map = new ShortcutMap(actions, () => false, () => false);
            map.SetReserved(new[] { new ReservedKeys("PITCH_DOWN", K.W) });
            return (map, new ShortcutKeyModel(map, "window:Ascent", NameOf, CodeOf, (k, c) => "refused: " + k.Problem));
        }

        [Fact]
        public void ASetBindsTheChordItsKeyNamesNameAndTheTextReadsItBack()
        {
            (ShortcutMap map, ShortcutKeyModel key) = Make();
            Assert.Equal("", key.Text);
            Assert.Null(key.Set("RightControl+Y"));
            Assert.Equal(new Chord(Y, ShortcutMods.RightControl), map.ChordOf("window:Ascent"));
            Assert.Equal("RightControl+Y", key.Text);
            Assert.True(key.Bound);
        }

        [Fact]
        public void AnUnknownNameIsRefusedAndTheKeyStays()
        {
            (ShortcutMap map, ShortcutKeyModel key) = Make();
            key.Set("RightControl+Y");
            Assert.NotNull(key.Set("RightControl+Nope"));
            Assert.NotNull(key.Set("Y+RightControl"));
            Assert.Equal("RightControl+Y", key.Text);
        }

        [Fact]
        public void AChordTheMapRefusesIsSaidThroughTheDescriptionAndNothingChanges()
        {
            (ShortcutMap map, ShortcutKeyModel key) = Make();
            string why = key.Set("W");
            Assert.StartsWith("refused: ", why);
            Assert.False(key.Bound);
            Assert.Equal(0, map.Count);
        }

        [Fact]
        public void AnEmptySetOrAClearRemovesTheKey()
        {
            (ShortcutMap map, ShortcutKeyModel key) = Make();
            key.Set("RightControl+Y");
            Assert.Null(key.Set(" "));
            Assert.False(key.Bound);
            key.Set("RightControl+Y");
            Assert.True(key.Clear());
            Assert.False(key.Clear());
        }

        [Fact]
        public void ASetEndsACaptureUnderWay()
        {
            (ShortcutMap map, ShortcutKeyModel key) = Make();
            map.BeginCapture("window:DeltaV");
            key.Set("RightControl+Y");
            Assert.Null(map.Capturing);
        }

        [Fact]
        public void TheBridgesSetAndClearAreCommitsOnTheTargetAndSayWhyNot()
        {
            (ShortcutMap map, ShortcutKeyModel key) = Make();
            var path = new CommitPath("test");
            CommitTarget<string> t = path.Target("ShortcutKey", () => key.Text, key.Commit);
            t.Model = key;
            int commits = 0;
            path.Committed += _ => commits++;

            Assert.Null(ControlActions.Run(t, "set", new[] { "RightControl+Y" }));
            Assert.Equal("RightControl+Y", key.Text);
            Assert.Equal(1, commits);

            int edits = 0;
            path.Edited += () => edits++;
            Assert.StartsWith("refused: ", ControlActions.Run(t, "set", new[] { "W" }));
            Assert.Equal("RightControl+Y", key.Text);
            // a refused set is no commit and no edit to save
            Assert.Equal(1, commits);
            Assert.Equal(0, edits);
            Assert.NotNull(ControlActions.Run(t, "set", new[] { "Nope" }));
            Assert.Equal(1, commits);

            Assert.Null(ControlActions.Run(t, "clear", new string[0]));
            Assert.False(key.Bound);
            Assert.NotNull(ControlActions.Run(t, "clear", new string[0]));

            ControlInfo info = ControlInfo.Of(t);
            Assert.Equal("key", info.Kind);
            Assert.Equal(new[] { "set", "clear" }, info.Actions);
        }
    }
}
