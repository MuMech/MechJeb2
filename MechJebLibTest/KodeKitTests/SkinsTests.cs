/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>MechJeb's skins as rule sets (<see cref="Skins"/>): every part KodeKit draws resolves in every skin, and the states read alike.</summary>
    public class SkinsTests
    {
        private static IEnumerable<StyleFlags> States() => Enumerable.Range(0, StyleStates.Count).Select(i => (StyleFlags)i);

        [Fact]
        public void EveryPartAWidgetDrawsResolvesInEverySkinNormalAndCompact()
        {
            List<StyleSheet> sheets = Skins.All();
            Assert.Equal(Skins.Names.Length * 2, sheets.Count);
            var missing = new List<string>();
            foreach (StyleSheet s in sheets)
            foreach (string part in StyleParts.All.Concat(StyleParts.Variants))
            {
                StyleTable t = s.Table(part);
                StyleLook rest = t[StyleFlags.None];
                // a part is styled when rules apply and its looks say what to draw: a sprite, a fill, a text colour, its visibility or its
                // opacity, at rest or in a state (a drop-down's entry is the button's own white fill until it is highlighted)
                bool says = rest.SetsSprite || rest.SetsText || rest.SetsHidden || rest.SetsAlpha || rest.Fill != StyleColor.White ||
                            rest.Tint != StyleColor.White || States().Any(f => !t[f].SameAs(rest));
                if (t.Rules == 0 || !says) missing.Add(s.Name + ": " + part);
            }
            Assert.True(missing.Count == 0, "parts no rule styles: " + string.Join(", ", missing));
        }

        [Fact]
        public void EachToneVariantPaintsItsTonesColourAndNormalIsThePartItself()
        {
            Assert.Equal(StyleParts.Status, StyleParts.Toned(StyleParts.Status, StatusTone.Normal));
            Assert.Equal("tone-text.caution", StyleParts.Toned(StyleParts.ToneText, StatusTone.Caution));
            Assert.Same(StyleParts.Toned(StyleParts.Badge, StatusTone.Warn), StyleParts.Toned(StyleParts.Badge, StatusTone.Warn));
            Assert.Equal(StyleParts.TonedParts.Length * 5, StyleParts.Variants.Length);
            foreach (string name in Skins.Names)
            {
                SkinPalette p = Skins.PaletteFor(name);
                StyleSheet s = Skins.For(name);
                foreach (StatusTone tone in StyleParts.Tones)
                {
                    StyleColor accent = p.ToneColor(tone, p.Accent);
                    StyleLook bar = s.Resolve(StyleParts.Toned(StyleParts.Status, tone), StyleFlags.None);
                    Assert.Equal(accent.WithAlpha(0.14f), bar.Fill);
                    Assert.True(bar.SetsHidden && !bar.Hidden, name + " " + tone);
                    Assert.Equal(accent, s.Resolve(StyleParts.Toned(StyleParts.StatusEdge, tone), StyleFlags.None).Fill);
                    StyleLook badge = s.Resolve(StyleParts.Toned(StyleParts.Badge, tone), StyleFlags.None);
                    Assert.Equal(accent.WithAlpha(0.2f), badge.Fill);
                    Assert.Equal(accent, badge.Text);
                    Assert.Equal(p.ToneColor(tone, p.Text), s.Resolve(StyleParts.Toned(StyleParts.ToneText, tone), StyleFlags.None).Text);
                    Assert.Equal(p.ToneColor(tone, p.NormalText), s.Resolve(StyleParts.Toned(StyleParts.ButtonToneText, tone), StyleFlags.None).Text);
                }
                Assert.Equal(p.Good, s.Resolve("tone-text.good", StyleFlags.None).Text);
                Assert.Equal(p.Dim, s.Resolve("status-edge.dim", StyleFlags.None).Fill);
            }
        }

        [Fact]
        public void ATreesBranchRowHasTheHeaderColourSelectedOrNotAndALeafRowTheTextColour()
        {
            foreach (string name in Skins.Names)
            {
                SkinPalette p = Skins.PaletteFor(name);
                StyleSheet s = Skins.For(name);
                foreach (StyleFlags f in new[] { StyleFlags.None, StyleFlags.Hover, StyleFlags.On })
                    Assert.Equal(p.Header, s.Resolve(StyleParts.TreeBranch, f).Text);
                Assert.Equal(p.Text, s.Resolve(StyleParts.ListRow, StyleFlags.None).Text);
                // a branch is a list row otherwise: the wash under the pointer is the same
                Assert.True(s.Resolve(StyleParts.ListRow, StyleFlags.Hover).Tint == s.Resolve(StyleParts.TreeBranch, StyleFlags.Hover).Tint, name);
            }
        }

        [Fact]
        public void APartThatFadesWhileDisabledIsOpaqueAtRest()
        {
            foreach (string name in Skins.Names)
            {
                StyleSheet s = Skins.For(name);
                foreach (string part in new[]
                         { StyleParts.ComboChip, StyleParts.Swatch, StyleParts.SplitHandle, StyleParts.TreeCheck, StyleParts.CheckBox, StyleParts.Field })
                {
                    StyleLook rest = s.Resolve(part, StyleFlags.None);
                    Assert.True(rest.SetsAlpha && rest.Alpha == 1f, $"{name} {part}: opaque at rest");
                    Assert.Equal(Skins.UnavailableAlpha, s.Resolve(part, StyleFlags.Disabled).Alpha);
                }
            }
        }

        [Fact]
        public void APartThatFadesWhileDisabledKeepsItsTintAtRestSoTheTwoDontCompound()
        {
            var cases = new[]
            {
                (StyleParts.Segment, StyleFlags.On), (StyleParts.Segment, StyleFlags.Highlighted), (StyleParts.Segment, StyleFlags.On | StyleFlags.Highlighted),
                (StyleParts.Pill, StyleFlags.None), (StyleParts.Pill, StyleFlags.On), (StyleParts.Pill, StyleFlags.Highlighted),
                (StyleParts.Pill, StyleFlags.On | StyleFlags.Highlighted), (StyleParts.Chip, StyleFlags.None), (StyleParts.Chip, StyleFlags.Highlighted),
                (StyleParts.ComboChip, StyleFlags.None), (StyleParts.Crumb, StyleFlags.Highlighted)
            };
            foreach (string name in Skins.Names)
            {
                StyleSheet s = Skins.For(name);
                foreach ((string part, StyleFlags f) in cases)
                {
                    StyleLook rest = s.Resolve(part, f), disabled = s.Resolve(part, f | StyleFlags.Disabled);
                    Assert.True(rest.Tint == disabled.Tint, $"{name} {part} {f}: disabled keeps the tint at rest");
                    Assert.Equal(Skins.UnavailableAlpha, disabled.Alpha);
                    // hovered or pressed, disabled still wins
                    Assert.True(rest.Tint == s.Resolve(part, f | StyleFlags.Hover | StyleFlags.Press | StyleFlags.Disabled).Tint, $"{name} {part} {f}: pressed");
                }
            }
        }

        [Fact]
        public void EveryRuleOfEverySkinIsForAPartAWidgetDraws()
        {
            var stray = new List<string>();
            foreach (StyleSheet s in Skins.All())
            foreach (StyleRule r in s.Rules)
                if (!StyleParts.All.Concat(StyleParts.Variants).Any(r.AppliesTo))
                    stray.Add(s.Name + ": " + r.Part);
            Assert.True(stray.Count == 0, "rules for parts no widget draws (a typo?): " + string.Join(", ", stray.Distinct()));
        }

        [Fact]
        public void EverySpriteASkinNamesIsAKnownSpriteId()
        {
            string[] unknown = Skins.All().SelectMany(s => s.Sprites).Where(id => !SpriteIds.All.Contains(id)).Distinct().ToArray();
            Assert.Empty(unknown);
        }

        [Fact]
        public void ACompactSkinPaintsEveryPartInEveryStateAsItsSkin()
        {
            foreach (string name in Skins.Names)
            {
                StyleSheet normal = Skins.For(name), compact = Skins.Compact(name);
                Assert.Equal("Compact (" + name + ")", compact.Name);
                foreach (string part in StyleParts.All.Concat(StyleParts.Variants))
                foreach (StyleFlags f in States())
                    Assert.True(normal.Resolve(part, f).SameAs(compact.Resolve(part, f)), $"{name} {part} {f}");
            }
        }

        [Fact]
        public void EverySkinDrawsTheSameThingsInEachStateOnlyItsColoursDiffer()
        {
            StyleSheet first = Skins.For(Skins.Names[0]);
            foreach (string name in Skins.Names.Skip(1))
            {
                StyleSheet s = Skins.For(name);
                foreach (string part in StyleParts.All.Concat(StyleParts.Variants))
                foreach (StyleFlags f in States())
                {
                    StyleLook a = first.Resolve(part, f), b = s.Resolve(part, f);
                    string where = $"{name} {part} {f}";
                    Assert.True(a.SetsSprite == b.SetsSprite && a.Sprite == b.Sprite, where + ": sprite");
                    Assert.True(a.SetsHidden == b.SetsHidden && a.Hidden == b.Hidden, where + ": shown");
                    Assert.True(a.SetsBold == b.SetsBold && a.Bold == b.Bold, where + ": weight");
                    Assert.True(a.SetsText == b.SetsText, where + ": text");
                }
            }
        }

        [Fact]
        public void DisabledBeatsPressedBeatsFocusedBeatsHoveredAsInUguisTransitions()
        {
            StyleSheet s = Skins.For("Flat");
            StyleColor wash = new StyleColor(1, 1, 1, 0.1f), press = new StyleColor(1, 1, 1, 0.18f);
            Assert.Equal(wash, s.Resolve(StyleParts.Segment, StyleFlags.Hover).Tint);
            // a button just clicked is uGUI's selected: its normal tint, not the hover one
            Assert.Equal(StyleColor.Clear, s.Resolve(StyleParts.Segment, StyleFlags.Hover | StyleFlags.Focus).Tint);
            Assert.Equal(press, s.Resolve(StyleParts.Segment, StyleFlags.Hover | StyleFlags.Focus | StyleFlags.Press).Tint);
            Assert.Equal(Skins.DisabledTint(StyleColor.Clear),
                s.Resolve(StyleParts.Segment, StyleFlags.Hover | StyleFlags.Press | StyleFlags.Focus | StyleFlags.Disabled).Tint);
        }

        [Fact]
        public void AChosenSegmentKeepsItsOwnTintsInEveryState()
        {
            StyleSheet s = Skins.For("Classic");
            Assert.Equal(StyleColor.White, s.Resolve(StyleParts.Segment, StyleFlags.On).Tint);
            Assert.Equal(StyleColor.Grey(0.92f), s.Resolve(StyleParts.Segment, StyleFlags.On | StyleFlags.Hover).Tint);
            Assert.Equal(StyleColor.Grey(0.8f), s.Resolve(StyleParts.Segment, StyleFlags.On | StyleFlags.Hover | StyleFlags.Press).Tint);
            // disabled, it keeps its tint at rest: its fade alone dims it
            Assert.Equal(StyleColor.White, s.Resolve(StyleParts.Segment, StyleFlags.On | StyleFlags.Hover | StyleFlags.Disabled).Tint);
            Assert.Equal(SpriteIds.RoleSelected, s.Resolve(StyleParts.Segment, StyleFlags.On | StyleFlags.Hover).Sprite);
            Assert.Null(s.Resolve(StyleParts.Segment, StyleFlags.Hover).Sprite);
        }

        [Fact]
        public void ADisabledTintIsUguisGreyAsSeeThroughAsTheTintAtRest()
        {
            Assert.Equal(StyleColor.FromBytes(200, 200, 200, 128), Skins.DisabledTint(StyleColor.White));
            Assert.Equal(0, Skins.DisabledTint(StyleColor.Clear).A);
        }

        [Fact]
        public void ASwitchIsTheAccentWhenOnAndItsKnobWhite()
        {
            foreach (string name in Skins.Names)
            {
                StyleSheet s = Skins.For(name);
                SkinPalette p = Skins.PaletteFor(name);
                Assert.Equal(p.Accent, s.Resolve(StyleParts.Switch, StyleFlags.On).Fill);
                Assert.Equal(p.Dim.WithAlpha(0.35f), s.Resolve(StyleParts.Switch, StyleFlags.None).Fill);
                Assert.Equal(StyleColor.White, s.Resolve(StyleParts.SwitchKnob, StyleFlags.On).Fill);
                Assert.Equal(p.Text.WithAlpha(0.9f), s.Resolve(StyleParts.SwitchKnob, StyleFlags.None).Fill);
            }
        }

        [Fact]
        public void TheChosenTabIsBoldAndBrightOverItsUnderline()
        {
            StyleSheet s = Skins.For("Flat");
            SkinPalette p = Skins.PaletteFor("Flat");
            StyleLook off = s.Resolve(StyleParts.Tab, StyleFlags.Hover), on = s.Resolve(StyleParts.Tab, StyleFlags.On | StyleFlags.Hover);
            Assert.False(off.Bold);
            Assert.Equal(p.Dim, off.Text);
            Assert.True(on.Bold);
            Assert.Equal(p.Text, on.Text);
            Assert.Equal(StyleColor.Clear, on.Tint);
            Assert.True(s.Resolve(StyleParts.TabLine, StyleFlags.None).Hidden);
            Assert.False(s.Resolve(StyleParts.TabLine, StyleFlags.On).Hidden);
        }

        [Theory]
        [InlineData("Classic")]
        [InlineData("Flat")]
        [InlineData("Glass")]
        [InlineData("ZTheme")]
        public void ATabAskingForAttentionIsATabInTheWarnToneChosenOrNot(string skin)
        {
            StyleSheet s = Skins.For(skin);
            foreach (StyleFlags f in new[] { StyleFlags.None, StyleFlags.Hover, StyleFlags.On, StyleFlags.On | StyleFlags.Hover })
            {
                StyleLook tab = s.Resolve(StyleParts.Tab, f), warn = s.Resolve(StyleParts.TabAttention, f);
                Assert.Equal(Skins.WarnText, warn.Text);
                Assert.Equal(tab.Bold, warn.Bold);
                Assert.Equal(tab.Tint, warn.Tint);
                Assert.Equal(tab.Fill, warn.Fill);
            }
        }

        [Fact]
        public void TheFocusFrameIsOneSpriteInTheAccentShownOnlyWithFocus()
        {
            foreach (StyleSheet s in Skins.All())
            {
                Assert.True(s.Resolve(StyleParts.FocusFrame, StyleFlags.None).Hidden);
                StyleLook f = s.Resolve(StyleParts.FocusFrame, StyleFlags.Focus);
                Assert.False(f.Hidden);
                Assert.Equal(SpriteIds.Frame, f.Sprite);
            }
        }

        [Fact]
        public void ARoleButtonTakesItsRolesSpriteFillAndTextAndTheButtonsTints()
        {
            SkinPalette p = Skins.PaletteFor("Classic");
            StyleSheet s = Skins.For("Classic");
            StyleLook danger = s.Resolve(StyleParts.ButtonDanger, StyleFlags.Hover);
            Assert.Equal(SpriteIds.RoleDangerHover, danger.Sprite);
            Assert.Equal(SpriteIds.RoleDanger, s.Resolve(StyleParts.ButtonDanger, StyleFlags.None).Sprite);
            Assert.Equal(p.DangerFill, danger.Fill);
            Assert.Equal(p.DangerText, danger.Text);
            Assert.Equal(StyleColor.Grey(0.92f), danger.Tint);
            Assert.Equal(StyleColor.Grey(0.78f), s.Resolve(StyleParts.ButtonPrimary, StyleFlags.Press).Tint);
        }

        // the window's background each skin's parts are drawn over, as KodeKit's Theme builds it (Flat, Glass, ZTheme: the window
        // sprite's fill, Glass's taken as opaque, darker over a dark scene); Classic's is KSP's stock window sprite, which no palette
        // holds: a dark grey of 0.2 is assumed
        private static readonly Dictionary<string, StyleColor> WindowBackground = new Dictionary<string, StyleColor>
        {
            { "Classic", StyleColor.Grey(0.2f) },
            { "Flat", new StyleColor(0.086f, 0.102f, 0.122f) },
            { "Glass", new StyleColor(0.055f, 0.086f, 0.118f) },
            { "ZTheme", StyleColor.Rgb(0x201C24) }
        };

        // the colour a part's look puts on the screen over the window: its fill by its tint, at its alpha (and its fade's)
        private static StyleColor OnScreen(StyleLook l, StyleColor bg)
        {
            StyleColor c = l.Fill * l.Tint;
            float a = c.A * (l.SetsAlpha ? l.Alpha : 1);
            return new StyleColor(bg.R + (c.R - bg.R) * a, bg.G + (c.G - bg.G) * a, bg.B + (c.B - bg.B) * a);
        }

        private static float Step(StyleColor a, StyleColor b) =>
            new[] { System.Math.Abs(a.R - b.R), System.Math.Abs(a.G - b.G), System.Math.Abs(a.B - b.B) }.Max();

        /// <summary>The least step a pointer's state must make on the screen to be seen: 0.05 in one channel (13 of 255).</summary>
        private const float VisibleStep = 0.05f;

        [Fact]
        public void HoverAndPressAreAVisibleStepOnSwitchesThumbsAndRoleButtons()
        {
            var faint = new List<string>();
            foreach (string name in Skins.Names)
            {
                StyleSheet s = Skins.For(name);
                StyleColor bg = WindowBackground[name];
                foreach ((string part, StyleFlags on) in new[] { (StyleParts.Switch, StyleFlags.None), (StyleParts.Switch, StyleFlags.On), (StyleParts.RangeThumb, StyleFlags.None) })
                {
                    StyleColor rest = OnScreen(s.Resolve(part, on), bg), hover = OnScreen(s.Resolve(part, on | StyleFlags.Hover), bg),
                        press = OnScreen(s.Resolve(part, on | StyleFlags.Hover | StyleFlags.Press), bg);
                    string where = $"{name} {part}{(on == StyleFlags.On ? " On" : "")}";
                    if (Step(rest, hover) < VisibleStep) faint.Add($"{where}: hover {Step(rest, hover):0.000} from rest");
                    if (Step(rest, press) < VisibleStep) faint.Add($"{where}: press {Step(rest, press):0.000} from rest");
                    if (Step(hover, press) < VisibleStep) faint.Add($"{where}: press {Step(hover, press):0.000} from hover");
                    // a disabled part takes no pointer state
                    Assert.True(s.Resolve(part, on | StyleFlags.Disabled).SameAs(s.Resolve(part, on | StyleFlags.Disabled | StyleFlags.Hover | StyleFlags.Press)), where);
                }
                // a role button's hover and press are the skin's own sprites for them (a dark fill shows no tint). The sheet names only
                // ids: that each maps to a sprite of its own (Theme's hover and press fills, Styling's mapping) is checked in game
                foreach (string part in new[] { StyleParts.ButtonNormal, StyleParts.ButtonDanger })
                {
                    string rest = s.Resolve(part, StyleFlags.None).Sprite, hover = s.Resolve(part, StyleFlags.Hover).Sprite,
                        press = s.Resolve(part, StyleFlags.Hover | StyleFlags.Press).Sprite;
                    if (hover == rest || press == rest || press == hover) faint.Add($"{name} {part}: sprites {rest}, {hover}, {press}");
                    Assert.Equal(rest, s.Resolve(part, StyleFlags.Hover | StyleFlags.Disabled).Sprite);
                    Assert.Equal(rest, s.Resolve(part, StyleFlags.Hover | StyleFlags.Focus).Sprite);
                }
            }
            Assert.True(faint.Count == 0, "pointer states too faint to see:\n" + string.Join("\n", faint));
        }

        [Fact]
        public void TheCloseButtonRefinesTheTitleIconWithARedHover()
        {
            StyleSheet s = Skins.For("Glass");
            Assert.Equal(new StyleColor(0.85f, 0.25f, 0.2f, 0.85f), s.Resolve(StyleParts.TitleClose, StyleFlags.Hover).Tint);
            Assert.Equal(s.Resolve(StyleParts.TitleIcon, StyleFlags.Hover).Text, s.Resolve(StyleParts.TitleClose, StyleFlags.Hover).Text);
            Assert.NotEqual(s.Resolve(StyleParts.TitleIcon, StyleFlags.Hover).Tint, s.Resolve(StyleParts.TitleClose, StyleFlags.Hover).Tint);
        }

        // the part KodeKit draws each model's parts with (KodeWindow.Layouts.cs, Dialog.cs): the model's flags paint it
        [Fact]
        public void TheFlagsAModelReportsPaintThePartItsWidgetDraws()
        {
            StyleSheet s = Skins.For("Flat");
            SkinPalette p = Skins.PaletteFor("Flat");
            var parts = new List<PartDescription>();
            new ToggleModel(ToggleKind.Switch, () => true, (v, src) => { }) { Label = "Autostage" }.Describe(parts);
            Assert.Equal(p.Accent, s.Resolve(StyleParts.Switch, StyleStates.From(parts[0].Flags)).Fill);

            parts.Clear();
            new ChoiceModel(3, () => 1, (v, src) => { }) { Label = "Mode" }.Describe(parts);
            PartDescription chosen = parts.Single(d => d.Name == "item.1"), other = parts.Single(d => d.Name == "item.0");
            Assert.Equal(p.SelectedText, s.Resolve(StyleParts.Segment, StyleStates.From(chosen.Flags)).Text);
            Assert.Equal(p.Text, s.Resolve(StyleParts.Segment, StyleStates.From(other.Flags)).Text);
            Assert.Equal(p.AccentText, s.Resolve(StyleParts.Pill, StyleStates.From(chosen.Flags)).Text);

            parts.Clear();
            var dialog = new DialogModel("Delete window?", "It can't be undone.") { ConfirmText = "Delete", Destructive = true };
            dialog.Describe(parts);
            foreach (PartDescription stop in parts.Where(d => d.Role == PartRole.Button))
                Assert.Equal(!stop.Has(PartFlags.Focus), s.Resolve(StyleParts.FocusFrame, StyleStates.From(stop.Flags)).Hidden);
            Assert.Contains(parts, d => d.Has(PartFlags.Focus));
        }

        // the drop-down's highlighted entry was tinted by hand: its fill times the accent mixed 60 % into white (ComboBox's Light)
        [Fact]
        public void ADropDownsHighlightedEntryIsTheButtonsFillMixedTowardTheAccentInEverySkin()
        {
            foreach (string name in Skins.Names)
            {
                SkinPalette p = Skins.PaletteFor(name);
                StyleSheet s = Skins.For(name);
                StyleColor Mixed(float t) => new StyleColor(1 + (p.Accent.R - 1) * t, 1 + (p.Accent.G - 1) * t, 1 + (p.Accent.B - 1) * t,
                    1 + (p.Accent.A - 1) * t);
                Assert.Equal(p.NormalFill, s.Resolve(StyleParts.ComboRow, StyleFlags.None).Fill);
                Assert.Equal(p.NormalFill * Mixed(0.6f), s.Resolve(StyleParts.ComboRow, StyleFlags.Highlighted).Fill);
                // the entry that is the value now is mixed a little, and most when highlighted too
                Assert.Equal(p.NormalFill * Mixed(Skins.ComboOnMix), s.Resolve(StyleParts.ComboRow, StyleFlags.On).Fill);
                Assert.Equal(p.NormalFill * Mixed(Skins.ComboOnHighlightMix),
                    s.Resolve(StyleParts.ComboRow, StyleFlags.Highlighted | StyleFlags.Hover | StyleFlags.On).Fill);
                // the pointer's states are the skin's button's (its own transition): the part never changes the tint
                foreach (StyleFlags f in States()) Assert.Equal(StyleColor.White, s.Resolve(StyleParts.ComboRow, f).Tint);
                Assert.Equal(p.NormalFill, s.Resolve(StyleParts.ComboRow, StyleFlags.Hover).Fill);
            }
        }

        // a fill mixed toward the accent over a dark sprite is too faint in some skins: the entry that is the value now and the
        // highlighted one also change the text or the sprite, and the rest look sets both back when the state ends
        [Fact]
        public void ADropDownsChosenAndHighlightedEntriesChangeTheTextOrTheSpriteInEverySkin()
        {
            foreach (string name in Skins.Names)
            {
                StyleSheet s = Skins.For(name);
                StyleLook rest = s.Resolve(StyleParts.ComboRow, StyleFlags.None);
                StyleLook on = s.Resolve(StyleParts.ComboRow, StyleFlags.On), hl = s.Resolve(StyleParts.ComboRow, StyleFlags.Highlighted);
                StyleLook both = s.Resolve(StyleParts.ComboRow, StyleFlags.On | StyleFlags.Highlighted);
                bool TextOrSprite(StyleLook a, StyleLook b) =>
                    a.SetsText && b.SetsText && a.Text != b.Text || a.SetsSprite && b.SetsSprite && a.Sprite != b.Sprite;
                Assert.True(TextOrSprite(on, rest), $"{name}: On");
                Assert.True(TextOrSprite(hl, rest), $"{name}: Highlighted");
                Assert.True(TextOrSprite(both, on), $"{name}: Highlighted over On");
                Assert.True(TextOrSprite(both, hl), $"{name}: On over Highlighted");
            }
        }

        // a chip's Highlighted (the keys' cursor in a toggle group) must show over a faint outline and over a light pill
        [Fact]
        public void AHighlightedChipChangesItsFillOrTextInEverySkin()
        {
            foreach (StyleSheet s in Skins.All())
            {
                foreach (StyleFlags f in new[] { StyleFlags.None, StyleFlags.On })
                {
                    StyleLook rest = s.Resolve(StyleParts.Chip, f), hl = s.Resolve(StyleParts.Chip, f | StyleFlags.Highlighted);
                    Assert.True(hl.Fill != rest.Fill || hl.Text != rest.Text, $"{s.Name} {f}: Highlighted");
                }
            }
        }

        // a list's status line was toned by hand (Dim, or Bad when failed)
        [Fact]
        public void AListsStatusLineIsTheSkinsDimTextAndTheBadToneWhileInvalidInEverySkin()
        {
            foreach (string name in Skins.Names)
            {
                SkinPalette p = Skins.PaletteFor(name);
                StyleSheet s = Skins.For(name);
                Assert.Equal(p.Dim, s.Resolve(StyleParts.ListStatus, StyleFlags.None).Text);
                Assert.Equal(Skins.BadText, s.Resolve(StyleParts.ListStatus, StyleFlags.Invalid).Text);
            }
        }

        // the palette's unavailable command was a CanvasGroup at 0.45 over the row, its texts, separator and bar
        [Fact]
        public void APalettesUnavailableResultIsItsRowAt45PercentWithThePointersWashKept()
        {
            StyleSheet s = Skins.For("Flat");
            Assert.Equal(1f, s.Resolve(StyleParts.PaletteRow, StyleFlags.None).Alpha);
            Assert.Equal(0.45f, s.Resolve(StyleParts.PaletteRow, StyleFlags.Disabled).Alpha);
            Assert.Equal(0.45f, s.Resolve(StyleParts.PaletteRow, StyleFlags.Disabled | StyleFlags.Highlighted).Alpha);
            foreach (StyleFlags pointer in new[] { StyleFlags.None, StyleFlags.Hover, StyleFlags.Press, StyleFlags.Hover | StyleFlags.Press })
                Assert.Equal(s.Resolve(StyleParts.ListRow, pointer).Tint, s.Resolve(StyleParts.PaletteRow, pointer | StyleFlags.Disabled).Tint);
        }

        // uGUI's disabled tint greyed only the cell, which a dark skin hid: a disabled button fades whole (its label and icon too), in
        // every role and pointer state, its cell in its look at rest under the fade
        [Fact]
        public void ADisabledButtonFadesWholeWithOrWithoutARoleInEverySkin()
        {
            // the plain button (no role: its fade only, StyledPart.Fade) and each role
            string[] roles = { StyleParts.Button, StyleParts.ButtonNormal, StyleParts.ButtonPrimary, StyleParts.ButtonDanger, StyleParts.ButtonSelected };
            foreach (StyleSheet s in Skins.All())
            foreach (string role in roles)
            {
                StyleLook rest = s.Resolve(role, StyleFlags.None);
                Assert.Equal(1f, rest.Alpha);
                foreach (StyleFlags pointer in new[] { StyleFlags.None, StyleFlags.Hover, StyleFlags.Press, StyleFlags.Highlighted })
                {
                    StyleLook off = s.Resolve(role, pointer | StyleFlags.Disabled);
                    Assert.Equal(Skins.UnavailableAlpha, off.Alpha);
                    Assert.Equal(rest.Tint, off.Tint);
                    // the role's own look stays: a disabled primary button is still the primary colour, faded
                    Assert.Equal(rest.Fill, off.Fill);
                    Assert.Equal(rest.Text, off.Text);
                }
            }
        }

        // a list row that can't be picked (an out-of-range entry, a seat that can't be filled) fades as a button does, selected or not,
        // and so do the parts built on it
        [Fact]
        public void AListRowAndTheRowsBuiltOnItFadeWhileDisabledSelectedOrNotInEverySkin()
        {
            string[] rows = { StyleParts.ListRow, StyleParts.HeaderButton, StyleParts.TreeBranch, StyleParts.MenuEntry, StyleParts.PaletteRow };
            foreach (StyleSheet s in Skins.All())
            foreach (string part in rows)
            {
                Assert.Equal(1f, s.Resolve(part, StyleFlags.None).Alpha);
                Assert.Equal(1f, s.Resolve(part, StyleFlags.On).Alpha);
                Assert.Equal(Skins.UnavailableAlpha, s.Resolve(part, StyleFlags.Disabled).Alpha);
                Assert.Equal(Skins.UnavailableAlpha, s.Resolve(part, StyleFlags.On | StyleFlags.Disabled).Alpha);
            }
        }

        // a menu entry's dimmed look (a CanvasGroup at 0.4 at build) and its check (SetSelected at build) are rules now, in every skin
        [Fact]
        public void AMenuEntryIsAListRowDimmedWhileDisabledAndInTheSelectedLookWhenOnOrOpenInEverySkin()
        {
            foreach (StyleSheet s in Skins.All())
            {
                StyleLook rest = s.Resolve(StyleParts.MenuEntry, StyleFlags.None);
                Assert.Equal(s.Resolve(StyleParts.ListRow, StyleFlags.None).Text, rest.Text);
                Assert.Equal(1f, rest.Alpha);
                Assert.Equal(Skins.UnavailableAlpha, s.Resolve(StyleParts.MenuEntry, StyleFlags.Disabled).Alpha);
                // On (a checked entry) is a selected list row's text; Highlighted (the open submenu's entry, a bar's open trigger) too, with the wash
                Assert.Equal(s.Resolve(StyleParts.ListRow, StyleFlags.On).Text, s.Resolve(StyleParts.MenuEntry, StyleFlags.On).Text);
                Assert.Equal(s.Resolve(StyleParts.ListRow, StyleFlags.On).Text, s.Resolve(StyleParts.MenuEntry, StyleFlags.Highlighted).Text);
                Assert.Equal(s.Resolve(StyleParts.ListRow, StyleFlags.Hover).Tint, s.Resolve(StyleParts.MenuEntry, StyleFlags.Highlighted).Tint);
                // the pointer's wash is still the list row's
                Assert.Equal(s.Resolve(StyleParts.ListRow, StyleFlags.Hover).Tint, s.Resolve(StyleParts.MenuEntry, StyleFlags.Hover).Tint);
                Assert.True(s.Resolve(StyleParts.MenuBar, StyleFlags.None).Hidden);
                Assert.False(s.Resolve(StyleParts.MenuBar, StyleFlags.On).Hidden);
                Assert.Equal(new StyleColor(0.95f, 0.82f, 0.35f), s.Resolve(StyleParts.MenuBar, StyleFlags.On).Fill);
            }
        }

        [Fact]
        public void AButtonWhoseMenuOrPanelIsOpenStaysInThePressedTintInEveryRole()
        {
            foreach (StyleSheet s in Skins.All())
                foreach (string part in new[] { StyleParts.ButtonNormal, StyleParts.ButtonPrimary, StyleParts.ButtonDanger, StyleParts.ButtonSelected })
                {
                    Assert.Equal(s.Resolve(part, StyleFlags.Press).Tint, s.Resolve(part, StyleFlags.Highlighted).Tint);
                    Assert.NotEqual(s.Resolve(part, StyleFlags.None).Tint, s.Resolve(part, StyleFlags.Highlighted).Tint);
                }
        }

        // the range slider's disabled look was a CanvasGroup at 0.5 set by hand; now its root's part carries it in every skin
        [Fact]
        public void ADisabledRangeSliderIsHalfSeeThroughInEverySkin()
        {
            foreach (StyleSheet s in Skins.All())
            {
                Assert.Equal(1f, s.Resolve(StyleParts.RangeSlider, StyleFlags.None).Alpha);
                Assert.Equal(1f, s.Resolve(StyleParts.RangeSlider, StyleFlags.Hover).Alpha);
                Assert.Equal(0.5f, s.Resolve(StyleParts.RangeSlider, StyleFlags.Disabled).Alpha);
            }
        }

        [Fact]
        public void APalettesHighlightedResultLooksLikeASelectedListRowWithItsBar()
        {
            foreach (string name in Skins.Names)
            {
                StyleSheet s = Skins.For(name);
                Assert.Equal(s.Resolve(StyleParts.ListRow, StyleFlags.On).Text, s.Resolve(StyleParts.PaletteRow, StyleFlags.Highlighted).Text);
                Assert.Equal(s.Resolve(StyleParts.ListRow, StyleFlags.None).Text, s.Resolve(StyleParts.PaletteRow, StyleFlags.None).Text);
                Assert.True(s.Resolve(StyleParts.PaletteBar, StyleFlags.None).Hidden);
                Assert.False(s.Resolve(StyleParts.PaletteBar, StyleFlags.Highlighted | StyleFlags.Disabled).Hidden);
                Assert.Equal(new StyleColor(0.95f, 0.82f, 0.35f), s.Resolve(StyleParts.PaletteBar, StyleFlags.Highlighted).Fill);
            }
        }

        [Fact]
        public void TheDefaultPalettesAreMechJebsSkins()
        {
            Assert.Equal(Skins.Names, new[] { "Classic", "Flat", "Glass", "ZTheme" });
            foreach (string n in Skins.Names) Assert.Equal(n, Skins.PaletteFor(n).Name);
            Assert.Null(Skins.PaletteFor("Default"));
            // the drawn skins carry their colour in their role sprites; Classic tints KSP's button by role
            Assert.Equal(StyleColor.White, Skins.PaletteFor("Flat").PrimaryFill);
            Assert.Equal(new StyleColor(0.62f, 0.8f, 1f), Skins.PaletteFor("Classic").PrimaryFill);
        }

        private static string UiFolder([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "MechJeb2.UI"));

        [Fact]
        public void EveryStylePartIsDrawnByAKodeKitWidgetAndEveryPartAWidgetNamesIsAStylePart()
        {
            string ui = UiFolder();
            if (!Directory.Exists(ui)) return; // the sources are not next to this build
            var used = new HashSet<string>();
            var literal = new List<string>();
            var name = new Regex(@"StyleParts\.(\w+)");
            var add = new Regex(@"StyledPart\.Add\([^,]+,\s*""|\.Follower\([^,]+,\s*""|\bPart\([^,]+,[^,]+,\s*""");
            foreach (string file in Directory.GetFiles(ui, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "Headless" + Path.DirectorySeparatorChar)) continue;
                string text = File.ReadAllText(file);
                foreach (Match m in name.Matches(text)) used.Add(m.Groups[1].Value);
                if (add.IsMatch(text)) literal.Add(Path.GetFileName(file));
            }
            string[] constants = typeof(StyleParts).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral).Select(f => f.Name).ToArray();
            Assert.True(constants.Length == StyleParts.All.Length, "StyleParts.All lists " + StyleParts.All.Length + " of " + constants.Length + " parts");
            string[] unused = constants.Where(c => !used.Contains(c)).ToArray();
            Assert.True(unused.Length == 0, "style parts no widget draws: " + string.Join(", ", unused));
            Assert.True(literal.Count == 0, "a part named by a literal, not a StyleParts constant: " + string.Join(", ", literal));
        }
    }
}
