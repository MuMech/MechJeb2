/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// KodeKit's layering rules in the views (<c>MechJeb2.UI/src</c>) and KodeKit's Unity side, by scanning their sources, as
    /// <see cref="HeadlessConventionsTests"/> does for the headless folder. Each rule comes from the kodekit skill or PORTING; what
    /// stays is in the rule's allowlist with its reason (the paint rule: with the file's count of writes), and an entry that no longer
    /// matches fails too, so the list stays reviewed. The scans are narrow heuristics: a false positive goes in the allowlist with its
    /// reason, a real violation is fixed.
    /// </summary>
    public class ViewConventionsTests
    {
        private static string UiFolder([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "MechJeb2.UI"));

        // the scanned files, by their path under MechJeb2.UI: the views and KodeKit's Unity side (not Headless, not KodeUI)
        private static IEnumerable<(string rel, string[] lines)> Sources(bool viewsOnly = false)
        {
            string ui = UiFolder();
            if (!Directory.Exists(ui)) yield break; // the sources are not next to this build
            foreach (string file in Directory.GetFiles(ui, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, System.StringComparer.Ordinal))
            {
                string rel = file.Substring(ui.Length + 1).Replace('\\', '/');
                bool view = rel.StartsWith("src/");
                if (!view && (viewsOnly || !rel.StartsWith("KodeKit/") || rel.StartsWith("KodeKit/Headless/"))) continue;
                yield return (rel, File.ReadAllLines(file).Select(CodeOf).ToArray());
            }
        }

        // a line with its comment and its string literals' contents out (a "//" inside a string is kept as the string's)
        private static string CodeOf(string line)
        {
            var sb = new StringBuilder(line.Length);
            bool inString = false, verbatim = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inString)
                {
                    if (!verbatim && c == '\\') i++;
                    else if (c == '"')
                    {
                        if (verbatim && i + 1 < line.Length && line[i + 1] == '"') i++;
                        else
                        {
                            inString = false;
                            sb.Append('"');
                        }
                    }
                    continue;
                }
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') break;
                if (c == '\'' && i + 2 < line.Length)
                {
                    // a char literal: skip it ('"', '\'', 'x')
                    int end = line.IndexOf('\'', i + (line[i + 1] == '\\' ? 3 : 2));
                    if (end > i)
                    {
                        sb.Append("' '");
                        i = end;
                        continue;
                    }
                }
                if (c == '"')
                {
                    inString = true;
                    verbatim = i > 0 && line[i - 1] == '@';
                    sb.Append('"');
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        // what a rule found, against its allowlist (an entry's key: a file, or "file|text" for a rule that names the text)
        private static void Check(string rule, List<(string key, string where)> found, Dictionary<string, string> allowed)
        {
            string[] bad = found.Where(f => !allowed.ContainsKey(f.key)).Select(f => f.where).ToArray();
            string[] stale = allowed.Keys.Where(k => found.All(f => f.key != k)).OrderBy(k => k, System.StringComparer.Ordinal).ToArray();
            if (found.Count == 0 && !Directory.Exists(UiFolder())) return;
            Assert.True(bad.Length == 0 && stale.Length == 0,
                rule + "\n" + (bad.Length > 0 ? "not allowed (fix it, or add it to the allowlist with the reason):\n  " + string.Join("\n  ", bad) + "\n" : "") +
                (stale.Length > 0 ? "allowlist entries that match nothing any more (take them out):\n  " + string.Join("\n  ", stale) : ""));
        }

        // ---- 1. state paint belongs to the binder ----

        // SKILL "A new widget's state look is never painted in a closure or by a uGUI tint": a StyledPart with a rule in Headless.Skins
        // Graphic.color, Image.sprite, Selectable.colors and TMP's faceColor written (also *=, and in an object initialiser), a
        // CanvasRenderer's SetColor, uGUI's CrossFadeColor and CrossFadeAlpha
        private static readonly Regex Paint = new Regex(
            @"\.(color|sprite|colors|faceColor)\s*\*?=(?!=)|[{,]\s*(color|sprite|colors|faceColor)\s*=(?!=)|\bSetColor\s*\(|\bCrossFade(Color|Alpha)\s*\(");

        // by file, with the number of writes it has: a write that is no state look (a data colour, a theme colour, a sprite set at
        // build), and the binder itself. A file with one write more or fewer fails, so a new write is looked at
        // even in a listed file
        private static readonly Dictionary<string, (int count, string why)> PaintAllowed = new Dictionary<string, (int count, string why)>
        {
            // the views
            ["src/AscentClassicPathView.cs"]         = (2, "the path graph's line colours, set once at build (data)"),
            ["src/FlightRecorderGraphView.Ranges.cs"] = (1, "a range's name in its series colour (data), in the theme closure"),
            ["src/KodeHost.cs"]                      = (1, "the window background's theme tint, on a theme change"),
            ["src/KodeView.cs"]                      = (2, "the overlay window's background, set at build"),
            ["src/Map/MapIcons.cs"]                  = (2, "a map icon's stock sprite and its orbit's or point's colour (data)"),
            ["src/Map/MapLines.cs"]                  = (3, "Vectrosity's line colours in the map picture (data)"),
            ["src/Map/MapRender.cs"]                 = (2, "the sky's shader colour set for the map's render and put back after it"),
            ["src/MapWindowView.cs"]                 = (2, "the read-out over the map picture: white on a dark panel in every theme, as the picture under it"),
            ["src/MenuView.cs"]                      = (1, "the menu tab's arrows point the way the menu slides: an icon's content, not a state look"),
            ["src/PSGSolutionGraphView.cs"]          = (5, "the solution graph's phase and stage colours (data)"),
            ["src/ResizeGrip.cs"]                    = (2, "the grip's sprite at build and its theme colour"),
            ["src/SmartASSView.cs"]                  = (1, "a marker icon's colour, fixed per marker at build"),
            // KodeKit's Unity side
            ["KodeKit/StyledPart.cs"]                = (9, "the binder itself: a styled part writes its look"),
            ["KodeKit/InstantTint.cs"]               = (4, "the binder's tint: the ColorBlock it paints from"),
            ["KodeKit/Theme.cs"]                     = (3, "the theme applies its button and text looks"),
            ["KodeKit/Breadcrumb.cs"]                = (1, "the separator's theme colour, in the theme closure"),
            ["KodeKit/ComboBox.cs"]                  = (7, "the caret and tick sprites at build, an entry's colour dot (data), the hint's dim text, the blocker's clear fill"),
            ["KodeKit/CommandPalette.cs"]            = (3, "the blocker's shade, the hint's dim text, the status line's tone"),
            ["KodeKit/Dialog.cs"]                    = (1, "the modal blocker's shade"),
            ["KodeKit/GraphReadout.cs"]              = (1, "the read-out cursor's colour"),
            ["KodeKit/Graphs.cs"]                    = (13, "the graphs' series, axes, outline and selection colours (data and setup)"),
            ["KodeKit/HoverCard.cs"]                 = (1, "a row's colour swatch (data)"),
            ["KodeKit/InlineEdit.cs"]                = (2, "the hit area's clear fill and the read-out rule's theme colour (the text's is the skin's field-text.inline)"),
            ["KodeKit/KodeWindow.Attention.cs"]      = (4, "the attention frame and dot in the theme's caution colour (shown or hidden, not recoloured)"),
            ["KodeKit/KodeWindow.Feedback.cs"]       = (6, "the swatch, spinner and pip sprites at build; the jump chevron's theme colour"),
            ["KodeKit/KodeWindow.Layouts.cs"]        = (8, "knob sprites, a rule's theme colour, a gauge's track, fill, marks and rating colour"),
            ["KodeKit/KodeWindow.MenuWidgets.cs"]    = (1, "the click blocker's clear fill"),
            ["KodeKit/KodeWindow.Numbers.cs"]        = (4, "the range slider's blocker, thumb sprites, and track and fill theme colours"),
            ["KodeKit/KodeWindow.cs"] =
                (15, "the click flash animation, slider, scroll bar and list theme colours, a list row's bar and separators, a title icon"),
            ["KodeKit/ListDrag.cs"]                  = (2, "the drop indicator's accent and the drag ghost's fill"),
            ["KodeKit/MenuPopup.cs"]                 = (2, "the popup panel's fill and the submenu arrow's theme colour"),
            ["KodeKit/NodeCanvas.cs"]                = (3, "the remove cross's sprite; a link's line copies its carrier's colour, which the binder paints"),
            ["KodeKit/TableGrid.cs"]                 = (3, "the sort mark's theme colour and its arrow (content), the clear cell fill"),
            ["KodeKit/Timeline.cs"]                  = (14, "the timeline's items, lanes, now line and selection (data drawing; an item past now fades)"),
            ["KodeKit/Toasts.cs"]                    = (3, "a toast's severity strip (a tone), the close cross's sprite and dim colour"),
            ["KodeKit/TreeList.cs"]                  = (3, "the chevron and tick sprites at build, the chevron's theme header colour"),
            ["KodeKit/VirtualList.cs"]               = (2, "the scroll bar's theme colours")
        };

        [Fact]
        public void NoViewPaintsAStateLookByHand()
        {
            var found = new SortedDictionary<string, List<string>>(System.StringComparer.Ordinal);
            foreach ((string rel, string[] lines) in Sources())
                for (int i = 0; i < lines.Length; i++)
                    if (Paint.IsMatch(lines[i]))
                    {
                        if (!found.TryGetValue(rel, out List<string> at)) found[rel] = at = new List<string>();
                        at.Add(rel + ":" + (i + 1) + ": " + lines[i].Trim());
                    }
            if (found.Count == 0 && !Directory.Exists(UiFolder())) return;
            var wrong = new List<string>();
            foreach (KeyValuePair<string, List<string>> f in found)
            {
                int expected = PaintAllowed.TryGetValue(f.Key, out (int count, string why) a) ? a.count : 0;
                if (f.Value.Count != expected)
                    wrong.Add(f.Key + ": " + f.Value.Count + " writes, the list says " + expected + "\n    " + string.Join("\n    ", f.Value));
            }
            foreach (string gone in PaintAllowed.Keys.Where(k => !found.ContainsKey(k)).OrderBy(k => k, System.StringComparer.Ordinal))
                wrong.Add(gone + ": 0 writes, the list says " + PaintAllowed[gone].count);
            Assert.True(wrong.Count == 0,
                "A view or a KodeKit widget writes Graphic.color, Image.sprite, Selectable.colors, TMP's faceColor, a CanvasRenderer's colour or a " +
                "CrossFade (state paint is the binder's: a StyledPart with its rules in Headless.Skins). Fix a new write, or check it is no " +
                "state look and update the file's count (and its reason):\n" + string.Join("\n", wrong));
        }

        // ---- 2. keys go through a keyboard scope or a field ----

        // SKILL "No Input.GetKey* in a view or a widget, no control lock taken by hand": a KeyboardScope, or the focused field's Route
        private static readonly Regex GetKey = new Regex(@"\bInput\.GetKey(Down|Up)?\s*\(");

        // by file, with the number of lines that read a key: the scope and the fields themselves, and a modifier's state read beside a
        // key one of them delivered. A file with one line more or fewer fails, so a new read is looked at even in a listed file
        private static readonly Dictionary<string, (int count, string why)> GetKeyAllowed = new Dictionary<string, (int count, string why)>
        {
            ["KodeKit/KeyboardScope.cs"]           = (25, "the keyboard scope itself: it reads the keys it delivers"),
            ["KodeKit/EditField.cs"]               = (2, "a text field's own keys (Ctrl or Cmd with Enter), read only while the field has the keyboard"),
            ["KodeKit/Dialog.cs"]                  = (2, "Shift held beside the Tab its scope or its field's route delivered (Tab backwards)"),
            ["KodeKit/KodeWindow.InputHistory.cs"] = (2, "the modifiers that keep Up or Down, routed by the field's scope, from walking the history"),
            ["KodeKit/KodeWindow.Layouts.cs"]      = (4, "Modifiers: the modifiers held for a stepper's step size (StepperModel decides), no key acted on"),
            ["KodeKit/Shortcuts.cs"]               = (4, "the opt-in shortcut layer: ShortcutMap's key reader and the capture of a key the player binds")
        };

        [Fact]
        public void NoKeyIsReadOutsideAKeyboardScopeOrAField()
        {
            var found = new SortedDictionary<string, List<string>>(System.StringComparer.Ordinal);
            foreach ((string rel, string[] lines) in Sources())
                for (int i = 0; i < lines.Length; i++)
                    if (GetKey.IsMatch(lines[i]))
                    {
                        if (!found.TryGetValue(rel, out List<string> at)) found[rel] = at = new List<string>();
                        at.Add(rel + ":" + (i + 1) + ": " + lines[i].Trim());
                    }
            var wrong = new List<string>();
            foreach (KeyValuePair<string, List<string>> f in found)
            {
                int expected = GetKeyAllowed.TryGetValue(f.Key, out (int count, string why) a) ? a.count : 0;
                if (f.Value.Count != expected)
                    wrong.Add(f.Key + ": " + f.Value.Count + " lines, the list says " + expected + "\n    " + string.Join("\n    ", f.Value));
            }
            foreach (string gone in GetKeyAllowed.Keys.Where(k => !found.ContainsKey(k)).OrderBy(k => k, System.StringComparer.Ordinal))
                wrong.Add(gone + ": 0 lines, the list says " + GetKeyAllowed[gone].count);
            Assert.True(wrong.Count == 0,
                "Input.GetKey* outside KeyboardScope and the fields (SKILL: a KeyboardScope, or the focused field's Route). Fix a new read, " +
                "or check it reads only a modifier beside a key a scope or a field delivered and update the file's count (and its reason):\n" +
                string.Join("\n", wrong));
        }

        // The scans here, in HeadlessConventionsTests and in ReferenceTests find the sources from this file's path and pass with nothing
        // read when they are not there: this one fails then, so a build that moves the sources can't turn them all green.
        [Fact]
        public void TheScannedSourcesAreFound()
        {
            string ui = UiFolder();
            Assert.True(Directory.Exists(ui), "MechJeb2.UI is not found at " + ui + " (the convention tests read it from this file's path)");
            Assert.True(Sources(true).Count() > 50, "fewer than 50 views found under " + Path.Combine(ui, "src"));
            Assert.True(Sources().Count(s => s.rel.StartsWith("KodeKit/")) > 50, "fewer than 50 KodeKit sources found under " + Path.Combine(ui, "KodeKit"));
            Assert.True(Directory.GetFiles(Path.Combine(ui, "KodeKit", "Headless"), "*.cs").Length > 50, "the Headless folder is nearly empty");
            Assert.True(File.Exists(Path.Combine(ui, "KodeKit", "REFERENCE.md")), "KodeKit/REFERENCE.md is not found");
        }

        // ---- 3. no uGUI selection on a click ----

        // LAYOUTS, Conventions: "Every such widget goes through KodeWindow.NoSelect" (a button, toggle, switch, slider or scrollbar); text
        // fields keep uGUI's selection. A Selectable made here must reach NoSelect (or navigation None) within the next lines.
        private static readonly Regex MakesSelectable = new Regex(
            @"\.Add<(UIButton|UIToggle|UIScrollbar)>\s*\(|AddComponent<(UnityEngine\.UI\.)?(Button|Toggle|Slider|Scrollbar|Selectable|Dropdown|TMP_Dropdown)>\s*\(|" +
            @"typeof\((UnityEngine\.UI\.)?(Button|Toggle|Slider|Scrollbar|Dropdown)\)|DefaultControls\.Create(Button|Toggle|Slider|Scrollbar|Dropdown)\s*\(");

        private static readonly Regex Unselected = new Regex(@"\bNoSelect\s*\(|Navigation\.Mode\.None");

        private const int NoSelectWithin = 25;

        // by file (none: every Selectable made here takes NoSelect)
        private static readonly Dictionary<string, string> NoSelectAllowed = new Dictionary<string, string>();

        [Fact]
        public void EverySelectableAFactoryMakesTakesNoSelect()
        {
            var found = new List<(string, string)>();
            foreach ((string rel, string[] lines) in Sources())
                for (int i = 0; i < lines.Length; i++)
                {
                    if (!MakesSelectable.IsMatch(lines[i])) continue;
                    bool unselected = false;
                    for (int k = i; k < lines.Length && k <= i + NoSelectWithin && !unselected; k++) unselected = Unselected.IsMatch(lines[k]);
                    if (!unselected) found.Add((rel, rel + ":" + (i + 1) + ": " + lines[i].Trim()));
                }
            Check("A Selectable made without KodeWindow.NoSelect within " + NoSelectWithin + " lines (a click would leave a uGUI selection that " +
                  "Enter or Space clicks again).", found, NoSelectAllowed);
        }

        // ---- 4. a view's getter reads the module, it doesn't reach through it ----

        // SKILL "A view holds no logic on module or game state" (SKILL:61): a getter lambda that reads a chain of three members or more
        // past a field or local (core.Target.Orbit.ApA) often combines or digs where an internal member on the module should answer. A
        // narrow heuristic: the views only, `() =>` lambdas with an expression body (on its line or the next), chains not ending in a call.
        private static readonly Regex Getter = new Regex(@"(?<![\w\]>)])\(\)\s*=>(?!\s*\{)(?<body>[^;{]*)");

        // a name and three members or more, null-conditional or not (Core.vessel?.mainBody.atmosphere), not ending in a call; the key
        // drops the '?'
        private static readonly Regex Chain = new Regex(@"(?<![\w.?])(?>[A-Za-z_]\w*(?:\??\.[A-Za-z_]\w*){3,})(?!\s*[\(\w])");

        // by "file|chain": a plain field path (a null guard at most), and a chain that is no module's
        private static readonly Dictionary<string, string> ChainAllowed = new Dictionary<string, string>
        {
            ["src/AttitudeControllerPanels.cs|p.C.KWlimit.Val"] = "a plain field path: the controller's setting, behind a null guard",
            ["src/CustomInfoWindowView.cs|w.Behaviour.Theme.Padding"] = "not a module: the window's theme padding, read at build",
            ["src/CustomWindowEditorView.cs|ed.editedWindow.items.Count"] = "a plain field path: the edited window's item count, behind a null guard",
            ["src/NodeEditorView.cs|ed.Vessel.patchedConicRenderer.relativityMode"] = "a plain field path: the game's relativity mode, read and written as is",
            ["src/KodeView.cs|KodeKit.Agent.AgentServer.ServesPages"] = "not a chain: a static property named with its namespace",
            ["src/MenuView.cs|KodeKit.Agent.AgentServer.ServesPages"] = "not a chain: a static property named with its namespace",
            ["src/UtilitiesView.cs|Core.Staging.Rules.AutostageLimit"] = "a plain field path: the autostage limit, read into the memo's key (the status comes from the module)"
        };

        [Fact]
        public void NoViewGetterReachesThroughTheModule()
        {
            var found = new List<(string, string)>();
            foreach ((string rel, string[] lines) in Sources(true))
                for (int i = 0; i < lines.Length; i++)
                    foreach (Match g in Getter.Matches(lines[i]))
                    {
                        string body = g.Groups["body"].Value;
                        if (body.Trim().Length == 0 && i + 1 < lines.Length)
                        {
                            string next = lines[i + 1];
                            int end = next.IndexOfAny(new[] { ';', '{' });
                            body = end < 0 ? next : next.Substring(0, end);
                        }
                        foreach (Match c in Chain.Matches(body))
                            found.Add((rel + "|" + c.Value.Replace("?", ""), rel + ":" + (i + 1) + ": " + c.Value + "   in   " + lines[i].Trim()));
                    }
            Check("A view's getter lambda reads a member chain of three or more (SKILL: an internal member on the module, which the view reads).",
                found, ChainAllowed);
        }
    }
}
