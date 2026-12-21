using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using TMPro;
using UnityEngine;
using LayoutElement = UnityEngine.UI.LayoutElement;

namespace MuMech.UI
{
    /// <summary>
    /// The Keyboard shortcuts window (<see cref="MechJebModuleShortcutsWindow"/>): every action a key can be bound to, grouped (the
    /// flight commands by autopilot, then the windows), each on a row with its key and an options button.
    /// <list type="bullet">
    /// <item>A search field (an action's name, its English name, or its key) and a "Bound only" switch filter the rows; a group with no
    /// row left is hidden.</item>
    /// <item>The key's button starts a capture (the next key, with Shift, Ctrl or Left Alt held; Escape or a click cancels), as the
    /// Settings row did; a refused key and a binding KSP's keys now collide with are said on a line under the row.</item>
    /// <item>The options button opens a popover: the key with Change and Clear, "Press twice to run" for a command that may ask for it,
    /// "Repeat while held" for a repeatable one, and why the command can't run now.</item>
    /// <item>Built again only when the actions change (a window added or renamed); a binding made, changed or cleared shows live, so an
    /// open popover stays open while its switches are used. The texts are made once per binding version: a frame allocates nothing.</item>
    /// <item>A binding whose window is gone keeps its row, under "Missing windows", with its Clear.</item>
    /// </list>
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleShortcutsWindow), Headless = true)]
    public class ShortcutsView : KodeView
    {
        public ShortcutsView(MechJebModuleShortcutsWindow window) : base(window) { }

        protected override float MinWidth => 360;

        // the list's height at scale 1: the window fits a 1080-line screen at scale 1.5
        const float ListHeight = 380;

        static ShortcutMap Map => Shortcuts.Map;

        // static: a rebuild makes a new view, and the filter and the last capture must survive it (there is one such window)
        static string query = "";
        static bool boundOnly;
        static string captureFor;

        int builtActions = -1;

        protected override void BeforeSync()
        {
            if (builtActions >= 0 && Shortcuts.Actions.Version != builtActions) RebuildRequested = true;
        }

        // the filter's version: rows test themselves again only when it, or a binding, changed
        static int filterVersion;

        protected override void BuildContents(KodeWindow w)
        {
            builtActions = Shortcuts.Actions.Version;
            IPart r = w.RootPart;

            IPart search = KodeWindow.Row(r);
            KodeWindow.Label(search, "#MechJeb_NewUI_ShortcutSearch"); //Search:
            EditFields.Field(w, search, () => query, s =>
            {
                query = s ?? "";
                filterVersion++;
            }, 160, kind: FieldKind.Text);
            w.Toggle(search, "#MechJeb_NewUI_ShortcutBoundOnly", () => boundOnly, v => //Bound only
            {
                boundOnly = v;
                filterVersion++;
            });

            if (w.IsHeadlessWindow)
            {
                BuildHeadless(w, r);
                return;
            }

            // the list asks for its rows' width, so a long name widens the window instead of running under its key (its content is
            // a uGUI object: the part is the scroll view)
            KodeWindow.ScrollList(r, ListHeight, out Layout list, fitWidth: true);
            var shownAny = new List<Func<bool>>();
            IReadOnlyList<UiAction> actions = Shortcuts.Actions.All;
            foreach (string g in MechJebCommands.Groups)
            {
                var ids = new List<UiAction>();
                for (int i = 0; i < actions.Count; i++)
                    if (MechJebCommands.IsFlightCommand(actions[i]) && actions[i].Group == g) ids.Add(actions[i]);
                shownAny.Add(BuildGroup(w, list, Localizer.Format("#MechJeb_NewUI_ShortcutGroupFlight", GroupName(g)), ids));
            }
            var windows = new List<UiAction>();
            for (int i = 0; i < actions.Count; i++)
                if (!MechJebCommands.IsFlightCommand(actions[i])) windows.Add(actions[i]);
            shownAny.Add(BuildGroup(w, list, Localizer.Format("#MechJeb_NewUI_ShortcutGroupWindows"), windows));
            BuildMissing(w, list, shownAny);
            KodeWindow.Styled(list.gameObject, SizeColumns);

#pragma warning disable CS0618 // the scroll list's content is not its part's body
            IPart none = KodeWindow.PartOf(KodeWindow.Label(list, "#MechJeb_NewUI_ShortcutNoMatch")); //No action matches.
#pragma warning restore CS0618
            w.Visible(none, () =>
            {
                for (int i = 0; i < shownAny.Count; i++)
                    if (shownAny[i]()) return false;
                return true;
            });

            BuildFooter(w, r);
        }

        // "Clear all keys…", which asks first (a headless window's question is answered in the page that acted)
        static void BuildFooter(KodeWindow w, IPart r)
        {
            IPart footer = KodeWindow.Row(r);
            KodeWindow.Label(footer, "", true);
            IPart clearAll = null;
            clearAll = KodeWindow.Button(footer, "#MechJeb_NewUI_ShortcutClearAll", () => //Clear all keys…
                Dialogs.Confirm(KodeWindow.InHeadless(clearAll) ? null : KodeWindow.ObjectOf(clearAll), "#MechJeb_NewUI_ShortcutClearAllTitle", //Clear all keyboard shortcuts?
                    "#MechJeb_NewUI_ShortcutClearAllWarning", "#MechJeb_NewUI_ShortcutClearAllConfirm", ClearAll)); //Clear all keys
            w.Visible(clearAll, () => Map.Count > 0);
        }

        // A window with no key capture: the groups as columns of rows, each row's key a field of key names (RightControl+Y) on a
        // ShortcutKeyModel, and its options (Clear, press twice, repeat while held, why not now) on the row's lines instead of a popover.
        // The columns' widths and the name's ellipsis are the drawn list's look.
        void BuildHeadless(KodeWindow w, IPart r)
        {
            IPart list = SpecRecorders.Container(r, SpecKinds.Column);
            var shownAny = new List<Func<bool>>();
            IReadOnlyList<UiAction> actions = Shortcuts.Actions.All;
            Func<bool> Group(string title, List<string> ids, List<UiAction> of)
            {
                if (ids.Count == 0) return () => false;
                IPart group = w.Group(list, title);
                var rows = new List<Row>();
                for (int i = 0; i < ids.Count; i++) rows.Add(BuildRowHeadless(w, group, ids[i], of?[i]));
                bool Any()
                {
                    for (int i = 0; i < rows.Count; i++)
                        if (rows[i].Shown()) return true;
                    return false;
                }
                w.Visible(group, Any);
                return Any;
            }
            List<string> Ids(List<UiAction> a)
            {
                var ids = new List<string>();
                foreach (UiAction x in a) ids.Add(x.Id);
                return ids;
            }
            foreach (string g in MechJebCommands.Groups)
            {
                var of = new List<UiAction>();
                for (int i = 0; i < actions.Count; i++)
                    if (MechJebCommands.IsFlightCommand(actions[i]) && actions[i].Group == g) of.Add(actions[i]);
                shownAny.Add(Group(Localizer.Format("#MechJeb_NewUI_ShortcutGroupFlight", GroupName(g)), Ids(of), of));
            }
            var windows = new List<UiAction>();
            for (int i = 0; i < actions.Count; i++)
                if (!MechJebCommands.IsFlightCommand(actions[i])) windows.Add(actions[i]);
            shownAny.Add(Group(Localizer.Format("#MechJeb_NewUI_ShortcutGroupWindows"), Ids(windows), windows));
            var missing = new List<string>();
            foreach (ShortcutBinding b in Map.Bindings)
                if (Map.IsOrphan(b)) missing.Add(b.ActionId);
            shownAny.Add(Group(Localizer.Format("#MechJeb_NewUI_ShortcutGroupMissing"), missing, null)); //Missing windows

            IPart none = KodeWindow.Label(list, "#MechJeb_NewUI_ShortcutNoMatch"); //No action matches.
            w.Visible(none, () =>
            {
                for (int i = 0; i < shownAny.Count; i++)
                    if (shownAny[i]()) return false;
                return true;
            });
            BuildFooter(w, r);
        }

        Row BuildRowHeadless(KodeWindow w, IPart parent, string id, UiAction a)
        {
            var row = new Row { Id = id, Action = a, Label = a != null ? a.Label : Shortcuts.ActionName(id), Search = a?.SearchKey };
            IPart line = KodeWindow.Row(parent);
            IPart name = KodeWindow.Label(line, row.Label, true);
            w.ToneText(name, () => row.Bad ? KodeWindow.Tone.Bad : KodeWindow.Tone.Normal);
            var key = new ShortcutKeyModel(Map, id, Shortcuts.CodeName, Shortcuts.CodeOf, Shortcuts.Describe);
            IPart field = SpecRecorders.ShortcutKey(line, key, row.Label);
            KodeWindow.Tooltip(field, () => Localizer.Format("#MechJeb_NewUI_ShortcutKey_tooltip"));
            IPart clear = KodeWindow.Button(line, "#MechJeb_NewUI_ShortcutClear", () => //Clear
            {
                if (captureFor == id) captureFor = null;
                key.Clear();
            });
            w.Visible(clear, () => row.Bound);
            w.Visible(line, row.Shown);

            if (a != null && a.SecondPress != SecondPress.Never)
            {
                IPart twice = w.Toggle(parent, "#MechJeb_NewUI_ShortcutPressTwice", () => Map.AsksTwice(Map.Find(id)), v => Map.SetTwice(id, v)); //Press twice to run
                KodeWindow.SwitchTooltip(twice, "#MechJeb_NewUI_ShortcutPressTwice_tooltip");
                w.Visible(twice, () => row.Shown() && row.Bound);
            }
            if (a != null && a.Repeatable)
            {
                IPart repeat = w.Toggle(parent, "#MechJeb_NewUI_ShortcutRepeat", () => Map.Find(id)?.Repeat == true, v => Map.SetRepeat(id, v)); //Repeat while held
                KodeWindow.SwitchTooltip(repeat, "#MechJeb_NewUI_ShortcutRepeat_tooltip");
                w.Visible(repeat, () => row.Shown() && row.Bound && !Map.AsksTwice(Map.Find(id)));
            }

            // a refused key or a conflict with KSP's keys, as the drawn row's line under it
            IPart why = w.BoundLabel(parent, row.Why, true);
            KodeWindow.ToneText(why, KodeWindow.Tone.Bad);
            w.Visible(why, () => row.Shown() && row.Why().Length > 0);
            // why the last keys typed were refused (the map's rule, or an unknown key name)
            IPart refused = w.BoundLabel(parent, () => key.LastRefusal ?? "", true);
            KodeWindow.ToneText(refused, KodeWindow.Tone.Bad);
            w.Visible(refused, () => row.Shown() && !string.IsNullOrEmpty(key.LastRefusal));

            // why the action can't run now, as the drawn popover says it
            if (a != null)
            {
                string reasonShown = null, reasonText = "";
                float nextRead = 0;
                IPart now = w.BoundLabel(parent, () =>
                {
                    // read twice a second, as the drawn popover does
                    if (Time.unscaledTime < nextRead) return reasonText;
                    nextRead = Time.unscaledTime + 0.5f;
                    string reason = a.Available ? "" : a.Reason ?? Localizer.Format("#MechJeb_NewUI_PaletteCantRun");
                    if (reason == reasonShown) return reasonText;
                    reasonShown = reason;
                    reasonText = reason.Length > 0 ? Localizer.Format("#MechJeb_NewUI_ShortcutNotNow", reason) : "";
                    return reasonText;
                }, true);
                w.Visible(now, () => row.Shown() && reasonText.Length > 0);
            }
            return row;
        }

        // the widest name a row makes room for; a custom window's name can be any length, and past this it ends in an ellipsis
        const float NameCap = 300;

        // the key button's narrowest width, wide enough for a chord with modifiers
        const float ChordMin = 120;

        // every row's name and key button, sized together by SizeColumns
        readonly List<UIText> names = new List<UIText>();
        readonly List<string> nameTexts = new List<string>();
        readonly List<LayoutElement> chordSizes = new List<LayoutElement>();

        // every name as wide as the widest (up to NameCap), and every key button as wide as its widest text: each row then has
        // one width whatever the filter shows, and the list (fitWidth) gives the window that width. Run again at each theme change.
        void SizeColumns(Theme th)
        {
            float name = 0;
            foreach (string s in nameTexts) name = Mathf.Max(name, TextMeasure.Measure(s, th).x);
            name = Mathf.Min(Mathf.Ceil(name) + 2, NameCap);
            foreach (UIText t in names)
            {
                LayoutElement le = t.GetComponent<LayoutElement>() ?? t.gameObject.AddComponent<LayoutElement>();
                le.minWidth = le.preferredWidth = name;
            }

            // the capture prompt is the key button's longest text; the button's padding is 6 on each side
            float chord = Mathf.Max(TextMeasure.Measure(Localizer.Format("#MechJeb_NewUI_ShortcutPress"), th).x,
                TextMeasure.Measure(Localizer.Format("#MechJeb_NewUI_ShortcutAdd"), th).x);
            chord = Mathf.Max(ChordMin, Mathf.Ceil(chord) + 16);
            foreach (LayoutElement le in chordSizes) le.minWidth = le.preferredWidth = chord;
        }

        static void ClearAll()
        {
            captureFor = null;
            Map.CancelCapture();
            var ids = new List<string>();
            foreach (ShortcutBinding b in Map.Bindings) ids.Add(b.ActionId);
            foreach (string id in ids) Map.Clear(id);
        }

        static string GroupName(string g)
        {
            switch (g)
            {
                case MechJebCommands.GroupAscent: return Localizer.Format("#MechJeb_NewUI_ShortcutGroupAscent");
                case MechJebCommands.GroupSmartAss: return Localizer.Format("#MechJeb_NewUI_ShortcutGroupSmartAss");
                case MechJebCommands.GroupSmartRcs: return Localizer.Format("#MechJeb_NewUI_ShortcutGroupSmartRcs");
                case MechJebCommands.GroupNodes: return Localizer.Format("#MechJeb_NewUI_ShortcutGroupNodes");
                case MechJebCommands.GroupTranslatron: return Localizer.Format("#MechJeb_NewUI_ShortcutGroupTranslatron");
                case MechJebCommands.GroupLanding: return Localizer.Format("#MechJeb_NewUI_ShortcutGroupLanding");
                case MechJebCommands.GroupPanic: return Localizer.Format("#MechJeb_NewUI_ShortcutGroupPanic");
                default: return g;
            }
        }

        // a group of rows; its header hidden with its last row. Returns whether any of its rows is shown now.
        Func<bool> BuildGroup(KodeWindow w, UIObject list, string title, List<UiAction> actions)
        {
            if (actions.Count == 0) return () => false;
#pragma warning disable CS0618 // the scroll list's content is not its part's body
            IPart group = KodeWindow.PartOf(w.Group(list, title));
#pragma warning restore CS0618
            var rows = new List<Row>();
            foreach (UiAction a in actions) rows.Add(BuildRow(w, group, a.Id, a));
            bool Any()
            {
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Shown()) return true;
                return false;
            }
            // the group's body, as before the parts
            w.Visible(KodeWindow.UI(group).gameObject, Any);
            return Any;
        }

        // the bindings whose action is gone (a custom window renamed or deleted): their rows, to clear them
        void BuildMissing(KodeWindow w, UIObject list, List<Func<bool>> shownAny)
        {
            var missing = new List<string>();
            foreach (ShortcutBinding b in Map.Bindings)
                if (Map.IsOrphan(b)) missing.Add(b.ActionId);
            if (missing.Count == 0) return;
#pragma warning disable CS0618 // the scroll list's content is not its part's body
            IPart group = KodeWindow.PartOf(w.Group(list, Localizer.Format("#MechJeb_NewUI_ShortcutGroupMissing"))); //Missing windows
#pragma warning restore CS0618
            var rows = new List<Row>();
            foreach (string id in missing) rows.Add(BuildRow(w, group, id, null));
            bool Any()
            {
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Shown()) return true;
                return false;
            }
            // the group's body, as before the parts
            w.Visible(KodeWindow.UI(group).gameObject, Any);
            shownAny.Add(Any);
        }

        /// <summary>One action's row: its texts made again when the bindings or the filter change, never per frame.</summary>
        sealed class Row
        {
            public string   Id;
            public UiAction Action;
            public string   Label, Search;
            int    madeAt = -1, matchedAt = -1, matchMapAt = -1;
            string chord = "", why = "";
            bool   match;

            void Make()
            {
                int v = Map.Version;
                if (madeAt == v) return;
                madeAt = v;
                ShortcutBinding b = Map.Find(Id);
                if (Map.Capturing == Id) chord = Localizer.Format("#MechJeb_NewUI_ShortcutPress"); //Press a key… (Esc cancels)
                else chord = b != null ? Shortcuts.Show(b.Chord) : Localizer.Format("#MechJeb_NewUI_ShortcutAdd"); //Add
                why = "";
                if (captureFor == Id && Map.Capturing == null && !Map.LastCapture.Ok && !Map.LastCaptured.IsEmpty)
                    why = Localizer.Format("#MechJeb_NewUI_ShortcutRefused", Shortcuts.Show(Map.LastCaptured),
                        Shortcuts.Describe(Map.LastCapture, Map.LastCaptured));
                else if (b != null && !b.Live.Ok)
                    why = Localizer.Format("#MechJeb_NewUI_ShortcutConflict", Shortcuts.Describe(b.Live, b.Chord));
            }

            public string Chord()
            {
                Make();
                return chord;
            }

            public string Why()
            {
                Make();
                return why;
            }

            public bool Bound => Map.Find(Id) != null;

            public bool Bad
            {
                get
                {
                    ShortcutBinding b = Map.Find(Id);
                    return b != null && (!b.Live.Ok || Map.IsOrphan(b));
                }
            }

            static readonly FuzzyMatcher matcher = new FuzzyMatcher();
            static string matcherQuery;

            public bool Shown()
            {
                // a missing window's row goes once it is cleared
                if (Action == null && !Bound) return false;
                if (matchedAt == filterVersion && matchMapAt == Map.Version) return match;
                matchedAt = filterVersion;
                matchMapAt = Map.Version;
                match = !(boundOnly && !Bound) && Matches();
                return match;
            }

            bool Matches()
            {
                if (string.IsNullOrEmpty(query)) return true;
                if (!ReferenceEquals(matcherQuery, query))
                {
                    matcher.Query = query;
                    matcherQuery = query;
                }
                return matcher.Score(Label) != FuzzyMatcher.NoMatch || Search != null && matcher.Score(Search) != FuzzyMatcher.NoMatch ||
                       Bound && matcher.Score(Chord()) != FuzzyMatcher.NoMatch;
            }
        }

        Row BuildRow(KodeWindow w, IPart parent, string id, UiAction a)
        {
            var row = new Row { Id = id, Action = a, Label = a != null ? a.Label : Shortcuts.ActionName(id), Search = a?.SearchKey };
            IPart line = KodeWindow.Row(parent);
            IPart namePart = KodeWindow.Label(line, row.Label, true);
            // the label itself, sized by SizeColumns
            UIText name = KodeWindow.ObjectOf(namePart).GetComponent<UIText>();
            name.gameObject.name = "ShortcutName";
            w.ToneText(namePart, () => row.Bad ? KodeWindow.Tone.Bad : KodeWindow.Tone.Normal);
            // a name past NameCap ends in an ellipsis, and shows whole in its tooltip
            name.tmpText.overflowMode = TextOverflowModes.Ellipsis;
            KodeWindow.Tooltip(namePart, () => name.tmpText.isTextTruncated ? row.Label : null);
            names.Add(name);
            nameTexts.Add(row.Label);

            IPart chordPart = KodeWindow.Button(line, row.Chord(), () =>
            {
                captureFor = id;
                Map.BeginCapture(id);
            });
            // the button itself: named, sized by SizeColumns, its text written by the sync below
            UIButton chord = KodeWindow.ObjectOf(chordPart).GetComponent<UIButton>();
            chord.gameObject.name = "ShortcutChord";
            // its text is the chord bound: named by the action
            KodeWindow.NameButton(chord, "#MechJeb_NewUI_ShortcutKey");
            KodeWindow.Tooltip(chordPart, () => Localizer.Format("#MechJeb_NewUI_ShortcutKey_tooltip") + "\n" + Localizer.Format("#MechJeb_NewUI_ShortcutsHint"));
            chordSizes.Add(chord.GetComponent<LayoutElement>() ?? chord.gameObject.AddComponent<LayoutElement>());
            TMP_Text chordText = chord.GetComponentInChildren<TMP_Text>();
            string shown = null;
            w.AddSync(() =>
            {
                string s = row.Chord();
                if (ReferenceEquals(s, shown)) return;
                shown = s;
                chordText.text = s;
            });

            IPart options = KodeWindow.Button(line, "#MechJeb_NewUI_ShortcutOptions", null); //…
            KodeWindow.ObjectOf(options).name = "ShortcutOptions";
            KodeWindow.Tooltip(options, "#MechJeb_NewUI_ShortcutOptions_tooltip");
            w.Popover(KodeWindow.ObjectOf(options).GetComponent<UIButton>(), p => BuildOptions(w, p, row), label: Localizer.Format("#MechJeb_NewUI_ShortcutOptionsFor", row.Label));

            IPart why = GuidanceUi.Wrapped(parent, "");
            KodeWindow.ObjectOf(why).name = "ShortcutWhy";
            KodeWindow.ToneText(why, KodeWindow.Tone.Bad);
            // its text, written by the sync
            TMP_Text whyText = KodeWindow.TextOf(why);
            string whyShown = null;
            w.AddSync(() =>
            {
                string s = row.Why();
                if (ReferenceEquals(s, whyShown)) return;
                whyShown = s;
                whyText.text = s;
            });

            w.Visible(line, row.Shown);
            w.Visible(why, () => row.Shown() && row.Why().Length > 0);
            return row;
        }

        // a row's options: the key, its second press and its repeat where the action allows them, and why it can't run now (a
        // popover's content, on uGUI objects: it has no window to record parts in)
        static void BuildOptions(KodeWindow w, UIObject p, Row row)
        {
            string id = row.Id;
            UiAction a = row.Action;

#pragma warning disable CS0618 // a popover's content: no window to record parts in
            Layout key = KodeWindow.Row(p);
            KodeWindow.Label(key, "#MechJeb_NewUI_ShortcutKey", true); //Shortcut:
            w.BoundLabel(key, row.Chord);
            UIButton change = KodeWindow.Button(key, "#MechJeb_NewUI_ShortcutChange", () => //Change
            {
                captureFor = id;
                Map.BeginCapture(id);
            });
            change.gameObject.name = "ShortcutChange";
            UIButton clear = KodeWindow.Button(key, "#MechJeb_NewUI_ShortcutClear", () => //Clear
            {
                if (captureFor == id) captureFor = null;
                Map.CancelCapture();
                Map.Clear(id);
            });
            clear.gameObject.name = "ShortcutClear";
            w.Visible(clear.gameObject, () => row.Bound);

            if (a != null && a.SecondPress != SecondPress.Never)
            {
                UnityEngine.UI.Toggle twice = w.Toggle(p, "#MechJeb_NewUI_ShortcutPressTwice", () => Map.AsksTwice(Map.Find(id)), //Press twice to run
                    v => Map.SetTwice(id, v));
                Tooltips.Add(twice.gameObject, "#MechJeb_NewUI_ShortcutPressTwice_tooltip");
                w.Visible(twice, () => row.Bound);
            }

            if (a != null && a.Repeatable)
            {
                UnityEngine.UI.Toggle repeat = w.Toggle(p, "#MechJeb_NewUI_ShortcutRepeat", () => Map.Find(id)?.Repeat == true, v => Map.SetRepeat(id, v)); //Repeat while held
                Tooltips.Add(repeat.gameObject, "#MechJeb_NewUI_ShortcutRepeat_tooltip");
                w.Visible(repeat, () => row.Bound && !Map.AsksTwice(Map.Find(id)));
            }

            if (a == null)
            {
                KodeWindow.Label(p, Shortcuts.ActionName(id));
                return;
            }

            // why it can't run now (read when the popover is shown: twice a second)
            string reasonShown = null, reasonText = "";
            float nextRead = 0;
            UIText now = w.BoundLabel(p, () =>
            {
                if (Time.unscaledTime < nextRead) return reasonText;
                nextRead = Time.unscaledTime + 0.5f;
                string reason = a.Available ? "" : a.Reason ?? Localizer.Format("#MechJeb_NewUI_PaletteCantRun");
                if (reason == reasonShown) return reasonText;
                reasonShown = reason;
                reasonText = reason.Length > 0 ? Localizer.Format("#MechJeb_NewUI_ShortcutNotNow", reason) : "";
                return reasonText;
            }, true);
            now.gameObject.name = "ShortcutNotNow";
            w.Visible(now.gameObject, () => reasonText.Length > 0);
#pragma warning restore CS0618
        }
    }
}
