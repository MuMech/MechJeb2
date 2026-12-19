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
    /// <summary>
    /// The shape every model shares (ui-sdk item 36): a change's reason on the commit path and in each model's
    /// <c>ValueChanged</c>, the common flags, <c>Key(PartKey, source)</c>, and the close reasons' mapping.
    /// </summary>
    public class ModelShapeTests
    {
        // ---- the reason on the commit path ----

        [Fact]
        public void ACommitMadeInsideBecauseHasThatReason()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> t = path.Target("Segmented", () => v, x => v = x);
            using (CommitPath.Because(ChangeReason.ListNavigation))
                t.Set(2, ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.ListNavigation, path.Last.Reason);
        }

        [Fact]
        public void ACommitWithNoReasonGivenTakesTheReasonItsSourceImplies()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> t = path.Target("Segmented", () => v, x => v = x);
            t.Set(1, ChangeSource.Program);
            Assert.Equal(ChangeReason.Programmatic, path.Last.Reason);
            t.Set(2, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.Unspecified, path.Last.Reason);
        }

        [Fact]
        public void ANestedCommitDoesNotInheritTheOuterReason()
        {
            var path = new CommitPath("W");
            var commits = new List<Commit>();
            path.Committed += c => commits.Add(c);
            int inner = 0, outer = 0;
            CommitTarget<int> b = path.Target("Field", () => inner, x => inner = x);
            CommitTarget<int> a = path.Target("Segmented", () => outer, x =>
            {
                outer = x;
                b.Set(x * 10, ChangeSource.Program);
            });
            using (CommitPath.Because(ChangeReason.ItemPress))
                a.Set(3, ChangeSource.Pointer);
            Assert.Equal(2, commits.Count);
            Assert.True(commits[0].Nested);
            Assert.Equal(ChangeReason.Programmatic, commits[0].Reason);
            Assert.Equal(ChangeReason.ItemPress, commits[1].Reason);
        }

        [Fact]
        public void AGroupedGesturesCommitHasItsLatestReason()
        {
            var path = new CommitPath("W");
            float v = 0;
            CommitTarget<float> t = path.Target("Slider", () => v, x => v = x);
            t.BeginGroup();
            using (CommitPath.Because(ChangeReason.ItemPress))
                t.Set(1, ChangeSource.Pointer);
            using (CommitPath.Because(ChangeReason.Drag))
                t.Set(2, ChangeSource.Pointer);
            t.EndGroup();
            Assert.Equal(2, path.Last.Count);
            Assert.Equal(ChangeReason.Drag, path.Last.Reason);
        }

        [Fact]
        public void AnUndoWriteIsAlwaysReasonUndo()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> t = path.Target("Segmented", () => v, x => v = x);
            using (CommitPath.Because(ChangeReason.ItemPress))
                t.Write(4, ChangeSource.Undo);
            Assert.Equal(ChangeReason.Undo, path.Last.Reason);
        }

        [Fact]
        public void AnAgentRunningAWidgetKeepsTheWidgetsReasonWithItsOwnSource()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> t = path.Target("Segmented", () => v, x => v = x);
            var c = new ChoiceModel(3, () => t.Value, (i, s) => t.Set(i, CommitPath.Resolve(s)));
            using (CommitPath.As(ChangeSource.Agent))
                c.Select(2, ChangeSource.Pointer);
            Assert.Equal(ChangeSource.Agent, path.Last.Source);
            Assert.Equal(ChangeReason.ItemPress, path.Last.Reason);
        }

        [Fact]
        public void AReasonScopePutsBackTheOuterReasonWhenDisposed()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> t = path.Target("Segmented", () => v, x => v = x);
            using (CommitPath.Because(ChangeReason.Enter))
            {
                using (CommitPath.Because(ChangeReason.Typeahead))
                    t.Set(1, ChangeSource.Keyboard);
                Assert.Equal(ChangeReason.Typeahead, path.Last.Reason);
                t.Set(2, ChangeSource.Keyboard);
                Assert.Equal(ChangeReason.Enter, path.Last.Reason);
            }
            t.Set(3, ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.Unspecified, path.Last.Reason);
        }

        [Fact]
        public void ACommitObserversOwnWriteDoesNotInheritTheReason()
        {
            var path = new CommitPath("W");
            int a = 0, b = 0;
            CommitTarget<int> other = path.Target("Field", () => b, x => b = x);
            CommitTarget<int> t = path.Target("Segmented", () => a, x => a = x);
            path.Committed += c =>
            {
                if (c.Target == t) other.Set(9, ChangeSource.Program);
            };
            using (CommitPath.Because(ChangeReason.ItemPress))
                t.Set(1, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.ItemPress, t.Last.Reason);
            Assert.Equal(ChangeReason.Programmatic, other.Last.Reason);
        }

        [Fact]
        public void ASetterThatThrowsLeavesNoReasonBehind()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> bad = path.Target("Segmented", () => v, x => throw new InvalidOperationException());
            CommitTarget<int> good = path.Target("Field", () => v, x => v = x);
            Assert.Throws<InvalidOperationException>(() =>
            {
                using (CommitPath.Because(ChangeReason.Drag))
                    bad.Set(1, ChangeSource.Pointer);
            });
            good.Set(2, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.Unspecified, good.Last.Reason);
        }

        [Fact]
        public void AReasonScopeDisposedTwicePutsBackOnce()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> t = path.Target("Segmented", () => v, x => v = x);
            using (CommitPath.Because(ChangeReason.Enter))
            {
                CommitPath.ReasonScope inner = CommitPath.Because(ChangeReason.Drag);
                inner.Dispose();
                CommitPath.ReasonScope later = CommitPath.Because(ChangeReason.Step);
                inner.Dispose();
                t.Set(1, ChangeSource.Keyboard);
                Assert.Equal(ChangeReason.Step, path.Last.Reason);
                later.Dispose();
            }
        }

        private sealed class Counter : IUndoState
        {
            public int N;
            public object Take() => N;

            public bool Restore(object state)
            {
                N = (int)state;
                return true;
            }
        }

        [Fact]
        public void AnUndoStacksUndoIsACommitWithReasonUndo()
        {
            var path = new CommitPath("W");
            var stack = new UndoStack(path) { Recording = true };
            int v = 0;
            CommitTarget<int> t = path.Target("Segmented", () => v, x => v = x);
            using (CommitPath.Because(ChangeReason.ItemPress))
                t.Set(3, ChangeSource.Pointer);
            Assert.Equal(UndoResult.Done, stack.Undo());
            Assert.Equal(0, v);
            Assert.Equal(ChangeSource.Undo, path.Last.Source);
            Assert.Equal(ChangeReason.Undo, path.Last.Reason);
        }

        [Fact]
        public void ARestoreCarriesTheReasonGivenAroundIt()
        {
            var path = new CommitPath("W");
            var state = new Counter();
            CommitTarget<int> t = path.Target("Node", () => state.N, x => state.N = x);
            t.State = state;
            using (CommitPath.Because(ChangeReason.Drag))
                Assert.True(t.Restore(5, ChangeSource.Pointer));
            Assert.Equal(ChangeReason.Drag, path.Last.Reason);
        }

        [Fact]
        public void TheValueStepperAndComboModelsGiveTheirReasonToTheCommit()
        {
            var path = new CommitPath("W");
            bool on = false;
            CommitTarget<bool> sw = path.Target("Switch", () => on, x => on = x);
            var toggle = new ToggleModel(ToggleKind.Switch, () => sw.Value, sw.Set);
            toggle.Key(PartKey.Space, ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.Enter, sw.Last.Reason);

            double speed = 0;
            CommitTarget<double> st = path.Target("Stepper", () => speed, x => speed = x);
            var stepper = new StepperModel(() => speed.ToString(System.Globalization.CultureInfo.InvariantCulture), (s, src) => st.Set(double.Parse(s, System.Globalization.CultureInfo.InvariantCulture), src),
                (d, src) => st.Apply(d, x => speed += x, src), () => 1);
            stepper.Nudge(1, false, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.Step, st.Last.Reason);
            stepper.Type("4", ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.Typing, st.Last.Reason);

            int item = 0;
            CommitTarget<int> cb = path.Target("ComboBox", () => item, x => item = x);
            var combo = new ComboModel(() => cb.Value, cb.Set);
            combo.SetItems(new[] { "a", "b", "c" });
            combo.Open();
            combo.Key(PartKey.Down, ChangeSource.Keyboard);
            combo.Key(PartKey.Enter, ChangeSource.Keyboard);
            Assert.Equal(1, item);
            Assert.Equal(ChangeReason.Enter, cb.Last.Reason);
        }

        [Fact]
        public void TheBridgeNamesAReasonWithALowerCaseFirstLetter()
        {
            Assert.Equal("itemPress", ChangeReasons.Name(ChangeReason.ItemPress));
            Assert.Equal("undo", ChangeReasons.Name(ChangeReason.Undo));
            Assert.Same(ChangeReasons.Name(ChangeReason.Drag), ChangeReasons.Name(ChangeReason.Drag));
        }

        // ---- close reasons ----

        [Fact]
        public void EveryPopupDismissMapsToACloseReasonAndBack()
        {
            foreach (PopupDismiss d in Enum.GetValues(typeof(PopupDismiss)))
                Assert.Equal(d, CloseReasons.ToPopupDismiss(CloseReasons.From(d)));
        }

        [Fact]
        public void EveryMenuCloseMapsToACloseReasonAndBack()
        {
            foreach (MenuClose c in Enum.GetValues(typeof(MenuClose)))
                Assert.Equal(c, CloseReasons.ToMenuClose(CloseReasons.From(c)));
        }

        [Fact]
        public void EveryPaletteCloseMapsToACloseReasonAndBack()
        {
            foreach (PaletteClose c in Enum.GetValues(typeof(PaletteClose)))
                Assert.Equal(c, CloseReasons.ToPaletteClose(CloseReasons.From(c)));
        }

        // ---- ChoiceModel ----

        private static (Func<int> get, ChoiceModel c, List<ValueChange<int>> seen) Choice(int count, int value = 0)
        {
            int v = value;
            var c = new ChoiceModel(count, () => v, i => v = i);
            var seen = new List<ValueChange<int>>();
            c.ValueChanged += e => seen.Add(e);
            return (() => v, c, seen);
        }

        [Fact]
        public void AChoicePickRaisesValueChangedOnceWithOldNewSourceAndItemPress()
        {
            (_, ChoiceModel c, List<ValueChange<int>> seen) = Choice(4, 1);
            c.Select(3, ChangeSource.Pointer);
            Assert.Single(seen);
            Assert.Equal(1, seen[0].Old);
            Assert.Equal(3, seen[0].New);
            Assert.Equal(ChangeSource.Pointer, seen[0].Source);
            Assert.Equal(ChangeReason.ItemPress, seen[0].Reason);
            Assert.Equal(ChangeReason.ItemPress, c.LastReason);
        }

        [Fact]
        public void AChoiceKeyThatMovesIsListNavigationAndEnterIsEnter()
        {
            (_, ChoiceModel c, List<ValueChange<int>> seen) = Choice(4, 1);
            Assert.True(c.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(ChangeReason.ListNavigation, seen[0].Reason);
            Assert.True(c.Key(PartKey.Enter, ChangeSource.Agent));
            Assert.Equal(ChangeReason.Enter, c.LastReason);
            Assert.Equal(ChangeSource.Agent, c.LastSource);
        }

        [Fact]
        public void AChoiceChangeSeenBySyncIsProgramAndProgrammatic()
        {
            int v = 0;
            var c = new ChoiceModel(3, () => v, i => v = i);
            c.Select(1, ChangeSource.Pointer);
            var seen = new List<ValueChange<int>>();
            c.ValueChanged += e => seen.Add(e);
            v = 2;
            c.Sync();
            Assert.Single(seen);
            Assert.Equal(1, seen[0].Old);
            Assert.Equal(ChangeSource.Program, seen[0].Source);
            Assert.Equal(ChangeReason.Programmatic, seen[0].Reason);
            Assert.Equal(ChangeReason.ItemPress, c.LastReason);
        }

        [Fact]
        public void PickingTheShownEntryCallsTheSetterAndRaisesNoValueChanged()
        {
            int v = 1, calls = 0;
            var c = new ChoiceModel(3, () => v, i => { v = i; calls++; });
            var seen = new List<ValueChange<int>>();
            c.ValueChanged += e => seen.Add(e);
            Assert.True(c.Select(1, ChangeSource.Pointer));
            Assert.Equal(1, calls);
            Assert.Empty(seen);
        }

        [Fact]
        public void ADisabledChoiceRefusesPicksAndKeys()
        {
            int calls = 0, v = 0;
            bool on = false;
            var c = new ChoiceModel(3, () => v, i => { v = i; calls++; }) { EnabledWhen = () => on };
            Assert.False(c.Enabled);
            Assert.False(c.Select(2, ChangeSource.Pointer));
            Assert.False(c.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(0, calls);
            Assert.Equal(0, c.Highlight);
            on = true;
            Assert.True(c.Select(2, ChangeSource.Pointer));
        }

        [Fact]
        public void AChoicesValueIsTheModelsValueEvenOutsideTheEntries()
        {
            (_, ChoiceModel c, _) = Choice(3, 7);
            Assert.Equal(7, c.Value);
            Assert.Equal(-1, c.Shown);
        }

        [Fact]
        public void AChoicePickWithASubscriberDoesNotAllocate()
        {
            int v = 0, n = 0;
            var c = new ChoiceModel(3, () => v, i => v = i);
            c.ValueChanged += e => n += e.New;
            c.Select(1, ChangeSource.Pointer);
            c.Select(2, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) c.Select(i % 3, ChangeSource.Pointer);
            });
        }

        // ---- ValueModel and the widgets on it ----

        [Fact]
        public void AValueSetRaisesValueChangedWithTheReasonGiven()
        {
            float v = 0;
            var m = new ValueModel<float>(() => v, x => v = x);
            var seen = new List<ValueChange<float>>();
            m.ValueChanged += e => seen.Add(e);
            m.Set(2, ChangeSource.Pointer, ChangeReason.Drag);
            m.Set(3, ChangeSource.Program);
            Assert.Equal(2, seen.Count);
            Assert.Equal(ChangeReason.Drag, seen[0].Reason);
            Assert.Equal(0f, seen[0].Old);
            Assert.Equal(ChangeReason.Programmatic, seen[1].Reason);
        }

        [Fact]
        public void AReadOnlyValueRefusesEverySetAndCallsNothing()
        {
            int calls = 0;
            bool v = false;
            var m = new ValueModel<bool>(() => v, x => { v = x; calls++; }) { ReadOnlyWhen = () => true };
            Assert.True(m.ReadOnly);
            Assert.True(m.Enabled);
            Assert.False(m.Set(true, ChangeSource.Pointer));
            Assert.False(m.CanSet(true, ChangeSource.Agent));
            Assert.Equal(0, calls);
        }

        [Fact]
        public void AValueSetWithASubscriberDoesNotAllocate()
        {
            float v = 0, sum = 0;
            var m = new ValueModel<float>(() => v, x => v = x);
            m.ValueChanged += e => sum += e.New;
            m.Set(1, ChangeSource.Pointer, ChangeReason.Drag);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) m.Set(i, ChangeSource.Pointer, ChangeReason.Drag);
            });
        }

        [Fact]
        public void AToggleClickIsAnItemPressAndItsKeyIsEnter()
        {
            bool on = false;
            var t = new ToggleModel(ToggleKind.Switch, () => on, (x, s) => on = x);
            var seen = new List<ValueChange<bool>>();
            t.ValueChanged += e => seen.Add(e);
            t.Set(true, ChangeSource.Pointer);
            Assert.True(t.Key(PartKey.Space, ChangeSource.Keyboard));
            Assert.Equal(2, seen.Count);
            Assert.Equal(ChangeReason.ItemPress, seen[0].Reason);
            Assert.Equal(ChangeReason.Enter, seen[1].Reason);
            Assert.False(on);
        }

        [Fact]
        public void ASwitch3PickIsAnItemPressAndItsKeysListNavigation()
        {
            int p = 0;
            var s3 = new Switch3Model(new[] { "a", "b", "c" }, () => p, (x, s) => p = x);
            s3.Pick(2, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.ItemPress, s3.LastReason);
            s3.Key(PartKey.Home, ChangeSource.Agent);
            Assert.Equal(0, p);
            Assert.Equal(ChangeReason.ListNavigation, s3.LastReason);
            Assert.Equal(ChangeSource.Agent, s3.LastSource);
        }

        [Fact]
        public void ASliderMoveIsADragWhileDraggingAndAnItemPressOtherwise()
        {
            float f = 0;
            var sl = new SliderModel(() => f, (x, s) => f = x, 0, 10);
            sl.Set(3, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.ItemPress, sl.LastReason);
            sl.BeginDrag();
            sl.Set(4, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.Drag, sl.LastReason);
            sl.EndDrag();
            sl.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.Step, sl.LastReason);
            sl.Key(PartKey.End, ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.ListNavigation, sl.LastReason);
        }

        [Fact]
        public void ATextFieldsWritesAreTypingEnterFocusOutAndEscape()
        {
            string text = "1";
            var typed = new TextFieldModel(() => text, (s, src) => text = s, TextCommit.AsTyped);
            typed.Begin();
            typed.Type("12", ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.Typing, typed.LastReason);
            typed.Cancel(ChangeSource.Keyboard);
            Assert.Equal("1", text);
            Assert.Equal(ChangeReason.Escape, typed.LastReason);

            var atEnd = new TextFieldModel(() => text, (s, src) => text = s, TextCommit.AtEnd);
            atEnd.Begin();
            atEnd.Type("5", ChangeSource.Keyboard);
            atEnd.Submit(ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.Enter, atEnd.LastReason);
            atEnd.Begin();
            atEnd.Type("6", ChangeSource.Keyboard);
            atEnd.Leave(ChangeSource.Pointer);
            Assert.Equal("6", text);
            Assert.Equal(ChangeReason.FocusOut, atEnd.LastReason);
        }

        [Fact]
        public void AReadOnlyTextFieldOpensNoEditAndEndsAnOpenOne()
        {
            string text = "1";
            bool locked = false;
            var m = new TextFieldModel(() => text, (s, src) => text = s, TextCommit.AtEnd);
            m.Store.ReadOnlyWhen = () => locked;
            Assert.True(m.Begin());
            locked = true;
            Assert.True(m.Sync());
            Assert.False(m.Editing);
            Assert.Equal(TextEditEnd.Disabled, m.LastEnd);
            Assert.False(m.Begin());
            Assert.True(m.ReadOnly);
        }

        // ---- StepperModel ----

        private sealed class Editable
        {
            public double Value;
            public string Text => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            public void SetText(string s) => Value = double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public void Add(double d) => Value += d;
        }

        [Fact]
        public void AStepperNudgeIsAStepAndTypedTextIsTyping()
        {
            var e = new Editable();
            var m = new StepperModel(() => e.Text, e.SetText, e.Add, () => 1);
            var seen = new List<ValueChange<string>>();
            m.ValueChanged += x => seen.Add(x);
            m.PressButton(1, StepperModifiers.None, ChangeSource.Pointer);
            m.Type("7", ChangeSource.Keyboard);
            Assert.Equal(2, seen.Count);
            Assert.Equal("0", seen[0].Old);
            Assert.Equal("1", seen[0].New);
            Assert.Equal(ChangeReason.Step, seen[0].Reason);
            Assert.Equal(ChangeReason.Typing, seen[1].Reason);
            Assert.Equal("7", m.Value);
        }

        [Fact]
        public void ADisabledStepperRefusesNudgesTypingAndKeys()
        {
            var e = new Editable();
            var m = new StepperModel(() => e.Text, e.SetText, e.Add, () => 1) { EnabledWhen = () => false };
            Assert.False(m.PressButton(1, StepperModifiers.None, ChangeSource.Pointer));
            Assert.False(m.Type("4", ChangeSource.Keyboard));
            Assert.False(m.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Equal(0, e.Value);
        }

        [Fact]
        public void AStepperIsInvalidWhenItsModelDidNotParse()
        {
            bool parsed = false;
            var e = new Editable();
            var m = new StepperModel(() => e.Text, e.SetText, e.Add, () => 1, () => parsed);
            Assert.True(m.Invalid);
            parsed = true;
            Assert.False(m.Invalid);
        }

        // ---- ComboModel ----

        private static (Func<int> get, ComboModel m, List<ValueChange<int>> seen) Combo(int value = 0)
        {
            int v = value;
            var m = new ComboModel(() => v, (i, s) => v = i);
            m.SetItems(new[] { "Alpha", "Beta", "Gamma" });
            var seen = new List<ValueChange<int>>();
            m.ValueChanged += e => seen.Add(e);
            return (() => v, m, seen);
        }

        [Fact]
        public void AComboRowClickIsAnItemPressAndEnterIsEnter()
        {
            (Func<int> get, ComboModel m, List<ValueChange<int>> seen) = Combo();
            m.Open();
            m.PickRow(m.RowOf(2), ChangeSource.Pointer);
            Assert.Equal(2, get());
            Assert.Single(seen);
            Assert.Equal(0, seen[0].Old);
            Assert.Equal(ChangeReason.ItemPress, seen[0].Reason);
            m.Open();
            m.Key(PartKey.Up, ChangeSource.Keyboard);
            Assert.True(m.Key(PartKey.Enter, ChangeSource.Keyboard));
            Assert.Equal(1, get());
            Assert.Equal(ChangeReason.Enter, seen[1].Reason);
            Assert.Equal(1, m.Value);
        }

        [Fact]
        public void PickingTheSelectedComboEntryRaisesNoValueChanged()
        {
            (_, ComboModel m, List<ValueChange<int>> seen) = Combo(1);
            m.Open();
            Assert.True(m.Key(PartKey.Enter, ChangeSource.Keyboard));
            Assert.Empty(seen);
        }

        [Fact]
        public void AComboPickWhoseSetterKeepsTheValueRaisesNothing()
        {
            int v = 0, calls = 0;
            var m = new ComboModel(() => v, (i, s) => calls++);
            m.SetItems(new[] { "Alpha", "Beta", "Gamma" });
            var seen = new List<ValueChange<int>>();
            m.ValueChanged += e => seen.Add(e);
            m.Open();
            Assert.True(m.PickRow(m.RowOf(2), ChangeSource.Pointer));
            Assert.Equal(1, calls);
            Assert.Empty(seen);
        }

        [Fact]
        public void AValueChangeSeenBySyncIsProgramAndProgrammatic()
        {
            int v = 0;
            var m = new ValueModel<int>(() => v, x => v = x);
            m.Set(1, ChangeSource.Pointer, ChangeReason.ItemPress);
            var seen = new List<ValueChange<int>>();
            m.ValueChanged += e => seen.Add(e);
            v = 5;
            Assert.True(m.Sync());
            Assert.Single(seen);
            Assert.Equal(ChangeSource.Program, seen[0].Source);
            Assert.Equal(ChangeReason.Programmatic, seen[0].Reason);
            Assert.Equal(ChangeReason.ItemPress, m.LastReason);
        }

        [Fact]
        public void ASelectionSetsVerbIsAnItemPressAndAPruneProgrammatic()
        {
            var items = new List<string> { "a", "b", "c" };
            var s = new SelectionSet<string>(() => items.Count, i => items[i]);
            s.Set(1, true, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.ItemPress, s.LastReason);
            items.RemoveAt(1);
            Assert.True(s.Prune());
            Assert.Equal(ChangeReason.Programmatic, s.LastReason);
        }

        [Fact]
        public void ADisabledComboDoesNotOpenAndPicksNothing()
        {
            (Func<int> get, ComboModel m, _) = Combo();
            bool on = true;
            m.EnabledWhen = () => on;
            m.Open();
            on = false;
            Assert.False(m.PickRow(m.RowOf(2), ChangeSource.Pointer));
            Assert.True(m.Key(PartKey.Escape, ChangeSource.Keyboard));
            Assert.False(m.IsOpen);
            m.Open();
            Assert.False(m.IsOpen);
            Assert.Equal(0, get());
        }

        // ---- TimelineModel, ViewportModel, PaletteModel, DialogModel ----

        [Fact]
        public void ATimelinesSelectionChangeIsAValueChangeWithItsReason()
        {
            var t = new TimelineModel(new ViewportModel(0, 1000));
            t.Set(1, 10, 20, 0, 0, "a");
            t.Set(2, 30, 40, 0, 0, "b");
            var seen = new List<ValueChange<int>>();
            t.ValueChanged += e => seen.Add(e);
            t.SelectId(1, ChangeSource.Pointer);
            t.SelectId(1, ChangeSource.Pointer);
            t.Key(PartKey.Right, ChangeSource.Keyboard);
            t.Key(PartKey.Escape, ChangeSource.Keyboard);
            Assert.Equal(3, seen.Count);
            Assert.Equal(ChangeReason.ItemPress, seen[0].Reason);
            Assert.Equal(1, seen[1].Old);
            Assert.Equal(2, seen[1].New);
            Assert.Equal(ChangeReason.ListNavigation, seen[1].Reason);
            Assert.Equal(TimelineModel.NoId, seen[2].New);
            Assert.Equal(ChangeReason.Escape, seen[2].Reason);
        }

        [Fact]
        public void AViewportKeyAsAPartKeyDoesWhatItsViewportKeyDoes()
        {
            ViewportKey[] old = { ViewportKey.ZoomIn, ViewportKey.PanRight, ViewportKey.ZoomIn, ViewportKey.PanLeft, ViewportKey.ZoomOut, ViewportKey.End, ViewportKey.Home };
            PartKey[] now = { PartKey.Up, PartKey.Right, PartKey.Up, PartKey.Left, PartKey.Down, PartKey.End, PartKey.Home };
            var a = new ViewportModel(0, 1000);
            var b = new ViewportModel(0, 1000);
            for (int k = 0; k < old.Length; k++)
            {
                Assert.Equal(a.Key(old[k], ChangeSource.Keyboard), b.Key(now[k], ChangeSource.Keyboard));
                Assert.Equal(a.Start, b.Start);
                Assert.Equal(a.Span, b.Span);
            }
            Assert.False(b.Key(PartKey.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void APaletteKeyAsAPartKeyIsItsScopeKey()
        {
            var m = new PaletteModel();
            m.Open(new PaletteCommand[0]);
            Assert.True(m.IsOpen);
            Assert.False(m.Key(PartKey.Space, ChangeSource.Keyboard));
            Assert.True(m.IsOpen);
            Assert.True(m.Key(PartKey.Escape, ChangeSource.Keyboard));
            Assert.False(m.IsOpen);
        }

        [Fact]
        public void ADialogKeyAsAPartKeyIsItsScopeKey()
        {
            var d = new DialogModel("Delete", "It can't be undone.");
            DialogStop first = d.Highlight;
            Assert.True(d.Key(PartKey.Tab, ChangeSource.Keyboard));
            Assert.NotEqual(first, d.Highlight);
            Assert.True(d.Key(PartKey.Escape, ChangeSource.Agent));
            Assert.Equal(DialogResult.Cancelled, d.Result);
            Assert.Equal(ChangeSource.Agent, d.LastSource);
            Assert.False(d.Invalid);
        }

        // ---- the bridge ----

        [Fact]
        public void TheBridgeReportsAChoiceStepperOrComboAsDisabledWhenItsHostSaysSo()
        {
            var p = new CommitPath("W");
            int v = 0;
            string s = "1";
            CommitTarget<int> choice = p.Target("Segmented", () => v, x => v = x);
            choice.Model = new ChoiceModel(2, () => v, i => v = i) { EnabledWhen = () => false };
            CommitTarget<string> stepper = p.Target("Stepper", () => s, x => s = x);
            stepper.Model = new StepperModel(() => s, x => s = x, d => { }, () => 1) { EnabledWhen = () => false };
            CommitTarget<int> combo = p.Target("ComboBox", () => v, x => v = x);
            combo.Model = new ComboModel(() => v, (i, src) => v = i) { EnabledWhen = () => false };
            Assert.False(ControlInfo.Of(choice).Enabled);
            Assert.False(ControlInfo.Of(stepper).Enabled);
            Assert.False(ControlInfo.Of(combo).Enabled);
            ((ChoiceModel)choice.Model).EnabledWhen = null;
            Assert.True(ControlInfo.Of(choice).Enabled);
        }

        // ---- the convention ----

        // the models with a value a player changes (design note 36, step 3) and those that read part keys (step 5)
        private static readonly Type[] ValueModels =
        {
            typeof(ChoiceModel), typeof(StepperModel), typeof(ComboModel), typeof(ToggleModel), typeof(Switch3Model), typeof(SliderModel),
            typeof(TextFieldModel), typeof(InlineEditModel), typeof(TimelineModel), typeof(SelectionSet<int>), typeof(ValueModel<int>),
            typeof(ColorModel), typeof(RangeSliderModel), typeof(TimeFieldModel), typeof(ToggleGroupModel), typeof(SplitModel),
            typeof(BreadcrumbModel), typeof(FilePickerModel), typeof(CanvasModel), typeof(NumberModel), typeof(OrbitModel), typeof(ZoomStepsModel)
        };

        [Fact]
        public void EveryValueModelHasTheCommonShape()
        {
            var missing = new List<string>();
            foreach (Type t in ValueModels)
            {
                bool selection = t == typeof(SelectionSet<int>) || t == typeof(TimelineModel);
                if (!selection && t.GetProperty("Enabled") == null) missing.Add(t.Name + ".Enabled");
                if (t.GetProperty("LastSource") == null) missing.Add(t.Name + ".LastSource");
                if (t.GetProperty("LastReason") == null) missing.Add(t.Name + ".LastReason");
                if (t.GetEvent("ValueChanged") == null && t.GetProperty("Version") == null) missing.Add(t.Name + ".ValueChanged or Version");
            }
            Assert.True(missing.Count == 0, "missing: " + string.Join(", ", missing));
        }

        [Fact]
        public void EveryModelThatReadsKeysTakesAPartKeyAndASource()
        {
            Type[] keyed =
            {
                typeof(ChoiceModel), typeof(StepperModel), typeof(TimelineModel), typeof(ViewportModel), typeof(ComboModel), typeof(PaletteModel),
                typeof(DialogModel), typeof(ToggleModel), typeof(Switch3Model), typeof(SliderModel), typeof(RangeSliderModel), typeof(TextFieldModel), typeof(TimeFieldModel),
                typeof(ToggleGroupModel), typeof(PopoverModel), typeof(SplitModel), typeof(BreadcrumbModel), typeof(FilePickerModel), typeof(CanvasModel),
                typeof(NumberModel), typeof(OrbitModel)
            };
            var missing = new List<string>();
            foreach (Type t in keyed)
            {
                bool found = false;
                foreach (System.Reflection.MethodInfo m in t.GetMethods())
                {
                    if (m.Name != "Key") continue;
                    System.Reflection.ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length >= 2 && ps[0].ParameterType == typeof(PartKey) && Array.Exists(ps, x => x.ParameterType == typeof(ChangeSource) && !x.IsOptional))
                        found = true;
                }
                if (!found) missing.Add(t.Name);
            }
            Assert.True(missing.Count == 0, "no Key(PartKey, source): " + string.Join(", ", missing));
        }
    }
}
