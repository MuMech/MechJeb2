/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>A form of drafts (<see cref="FormModel"/>, <see cref="ValueModel{T}.Draft"/>), without KSP or Unity.</summary>
    public class FormModelTests
    {
        // a settings object with a name, a min and a max, a switch: what a settings window edits
        private sealed class Settings
        {
            public string Name = "Ascent";
            public int    Min  = 10;
            public int    Max  = 90;
            public bool   On   = true;
            public int    Writes;
        }

        private sealed class Rig
        {
            public readonly Settings        S    = new Settings();
            public readonly CommitPath      Path = new CommitPath("form");
            public readonly FormModel       Form;
            public readonly UndoStack       Undo;
            public readonly ValueModel<string> Name;
            public readonly ValueModel<int>    Min, Max;
            public readonly ValueModel<bool>   On;

            public Rig(bool withPath = true)
            {
                Form = withPath ? new FormModel(Path) : new FormModel();
                Undo = new UndoStack(Path) { Recording = true };
                CommitTarget<string> name = Path.Target("Field", () => S.Name, v => { S.Name = v; S.Writes++; });
                CommitTarget<int>    min  = Path.Target("Stepper", () => S.Min, v => { S.Min = v; S.Writes++; });
                CommitTarget<int>    max  = Path.Target("Stepper", () => S.Max, v => { S.Max = v; S.Writes++; });
                CommitTarget<bool>   on   = Path.Target("Switch", () => S.On, v => { S.On = v; S.Writes++; });
                Name = new ValueModel<string>(() => S.Name, name.Set);
                Min  = new ValueModel<int>(() => S.Min, min.Set);
                Max  = new ValueModel<int>(() => S.Max, max.Set);
                On   = new ValueModel<bool>(() => S.On, on.Set);
                Name.Draft(Form, "name", v => string.IsNullOrEmpty(v) ? "a name is required" : null, () => "Default");
                Min.Draft(Form, "min", null, () => 0);
                Max.Draft(Form, "max", null, () => 100);
                On.Draft(Form, "on", null, () => false);
                Form.AddRule(() => Min.Value < Max.Value ? null : "min must be below max");
            }
        }

        [Fact]
        public void ADraftDoesNotWriteTheModule()
        {
            var r = new Rig();
            Assert.True(r.Min.Set(20, ChangeSource.Pointer));
            Assert.Equal(10, r.S.Min);
            Assert.Equal(0, r.S.Writes);
            Assert.Equal(20, r.Min.Value);
            Assert.Equal(20, r.Min.Shown);
            Assert.True(r.Min.Dirty);
            Assert.True(r.Form.Dirty);
        }

        [Fact]
        public void ApplyWritesEveryDraftAsOneCommitOnTheFormsTarget()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.Name.Set("Landing", ChangeSource.Keyboard);
            r.On.Set(false, ChangeSource.Pointer);
            r.Path.ClearLog();

            Assert.True(r.Form.Apply(ChangeSource.Pointer));

            Assert.Equal(20, r.S.Min);
            Assert.Equal("Landing", r.S.Name);
            Assert.False(r.S.On);
            Assert.Equal(3, r.S.Writes);
            Assert.False(r.Form.Dirty);
            // the fields' commits are inside the form's: one commit that isn't nested, of the form
            Commit[] outer = r.Path.Log.Where(c => !c.Nested).ToArray();
            Assert.Single(outer);
            Assert.Equal("Form", outer[0].Target.Kind);
            Assert.Equal(3, r.Path.Log.Count(c => c.Nested));
            Assert.Equal(ChangeSource.Pointer, outer[0].Source);
            Assert.Equal(ChangeReason.ItemPress, outer[0].Reason);
        }

        [Fact]
        public void ApplyWritesOnlyTheFieldsThatHaveADraft()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.Form.Apply(ChangeSource.Pointer);
            Assert.Equal(1, r.S.Writes);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public void ApplyLeavesACleanFieldThatAnotherFieldsSetterChanged(bool withPath, bool presetFirst)
        {
            // a preset whose setter also sets the gain: the player drafts the preset only
            int preset = 1, gain = 10;
            var path = new CommitPath("form");
            var form = withPath ? new FormModel(path) : new FormModel();
            var undo = new UndoStack(path) { Recording = true };
            CommitTarget<int> presetTarget = path.Target("Stepper", () => preset, v => { preset = v; gain = v * 100; });
            CommitTarget<int> gainTarget = path.Target("Stepper", () => gain, v => gain = v);
            var presetValue = new ValueModel<int>(() => preset, presetTarget.Set);
            var gainValue = new ValueModel<int>(() => gain, gainTarget.Set);
            // in either order: the result never depends on which field the form holds first
            if (presetFirst) presetValue.Draft(form, "preset");
            gainValue.Draft(form, "gain");
            if (!presetFirst) presetValue.Draft(form, "preset");
            presetValue.Set(2, ChangeSource.Pointer);
            Assert.True(form.Apply(ChangeSource.Pointer));
            Assert.Equal(2, preset);
            Assert.Equal(200, gain);
            Assert.False(form.Dirty);
            if (!withPath) return;
            // the undo puts both back, the redo both forward
            Assert.Equal(UndoResult.Done, undo.Undo());
            Assert.Equal(1, preset);
            Assert.Equal(10, gain);
            Assert.Equal(UndoResult.Done, undo.Redo());
            Assert.Equal(2, preset);
            Assert.Equal(200, gain);
        }

        [Fact]
        public void ApplyIsRefusedWhileAFieldIsInvalid()
        {
            var r = new Rig();
            r.Name.Set("", ChangeSource.Keyboard);
            r.Min.Set(20, ChangeSource.Pointer);
            Assert.False(r.Form.Valid);

            Assert.False(r.Form.Apply(ChangeSource.Pointer));

            Assert.Equal("Ascent", r.S.Name);
            Assert.Equal(10, r.S.Min);
            Assert.Equal(0, r.S.Writes);
            Assert.True(r.Form.Dirty);
        }

        [Fact]
        public void ApplyIsRefusedWhileACrossFieldRuleFails()
        {
            var r = new Rig();
            r.Min.Set(95, ChangeSource.Pointer);
            Assert.False(r.Form.Valid);
            Assert.Equal("min must be below max", r.Form.RuleError());

            Assert.False(r.Form.Apply(ChangeSource.Pointer));
            Assert.Equal(10, r.S.Min);

            r.Max.Set(99, ChangeSource.Pointer);
            Assert.True(r.Form.Apply(ChangeSource.Pointer));
            Assert.Equal(95, r.S.Min);
            Assert.Equal(99, r.S.Max);
        }

        [Fact]
        public void ApplyWithNothingToWriteDoesNothing()
        {
            var r = new Rig();
            Assert.False(r.Form.Apply(ChangeSource.Pointer));
            Assert.Equal(0, r.Path.Total);
        }

        [Fact]
        public void ApplyIsRefusedWhileADirtyFieldCannotBeWritten()
        {
            var  r        = new Rig();
            bool readOnly = false;
            r.Min.ReadOnlyWhen = () => readOnly;
            r.Min.Set(20, ChangeSource.Pointer);
            readOnly = true;

            Assert.False(r.Form.CanApply);
            Assert.False(r.Form.Apply(ChangeSource.Pointer));
            Assert.Equal(10, r.S.Min);
            Assert.True(r.Min.Dirty);
        }

        [Fact]
        public void RevertDropsTheDrafts()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.Name.Set("", ChangeSource.Keyboard);
            r.Form.Apply(ChangeSource.Pointer);

            Assert.True(r.Form.Revert(ChangeSource.Pointer));

            Assert.False(r.Form.Dirty);
            Assert.Equal(10, r.Min.Value);
            Assert.Equal(10, r.Min.Shown);
            Assert.Equal("Ascent", r.Name.Shown);
            Assert.Equal(0, r.S.Writes);
            Assert.False(r.Form.Submitted);
            Assert.False(r.Name.FormError.Touched);
        }

        [Fact]
        public void DefaultsIsADraftAndApplyIsStillNeeded()
        {
            var r = new Rig();
            Assert.True(r.Form.Defaults(ChangeSource.Pointer));

            Assert.Equal("Default", r.Name.Shown);
            Assert.Equal(0, r.Min.Shown);
            Assert.Equal(100, r.Max.Shown);
            Assert.False(r.On.Shown);
            Assert.Equal("Ascent", r.S.Name);
            Assert.Equal(10, r.S.Min);
            Assert.Equal(0, r.S.Writes);
            Assert.True(r.Form.Dirty);

            Assert.True(r.Form.Apply(ChangeSource.Pointer));
            Assert.Equal("Default", r.S.Name);
            Assert.Equal(0, r.S.Min);
            Assert.Equal(100, r.S.Max);
        }

        [Fact]
        public void AFieldWithNoDefaultKeepsItsValueUnderDefaults()
        {
            var  s    = new Settings();
            var  form = new FormModel();
            var  a    = new ValueModel<int>(() => s.Min, v => s.Min = v);
            var  b    = new ValueModel<int>(() => s.Max, v => s.Max = v);
            a.Draft(form, "a", null, () => 1);
            b.Draft(form, "b");
            Assert.True(form.Defaults(ChangeSource.Pointer));
            Assert.Equal(1, a.Value);
            Assert.Equal(90, b.Value);
            Assert.False(b.Dirty);
        }

        [Fact]
        public void ALiveChangeShowsWhileTheFieldIsCleanAndNotWhileItIsDirty()
        {
            var r = new Rig();
            r.S.Min = 15;
            Assert.True(r.Min.Sync());
            Assert.Equal(15, r.Min.Shown);

            r.Min.Set(25, ChangeSource.Pointer);
            r.S.Min = 30;
            Assert.False(r.Min.Sync());
            Assert.Equal(25, r.Min.Shown);
            Assert.Equal(25, r.Min.Value);

            // another field of the form is still clean, so it follows
            r.S.Max = 80;
            Assert.True(r.Max.Sync());
            Assert.Equal(80, r.Max.Shown);
        }

        [Fact]
        public void ASetOfTheLiveValueDropsTheDraft()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            Assert.True(r.Min.Dirty);
            r.Min.Set(10, ChangeSource.Pointer);
            Assert.False(r.Min.Dirty);
            Assert.False(r.Form.Dirty);
            Assert.Equal(10, r.Min.Shown);
        }

        [Fact]
        public void TheErrorShowsOnlyOnceTheFieldIsTouched()
        {
            var r = new Rig();
            r.Name.Set("", ChangeSource.Keyboard);

            Assert.Equal("a name is required", r.Name.FormError.Error);
            Assert.Null(r.Name.FormError.Shown);

            Assert.True(r.Name.FormError.Touch());
            Assert.Equal("a name is required", r.Name.FormError.Shown);
            Assert.False(r.Name.FormError.Touch());

            r.Name.Set("x", ChangeSource.Keyboard);
            Assert.Null(r.Name.FormError.Shown);
            Assert.Null(r.Name.FormError.Error);
        }

        [Fact]
        public void TheFirstApplyAttemptSubmitsAndTouchesEveryField()
        {
            var r = new Rig();
            r.Name.Set("", ChangeSource.Keyboard);
            Assert.False(r.Form.Submitted);
            Assert.False(r.Min.FormError.Touched);

            Assert.False(r.Form.Apply(ChangeSource.Pointer));

            Assert.True(r.Form.Submitted);
            Assert.True(r.Min.FormError.Touched);
            Assert.True(r.Max.FormError.Touched);
            Assert.Equal("a name is required", r.Name.FormError.Shown);
        }

        [Fact]
        public void TheFormWideErrorShowsOnceAFieldIsTouchedOrTheFormSubmitted()
        {
            var r = new Rig();
            r.Min.Set(95, ChangeSource.Pointer);
            Assert.Null(r.Form.FormErrorShown);
            r.Min.FormError.Touch();
            Assert.Equal("min must be below max", r.Form.FormErrorShown);
        }

        [Fact]
        public void TheUndoOfAnApplyIsOneStepThatPutsEveryFieldBack()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.Name.Set("Landing", ChangeSource.Keyboard);
            r.On.Set(false, ChangeSource.Pointer);
            r.Form.Apply(ChangeSource.Pointer);
            Assert.Single(r.Undo.Done);

            Assert.Equal(UndoResult.Done, r.Undo.Undo());

            Assert.Equal(10, r.S.Min);
            Assert.Equal("Ascent", r.S.Name);
            Assert.True(r.S.On);
            Assert.Empty(r.Undo.Done);

            Assert.Equal(UndoResult.Done, r.Undo.Redo());
            Assert.Equal(20, r.S.Min);
            Assert.Equal("Landing", r.S.Name);
            Assert.False(r.S.On);
        }

        [Fact]
        public void ADraftIsNoUndoStep()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            Assert.Empty(r.Undo.Done);
        }

        [Fact]
        public void AFormWithNoPathWritesTheFieldsAtApply()
        {
            var r = new Rig(false);
            r.Min.Set(20, ChangeSource.Pointer);
            Assert.True(r.Form.Apply(ChangeSource.Pointer));
            Assert.Equal(20, r.S.Min);
            Assert.False(r.Form.Dirty);
        }

        [Fact]
        public void AFieldGivesItsDraftToTheSetterWithTheAppliesSource()
        {
            var r = new Rig();
            var sources = new List<ChangeSource>();
            r.Path.Committed += c =>
            {
                if (c.Nested) sources.Add(c.Source);
            };
            r.Min.Set(20, ChangeSource.Keyboard);
            r.Form.Apply(ChangeSource.Agent);
            AssertionExtensions.EqualSequence(new[] { ChangeSource.Agent }, sources);
        }

        [Fact]
        public void ApplyDraftWritesOneFieldAtOnceAsAValueOutsideAFormWould()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.Name.Set("Landing", ChangeSource.Keyboard);
            Assert.True(r.Min.ApplyDraft(ChangeSource.Pointer));
            Assert.Equal(20, r.S.Min);
            Assert.Equal("Ascent", r.S.Name);
            Assert.False(r.Min.Dirty);
            Assert.True(r.Name.Dirty);
            Assert.False(r.Min.ApplyDraft(ChangeSource.Pointer));
        }

        [Fact]
        public void ARevertOfOneFieldLeavesTheOthersDirty()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.Name.Set("Landing", ChangeSource.Keyboard);
            Assert.True(r.Min.Revert());
            Assert.False(r.Min.Dirty);
            Assert.Equal(10, r.Min.Shown);
            Assert.True(r.Form.Dirty);
            Assert.False(r.Min.Revert());
        }

        [Fact]
        public void ADraftStillRefusesWhatTheValueRefuses()
        {
            var r = new Rig();
            r.Min.Allow = (v, s) => v != 77;
            Assert.False(r.Min.Set(77, ChangeSource.Pointer));
            Assert.False(r.Min.Dirty);
            r.Min.ReadOnlyWhen = () => true;
            Assert.False(r.Min.Set(20, ChangeSource.Pointer));
        }

        [Fact]
        public void ADraftRaisesValueChangedWithTheSetsSourceAndReason()
        {
            var r = new Rig();
            var seen = new List<ValueChange<int>>();
            r.Min.ValueChanged += seen.Add;
            r.Min.Set(20, ChangeSource.Pointer, ChangeReason.Step);
            Assert.Single(seen);
            Assert.Equal(10, seen[0].Old);
            Assert.Equal(20, seen[0].New);
            Assert.Equal(ChangeSource.Pointer, seen[0].Source);
            Assert.Equal(ChangeReason.Step, seen[0].Reason);
        }

        [Fact]
        public void AValueNeverGivenAFormSetsAtOnce()
        {
            var s = new Settings();
            var m = new ValueModel<int>(() => s.Min, v => { s.Min = v; s.Writes++; });
            Assert.False(m.InForm);
            Assert.False(m.Dirty);
            Assert.Null(m.FormError);
            Assert.True(m.Set(20, ChangeSource.Pointer));
            Assert.Equal(20, s.Min);
            Assert.Equal(1, s.Writes);
            Assert.False(m.Revert());
            Assert.False(m.ApplyDraft());
        }

        [Fact]
        public void AValueIsAFieldOfOneFormOnce()
        {
            var r = new Rig();
            Assert.Throws<System.InvalidOperationException>(() => r.Min.Draft(new FormModel(), "again"));
            var s = new Settings();
            var m = new ValueModel<int>(() => s.Min, v => s.Min = v);
            Assert.Throws<System.ArgumentException>(() => m.Draft(r.Form, "min"));
        }

        [Fact]
        public void ADraftSetAndASyncAllocateNothing()
        {
            var r = new Rig();
            int n = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                n++;
                r.Min.Set(20 + (n & 1), ChangeSource.Pointer);
                r.Min.Sync();
                r.Form.Sync();
            });
        }

        // ---- parts ----

        private static string Parts(FormModel f)
        {
            var into = new List<PartDescription>();
            f.Describe(into);
            return string.Join(";", into.Select(p => p.Name + ":" + p.Flags));
        }

        [Fact]
        public void TheFormsPartsFollowTheDirtyStateTheErrorsAndTheDefaults()
        {
            var r = new Rig();
            r.Form.Label = "Settings";
            Assert.Equal("form:None;apply:Disabled;revert:Disabled;defaults:None", Parts(r.Form));

            r.Min.Set(20, ChangeSource.Pointer);
            Assert.Equal("form:None;apply:None;revert:None;defaults:None", Parts(r.Form));

            r.Name.Set("", ChangeSource.Keyboard);
            // invalid, but the error shows only once touched
            Assert.Equal("form:Invalid;apply:Disabled;revert:None;defaults:None", Parts(r.Form));

            r.Name.FormError.Touch();
            Assert.Equal("form:Invalid;error.name:Invalid;apply:Disabled;revert:None;defaults:None", Parts(r.Form));
        }

        [Fact]
        public void TheFormWideErrorIsTheErrorPartAndAFieldsIsErrorDotItsName()
        {
            var r = new Rig();
            r.Min.Set(95, ChangeSource.Pointer);
            r.Name.Set("", ChangeSource.Keyboard);
            r.Form.Apply(ChangeSource.Pointer);
            var into = new List<PartDescription>();
            r.Form.Describe(into);
            Assert.Equal(new[] { "error", "error.name" }, into.Where(p => p.Role == PartRole.Status).Select(p => p.Name).ToArray());
            Assert.Equal("min must be below max", into.First(p => p.Name == "error").Label);
        }

        [Fact]
        public void APressOnTheButtonsApplyRevertAndDefault()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            Assert.True(r.Form.Press(FormModel.ApplySlot, 0, ChangeSource.Pointer));
            Assert.Equal(20, r.S.Min);
            Assert.False(r.Form.Press(FormModel.RevertSlot, 0, ChangeSource.Pointer));
            Assert.True(r.Form.Press(FormModel.DefaultsSlot, 0, ChangeSource.Pointer));
            Assert.True(r.Form.Dirty);
            Assert.True(r.Form.Press(FormModel.RevertSlot, 0, ChangeSource.Pointer));
            Assert.False(r.Form.Dirty);
        }

        [Fact]
        public void ASyncMovesThePartsVersionWhenALiveChangeMakesAFieldInvalid()
        {
            var r = new Rig();
            r.Form.Sync();
            int v = r.Form.PartsVersion;
            r.S.Name = "";
            Assert.True(r.Form.Sync());
            Assert.NotEqual(v, r.Form.PartsVersion);
            Assert.False(r.Form.Sync());
        }

        // ---- the agent ----

        [Fact]
        public void TheBridgeReadsAFieldsShownErrorAndTheFormsKind()
        {
            var r = new Rig();
            CommitTarget<string> field = r.Path.Target("Field", () => r.S.Name, v => r.S.Name = v);
            field.FormError = r.Name.FormError;
            r.Name.Set("", ChangeSource.Keyboard);

            Assert.Null(ControlInfo.Of(field).Error);
            r.Name.FormError.Touch();
            Assert.Equal("a name is required", ControlInfo.Of(field).Error);

            ControlInfo form = ControlInfo.Of(r.Form.Target);
            Assert.Equal("form", form.Kind);
            Assert.Equal("dirty", form.Value);
            Assert.Equal("a name is required", form.Error);
            AssertionExtensions.EqualSequence(new[] { "apply", "revert", "defaults" }, form.Actions);
        }

        [Fact]
        public void AFormSteppersDraftEditsRaiseNoCommitAndApplyWritesInsideTheFormsCommit()
        {
            // the wiring of FormView.Stepper: a stepper over the text of a draft cell, whose setter is the module's commit target
            var path = new CommitPath("stepper");
            var form = new FormModel(path);
            string module = "10";
            int writes = 0;
            CommitTarget<string> target = path.Target("Stepper", () => module, v => { module = v; writes++; });
            var cell = new ValueModel<string>(() => module, target.Set);
            cell.Draft(form, "min");
            var stepper = new StepperModel(() => cell.Value, (s, source) => cell.Set(s, source, ChangeReason.Typing),
                (d, source) => cell.Set((double.Parse(cell.Value) + d).ToString("R"), source, ChangeReason.Step), () => 1);
            int commits = 0, settled = 0;
            path.Committed += _ => commits++;
            path.Settled += _ => settled++;

            Assert.True(stepper.PressButton(1, StepperModifiers.None, ChangeSource.Pointer));
            Assert.True(stepper.PressButton(1, StepperModifiers.None, ChangeSource.Pointer));
            Assert.True(stepper.PressButton(-1, StepperModifiers.None, ChangeSource.Pointer));
            Assert.Equal(ChangeSource.Pointer, cell.LastSource);
            Assert.True(stepper.Key(PartKey.Up, ChangeSource.Keyboard)); // Up/Down report the keyboard, not the pointer
            Assert.Equal(ChangeSource.Keyboard, cell.LastSource);
            Assert.Equal(ChangeReason.Step, cell.LastReason);
            Assert.True(stepper.Type("40", ChangeSource.Keyboard));
            Assert.Equal(ChangeReason.Typing, cell.LastReason);

            Assert.Equal("40", cell.Value);
            Assert.Equal("10", module);
            Assert.Equal(0, writes);
            Assert.Equal(0, commits);
            Assert.Equal(0, settled);
            Assert.Empty(path.Log);

            Assert.True(form.Apply(ChangeSource.Pointer));

            Assert.Equal("40", module);
            Assert.Equal(1, writes);
            Commit[] outer = path.Log.Where(c => !c.Nested).ToArray();
            Assert.Single(outer);
            Assert.Equal("Form", outer[0].Target.Kind);
            Assert.Single(path.Log, c => c.Nested && c.Target.Kind == "Stepper");
        }

        [Fact]
        public void AnAgentsApplyRevertAndDefaultsRunThroughTheFormsTarget()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            Assert.Null(ControlActions.Run(r.Form.Target, "apply", null));
            Assert.Equal(20, r.S.Min);
            Assert.Equal("nothing to apply", ControlActions.Run(r.Form.Target, "apply", null));
            Assert.Equal("nothing to revert", ControlActions.Run(r.Form.Target, "revert", null));
            Assert.Null(ControlActions.Run(r.Form.Target, "defaults", null));
            r.Name.Set("", ChangeSource.Keyboard);
            Assert.StartsWith("the form is not valid", ControlActions.Run(r.Form.Target, "apply", null));
            Assert.Null(ControlActions.Run(r.Form.Target, "revert", null));
        }

        [Fact]
        public void ADraftTheLiveValueComesToEqualIsDropped()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            Assert.True(r.Form.Dirty);

            r.S.Min = 20; // the module reached the draft by itself
            r.Min.Sync();

            Assert.False(r.Min.Dirty);
            Assert.False(r.Form.Dirty);
            r.S.Min = 30; // so a later change of the module shows
            r.Min.Sync();
            Assert.Equal(30, r.Min.Value);
            Assert.Equal(30, r.Min.Shown);
        }

        [Fact]
        public void TheFormsSyncDropsADraftTheLiveValueEqualsWithoutTheFieldsSync()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.S.Min = 20;
            Assert.True(r.Form.Dirty);
            r.Form.Sync();
            Assert.False(r.Form.Dirty);
        }

        [Fact]
        public void ApplyLeavesNoFieldDirtyWhoseLiveValueEqualsItsDraft()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.Max.Set(80, ChangeSource.Pointer);
            r.S.Min = 20; // no sync ran: min's draft is the live value, max's is not

            Assert.True(r.Form.Apply(ChangeSource.Pointer));

            Assert.Equal(80, r.S.Max);
            Assert.False(r.Min.Dirty);
            Assert.False(r.Max.Dirty);
            Assert.False(r.Form.Dirty);
            Assert.Single(r.Undo.Done);
        }

        [Fact]
        public void ApplyOfOneFieldWhoseDraftIsTheLiveValueLeavesTheFormClean()
        {
            var r = new Rig();
            r.Min.Set(20, ChangeSource.Pointer);
            r.S.Min = 20;

            r.Form.Apply(ChangeSource.Pointer);

            Assert.False(r.Form.Dirty);
            Assert.Equal(20, r.S.Min);
            r.S.Min = 40;
            r.Min.Sync();
            Assert.Equal(40, r.Min.Value);
        }

        [Fact]
        public void ADirtyFieldThatTurnedReadOnlyMovesThePartsAndApplysRefusalNamesIt()
        {
            var r = new Rig();
            bool readOnly = false;
            r.Min.ReadOnlyWhen = () => readOnly;
            r.Min.Set(20, ChangeSource.Pointer);
            r.Form.Sync();
            int version = r.Form.PartsVersion;
            Assert.Equal("form:None;apply:None;revert:None;defaults:None", Parts(r.Form));

            readOnly = true;
            Assert.True(r.Form.Sync());

            Assert.NotEqual(version, r.Form.PartsVersion);
            Assert.Equal("form:None;apply:Disabled;revert:None;defaults:None", Parts(r.Form));
            Assert.Equal("min", r.Form.BlockedField);
            string why = ControlActions.Run(r.Form.Target, "apply", null);
            Assert.Contains("min", why);
            Assert.Contains("can't be written", why);
            Assert.Equal(10, r.S.Min);
        }

        [Fact]
        public void ValueOfIsTheValueAFieldShowsAndARuleReadsIt()
        {
            var r = new Rig();
            Assert.Equal(10, r.Form.ValueOf<int>("min"));
            r.Min.Set(95, ChangeSource.Pointer);
            Assert.Equal(95, r.Form.ValueOf<int>("min"));
            Assert.Equal(10, r.S.Min);
            Assert.False(r.Form.Valid); // the rig's rule reads the drafts: 95 is not below 90
            Assert.Throws<System.ArgumentException>(() => r.Form.ValueOf<int>("nope"));
        }

        [Fact]
        public void AFieldWhoseCommitTargetIsRemovedLeavesTheFormWithItsDraftAndError()
        {
            var path = new CommitPath("remove");
            var form = new FormModel(path);
            var undo = new UndoStack(path) { Recording = true };
            int min = 10, max = 90;
            CommitTarget<int> tmin = path.Target("Stepper", () => min, v => min = v);
            CommitTarget<int> tmax = path.Target("Stepper", () => max, v => max = v);
            var vmin = new ValueModel<int>(() => min, tmin.Set);
            var vmax = new ValueModel<int>(() => max, tmax.Set);
            tmin.FormError = vmin.Draft(form, "min", v => v < 0 ? "negative" : null);
            tmax.FormError = vmax.Draft(form, "max");
            vmin.Set(-5, ChangeSource.Pointer);
            vmax.Set(80, ChangeSource.Pointer);
            Assert.False(form.Valid);

            path.Remove(tmin); // its control was destroyed

            Assert.Single(form.Fields);
            Assert.Null(form.ErrorOf("min"));
            Assert.True(form.Valid);
            Assert.True(form.Apply(ChangeSource.Pointer));
            Assert.Equal(10, min);
            Assert.Equal(80, max);
            Assert.False(form.Dirty);
            Assert.Single(undo.Done);
            Assert.Equal(UndoResult.Done, undo.Undo());
            Assert.Equal(90, max);
        }

        [Fact]
        public void TheFormsPartPropsAllocateNothing()
        {
            var r = new Rig();
            r.Min.Set(95, ChangeSource.Pointer);
            r.Form.Apply(ChangeSource.Pointer); // submitted: the rule's error is shown
            int n = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int slot = 0; slot < r.Form.SlotCount; slot++)
                {
                    int items = r.Form.ItemCount(slot);
                    for (int item = 0; item < items; item++)
                    {
                        n += (int)r.Form.Flags(slot, item);
                        n += r.Form.LabelOf(slot, item)?.Length ?? 0;
                    }
                }
            });
            Assert.NotEqual(0, n);
        }
    }
}
