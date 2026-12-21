using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;

namespace KodeKit
{
    // Parts as handles: a view holds the IPart a factory returns and passes it to the next factory, to Visible, to a tooltip, to a tone,
    // in place of the uGUI object. The factories' IPart overloads are in KodeWindow.Parts.cs.
    public partial class KodeWindow
    {
        /// <summary>The uGUI object a part's children go in (a section's body); null for a part with no uGUI object.</summary>
        public static UIObject UI(IPart part)
        {
            GameObject go = part?.Node.Body.View as GameObject;
            return go != null ? go.GetComponent<UIObject>() : null;
        }

        /// <summary>
        /// A part's own GameObject (a section's header row): for the uGUI work a view still does itself, until it moves into a factory.
        /// </summary>
        public static GameObject ObjectOf(IPart part) => part?.Node.View as GameObject;

        /// <summary>
        /// The part a uGUI object built by a factory stands for (the nearest recorded one up its parents; a body is its section's). Null
        /// for an object inside a widget that describes its own content (a table's cell, a list's row, a canvas's piece: <see
        /// cref="OwnsContent"/>): it has no part, and the widget's part would act on all of it. Null also outside a window.
        /// </summary>
        public static IPart PartOf(Component c) => c == null ? null : PartOf(c.gameObject);

        /// <summary>The part <paramref name="go"/> stands for; see <see cref="PartOf(Component)"/>.</summary>
        public static IPart PartOf(GameObject go)
        {
            KodeWindow w = go != null ? WindowOf(go.transform) : null;
            if (w == null) return null;
            SpecNode own = w.NodeOf(go);
            SpecNode n = own ?? w.NodeAt(go.transform);
            if (own == null && OwnsContent(n))
            {
                WarnInsideOwner(n, go);
                return null;
            }
            return n.Parent != null && n.Parent.Body == n ? n.Parent : n;
        }

        // an object inside a canvas, a list or a table has no part (its owner's model describes it). Debug builds say which, once per
        // object name, before the null reaches Visible, Tooltip or SetText
        [System.Diagnostics.Conditional("DEBUG")]
        static void WarnInsideOwner(SpecNode n, GameObject go)
        {
            if (!warnedInsideOwner.Add(n.Kind + "/" + go.name)) return;
            KodeLog.Warning("PartOf(" + go.name + "): it is inside a " + n.Kind + ", which describes its own content, so it has no part (null)");
        }

        // a part handle given null (PartOf of an object inside a table, a list or a canvas, or of an object no window holds)
        static ArgumentNullException NoPart(string name) =>
            new ArgumentNullException(name, "no part: PartOf gives none for an object inside a table, a list or a canvas, or outside a window (a popup's content)");

        static readonly HashSet<string> warnedInsideOwner = new HashSet<string>();

        /// <summary>The parts of several objects (a factory that returns one per cell).</summary>
        public static IPart[] PartsOf<T>(T[] objects) where T : Component
        {
            var parts = new IPart[objects.Length];
            for (int i = 0; i < objects.Length; i++) parts[i] = PartOf(objects[i]);
            return parts;
        }

        /// <summary>
        /// Shows <paramref name="part"/> only while <paramref name="visible"/> is true, as <see cref="Visible(GameObject, Func{bool})"/>
        /// does for an object. A section hides whole: its header, and its body, which shows again only if it is open.
        /// </summary>
        public void Visible(IPart part, Func<bool> visible)
        {
            if (part == null) throw NoPart(nameof(part));
            SpecNode n = part.Node;
            if (n.Spec.Headless)
            {
                // a headless part: its node's condition (a section's body is its child, so it hides with it)
                n.AddVisible(visible ?? throw new ArgumentNullException(nameof(visible)));
                return;
            }
            GameObject header = ObjectOf(part);
            Visible(header, visible);
            SpecNode body = n.Body;
            if (body == n || !(body.View is GameObject bodyObject)) return;
            // the body follows the section (its header, which the sync above just showed or hid: its conditions aren't asked again) and
            // its own condition (open): the fold shows it on open, this hides it again while the section is hidden (the header is, so
            // nothing can open it then)
            void Apply()
            {
                bool on = header != null && header.activeSelf && body.VisibleNow;
                if (bodyObject != null && bodyObject.activeSelf != on) bodyObject.SetActive(on);
            }
            // from the next sync, not now: a folded section's body stays active until the first sync so the view can fill it (FINDINGS
            // rule 4), and that sync runs before the window is first drawn
            syncs.Add(Apply);
        }

        // A tone, a wrap and a width are a drawn part's look: in a headless window they do nothing.

        /// <summary>A part's text in a tone (<see cref="ToneText(TMP_Text, Func{Tone}, bool)"/>); the part is a label.</summary>
        public void ToneText(IPart label, Func<Tone> tone)
        {
            if (!InHeadless(label)) ToneText(TextOf(label), tone);
        }

        /// <summary>A part's text in a fixed tone; the part is a label.</summary>
        public static void ToneText(IPart label, Tone tone)
        {
            if (!InHeadless(label)) ToneText(TextOf(label), tone);
        }

        /// <summary>A label part that wraps to the window width (<see cref="WrapToWidth(UIText)"/>).</summary>
        public static IPart WrapToWidth(IPart label)
        {
            if (!InHeadless(label)) WrapToWidth(ObjectOf(label).GetComponentInChildren<UIText>(true));
            return label;
        }

        /// <summary>A label part that wraps (<see cref="Wrap(UIText)"/>).</summary>
        public IPart Wrap(IPart label)
        {
            if (!InHeadless(label)) Wrap(ObjectOf(label).GetComponentInChildren<UIText>(true));
            return label;
        }

        /// <summary>Every text in a part (a property grid's row: its label, value and unit) in a fixed tone.</summary>
        public static void ToneTexts(IPart part, Tone tone)
        {
            if (part == null || InHeadless(part)) return;
            foreach (UIText t in ObjectOf(part).GetComponentsInChildren<UIText>(true)) ToneText(t, tone);
        }

        /// <summary>
        /// Whether <paramref name="child"/> is the last part in <paramref name="parent"/> now (nothing was added after it): a drawn one's
        /// object is the last child of the parent's object, a headless one's node the last child of the parent's body.
        /// </summary>
        public static bool IsLastIn(IPart child, IPart parent)
        {
            if (InHeadless(parent))
            {
                IReadOnlyList<SpecNode> children = parent.Node.Body.Children;
                return children.Count > 0 && children[children.Count - 1] == child.Node;
            }
            return ObjectOf(child).transform.GetSiblingIndex() == UI(parent).transform.childCount - 1;
        }

        /// <summary>A drawn part's object name (for a test or a log; the agent bridge names controls through <see cref="NameButton(IPart, string)"/>); nothing in a headless window.</summary>
        public static IPart ObjectName(IPart part, string name)
        {
            if (!InHeadless(part)) ObjectOf(part).name = name;
            return part;
        }

        /// <summary>
        /// The commit target of a control part (a stepper, a field, a toggle): a headless node's, or the one the drawn control
        /// registered (<see cref="CommitPath.Find"/>); null when it has none.
        /// </summary>
        public CommitTarget TargetOf(IPart control)
        {
            if (control == null) return null;
            return InHeadless(control) ? control.Node.Target : Commits.Find(UI(control));
        }

        /// <summary>Whether a part takes the extra width and height of its parent's layout (<see cref="UIObject.FlexibleLayout"/>).</summary>
        public static IPart Flexible(IPart part, bool width, bool height)
        {
            if (!InHeadless(part)) UI(part).FlexibleLayout(width, height);
            return part;
        }

        /// <summary>A part's preferred width (a help text's column); its look only, so nothing in a headless window.</summary>
        public static IPart PreferredWidth(IPart part, float width)
        {
            if (!InHeadless(part)) UI(part).PreferredWidth(width);
            return part;
        }

        /// <summary>Sets a label part's text, as <see cref="SetText(TMP_Text, string)"/> (a <c>#key</c> is localized); a headless node's text.</summary>
        public static void SetText(IPart label, string text)
        {
            if (label == null) throw NoPart(nameof(label));
            if (InHeadless(label)) label.Node.Text = text;
            else SetText(TextOf(label), text);
        }

        /// <summary>The text a part shows (its label's, or its button's), for a tone or a read-back; null in a headless window.</summary>
        public static TMP_Text TextOf(IPart part) => ObjectOf(part)?.GetComponentInChildren<TMP_Text>(true);

        /// <summary>A tooltip on a part (<see cref="Tooltips.Add(GameObject, string)"/>); a headless node's tip (null returned).</summary>
        public static TooltipTrigger Tooltip(IPart part, string textOrKey)
        {
            if (part == null) throw NoPart(nameof(part));
            if (!InHeadless(part)) return Tooltips.Add(ObjectOf(part), textOrKey);
            // localized once: a headless window is built again on a language switch
            string shown = null;
            part.Node.ReadsTip(() => shown ?? (shown = Loc(textOrKey)));
            return null;
        }

        /// <summary>
        /// A tooltip on a switch row's switch (<paramref name="onLabel"/>: on its label), where the player points at it; a headless
        /// node's tip (null returned).
        /// </summary>
        public static TooltipTrigger SwitchTooltip(IPart row, string textOrKey, bool onLabel = false)
        {
            if (row == null) throw NoPart(nameof(row));
            if (InHeadless(row)) return Tooltip(row, textOrKey);
            UnityEngine.UI.Toggle t = ObjectOf(row).GetComponentInChildren<UnityEngine.UI.Toggle>(true);
            return Tooltips.Add(onLabel ? LabelOf(t).gameObject : t.gameObject, textOrKey);
        }

        /// <summary>A tooltip on a part whose text changes (<see cref="Tooltips.Add(GameObject, Func{string})"/>); a headless node's tip.</summary>
        public static TooltipTrigger Tooltip(IPart part, Func<string> text)
        {
            if (part == null) throw NoPart(nameof(part));
            if (!InHeadless(part)) return Tooltips.Add(ObjectOf(part), text);
            part.Node.ReadsTip(() => Loc(text()));
            return null;
        }
    }
}
