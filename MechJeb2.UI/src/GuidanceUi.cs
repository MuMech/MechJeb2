using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MuMech.UI
{
    /// <summary>
    /// Small helpers shared by the landing, rendezvous and docking views (kept private to those views, in this assembly only).
    /// </summary>
    internal static class GuidanceUi
    {
        /// <summary>A static text that wraps to the window width instead of widening the window.</summary>
        public static IPart Wrapped(IPart parent, string textOrKey) => KodeWindow.Paragraph(parent, textOrKey);

        /// <summary>
        /// The target's name, read again only when the target or its vessel's name changes: a docking port localizes its name
        /// on every call.
        /// </summary>
        public sealed class TargetName
        {
            ITargetable shownTarget;
            string shownVesselName;
            string name;

            public string Get(MechJebModuleTargetController t)
            {
                ITargetable target = t.Target;
                // a port that left its vessel has none (the controller names it "")
                string vesselName = target is PartModule pm
                    ? pm != null && pm.vessel != null ? pm.vessel.vesselName : null
                    : target?.GetVessel()?.vesselName;
                if (name == null || !ReferenceEquals(target, shownTarget) || !ReferenceEquals(vesselName, shownVesselName))
                {
                    shownTarget = target;
                    shownVesselName = vesselName;
                    name = t.Name ?? "";
                }

                return name;
            }
        }

        /// <summary>The rendezvous windows' state: 0 = no target, 1 = target in another sphere of influence, 2 = usable target.</summary>
        public static int RendezvousMode(MechJebCore core, Orbit orbit)
        {
            if (core.Target == null || !core.Target.NormalTargetExists) return 0;
            return core.Target.TargetOrbit.referenceBody != orbit.referenceBody ? 1 : 2;
        }

        /// <summary>The rendezvous windows' notes for modes 0 (no target) and 1 (other sphere of influence); returns the panel shown in mode 2.</summary>
        public static IPart RendezvousGate(KodeWindow w, IPart r, Func<int> mode, string noneKey, string otherKey)
        {
            IPart none = KodeWindow.Panel(r);
            KodeWindow.ToneText(Wrapped(none, noneKey), KodeWindow.Tone.Dim); // the empty state: "No target: ..."
            w.Visible(none, () => mode() == 0);

            IPart other = KodeWindow.Panel(r);
            Wrapped(other, otherKey);
            w.Visible(other, () => mode() == 1);

            IPart main = KodeWindow.Panel(r);
            w.Visible(main, () => mode() == 2);
            return main;
        }

        /// <summary>A wrapping text in the theme's warning colour.</summary>
        public static IPart Warning(KodeWindow w, IPart parent, string textOrKey)
        {
            IPart t = Wrapped(parent, textOrKey);
            KodeWindow.ToneText(t, KodeWindow.Tone.Warn);
            return t;
        }

        /// <summary>
        /// A fixed-size label sized from <paramref name="template"/>, refilled every frame by <paramref name="fill"/> without
        /// allocating (CharText). Nothing runs while <paramref name="active"/> is false, and a throwing fill keeps the last text.
        /// </summary>
        public static UIText Live(KodeWindow w, IPart parent, string template, bool flexible, Action<CharText> fill, Func<bool> active = null)
        {
            IPart cell = LivePart(w, parent, template, flexible, fill, active);
            // a headless window's read-out has no text object: its node reads the characters
            return KodeWindow.InHeadless(parent) ? null : KodeWindow.TextOf(cell).GetComponent<UIText>();
        }

        /// <summary><see cref="Live"/>, returning the read-out's part (its cell) in a drawn or a headless window.</summary>
        public static IPart LivePart(KodeWindow w, IPart parent, string template, bool flexible, Action<CharText> fill, Func<bool> active = null)
        {
            CharText text = KodeWindow.LiveText(parent, template, flexible, out IPart cell);
            w.AddSync(() =>
            {
                if (active != null && !active()) return;
                // a fill that throws keeps what is shown, and KodeWindow.Sync logs it once: no silent catch here,
                // the active guard is what covers "no vessel, no target, no prediction yet"
                text.Clear();
                fill(text);
                text.Commit();
            });
            return cell;
        }

        /// <summary>A label on the left, a live value on the right.</summary>
        public static UIText Pair(KodeWindow w, IPart parent, string key, string template, Action<CharText> fill, Func<bool> active = null)
        {
            IPart row = KodeWindow.Row(parent);
            KodeWindow.Label(row, key, true);
            // the value flush right (the cell is as wide as the template, often wider than the value)
            UIText value = Live(w, row, template, false, fill, active);
            if (value != null) value.tmpText.alignment = TextAlignmentOptions.Right;
            return value;
        }

        /// <summary>The text before and after the &lt;&lt;1&gt;&gt; of a localized string, so a number can be appended without Localizer.Format.</summary>
        public sealed class Parts
        {
            readonly string key;
            string pre, post;

            public Parts(string key) => this.key = key;

            void Load()
            {
                if (pre != null) return;
                string s = Localizer.Format(key, "\u0001");
                int i = s.IndexOf('\u0001');
                pre = i < 0 ? s : s.Substring(0, i);
                post = i < 0 ? "" : s.Substring(i + 1);
            }

            public string Pre
            {
                get
                {
                    Load();
                    return pre;
                }
            }

            public string Post
            {
                get
                {
                    Load();
                    return post;
                }
            }
        }

        /// <summary>Localizer.Format(key, arg) rebuilt only when the argument changes.</summary>
        public static Func<string> Format1(string key, Func<string> arg)
        {
            string lastArg = null, last = null;
            return () =>
            {
                string a = arg() ?? "";
                if (last == null || a != lastArg)
                {
                    lastArg = a;
                    last = Localizer.Format(key, a);
                }

                return last;
            };
        }

        /// <summary>Enable or disable a button (GUI.enabled = ...) following a condition.</summary>
        public static void Enable(KodeWindow w, UIButton b, Func<bool> enabled)
        {
            var button = b.GetComponent<UnityEngine.UI.Button>();
            button.interactable = enabled();
            w.AddSync(() =>
            {
                bool e = enabled();
                if (button.interactable != e) button.interactable = e;
            });
        }

        /// <summary>Enable or disable a button part following a condition, in a drawn or a headless window.</summary>
        public static void Enable(KodeWindow w, IPart button, Func<bool> enabled) => w.Interactable(button, enabled);

        /// <summary>Make a button at least this wide (GUILayout.Width on a button).</summary>
        public static void MinWidth(UIButton b, float width)
        {
            var le = b.GetComponent<LayoutElement>() ?? b.gameObject.AddComponent<LayoutElement>();
            le.minWidth = width;
        }

        /// <summary>
        /// The "AUTO" state: while <paramref name="auto"/> holds, <paramref name="body"/> stays in view but inert, its controls each in
        /// their skin's disabled look, and a status bar under it says which module is in control (<paramref name="controller"/>).
        /// </summary>
        public static IPart AutoBar(KodeWindow w, IPart parent, IPart body, string autoKey, Func<bool> auto, Func<object> controller)
        {
            IPart bar = w.StatusBar(parent, () => KodeWindow.Tone.Warn);
            IPart row = KodeWindow.Row(bar);
            w.Badge(row, autoKey, KodeWindow.Tone.Warn);
            object shownUser = null;
            string text = Localizer.Format("#MechJeb_NewUI_OtherInControl"); //Another autopilot is in control
            w.Wrap(w.BoundLabel(row, () =>
            {
                object u = controller();
                if (ReferenceEquals(u, shownUser)) return text;
                shownUser = u;
                string name = UserName(u);
                text = name != null ? Localizer.Format("#MechJeb_NewUI_InControl", name) : Localizer.Format("#MechJeb_NewUI_OtherInControl"); //<<1>> is in control
                return text;
            }, true));
            w.Visible(bar, auto);

            // the body's interaction off (a headless body's models refuse input), and its controls fade themselves (their skin's
            // disabled look), as the ascent's type bar does: no alpha of the body's own on top of theirs
            w.EnableWhen(body, () => !auto());
            return bar;
        }

        /// <summary>
        /// A module's name for the player: its window title (for a logic module split from its window, as the Maneuver Planner's,
        /// that window's), or its type name in words ("Node Executor"). An acronym stays whole and is split from the word after it
        /// ("Ascent PSG Autopilot").
        /// </summary>
        public static string UserName(object user)
        {
            if (user is DisplayModule d) return d.GetName();
            if (!(user is ComputerModule c)) return null;
            string type = c.GetType().Name;
            foreach (ComputerModule m in c.Core.GetComputerModules<DisplayModule>())
                if (m is DisplayModule window && window.LogicModuleName == type)
                    return window.GetName();
            return SplitWords(type.Replace("MechJebModule", ""));
        }

        /// <summary>A PascalCase name in words: "AscentPSGAutopilot" → "Ascent PSG Autopilot".</summary>
        private static string SplitWords(string type)
        {
            var sb = new System.Text.StringBuilder(type.Length + 4);
            for (int i = 0; i < type.Length; i++)
            {
                if (i > 0 && char.IsUpper(type[i]) &&
                    (!char.IsUpper(type[i - 1]) || (i + 1 < type.Length && char.IsLower(type[i + 1]))))
                    sb.Append(' ');
                sb.Append(type[i]);
            }
            return sb.ToString();
        }

        /// <summary>GuiUtils.TimeToDHMS(seconds, decimalPlaces) without allocations, with the game's day and year lengths.</summary>
        public static CharText AppendDHMS(this CharText ct, double seconds, int decimalPlaces) =>
            ct.AppendDHMS(seconds, decimalPlaces, KSPUtil.dateTimeFormatter.Day, KSPUtil.dateTimeFormatter.Year);

        /// <summary>GuiUtils.TimeToDHMS(seconds, decimalPlaces) into a buffer (a table's cell), with the game's day and year lengths.</summary>
        public static KodeKit.Headless.CharBuffer AppendDHMS(this KodeKit.Headless.CharBuffer b, double seconds, int decimalPlaces) =>
            b.AppendDHMS(seconds, decimalPlaces, KSPUtil.dateTimeFormatter.Day, KSPUtil.dateTimeFormatter.Year);
    }
}
