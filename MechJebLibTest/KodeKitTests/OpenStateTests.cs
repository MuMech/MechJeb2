/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The open state the drop-down, palette and menu share, and the keyed Disclosure of folds.</summary>
    public class OpenStateTests
    {
        // ---- OpenState ----

        [Fact]
        public void OpeningAnOpenStateChangesNothing()
        {
            var s = new OpenState();
            object a = new object(), b = new object();
            Assert.True(s.Open(a, ChangeSource.Pointer));
            Assert.False(s.Open(b, ChangeSource.Keyboard));
            Assert.Same(a, s.Owner);
            Assert.Equal(ChangeSource.Pointer, s.LastSource);
        }

        [Fact]
        public void EachOpeningClosesOnceWithOneReason()
        {
            var s = new OpenState();
            s.Open(null, ChangeSource.Program);
            Assert.True(s.Close(CloseReason.Escape, ChangeSource.Keyboard));
            Assert.False(s.Close(CloseReason.OutsidePress, ChangeSource.Pointer));
            Assert.Equal(CloseReason.Escape, s.LastClose);
            Assert.Equal(ChangeSource.Keyboard, s.LastSource);
        }

        [Fact]
        public void AClosedStateForgetsItsOwner()
        {
            var s = new OpenState();
            s.Open(new object(), ChangeSource.Program);
            s.Close(CloseReason.OwnerClosed, ChangeSource.Program);
            Assert.Null(s.Owner);
            Assert.False(s.IsOpen);
        }

        [Fact]
        public void OpenAndCloseRaiseNothingUntilAnnounced()
        {
            var s = new OpenState();
            var seen = new List<OpenChange>();
            s.OpenChanged += c => seen.Add(c);
            s.Open(null, ChangeSource.Agent);
            Assert.Empty(seen);
            s.Announce(s.LastChange);
            s.Close(CloseReason.Picked, ChangeSource.Agent);
            s.Announce(s.LastChange);
            Assert.Equal(2, seen.Count);
            Assert.True(seen[0].Open);
            Assert.Equal(ChangeSource.Agent, seen[0].Source);
            Assert.False(seen[1].Open);
            Assert.Equal(CloseReason.Picked, seen[1].Reason);
        }

        [Fact]
        public void AnOpeningUndoneBeforeItWasAnnouncedIsNotAnnounced()
        {
            var s = new OpenState();
            var seen = new List<OpenChange>();
            s.OpenChanged += c => seen.Add(c);
            s.Open(null, ChangeSource.Pointer);
            OpenChange opened = s.LastChange;
            // a handler of the owner's closes it before the owner announces the opening
            s.Close(CloseReason.Program, ChangeSource.Program);
            s.Announce(s.LastChange);
            s.Announce(opened);
            Assert.Single(seen);
            Assert.False(seen[0].Open);
        }

        [Fact]
        public void AnOpeningHasNoCloseReasonOfItsOwn()
        {
            var s = new OpenState();
            s.Open(null, ChangeSource.Program);
            s.Close(CloseReason.Escape, ChangeSource.Keyboard);
            s.Open(null, ChangeSource.Pointer);
            Assert.Equal(CloseReason.Program, s.LastChange.Reason);
            Assert.Equal(CloseReason.Escape, s.LastClose);
        }

        [Theory]
        [InlineData(PopupDismiss.OutsidePress, CloseReason.OutsidePress)]
        [InlineData(PopupDismiss.Escape, CloseReason.Escape)]
        [InlineData(PopupDismiss.OwnerClosed, CloseReason.OwnerClosed)]
        [InlineData(PopupDismiss.ParentClosed, CloseReason.ParentClosed)]
        [InlineData(PopupDismiss.SceneChange, CloseReason.SceneChange)]
        [InlineData(PopupDismiss.Program, CloseReason.Program)]
        public void APopupLayersDismissalMapsToTheSharedReason(PopupDismiss d, CloseReason expected) =>
            Assert.Equal(expected, OpenState.FromDismiss(d));

        [Theory]
        [InlineData(CloseReason.OutsidePress, ChangeSource.Pointer)]
        [InlineData(CloseReason.PointerLeft, ChangeSource.Pointer)]
        [InlineData(CloseReason.Escape, ChangeSource.Keyboard)]
        [InlineData(CloseReason.KeyPress, ChangeSource.Keyboard)]
        [InlineData(CloseReason.FocusOut, ChangeSource.Keyboard)]
        [InlineData(CloseReason.OwnerClosed, ChangeSource.Program)]
        [InlineData(CloseReason.SceneChange, ChangeSource.Program)]
        [InlineData(CloseReason.Picked, ChangeSource.Program)]
        public void ACloseReasonImpliesItsSource(CloseReason r, ChangeSource expected) => Assert.Equal(expected, OpenState.SourceOf(r));

        [Fact]
        public void OpeningAndClosingAllocateNothing()
        {
            var s = new OpenState();
            s.OpenChanged += _ => { };
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                s.Open(null, ChangeSource.Pointer);
                s.Announce(s.LastChange);
                s.Close(CloseReason.Escape, ChangeSource.Keyboard);
                s.Announce(s.LastChange);
            });
        }

        // ---- Disclosure ----

        [Fact]
        public void ADisclosureWrapsItsOwnersSetOfOpenKeys()
        {
            var open = new HashSet<string> { "a" };
            var d = new Disclosure<string>(open);
            Assert.True(d.IsOpen("a"));
            Assert.True(d.Open("b", ChangeSource.Pointer));
            Assert.Contains("b", open);
            Assert.Same(open, d.OpenKeys);
        }

        [Fact]
        public void OpeningAnOpenKeyOrClosingAClosedOneChangesNothingAndRaisesNothing()
        {
            var d = new Disclosure<string>();
            int raised = 0;
            d.Changed += (k, c) => raised++;
            Assert.True(d.Open("a", ChangeSource.Pointer));
            Assert.False(d.Open("a", ChangeSource.Pointer));
            Assert.False(d.Close("b", ChangeSource.Pointer));
            Assert.Equal(1, raised);
        }

        [Fact]
        public void AFoldReportsItsKeyAndSource()
        {
            var d = new Disclosure<string>();
            var seen = new List<(string, OpenChange)>();
            d.Changed += (k, c) => seen.Add((k, c));
            d.Toggle("x", ChangeSource.Agent);
            d.Toggle("x", ChangeSource.Keyboard);
            Assert.Equal(2, seen.Count);
            Assert.True(seen[0].Item2.Open);
            Assert.Equal(ChangeSource.Agent, seen[0].Item2.Source);
            Assert.False(seen[1].Item2.Open);
            Assert.Equal("x", seen[1].Item1);
            Assert.Equal(ChangeSource.Keyboard, d.LastSource);
        }

        [Fact]
        public void AKeyNeverTouchedTakesTheCallersDefaultWhenClosedKeysAreRemembered()
        {
            var d = new Disclosure<string>(remembersClosed: true);
            Assert.True(d.IsOpen("section", true));
            Assert.False(d.IsOpen("section", false));
        }

        [Fact]
        public void ASectionThatStartsOpenStaysFoldedOnceFolded()
        {
            var d = new Disclosure<string>(remembersClosed: true);
            d.Set("section", false, ChangeSource.Pointer);
            Assert.False(d.IsOpen("section", true));
            d.Set("other", true, ChangeSource.Pointer);
            Assert.True(d.IsOpen("other", false));
        }

        [Fact]
        public void WithoutRememberingClosedKeysTheDefaultIsIgnored()
        {
            var d = new Disclosure<string>();
            Assert.False(d.IsOpen("section", true));
        }

        [Fact]
        public void CloseAllClosesEveryKeyAndSaysWhetherOneWasOpen()
        {
            var d = new Disclosure<string>(remembersClosed: true);
            Assert.False(d.CloseAll(ChangeSource.Program));
            d.Open("a", ChangeSource.Program);
            d.Open("b", ChangeSource.Program);
            Assert.True(d.CloseAll(ChangeSource.Program));
            Assert.Empty(d.OpenKeys);
            Assert.False(d.IsOpen("a", true));
        }
    }

    /// <summary>The typing glue over the drop-down's list: typeahead's drop rule and the filter's highlight.</summary>
    public class ListTypeaheadTests
    {
        private static readonly string[] Labels = { "Kerbin", "Mun", "Minmus", "Duna", "Ike" };

        private sealed class Fixture
        {
            public readonly List<int> Rows = new List<int>();
            public readonly ListNav Nav;
            public readonly ListTypeahead Typing;
            public readonly Func<int, string> LabelOf;
            public int Selected = 3;
            public int Rebuilt;

            public Fixture()
            {
                Nav = new ListNav(() => Rows.Count, r => Rows[r] < 0);
                Typing = new ListTypeahead(Nav, Rebuild, () => Rows.IndexOf(Selected));
                Typing.Filter.SetItems(Labels, null);
                Typing.Filter.Apply("");
                Rebuild();
                LabelOf = r => Rows[r] < 0 ? null : Labels[Rows[r]];
            }

            private void Rebuild()
            {
                Rebuilt++;
                Rows.Clear();
                foreach (FuzzyResult r in Typing.Filter.Results) Rows.Add(r.Index);
            }
        }

        [Fact]
        public void ATypedLetterHighlightsTheRowItFinds()
        {
            var l = new Fixture();
            Assert.Equal(1, l.Typing.Type('m', 0, l.Rows.Count, l.LabelOf));
            Assert.Equal(1, l.Nav.Highlight);
            Assert.Equal(ChangeReason.Typeahead, l.Nav.LastReason);
        }

        [Fact]
        public void ALetterThatFindsNothingIsDroppedWithTheBuffer()
        {
            var l = new Fixture();
            l.Typing.Type('m', 0, l.Rows.Count, l.LabelOf);
            Assert.Equal(-1, l.Typing.Type('9', 0.1, l.Rows.Count, l.LabelOf));
            Assert.Equal("", l.Typing.Buffer);
            // the next letter starts afresh: "d", not "m9d"
            Assert.Equal(3, l.Typing.Type('d', 0.2, l.Rows.Count, l.LabelOf));
        }

        [Fact]
        public void ALetterThatFindsARowThatCantBeHighlightedIsDropped()
        {
            var l = new Fixture();
            l.Rows.Insert(0, -1); // a header row, labelled by its text
            Func<int, string> label = r => r == 0 ? "Planets" : Labels[l.Rows[r]];
            Assert.Equal(-1, l.Typing.Type('p', 0, l.Rows.Count, label));
            Assert.Equal("", l.Typing.Buffer);
            Assert.Equal(-1, l.Nav.Highlight);
        }

        [Fact]
        public void AQueryRebuildsTheRowsAndHighlightsTheBestMatch()
        {
            var l = new Fixture();
            int before = l.Rebuilt;
            Assert.True(l.Typing.Query("ike"));
            Assert.Equal(before + 1, l.Rebuilt);
            Assert.Equal(0, l.Nav.Highlight);
            Assert.Equal(4, l.Rows[0]);
            Assert.Equal(ChangeReason.Filter, l.Nav.LastReason);
        }

        [Fact]
        public void ABlankQueryHighlightsTheSelectedRow()
        {
            var l = new Fixture();
            l.Typing.Query("mu");
            Assert.True(l.Typing.Query("  "));
            Assert.Equal(3, l.Nav.Highlight);
        }

        [Fact]
        public void TheSameQueryDoesNothing()
        {
            var l = new Fixture();
            l.Typing.Query("mu");
            int before = l.Rebuilt;
            Assert.False(l.Typing.Query("mu"));
            Assert.Equal(before, l.Rebuilt);
        }

        [Fact]
        public void ATypedLetterAllocatesNothing()
        {
            var l = new Fixture();
            Func<int, string> label = l.LabelOf;
            int n = l.Rows.Count;
            double t = 0;
            l.Typing.Type('k', t, n, label);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                t += 5;
                l.Typing.Type('m', t, n, label);
                l.Typing.Type('i', t + 0.1, n, label);
            });
        }
    }
}
