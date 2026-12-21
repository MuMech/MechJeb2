/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// <c>KodeKit/REFERENCE.md</c>, the contract between the models, the skins' rules and the agent bridge, built from the code: each
    /// model's slots, flags, agent kind and actions (from <see cref="PatternChecksTests.Samples"/>), each style part's flags in each
    /// skin, and the change sources and reasons. The checked-in file must be what the code builds.
    /// </summary>
    [Collection("SpecKinds")]
    public class ReferenceTests
    {
        private const string WriteVariable = "KODEKIT_WRITE_REFERENCE";

        private const string Command =
            WriteVariable + "=1 dotnet test MechJebLibTest/MechJebLibTest.csproj --filter FullyQualifiedName~KodeKitTests.ReferenceTests";

        private static string ReferencePath([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "MechJeb2.UI", "KodeKit", "REFERENCE.md"));

        [Fact]
        public void TheCheckedInReferenceIsWhatTheCodeBuilds()
        {
            string path = ReferencePath();
            if (!Directory.Exists(Path.GetDirectoryName(path))) return; // the sources are not next to this build
            string built = Build();
            if (Environment.GetEnvironmentVariable(WriteVariable) == "1") File.WriteAllText(path, built, new UTF8Encoding(false));
            string old = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : "";
            if (old == built) return;
            string[] a = old.Split('\n'), b = built.Split('\n');
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            Assert.Fail("MechJeb2.UI/KodeKit/REFERENCE.md is not what the code builds (first difference at line " + (i + 1) + ":\n  file:  " +
                        (i < a.Length ? a[i] : "<end>") + "\n  built: " + (i < b.Length ? b[i] : "<end>") + ").\nRegenerate it from the repository root:\n  " +
                        Command);
        }

        [Fact]
        public void TheReferenceIsTheSameOnEveryBuild() => Assert.Equal(Build(), Build());

        // ---- the builder ----

        private static string Esc(string s) => (s ?? "").Replace("|", "\\|");

        private static string Code(string s) => "`" + s + "`";

        private static string List<T>(IEnumerable<T> items) where T : struct, Enum
        {
            T[] all = items.Distinct().OrderBy(x => Convert.ToInt64(x)).ToArray();
            return all.Length == 0 ? "—" : string.Join(", ", all.Select(x => x.ToString()));
        }

        private static string Flags<T>(long bits) where T : struct, Enum =>
            List(Enum.GetValues(typeof(T)).Cast<T>().Where(f => Convert.ToInt64(f) != 0 && (bits & Convert.ToInt64(f)) == Convert.ToInt64(f)));

        private static string TypeName(Type t) => t.IsGenericTypeDefinition ? t.Name.Substring(0, t.Name.IndexOf('`')) + "<T>" : t.Name;

        // one slot of a model, everything the samples show of it
        private sealed class SlotFacts
        {
            public string Name;
            public bool Repeated, Focusable, Named;
            public readonly HashSet<PartRole> Roles = new HashSet<PartRole>();
            public readonly HashSet<PartKey> Keys = new HashSet<PartKey>();
            public readonly SortedSet<string> Styles = new SortedSet<string>(StringComparer.Ordinal);
            public long Flags;
        }

        private static readonly Regex Index = new Regex(@"\d+");

        // the slots of a model's samples: by its part props, or for a model that only describes itself, by its parts' names (an index made n)
        private static List<SlotFacts> Slots(IDescribeParts[] samples)
        {
            var slots = new List<SlotFacts>();
            SlotFacts Get(string name)
            {
                SlotFacts f = slots.FirstOrDefault(x => x.Name == name);
                if (f == null) slots.Add(f = new SlotFacts { Name = name });
                return f;
            }

            foreach (IDescribeParts m in samples)
            {
                if (m is IPartProps p)
                {
                    for (int s = 0; s < p.SlotCount; s++)
                    {
                        PartSlot slot = p.Slot(s);
                        SlotFacts f = Get(slot.Name);
                        f.Repeated |= slot.Repeated;
                        f.Focusable |= slot.Focusable;
                        f.Named |= slot.NameOf != null;
                        if (slot.RoleOf == null) f.Roles.Add(slot.Role);
                        if (slot.KeysOf == null) f.Keys.UnionWith(slot.Keys);
                        if (slot.Style != null) f.Styles.Add(slot.Style);
                        int n = p.ItemCount(s);
                        for (int i = 0; i < n; i++)
                        {
                            if (slot.RoleOf != null) f.Roles.Add(slot.RoleOf(i));
                            if (slot.KeysOf != null) f.Keys.UnionWith(slot.KeysOf(i));
                            f.Flags |= (long)p.Flags(s, i);
                        }
                    }
                    continue;
                }
                var parts = new List<PartDescription>();
                m.Describe(parts);
                foreach (PartDescription d in parts)
                {
                    string name = Index.Replace(d.Name, "n");
                    SlotFacts f = Get(name);
                    f.Repeated |= name != d.Name;
                    f.Focusable |= d.Focusable;
                    f.Roles.Add(d.Role);
                    f.Keys.UnionWith(d.Keys);
                    if (d.Style != null) f.Styles.Add(d.Style);
                    f.Flags |= (long)d.Flags;
                }
            }
            return slots;
        }

        // the agent surface of the samples, asked with no commit target: each kind with its actions
        private static List<string> Agent(IDescribeParts[] samples)
        {
            var seen = new List<string>();
            foreach (IDescribeParts m in samples)
            {
                if (!(m is IAgentControl a)) continue;
                var info = new ControlInfo();
                string line;
                try
                {
                    string kind = a.Kind(null);
                    a.Read(null, info);
                    string actions = info.Actions == null || info.Actions.Length == 0 ? "none" : string.Join(", ", info.Actions);
                    line = Code(kind ?? "(none)") + ": " + actions;
                }
                catch (Exception e)
                {
                    line = "needs a commit target (" + e.GetType().Name + " with none)";
                }
                if (!seen.Contains(line)) seen.Add(line);
            }
            return seen;
        }

        internal static string Build()
        {
            var sb = new StringBuilder();
            void L(string s = "") => sb.Append(s).Append('\n');

            Type[] models = PatternChecksTests.Samples.Keys.OrderBy(TypeName, StringComparer.Ordinal).ToArray();
            var painted = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);

            L("# KodeKit reference");
            L();
            L("<!-- Generated by MechJebLibTest/KodeKitTests/ReferenceTests.cs: do not edit by hand. -->");
            L();
            L("Built from the code by `ReferenceTests`, which fails when this file differs from what the code builds. To regenerate it, from the");
            L("repository root:");
            L();
            L("```");
            L(Command);
            L("```");
            L();
            L("It lists what the models, the skins' rules and the agent bridge share: each widget model's slots, flags and agent surface, each");
            L("style part's flags in each skin, and the change sources and reasons. How to use them is in [LAYOUTS](LAYOUTS.md) and");
            L("[PORTING](../PORTING.md).");
            L();
            L("## Models");
            L();
            L("Each widget model of `KodeKit.Headless`, read from the samples in `PatternChecksTests.Samples` (one or more instances per model, in");
            L("the states they are drawn in), so a slot whose count or look depends on the instance shows what the samples have.");
            L();
            L("- **Slot**: the part's name (`.n`: repeated, one part per item; *named*: the model names each part itself).");
            L("- **Role**, **Keys**: what a description reports (a mixed slot lists each role and key of its items).");
            L("- **Style part**: the `StyleParts` name KodeKit's widget paints the slot with (the skins' rules below).");
            L("- **Flags seen**: the `PartFlags` the samples' parts report (not every flag the model can report).");
            L("- **Agent**: the kind and actions the model declares through `IAgentControl`, asked with no commit target; a model on a");
            L("  target can answer otherwise (a choice on an arrow selector is a `cycle`).");
            L();
            foreach (Type t in models)
            {
                IDescribeParts[] samples = PatternChecksTests.Samples[t]();
                string name = TypeName(t);
                L("### " + name);
                L();
                L((typeof(IPartProps).IsAssignableFrom(t) ? "Part props (`IPartProps`)" : "Describes its parts (`IDescribeParts`), no part props") + "; " +
                  samples.Length + (samples.Length == 1 ? " sample." : " samples."));
                L();
                List<string> agent = Agent(samples);
                L(agent.Count == 0 ? "Agent: none (no `IAgentControl`)." : "Agent: " + string.Join("; ", agent) + ".");
                L();
                L("| Slot | Role | Focusable | Keys | Style part | Flags seen |");
                L("|---|---|---|---|---|---|");
                foreach (SlotFacts f in Slots(samples))
                {
                    string slot = Code(f.Name + (f.Repeated && !f.Named && !f.Name.Contains(".n") ? ".n" : "")) + (f.Named ? " *named*" : "");
                    string styles = f.Styles.Count == 0 ? "—" : string.Join(", ", f.Styles.Select(Code));
                    L("| " + slot + " | " + List(f.Roles) + " | " + (f.Focusable ? "yes" : "no") + " | " + List(f.Keys) + " | " + styles + " | " +
                      Flags<PartFlags>(f.Flags) + " |");
                    foreach (string s in f.Styles)
                    {
                        if (!painted.TryGetValue(s, out SortedSet<string> on)) painted[s] = on = new SortedSet<string>(StringComparer.Ordinal);
                        on.Add(name + "." + f.Name);
                    }
                }
                L();
            }

            string[] others = typeof(ChoiceModel).Assembly.GetTypes()
                .Where(t => t.Namespace == "KodeKit.Headless" && t.IsPublic && !t.IsInterface && typeof(IAgentControl).IsAssignableFrom(t) &&
                            !PatternChecksTests.Samples.ContainsKey(t))
                .Select(TypeName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            if (others.Length > 0)
            {
                L("Agent surfaces with no parts of their own (no sample): " + string.Join(", ", others.Select(Code)) + ".");
                L();
            }

            L("## Style parts");
            L();
            L("Each name of `StyleParts.All`, with the `StyleFlags` its rules use (a rule's needed and excluded flags, its own rules and those of");
            L("the part it refines) in each skin of `Headless.Skins`, and the model slots painted with it. Hover and Press are the pointer's;");
            L("the other flags come from the part's `PartFlags` (below). A theme's author rules (`Theme.Rules`) are not included.");
            L();
            var sheets = Skins.Names.Select(Skins.For).ToArray();
            var compact = Skins.Names.Select(Skins.Compact).ToArray();
            L("Skins: " + string.Join(", ", Skins.Names) + ". A part whose flags differ between skins names each skin in its cell.");
            L();
            L("| Part | Refines | Flags its rules use | Painted on |");
            L("|---|---|---|---|");
            foreach (string part in StyleParts.All.OrderBy(p => p, StringComparer.Ordinal))
            {
                int dot = part.LastIndexOf('.');
                string refines = dot > 0 ? Code(part.Substring(0, dot)) : "—";
                string[] per = sheets.Select(s => Flags<StyleFlags>(UsedFlags(s, part))).ToArray();
                string flags = per.Distinct().Count() == 1 ? per[0] : string.Join("; ", per.Select((f, i) => Skins.Names[i] + ": " + f));
                string on = painted.TryGetValue(part, out SortedSet<string> slots) ? string.Join(", ", slots) : "—";
                L("| " + Code(part) + " | " + refines + " | " + flags + " | " + on + " |");
            }
            L();
            bool same = Skins.Names.Select((n, i) => StyleParts.All.All(p => UsedFlags(sheets[i], p) == UsedFlags(compact[i], p))).All(x => x);
            L(same
                ? "Each skin's Compact sheet (`Skins.Compact`) uses the same flags as the skin."
                : "A Compact sheet (`Skins.Compact`) uses other flags than its skin.");
            L();
            string[] unknown = painted.Keys.Where(k => !StyleParts.All.Contains(k)).ToArray();
            if (unknown.Length > 0)
            {
                L("Style parts slots use that are not in `StyleParts.All`: " + string.Join(", ", unknown.Select(Code)) + ".");
                L();
            }

            L("### Part flags to style flags");
            L();
            L("`StyleStates.From`: the style flag a part's flag paints (a check box's part takes `StyleStates.FromCheck` instead). A view can");
            L("have `PartBinder` paint Expanded as another style flag (its `expandedAs`; the skins' rules use Highlighted for a part whose menu is open).");
            L();
            L("| PartFlags | StyleFlags | FromCheck |");
            L("|---|---|---|");
            foreach (PartFlags f in Enum.GetValues(typeof(PartFlags)).Cast<PartFlags>().Where(f => f != PartFlags.None))
                L("| " + f + " | " + Flags<StyleFlags>((long)StyleStates.From(f)) + " | " + Flags<StyleFlags>((long)StyleStates.FromCheck(f)) + " |");
            L();

            L("## Change sources and reasons");
            L();
            L("Every value change carries who asked (`ChangeSource`) and why (`ChangeReason`); what closes says why (`CloseReason`).");
            L();
            Enumerate<ChangeSource>(s => L(s));
            Enumerate<ChangeReason>(L);
            Enumerate<CloseReason>(L);
            return sb.ToString();
        }

        private static void Enumerate<T>(Action<string> l) where T : struct, Enum
        {
            l("- `" + typeof(T).Name + "`: " + string.Join(", ", Enum.GetValues(typeof(T)).Cast<T>().Select(v => v + " (" + Convert.ToInt64(v) + ")")) + ".");
        }

        // the flags the rules that apply to a part need or exclude
        private static long UsedFlags(StyleSheet s, string part)
        {
            long bits = 0;
            foreach (StyleRule r in s.Rules)
                if (r.AppliesTo(part))
                    bits |= (long)r.Need | (long)r.Not;
            return bits;
        }
    }
}
