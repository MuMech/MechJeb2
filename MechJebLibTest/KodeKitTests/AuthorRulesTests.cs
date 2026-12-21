/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The author rule layer: a theme's own rules over the library's (Skins.Common).</summary>
    public class AuthorRulesTests
    {
        // every look of every part KodeKit draws (the tone variants included), in every skin normal and COMPACT, as one number: the
        // tables before the author layer was added gave 7011164928951547781 for the parts before button.chosen, chip-dot,
        // field-text.inline and table-cell, and 6874727566718515429 for the parts before the toned ones (status, status-edge, badge,
        // tone-text, button-tone-text), which those parts still give; this is the value with them
        private const ulong TodaysTables = 6326390857896569077;

        private static ulong Fingerprint(Func<SkinPalette, StyleSheet> build)
        {
            ulong h = 14695981039346656037;

            void Mix(int v)
            {
                h ^= (uint)v;
                h *= 1099511628211;
            }

            void Col(StyleColor c)
            {
                Mix(BitConverter.ToInt32(BitConverter.GetBytes(c.R), 0));
                Mix(BitConverter.ToInt32(BitConverter.GetBytes(c.G), 0));
                Mix(BitConverter.ToInt32(BitConverter.GetBytes(c.B), 0));
                Mix(BitConverter.ToInt32(BitConverter.GetBytes(c.A), 0));
            }

            foreach (string name in Skins.Names)
            foreach (SkinPalette p in new[] { Skins.PaletteFor(name), Skins.PaletteFor(name).Copy("Compact (" + name + ")") })
            {
                StyleSheet s = build(p);
                foreach (string part in StyleParts.All.Concat(StyleParts.Variants))
                {
                    StyleTable t = s.Table(part);
                    Mix(t.Rules);
                    for (int f = 0; f < StyleStates.Count; f++)
                    {
                        StyleLook l = t[(StyleFlags)f];
                        Mix(l.SetsSprite ? 1 : 0);
                        Mix(l.Sprite == null ? -1 : l.Sprite.Length);
                        if (l.Sprite != null)
                            foreach (char ch in l.Sprite)
                                Mix(ch);
                        Mix(l.SpriteIndex);
                        Col(l.Fill);
                        Col(l.Tint);
                        Mix(l.SetsText ? 1 : 0);
                        Col(l.Text);
                        Mix((l.SetsBold ? 2 : 0) | (l.Bold ? 1 : 0));
                        Mix((l.SetsHidden ? 2 : 0) | (l.Hidden ? 1 : 0));
                        Mix(l.SetsAlpha ? 1 : 0);
                        Mix(BitConverter.ToInt32(BitConverter.GetBytes(l.Alpha), 0));
                    }
                }
            }
            return h;
        }

        private static readonly StyleColor Gold = new StyleColor(1, 0.8f, 0.1f), Red = new StyleColor(1, 0, 0), Green = new StyleColor(0, 1, 0);

        [Fact]
        public void TodaysTablesAreUnchanged()
        {
            Assert.Equal(TodaysTables, Fingerprint(Skins.Build));
        }

        [Fact]
        public void EmptyRulesGiveTodaysTablesInEverySkin()
        {
            Assert.Equal(TodaysTables, Fingerprint(p => new AuthorRules().Build(Skins.Build(p))));
        }

        [Fact]
        public void AThemeRuleOfTheSameSpecificityBeatsALibraryRuleWhateverTheirOrder()
        {
            var s = new StyleSheet("t") { Layer = StyleLayer.Theme };
            s.Rule("cell", StyleFlags.Hover).Fill(Green);
            s.Layer = StyleLayer.Library;
            s.Rule("cell", StyleFlags.Hover).Fill(Red);
            Assert.Equal(StyleLayer.Theme, s.Rules[0].Layer);
            Assert.Equal(StyleLayer.Library, s.Rules[1].Layer);
            Assert.Equal(Green, s.Resolve("cell", StyleFlags.Hover).Fill);
        }

        [Fact]
        public void ARuleAddedToASkinBeatsItsLibraryRuleOfTheSameSpecificity()
        {
            var rules = new AuthorRules();
            rules.Rules.Add(s => s.Rule(StyleParts.ListRow).Text(Gold));
            StyleSheet sheet = rules.Build(Skins.For("Flat"));
            Assert.Equal(StyleLayer.Theme, sheet.Rules[sheet.Rules.Count - 1].Layer);
            Assert.Equal(Gold, sheet.Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            Assert.Equal(Gold, sheet.Resolve(StyleParts.ListRow, StyleFlags.Hover).Text);
        }

        [Fact]
        public void ARuleThatThrowsIsDroppedAndTheOthersStillBuildTheSheet()
        {
            var failed = new System.Collections.Generic.List<Exception>();
            var rules = new AuthorRules((r, e) => failed.Add(e));
            rules.Rules.Add(s => throw new InvalidOperationException("bad"));
            rules.Rules.Add(s => s.Rule(StyleParts.ListRow).Text(Gold));
            StyleSheet sheet = rules.Build(Skins.For("Flat"));
            Assert.Single(failed);
            Assert.Single(rules.Rules);
            Assert.Equal(StyleLayer.Library, sheet.Layer);
            Assert.Equal(Gold, sheet.Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            Assert.Same(sheet, rules.Build(Skins.For("Flat"))); // kept: the bad rule doesn't run again
        }

        [Fact]
        public void ARuleCannotAddRulesWhileTheSheetIsBuilt()
        {
            var failed = new System.Collections.Generic.List<Exception>();
            var rules = new AuthorRules((r, e) => failed.Add(e));
            rules.Rules.Add(s => rules.Add(x => { })); // through Add: refused, so the rule throws and is dropped
            rules.Rules.Add(s => rules.Rules.Add(x => { })); // straight into the list: what it added is dropped
            rules.Rules.Add(s => s.Rule(StyleParts.ListRow).Text(Gold));
            StyleSheet sheet = rules.Build(Skins.For("Flat"));
            Assert.Equal(2, failed.Count);
            Assert.Equal(2, rules.Rules.Count);
            Assert.Equal(Gold, sheet.Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            Assert.Same(sheet, rules.Sheet);
        }

        [Fact]
        public void ARemovedRuleDropsTheSheet()
        {
            var rules = new AuthorRules();
            Action<StyleSheet> gold = s => s.Rule(StyleParts.ListRow).Text(Gold);
            rules.Add(gold);
            Assert.Equal(Gold, rules.Build(Skins.For("Flat")).Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            int v = rules.Version;
            Assert.True(rules.Remove(gold));
            Assert.Null(rules.Sheet);
            Assert.True(rules.Version > v);
            Assert.NotEqual(Gold, rules.Build(Skins.For("Flat")).Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            Assert.False(rules.Remove(gold));
        }

        [Fact]
        public void AFlaglessThemeRuleDoesNotBeatALibraryStateRule()
        {
            foreach (string name in Skins.Names)
            {
                StyleSheet library = Skins.For(name);
                var rules = new AuthorRules();
                rules.Rules.Add(s => s.Rule(StyleParts.ListRow).Text(Gold).Alpha(0.9f));
                StyleSheet sheet = rules.Build(Skins.For(name));
                // the selected row's text and the disabled row's fade are the library's
                Assert.Equal(library.Resolve(StyleParts.ListRow, StyleFlags.On).Text, sheet.Resolve(StyleParts.ListRow, StyleFlags.On).Text);
                Assert.Equal(Skins.UnavailableAlpha, sheet.Resolve(StyleParts.ListRow, StyleFlags.Disabled).Alpha);
                // the hover wash and the press tint are untouched (the theme rule sets no tint)
                foreach (StyleFlags f in new[] { StyleFlags.Hover, StyleFlags.Press, StyleFlags.On | StyleFlags.Hover })
                    Assert.Equal(library.Resolve(StyleParts.ListRow, f).Tint, sheet.Resolve(StyleParts.ListRow, f).Tint);
            }
        }

        [Fact]
        public void AThemeRuleThatNamesTheStateBeatsTheLibraryStateRule()
        {
            var rules = new AuthorRules();
            rules.Rules.Add(s => s.Rule(StyleParts.ListRow, StyleFlags.On).Text(Gold));
            StyleSheet sheet = rules.Build(Skins.For("Classic"));
            Assert.Equal(Gold, sheet.Resolve(StyleParts.ListRow, StyleFlags.On).Text);
            Assert.Equal(Skins.PaletteFor("Classic").Text, sheet.Resolve(StyleParts.ListRow, StyleFlags.None).Text);
        }

        [Fact]
        public void TheSheetIsBuiltOnceAndKept()
        {
            var rules = new AuthorRules();
            int runs = 0;
            rules.Rules.Add(s => runs++);
            StyleSheet a = rules.Build(Skins.For("Flat"));
            Assert.Same(a, rules.Sheet);
            Assert.Same(a, rules.Build(Skins.For("Flat")));
            Assert.Equal(1, runs);
            // the library's layer is given back to the sheet
            Assert.Equal(StyleLayer.Library, a.Layer);
        }

        [Fact]
        public void ARuleAddedToALiveThemeRebuildsItsTableAndItsCompactCopys()
        {
            // a theme and its Compact copy share one AuthorRules (Theme.Compact): both read their sheet through it
            var shared = new AuthorRules();
            StyleSheet before = shared.Build(Skins.For("Flat"));
            StyleSheet compactBefore = shared.Sheet ?? shared.Build(Skins.Compact("Flat"));
            Assert.Same(before, compactBefore);
            StyleColor wasText = before.Resolve(StyleParts.ListRow, StyleFlags.None).Text;
            Assert.True(before.Frozen);
            int version = shared.Version;

            shared.Add(s => s.Rule(StyleParts.ListRow).Text(Gold));

            Assert.Null(shared.Sheet);
            Assert.Equal(version + 1, shared.Version);
            StyleSheet after = shared.Build(Skins.For("Flat"));
            Assert.NotSame(before, after);
            Assert.Equal(Gold, after.Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            Assert.Same(after, shared.Sheet ?? shared.Build(Skins.Compact("Flat")));
            // the old sheet's tables are as they were
            Assert.Equal(wasText, before.Resolve(StyleParts.ListRow, StyleFlags.None).Text);
        }

        [Fact]
        public void ARulePutStraightInTheListAfterABuildIsSeenAtTheNextRead()
        {
            var rules = new AuthorRules();
            StyleSheet a = rules.Build(Skins.For("Glass"));
            rules.Rules.Add(s => s.Rule(StyleParts.ListRow).Text(Gold));
            Assert.Null(rules.Sheet);
            Assert.Equal(Gold, rules.Build(Skins.For("Glass")).Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            Assert.NotSame(a, rules.Sheet);
        }

        [Fact]
        public void RulesTravelWithACopyInAListOfTheirOwn()
        {
            var rules = new AuthorRules();
            rules.Rules.Add(s => s.Rule(StyleParts.ListRow).Text(Gold));
            StyleSheet own = rules.Build(Skins.For("Flat"));
            AuthorRules copy = rules.Copy();
            Assert.Null(copy.Sheet);
            Assert.Equal(Gold, copy.Build(Skins.For("ZTheme")).Resolve(StyleParts.ListRow, StyleFlags.None).Text);
            Assert.NotSame(own, copy.Sheet);
            // a rule added to the copy stays there
            copy.Add(s => s.Rule(StyleParts.ListRow, StyleFlags.On).Text(Green));
            Assert.Single(rules.Rules);
            Assert.Same(own, rules.Sheet);
            Assert.Equal(2, copy.Rules.Count);
        }

        [Fact]
        public void TwoThemesRulesNeverMeet()
        {
            var a = new AuthorRules();
            var b = new AuthorRules();
            a.Add(s => s.Rule(StyleParts.ListRow).Text(Gold));
            Assert.Empty(b.Rules);
            Assert.Equal(Skins.PaletteFor("Flat").Text, b.Build(Skins.For("Flat")).Resolve(StyleParts.ListRow, StyleFlags.None).Text);
        }

        [Fact]
        public void ANullRuleIsRefused()
        {
            Assert.Throws<ArgumentNullException>(() => new AuthorRules().Add(null));
        }

        [Fact]
        public void ALookupThroughTheKeptSheetAllocatesNothing()
        {
            var rules = new AuthorRules();
            rules.Rules.Add(s => s.Rule(StyleParts.ListRow, StyleFlags.On).Text(Gold));
            rules.Build(Skins.For("Flat")).Table(StyleParts.ListRow);
            float sum = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                // the paint path: the kept sheet (Styling.SheetOf's first read), the part's table, a look by its flags
                StyleSheet sheet = rules.Sheet ?? rules.Build(null);
                StyleTable t = sheet.Table(StyleParts.ListRow);
                for (int f = 0; f < StyleStates.Count; f++) sum += t[(StyleFlags)f].Text.R;
            });
            Assert.True(sum > 0);
        }
    }
}
