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

            // the list asks for its rows' width, so a long name widens the window instead of running under its key
            IPart list = KodeWindow.ScrollColumn(r, ListHeight, fitWidth: true);
            // every name as wide as the widest (up to NameCap), and every key button as wide as its widest text (the capture prompt;
            // the button's padding is 6 on each side): each row then has one width whatever the filter shows
            nameColumn = new SharedWidth(most: NameCap, padding: 2);
            chordColumn = new SharedWidth(ChordMin, padding: 16, texts: new[]
            {
                Localizer.Format("#MechJeb_NewUI_ShortcutPress"), Localizer.Format("#MechJeb_NewUI_ShortcutAdd")
            });
            var shownAny = new List<Func<bool>>();
            IReadOnlyList<UiAction> actions = Shortcuts.Actions.All;
            foreach (string g in MechJebCommands.Groups)
            {
                var of = new List<UiAction>();
                for (int i = 0; i < actions.Count; i++)
                    if (MechJebCommands.IsFlightCommand(actions[i]) && actions[i].Group == g) of.Add(actions[i]);
                shownAny.Add(BuildGroup(w, list, Localizer.Format("#MechJeb_NewUI_ShortcutGroupFlight", GroupName(g)), Ids(of), of));
            }
            var windows = new List<UiAction>();
            for (int i = 0; i < actions.Count; i++)
                if (!MechJebCommands.IsFlightCommand(actions[i])) windows.Add(actions[i]);
            shownAny.Add(BuildGroup(w, list, Localizer.Format("#MechJeb_NewUI_ShortcutGroupWindows"), Ids(windows), windows));
            // the bindings whose action is gone (a custom window renamed or deleted): their rows, to clear them
            var missing = new List<string>();
            foreach (ShortcutBinding b in Map.Bindings)
                if (Map.IsOrphan(b)) missing.Add(b.ActionId);
            shownAny.Add(BuildGroup(w, list, Localizer.Format("#MechJeb_NewUI_ShortcutGroupMissing"), missing, null)); //Missing windows
            nameColumn.Bind(w);
            chordColumn.Bind(w);

            IPart none = KodeWindow.Label(list, "#MechJeb_NewUI_ShortcutNoMatch"); //No action matches.
            w.Visible(none, () =>
            {
                for (int i = 0; i < shownAny.Count; i++)
                    if (shownAny[i]()) return false;
                return true;
            });

            BuildFooter(w, r);
        }

        static List<string> Ids(List<UiAction> actions)
        {
            var ids = new List<string>();
            foreach (UiAction a in actions) ids.Add(a.Id);
            return ids;
        }

        // "Clear all keys…", which asks first (a headless window's question is answered in the page that acted)
        static void BuildFooter(KodeWindow w, IPart r)
        {
            IPart footer = KodeWindow.Row(r);
            KodeWindow.Label(footer, "", true);
            IPart clearAll = null;
            clearAll = KodeWindow.Button(footer, "#MechJeb_NewUI_ShortcutClearAll", () => //Clear all keys…
                Dialogs.ConfirmOn(clearAll,"#MechJeb_NewUI_ShortcutClearAllTitle", //Clear all keyboard shortcuts?
                    "#MechJeb_NewUI_ShortcutClearAllWarning", "#MechJeb_NewUI_ShortcutClearAllConfirm", ClearAll)); //Clear all keys
            w.Visible(clearAll, () => Map.Count > 0);
        }

        // why an action can't run now, as a row's line: "Can't run now: <reason>", or "Can't run now." for none; read twice a second
        static ActionReasonLine ReasonLine(UiAction a) =>
            new ActionReasonLine(a, () => Time.unscaledTime, () => Localizer.Format("#MechJeb_NewUI_ShortcutCantRunNow"),
                reason => Localizer.Format("#MechJeb_NewUI_ShortcutNotNow", reason));

        // the widest name a row makes room for; a custom window's name can be any length, and past this it ends in an ellipsis
        const float NameCap = 300;

        // the key button's narrowest width, wide enough for a chord with modifiers
        const float ChordMin = 120;

        // every row's name, and every row's key button: one width each
        SharedWidth nameColumn, chordColumn;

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

        // a group of rows (ids, with their actions; null: bindings whose action is gone); its header hidden with its last row.
        // Returns whether any of its rows is shown now.
        Func<bool> BuildGroup(KodeWindow w, IPart list, string title, List<string> ids, List<UiAction> of)
        {
            if (ids.Count == 0) return () => false;
            IPart group = w.Group(list, title);
            var rows = new List<Row>();
            for (int i = 0; i < ids.Count; i++) rows.Add(BuildRow(w, group, ids[i], of?[i]));
            bool Any()
            {
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Shown()) return true;
                return false;
            }
            w.VisibleBody(group, Any);
            return Any;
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
            IPart name = KodeWindow.ObjectName(KodeWindow.Label(line, row.Label, true), "ShortcutName");
            w.ToneText(name, () => row.Bad ? KodeWindow.Tone.Bad : KodeWindow.Tone.Normal);
            // a name past NameCap ends in an ellipsis, and shows whole in its tooltip
            KodeWindow.EllipsisTooltip(name, row.Label);
            nameColumn.Add(name, row.Label);

            // the key: a button that starts a capture of the next key pressed; where no key can be pressed, a field of key names
            var key = new ShortcutKeyModel(Map, id, Shortcuts.CodeName, Shortcuts.CodeOf, Shortcuts.Describe);
            IPart chord = KodeWindow.ObjectName(w.ShortcutKeyPart(line, parent, key, row.Label, row.Chord, () =>
            {
                captureFor = id;
                Map.BeginCapture(id);
            }, "#MechJeb_NewUI_ShortcutKey", row.Shown), "ShortcutChord");
            KodeWindow.Tooltip(chord, () => Localizer.Format("#MechJeb_NewUI_ShortcutKey_tooltip") + "\n" + Localizer.Format("#MechJeb_NewUI_ShortcutsHint"));
            chordColumn.Add(chord);

            w.Options(line, parent, "#MechJeb_NewUI_ShortcutOptions", "#MechJeb_NewUI_ShortcutOptions_tooltip", //…
                Localizer.Format("#MechJeb_NewUI_ShortcutOptionsFor", row.Label), row.Shown, o => Options(o, row), "ShortcutOptions");

            // a refused key or a conflict with KSP's keys, on a line under the row
            IPart why = KodeWindow.ObjectName(GuidanceUi.Wrapped(parent, ""), "ShortcutWhy");
            KodeWindow.ToneText(why, KodeWindow.Tone.Bad);
            string whyShown = null;
            w.AddSync(() =>
            {
                string s = row.Why();
                if (ReferenceEquals(s, whyShown)) return;
                whyShown = s;
                KodeWindow.SetRawText(why, s);
            });

            w.Visible(line, row.Shown);
            w.Visible(why, () => row.Shown() && row.Why().Length > 0);
            return row;
        }

        // a row's options: the key, its second press and its repeat where the action allows them, and why it can't run now
        static void Options(OptionList o, Row row)
        {
            string id = row.Id;
            UiAction a = row.Action;

            o.Row(k =>
            {
                k.Label("#MechJeb_NewUI_ShortcutKey", true, OptionList.Where.PopoverOnly); //Shortcut:
                k.Text(row.Chord, where: OptionList.Where.PopoverOnly);
                k.Button("#MechJeb_NewUI_ShortcutChange", () => //Change
                {
                    captureFor = id;
                    Map.BeginCapture(id);
                }, name: "ShortcutChange", where: OptionList.Where.PopoverOnly);
                k.Button("#MechJeb_NewUI_ShortcutClear", () => //Clear
                {
                    if (captureFor == id) captureFor = null;
                    Map.CancelCapture();
                    Map.Clear(id);
                }, () => row.Bound, "ShortcutClear");
            });

            if (a != null && a.SecondPress != SecondPress.Never)
                o.Toggle("#MechJeb_NewUI_ShortcutPressTwice", () => Map.AsksTwice(Map.Find(id)), v => Map.SetTwice(id, v), //Press twice to run
                    "#MechJeb_NewUI_ShortcutPressTwice_tooltip", () => row.Bound);

            if (a != null && a.Repeatable)
                o.Toggle("#MechJeb_NewUI_ShortcutRepeat", () => Map.Find(id)?.Repeat == true, v => Map.SetRepeat(id, v), //Repeat while held
                    "#MechJeb_NewUI_ShortcutRepeat_tooltip", () => row.Bound && !Map.AsksTwice(Map.Find(id)));

            if (a == null)
            {
                o.Label(Shortcuts.ActionName(id), where: OptionList.Where.PopoverOnly);
                return;
            }

            // why it can't run now (read while it shows: twice a second); under a row, only for one with a key, which would run it
            ActionReasonLine reason = ReasonLine(a);
            o.Text(() => reason.Text, true, () => reason.Shown, () => row.Bound, "ShortcutNotNow");
        }
    }
}
