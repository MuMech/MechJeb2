#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// A theme's own rules over its skin's (the author layer, KodeKit's <c>Theme.Rules</c>), and the sheet built from both, without
    /// Unity.
    /// <list type="bullet">
    /// <item>Each rule is a function that adds rules to a sheet. <see cref="Build"/> runs them, in their order, on the library's
    /// sheet (<see cref="Skins.Build"/>) after its own rules, with the sheet's <see cref="StyleSheet.Layer"/> set to
    /// <see cref="StyleLayer.Theme"/>: of two rules equally specific, the theme's wins.</item>
    /// <item>The sheet is built once and kept (<see cref="Sheet"/>). <see cref="Add"/> drops it, so the next <see cref="Build"/>
    /// makes it again with the new rule; nothing else drops it. A rule put straight into <see cref="Rules"/> after a build is seen
    /// at the next read when the count changed; a live theme takes rules through <see cref="Add"/> and <see cref="Remove"/>, which its
    /// theme follows with a restyle.</item>
    /// <item>A Compact copy of a theme shares this object (the same look at another spacing), so a rule added to either reaches both;
    /// a skin made from a theme takes a <see cref="Copy"/> (the same rules, its own sheet).</item>
    /// <item>Nothing here is static: each copy of KodeKit, and each theme, has its own rules.</item>
    /// </list>
    /// </summary>
    [NotAWidget("data: a theme's author rules and the sheet built with them")]
    public sealed class AuthorRules
    {
        readonly List<Action<StyleSheet>> rules;
        StyleSheet sheet;
        int builtWith;
        bool building;

        // told of a rule that threw while the sheet was built (the rule, or null for rules added during the build, and the exception);
        // the rule is then dropped and the sheet built with the others. A theme logs it.
        readonly Action<Action<StyleSheet>, Exception> failed;

        /// <param name="failed">Told of a rule that threw while the sheet was built, and was dropped (the rule, or null for rules a rule
        /// added during the build, and the exception); a theme logs it.</param>
        public AuthorRules(Action<Action<StyleSheet>, Exception> failed = null)
        {
            rules = new List<Action<StyleSheet>>();
            this.failed = failed;
        }

        AuthorRules(List<Action<StyleSheet>> from, Action<Action<StyleSheet>, Exception> failed)
        {
            rules = new List<Action<StyleSheet>>(from);
            this.failed = failed;
        }

        /// <summary>The rules, run in this order after the library's. Fill it before the theme is first used; on a live theme use <see cref="Add"/>.</summary>
        public List<Action<StyleSheet>> Rules => rules;

        /// <summary>Moves at each <see cref="Add"/>.</summary>
        public int Version { get; private set; }

        /// <summary>The sheet built with the rules there are now, or null when there is none yet or a rule came since.</summary>
        public StyleSheet Sheet => sheet != null && builtWith == rules.Count ? sheet : null;

        /// <summary>
        /// <see cref="Sheet"/> when there is one; else the rules run on <paramref name="library"/> (a new sheet holding the skin's
        /// rules only, which then takes no more), kept and returned.
        /// </summary>
        public StyleSheet Build(StyleSheet library)
        {
            StyleSheet built = Sheet;
            if (built != null) return built;
            if (library == null) throw new ArgumentNullException(nameof(library));
            // a rule runs while the sheet is built: one that throws is dropped (a bad rule from another mod mustn't stop every restyle
            // that follows), and one that adds a rule (Add, or straight into Rules) is refused, since that would build again and again
            if (building) throw new InvalidOperationException("a style rule can't add a rule or read the theme's sheet while the sheet is built");
            int count = rules.Count;
            StyleLayer was = library.Layer;
            library.Layer = StyleLayer.Theme;
            building = true;
            try
            {
                for (int i = 0; i < count && i < rules.Count; i++)
                {
                    Action<StyleSheet> rule = rules[i];
                    try
                    {
                        rule(library);
                    }
                    catch (Exception e)
                    {
                        rules.RemoveAt(i--);
                        count--;
                        failed?.Invoke(rule, e);
                    }
                }
                if (rules.Count > count)
                {
                    rules.RemoveRange(count, rules.Count - count);
                    failed?.Invoke(null, new InvalidOperationException("a style rule added rules to its theme while the sheet was built: they were dropped"));
                }
            }
            finally
            {
                building = false;
                library.Layer = was;
            }
            sheet = library;
            builtWith = rules.Count;
            return library;
        }

        /// <summary>Adds <paramref name="rule"/> and drops the sheet: the next <see cref="Build"/> makes it again.</summary>
        public void Add(Action<StyleSheet> rule)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (building) throw new InvalidOperationException("a style rule can't add a rule while the sheet is built");
            rules.Add(rule);
            sheet = null;
            Version++;
        }

        /// <summary>Takes <paramref name="rule"/> out and drops the sheet; false when it wasn't there.</summary>
        public bool Remove(Action<StyleSheet> rule)
        {
            if (building) throw new InvalidOperationException("a style rule can't remove a rule while the sheet is built");
            if (!rules.Remove(rule)) return false;
            sheet = null;
            Version++;
            return true;
        }

        /// <summary>The same rules in a list of their own, and no sheet (a skin made from a theme).</summary>
        public AuthorRules Copy() => new AuthorRules(rules, failed);
    }
}
