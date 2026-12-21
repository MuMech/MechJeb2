/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>A theme's metric tokens (Theme.Metrics): the paddings and proportions that were literals in the factories.</summary>
    public class ThemeMetricsTests
    {
        private static FieldInfo[] Tokens => typeof(ThemeMetrics).GetFields(BindingFlags.Public | BindingFlags.Instance);

        // the values the factories had as literals before the tokens: every skin, Compact and scale must draw the same pixels
        [Fact]
        public void TheDefaultsAreTheLiteralsTheFactoriesHad()
        {
            ThemeMetrics m = ThemeMetrics.Default;
            Assert.Equal(new Insets(6, 6, 1, 1), m.ButtonPadding);    // KodeWindow.Button
            Assert.Equal(new Insets(9, 9, 1, 1), m.PillPadding);      // Segmented pills, Chips toggle groups, Chip (6 at the left with a dot)
            Assert.Equal(new Insets(1, 1, 2, 4), m.TabPadding);       // Segmented tabs
            Assert.Equal(14, m.TabGap);                               // the tabs' row spacing
            Assert.Equal(new Insets(6, 18, 1, 1), m.FieldPadding);    // ComboBox's button (RestRightPadding 18)
            Assert.Equal(new Insets(8, 8, 2, 2), m.ListRowPadding);   // KodeWindow.ListRow
            Assert.Equal(1.8f, m.SwitchAspect);
            Assert.Equal(2.7f, m.Switch3Aspect);
            Assert.Equal(0.7f, m.CaretScale);
            Assert.Equal(9, Tokens.Length); // a new token gets its line here
        }

        // a token added without a default would be 0 in every theme: a zero width, a zero caret
        [Fact]
        public void EveryTokenHasADefault()
        {
            object d = ThemeMetrics.Default;
            foreach (FieldInfo f in Tokens)
            {
                object zero = f.FieldType.IsValueType ? System.Activator.CreateInstance(f.FieldType) : null;
                Assert.False(Equals(f.GetValue(d), zero), f.Name + " has no default in ThemeMetrics.Default");
            }
        }

        // Compact tightens the window (Padding, Spacing, RowHeight), not the widgets: its tokens are its skin's, a mod's own included
        [Fact]
        public void CompactKeepsEveryToken()
        {
            ThemeMetrics own = ThemeMetrics.Default;
            own.PillPadding = new Insets(4, 4, 0, 0);
            own.CaretScale = 0.5f;
            foreach (ThemeMetrics from in new[] { ThemeMetrics.Default, own })
            {
                object c = ThemeMetrics.Compact(from);
                foreach (FieldInfo f in Tokens) Assert.Equal(f.GetValue(from), f.GetValue(c));
            }
        }

        [Fact]
        public void InsetsCompareByValue()
        {
            Assert.Equal(new Insets(1, 2, 3, 4), new Insets(1, 2, 3, 4));
            Assert.NotEqual(new Insets(1, 2, 3, 4), new Insets(1, 2, 4, 3));
            Assert.Equal("(1, 2, 3, 4)", new Insets(1, 2, 3, 4).ToString());
        }

        // Theme is Unity-side and can't be built here: its source shows that every factory gives each token a value (its own,
        // or the base theme's through Copy) and that a new Theme starts with the defaults
        [Fact]
        public void EveryThemeFactorySetsEveryToken()
        {
            string file = Path.Combine(KitFolder(), "Theme.cs");
            if (!File.Exists(file)) return; // the sources are not next to this build
            string src = File.ReadAllText(file);
            Assert.Contains("public Headless.ThemeMetrics Metrics = Headless.ThemeMetrics.Default;", src);
            // Copy and Compact clone the theme (Metrics, a struct, is copied); Compact sets its own
            Assert.Matches(@"Theme Copy\(string name\)\s*\{\s*var t = \(Theme\)MemberwiseClone\(\);", src);
            MatchCollection factories = Regex.Matches(src, @"public static Theme (\w+)\((.*?)\n        \}", RegexOptions.Singleline);
            string[] names = factories.Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            Assert.Equal(new[] { "KodeDefault", "KspStock", "Compact", "Classic", "Flat", "Glass", "ZTheme" }, names);
            foreach (Match m in factories)
            {
                string body = m.Groups[2].Value;
                bool own = body.Contains("Metrics = Headless.ThemeMetrics.");
                bool fromBase = Regex.IsMatch(body, @"from\.Copy\(");
                Assert.True(own || fromBase, "Theme." + m.Groups[1].Value + " sets no Metrics and copies no base theme");
            }
            Assert.Contains("t.Metrics = Headless.ThemeMetrics.Compact(from.Metrics);", src);
        }

        // the literals the tokens replaced don't come back in KodeKit's factories
        [Fact]
        public void TheFactoriesReadTheTokensNotTheLiterals()
        {
            string kit = KitFolder();
            if (!Directory.Exists(kit)) return;
            var old = new Regex(@"Padding\((6, 6, 1, 1|9, 9, 1, 1|1, 1, 2, 4|8, 8, 2, 2|6, RestRightPadding, 1, 1)\)|FontSize \* 0\.7f|h \* (1\.8f|2\.7f)|RestRightPadding = 18|Spacing\(14\)");
            string[] found = Directory.GetFiles(kit, "*.cs").SelectMany(f => File.ReadAllLines(f).Where(l => old.IsMatch(l))
                .Select(l => Path.GetFileName(f) + ": " + l.Trim())).ToArray();
            Assert.True(found.Length == 0, "literals the metric tokens replaced: " + string.Join("; ", found));
        }

        private static string KitFolder([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "MechJeb2.UI", "KodeKit"));
    }
}
