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
    /// at the next read too (the count changed), but a live theme should take it through <see cref="Add"/>, which its theme follows
    /// with a restyle.</item>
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

        public AuthorRules() => rules = new List<Action<StyleSheet>>();

        AuthorRules(List<Action<StyleSheet>> from) => rules = new List<Action<StyleSheet>>(from);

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
            StyleLayer was = library.Layer;
            library.Layer = StyleLayer.Theme;
            try
            {
                for (int i = 0; i < rules.Count; i++) rules[i](library);
            }
            finally
            {
                library.Layer = was;
            }
            sheet = library;
            builtWith = rules.Count;
            return library;
        }

        /// <summary>Adds <paramref name="rule"/> and drops the sheet: the next <see cref="Build"/> makes it again.</summary>
        public void Add(Action<StyleSheet> rule)
        {
            rules.Add(rule ?? throw new ArgumentNullException(nameof(rule)));
            sheet = null;
            Version++;
        }

        /// <summary>The same rules in a list of their own, and no sheet (a skin made from a theme).</summary>
        public AuthorRules Copy() => new AuthorRules(rules);
    }
}
