/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// Every model with a state look is painted through a binder: a text field's Focus and Invalid, a folding section's Expanded, a
    /// slider's and a stepper's flags, as the views bind them, and the skin rules that give those flags their looks.
    /// </summary>
    public class BinderCoverageTests
    {
        private sealed class Paint : IPartPaint
        {
            public StyleFlags Flags;

            public void SetWidgetFlags(StyleFlags set, StyleFlags mask) => Flags = (Flags & ~mask) | (set & mask);
        }

        private static string SpriteOf(StyleSheet s, StyleLook l) => l.SpriteIndex < 0 ? null : s.Sprites[l.SpriteIndex];

        // the palette a sheet of Skins.All() was built over (a COMPACT one is named "Compact (<skin>)")
        private static SkinPalette PaletteOf(StyleSheet s) =>
            Skins.PaletteFor(s.Name.StartsWith("Compact (") ? s.Name.Substring(9, s.Name.Length - 10) : s.Name);

        [Fact]
        public void AFieldsTextTakesTheThemesFieldTextAndTheBadToneWhileInvalidInEverySkin()
        {
            foreach (StyleSheet s in Skins.All())
            {
                SkinPalette p = PaletteOf(s);
                StyleLook rest = s.Resolve(StyleParts.FieldText, StyleFlags.None), bad = s.Resolve(StyleParts.FieldText, StyleFlags.Invalid);
                Assert.True(rest.SetsText, s.Name);
                Assert.Equal(p.FieldText, rest.Text);
                Assert.Equal(p.Bad, bad.Text);
                // the bad tone stays while the field is focused, and goes with the Invalid flag
                Assert.Equal(p.Bad, s.Resolve(StyleParts.FieldText, StyleFlags.Invalid | StyleFlags.Focus).Text);
                Assert.Equal(p.FieldText, s.Resolve(StyleParts.FieldText, StyleFlags.Focus).Text);
            }
        }

        [Fact]
        public void MechJebsSkinsGiveTheFieldTheTextColourAndTheThemesBadTone()
        {
            foreach (string n in Skins.Names)
            {
                SkinPalette p = Skins.PaletteFor(n);
                Assert.Equal(p.Text, p.FieldText);
                Assert.Equal(Skins.BadText, p.Bad);
            }
        }

        [Fact]
        public void AFoldingSectionsChevronPointsRightFoldedAndDownOpenInTheHeaderColour()
        {
            foreach (StyleSheet s in Skins.All())
            {
                SkinPalette p = PaletteOf(s);
                StyleLook folded = s.Resolve(StyleParts.FoldHeader, StyleFlags.None), open = s.Resolve(StyleParts.FoldHeader, StyleFlags.Highlighted);
                Assert.Equal(SpriteIds.ChevronRight, SpriteOf(s, folded));
                Assert.Equal(SpriteIds.ChevronDown, SpriteOf(s, open));
                Assert.Equal(p.Header, folded.Fill);
                Assert.Equal(p.Header, open.Fill);
                // the chevron takes no pointer look (the header's click handler has none)
                Assert.Equal(SpriteOf(s, folded), SpriteOf(s, s.Resolve(StyleParts.FoldHeader, StyleFlags.Hover | StyleFlags.Press)));
            }
        }

        [Fact]
        public void TheFoldsBinderPaintsItsHeaderHighlightedWhileOpen()
        {
            var fold = new FoldModel(new Disclosure<string>(remembersClosed: true), "w/a", false);
            var chevron = new Paint();
            new PartBinder(fold, expandedAs: StyleFlags.Highlighted).Bind(FoldModel.HeaderSlot, 0, chevron);
            Assert.Equal(StyleFlags.None, chevron.Flags);
            fold.Open(ChangeSource.Pointer);
            Assert.Equal(StyleFlags.Highlighted, chevron.Flags);
            fold.Close(ChangeSource.Pointer);
            Assert.Equal(StyleFlags.None, chevron.Flags);
            Assert.Equal(StyleParts.FoldHeader, fold.Slot(FoldModel.HeaderSlot).Style);
        }

        [Fact]
        public void AFieldsBinderPaintsFocusWhileEditedAndInvalidWhileTheTextIsRefusedButNotDisabled()
        {
            string value = "1";
            bool enabled = true;
            var model = new TextFieldModel(() => value, (s, src) => value = s, TextCommit.AsTyped, null, () => double.TryParse(value, out _), () => enabled);
            var field = new Paint();
            var text = new Paint();
            var binder = new PartBinder(model, StyleFlags.Focus | StyleFlags.Invalid);
            binder.Bind(0, 0, field).Bind(0, 0, text);
            Assert.Equal(StyleFlags.None, text.Flags);
            model.Begin();
            Assert.Equal(StyleFlags.Focus, text.Flags);
            model.Type("x", ChangeSource.Keyboard);
            model.Sync();
            Assert.Equal(StyleFlags.Focus | StyleFlags.Invalid, text.Flags);
            Assert.Equal(text.Flags, field.Flags);
            // a value that can't be edited is the field's own look (its fade follows the input), never the binder's
            enabled = false;
            model.Sync();
            Assert.Equal(StyleFlags.None, text.Flags & StyleFlags.Disabled);
        }

        [Fact]
        public void AnInlineEditsFieldSlotPaintsOnlyWhileItIsEdited()
        {
            string value = "1";
            var model = new InlineEditModel(() => value, (s, src) => value = s);
            var text = new Paint();
            new PartBinder(model, StyleFlags.Focus | StyleFlags.Invalid).Bind(InlineEditModel.FieldSlot, 0, text);
            // its field slot has no item out of an edit: no Focus there, though the slot's flags say Focus
            Assert.Equal(StyleFlags.None, text.Flags);
            model.Begin();
            Assert.Equal(StyleFlags.Focus, text.Flags);
            Assert.Equal(StyleParts.Field, model.Slot(InlineEditModel.FieldSlot).Style);
        }

        [Fact]
        public void ANumberAndATimeFieldDeclareTheFieldStyleOnTheSlotTheirViewPaints()
        {
            Assert.Equal(StyleParts.Field, new NumberModel(() => "1", (s, src) => { }).Slot(0).Style);
            Assert.Equal(StyleParts.Field, new TimeFieldModel(() => 0, (v, src) => { }, KspCalendar.Earth, TimeFieldMode.Duration).Slot(TimeFieldModel.FieldSlot).Style);
        }

        [Fact]
        public void TheSteppersBinderPaintsItsThreePartsAndTheirControlsFromDisabled()
        {
            bool enabled = true;
            string text = "5";
            var model = new StepperModel(() => text, (s, src) => text = s, (d, src) => { }, () => 1, null) { EnabledWhen = () => enabled };
            Paint dec = new Paint(), field = new Paint(), inc = new Paint();
            new PartBinder(model).Bind(StepperModel.DecSlot, 0, dec).Bind(StepperModel.FieldSlot, 0, field).Bind(StepperModel.IncSlot, 0, inc);
            enabled = false;
            model.Sync();
            Assert.Equal(StyleFlags.Disabled, dec.Flags);
            Assert.Equal(StyleFlags.Disabled, field.Flags & StyleFlags.Disabled);
            Assert.Equal(StyleFlags.Disabled, inc.Flags);
            Assert.Equal(StyleParts.StepperButton, model.Slot(StepperModel.DecSlot).Style);
            Assert.Equal(StyleParts.StepperField, model.Slot(StepperModel.FieldSlot).Style);
        }

        [Fact]
        public void AStepperFieldsFocusAndInvalidStayItsFieldsWhenTheStepperRepaints()
        {
            // as the view binds it: the field's own model paints Focus and Invalid, the stepper's binder every other flag
            string text = "5";
            bool enabled = true;
            var stepper = new StepperModel(() => text, (s, src) => text = s, (d, src) => { }, () => 1, null) { EnabledWhen = () => enabled };
            var field = new TextFieldModel(() => text, (s, src) => text = s, TextCommit.AsTyped, null, () => double.TryParse(text, out _));
            var part = new Paint();
            new PartBinder(field, StyleFlags.Focus | StyleFlags.Invalid).Bind(0, 0, part);
            new PartBinder(stepper, StyleStates.FromModel & ~(StyleFlags.Focus | StyleFlags.Invalid)).Bind(StepperModel.FieldSlot, 0, part);
            field.Begin();
            enabled = false;
            stepper.Sync();
            Assert.Equal(StyleFlags.Focus | StyleFlags.Disabled, part.Flags);
        }

        [Fact]
        public void ASlidersBinderPaintsItsFlagsOnTheSlidersPart()
        {
            float v = 0.5f;
            bool enabled = true;
            var model = new SliderModel(() => v, (x, src) => v = x, 0, 1, enabled: () => enabled);
            var part = new Paint();
            new PartBinder(model).Bind(0, 0, part);
            Assert.Equal(StyleFlags.None, part.Flags);
            enabled = false;
            model.Sync();
            Assert.Equal(StyleFlags.Disabled, part.Flags);
        }

#if DEBUG
        // the check is a debug build's only: a release build answers true for any model (PartBinder.Paints)
        [Fact]
        public void ABindersModelIsKnownAsPaintedAndAModelWithNoBinderIsNot()
        {
            var fold = new FoldModel(new Disclosure<string>(remembersClosed: true), "w/b", true);
            var other = new FoldModel(new Disclosure<string>(remembersClosed: true), "w/c", true);
            Assert.False(PartBinder.Paints(fold));
            new PartBinder(fold);
            Assert.True(PartBinder.Paints(fold));
            Assert.False(PartBinder.Paints(other));
            Assert.False(PartBinder.Paints(null));
        }
#endif

        [Fact]
        public void TheRepaintsOfAFieldAFoldAndASliderAllocateNothing()
        {
            string value = "1";
            var field = new TextFieldModel(() => value, (s, src) => value = s, TextCommit.AsTyped, null, () => value != "x");
            var fold = new FoldModel(new Disclosure<string>(remembersClosed: true), "w/d", false);
            float v = 0.5f;
            bool enabled = true;
            var slider = new SliderModel(() => v, (x, src) => v = x, 0, 1, enabled: () => enabled);
            var parts = new List<Paint> { new Paint(), new Paint(), new Paint(), new Paint() };
            new PartBinder(field, StyleFlags.Focus | StyleFlags.Invalid).Bind(0, 0, parts[0]).Bind(0, 0, parts[1]);
            new PartBinder(fold, expandedAs: StyleFlags.Highlighted).Bind(FoldModel.HeaderSlot, 0, parts[2]);
            new PartBinder(slider).Bind(0, 0, parts[3]);
            field.Begin();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                value = "x";
                field.Sync();
                value = "1";
                field.Sync();
                fold.Toggle(ChangeSource.Pointer);
                fold.Toggle(ChangeSource.Pointer);
                enabled = false;
                slider.Sync();
                enabled = true;
                slider.Sync();
            });
            Assert.Equal(StyleFlags.Focus, parts[0].Flags);
        }
    }
}
