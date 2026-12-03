/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Globalization;

namespace MechJebLib.Staging
{
    /// <summary>What kind of part a payload fairing candidate is.</summary>
    public enum FairingKind
    {
        /// <summary>A stock-style fairing base (ModuleProceduralFairing): staging it jettisons its panels and keeps the base.</summary>
        Stock,

        /// <summary>A Procedural Fairings side (ProceduralFairingDecoupler) hanging from a ProceduralFairingBase.</summary>
        Procedural,

        /// <summary>
        ///     A decoupler that says it is a fairing (its name, title or tags): an RSB payload fairing half, an RN or a Tundra
        ///     fairing, or an adapter named a fairing.
        /// </summary>
        Decoupler,

        /// <summary>
        ///     A decoupler that releases only itself and says nothing of a fairing: a mod's shroud halves, or a decoupler left with
        ///     nothing on it. Offered for the player to pick, never guessed.
        /// </summary>
        PlainDecoupler
    }

    /// <summary>One part of the vessel that could be a payload fairing, as the staging controller found it.</summary>
    public readonly struct FairingCandidate
    {
        /// <summary>The part's key in the player's choice (<see cref="PayloadFairings.Key" />).</summary>
        public readonly string Key;

        /// <summary>The craftID of the part it hangs from, 0 for none.</summary>
        public readonly uint ParentId;

        /// <summary>The part's name (AvailablePart.name).</summary>
        public readonly string PartName;

        /// <summary>The stage that fires it (Part.inverseStage).</summary>
        public readonly int Stage;

        public readonly FairingKind Kind;

        /// <summary>
        ///     Used as an interstage: a stock fairing that isn't closed with a nose (its top closes onto a part above it, or it is
        ///     left open), a Procedural Fairings side whose base isn't in Payload mode (or has no base), a decoupler that carries
        ///     other parts away with it (a fairing adapter, or a stack decoupler in a rocket built from the top down).
        /// </summary>
        public readonly bool Interstage;

        public FairingCandidate(string key, uint parentId, string partName, int stage, FairingKind kind, bool interstage)
        {
            Key        = key;
            ParentId   = parentId;
            PartName   = partName;
            Stage      = stage;
            Kind       = kind;
            Interstage = interstage;
        }
    }

    /// <summary>
    ///     Which parts of a rocket are its payload fairings, whose staging waits for the fairing conditions (dynamic pressure,
    ///     altitude, aerothermal flux).
    ///     <list type="bullet">
    ///         <item>MechJeb guesses every fairing that isn't an interstage: a stock fairing closed with a nose, a Procedural Fairings side on a Payload base, a decoupler named a fairing that carries no other part.</item>
    ///         <item>A decoupler is offered when it is not omni, releases itself and is no fairing base, and it carries nothing or says "fairing" or "PLF" in its name, title or tags. Only one that says so is guessed.</item>
    ///         <item>A decoupler that carries other parts is offered (when named a fairing) but not guessed: in a rocket built from the top down, a stack decoupler or a fairing adapter releases itself with the stack below it.</item>
    ///         <item>The parts of one fairing (its halves, a base's sides) are one choice: same parent, same part, same stage, and alike (kind, interstage).</item>
    ///     </list>
    /// </summary>
    public static class PayloadFairings
    {
        /// <summary>
        ///     Whether MechJeb takes a part for a payload fairing when the player hasn't chosen: any that isn't an interstage, but
        ///     a decoupler that says nothing of a fairing.
        /// </summary>
        public static bool Guess(FairingKind kind, bool interstage) => kind != FairingKind.PlainDecoupler && !interstage;

        /// <summary>
        ///     Whether staging the part can drop other parts with it: a decoupler that carries other parts. A stock fairing keeps its
        ///     base and a Procedural Fairings side releases itself alone, so neither does. A stage with such a part is never
        ///     forced as a payload fairing stage, which could split the stack in a coast.
        /// </summary>
        public static bool DropsOtherParts(FairingKind kind, bool interstage) =>
            (kind == FairingKind.Decoupler || kind == FairingKind.PlainDecoupler) && interstage;

        /// <summary>
        ///     Whether a part calls itself a fairing: "fairing" or "plf" in its name, title or tags, in any case. The tags count:
        ///     Realism Overhaul retitles most RealScaleBoosters payload fairings without the word, and keeps it in their tags.
        /// </summary>
        public static bool NamesAFairing(string? name, string? title, string? tags) =>
            Mentions(name) || Mentions(title) || Mentions(tags);

        private static bool Mentions(string? s) =>
            s != null && (s.IndexOf("fairing", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("plf", StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>
        ///     Whether a decoupler could be a payload fairing panel, and its kind: one that says it is a fairing is
        ///     <see cref="FairingKind.Decoupler" />, one that carries nothing is <see cref="FairingKind.PlainDecoupler" />. A panel
        ///     releases itself from the part it hangs from; a Procedural Fairings base releases the part above it, and an omni
        ///     decoupler is a separator. A plain decoupler that carries parts is a stack or radial decoupler, which isn't offered.
        /// </summary>
        public static bool DecouplerCandidate(bool omni, bool releasesItself, bool isFairingBase, bool carriesParts, string? name, string? title,
            string? tags, out FairingKind kind)
        {
            kind = FairingKind.Decoupler;
            if (omni || !releasesItself || isFairingBase)
                return false;
            if (NamesAFairing(name, title, tags))
                return true;

            kind = FairingKind.PlainDecoupler;
            return !carriesParts;
        }

        /// <summary>
        ///     A part's key: its craftID, which every launch of a craft keeps (the persistentId changes when another vessel already
        ///     has it), and its name, so that a craftID from another design under the same vessel name takes nothing.
        /// </summary>
        public static string Key(uint craftID, string partName) => craftID.ToString(CultureInfo.InvariantCulture) + ":" + partName;

        /// <summary>
        ///     The rows the player chooses from: the candidates with the same parent, part and stage, of the same kind and alike as
        ///     interstages, are one row, in the order the stages fire (the highest stage first), then in the order given. A half
        ///     that carries parts is a row of its own, so that a row's guess and what it drops don't hang on which half came first.
        /// </summary>
        public static List<List<int>> Group(IReadOnlyList<FairingCandidate> candidates)
        {
            var groups = new List<List<int>>();

            for (int i = 0; i < candidates.Count; i++)
            {
                FairingCandidate c     = candidates[i];
                List<int>?       group = null;

                foreach (List<int> g in groups)
                {
                    FairingCandidate first = candidates[g[0]];
                    if (first.ParentId == c.ParentId && first.Stage == c.Stage && first.Kind == c.Kind && first.Interstage == c.Interstage &&
                        string.Equals(first.PartName, c.PartName, StringComparison.Ordinal))
                    {
                        group = g;
                        break;
                    }
                }

                if (group == null)
                {
                    group = new List<int>();
                    groups.Add(group);
                }

                group.Add(i);
            }

            // stable: List.Sort isn't, so the first index breaks ties
            groups.Sort((a, b) =>
            {
                int byStage = candidates[b[0]].Stage.CompareTo(candidates[a[0]].Stage);
                return byStage != 0 ? byStage : a[0].CompareTo(b[0]);
            });

            return groups;
        }

        /// <summary>One saved decision: the part's key and whether it is a payload fairing.</summary>
        public static string FormatEntry(string key, bool chosen) => key + "," + (chosen ? "True" : "False");

        /// <summary>Reads a saved decision; false for a line that isn't one.</summary>
        public static bool TryParseEntry(string? entry, out string key, out bool chosen)
        {
            key    = string.Empty;
            chosen = false;
            if (entry == null)
                return false;

            int comma = entry.LastIndexOf(',');
            if (comma <= 0 || !bool.TryParse(entry.Substring(comma + 1).Trim(), out chosen))
                return false;

            key = entry.Substring(0, comma).Trim();
            return key.Length > 0;
        }
    }

    /// <summary>
    ///     The player's decisions about the payload fairings of one rocket, over MechJeb's guess.
    ///     <list type="bullet">
    ///         <item>A part the player decided on keeps that decision; any other part is guessed (<see cref="PayloadFairings.Guess" />).</item>
    ///         <item>Decisions stay when their parts leave the vessel: a jettisoned fairing's decision is still saved for the next launch of the rocket.</item>
    ///         <item>Clear forgets every decision, and every part is guessed again.</item>
    ///     </list>
    /// </summary>
    public sealed class PayloadFairingChoice
    {
        private readonly Dictionary<string, bool> _decisions = new Dictionary<string, bool>();

        /// <summary>How many parts the player decided on.</summary>
        public int Count => _decisions.Count;

        /// <summary>Whether the part is a payload fairing: the player's decision, else the guess.</summary>
        public bool IsChosen(string key, FairingKind kind, bool interstage) =>
            _decisions.TryGetValue(key, out bool chosen) ? chosen : PayloadFairings.Guess(kind, interstage);

        /// <summary>
        ///     Whether the parts of one fairing are a payload fairing: the decision on the first of them the player decided on, else
        ///     the guess. A part the editor added to a decided fairing (a symmetry changed) takes its siblings' decision.
        /// </summary>
        public bool IsChosen(IReadOnlyList<string> keys, FairingKind kind, bool interstage)
        {
            // by index: a view asks every frame, and an interface's enumerator is boxed
            for (int i = 0; i < keys.Count; i++)
                if (_decisions.TryGetValue(keys[i], out bool chosen))
                    return chosen;
            return PayloadFairings.Guess(kind, interstage);
        }

        /// <summary>Whether the player decided on the part.</summary>
        public bool HasDecision(string key) => _decisions.ContainsKey(key);

        /// <summary>The player's decision on a part.</summary>
        public void Choose(string key, bool chosen) => _decisions[key] = chosen;

        /// <summary>Forgets every decision: each part is guessed again.</summary>
        public void Clear() => _decisions.Clear();

        /// <summary>The decisions to save, ordered by key so that a file only changes when they do.</summary>
        public List<string> Entries()
        {
            var keys = new List<string>(_decisions.Keys);
            keys.Sort(StringComparer.Ordinal);
            var entries = new List<string>(keys.Count);
            foreach (string key in keys)
                entries.Add(PayloadFairings.FormatEntry(key, _decisions[key]));
            return entries;
        }

        /// <summary>Replaces the decisions with saved ones; a line that isn't one is skipped.</summary>
        public void Load(IEnumerable<string> entries)
        {
            _decisions.Clear();
            foreach (string entry in entries)
                if (PayloadFairings.TryParseEntry(entry, out string key, out bool chosen))
                    _decisions[key] = chosen;
        }
    }
}
