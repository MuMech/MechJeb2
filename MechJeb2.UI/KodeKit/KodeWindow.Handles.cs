using System;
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

        /// <summary>The part a uGUI object built by a factory stands for (the nearest recorded one up its parents; a body is its section's).</summary>
        public static IPart PartOf(Component c) => c == null ? null : PartOf(c.gameObject);

        /// <summary>The part <paramref name="go"/> stands for; see <see cref="PartOf(Component)"/>.</summary>
        public static IPart PartOf(GameObject go)
        {
            KodeWindow w = go != null ? WindowOf(go.transform) : null;
            if (w == null) return null;
            SpecNode n = w.NodeOf(go) ?? w.NodeAt(go.transform);
            return n.Parent != null && n.Parent.Body == n ? n.Parent : n;
        }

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
            if (part == null) throw new ArgumentNullException(nameof(part), "no part (a popup's content has no window to record in)");
            SpecNode n = part.Node;
            Visible(ObjectOf(part), visible);
            SpecNode body = n.Body;
            if (body == n || !(body.View is GameObject bodyObject)) return;
            // the body follows the section's conditions and its own (open): the fold shows it on open, this hides it again while the
            // section is hidden (the header is, so nothing can open it then)
            void Apply()
            {
                bool on = n.VisibleNow && body.VisibleNow;
                if (bodyObject != null && bodyObject.activeSelf != on) bodyObject.SetActive(on);
            }
            // from the next sync, not now: a folded section's body stays active until the first sync so the view can fill it (FINDINGS
            // rule 4), and that sync runs before the window is first drawn
            syncs.Add(Apply);
        }

        /// <summary>A part's text in a tone (<see cref="ToneText(TMP_Text, Func{Tone}, bool)"/>); the part is a label.</summary>
        public void ToneText(IPart label, Func<Tone> tone) => ToneText(TextOf(label), tone);

        /// <summary>A part's text in a fixed tone; the part is a label.</summary>
        public static void ToneText(IPart label, Tone tone) => ToneText(TextOf(label), tone);

        /// <summary>A label part that wraps to the window width (<see cref="WrapToWidth(UIText)"/>).</summary>
        public static IPart WrapToWidth(IPart label)
        {
            WrapToWidth(ObjectOf(label).GetComponentInChildren<UIText>(true));
            return label;
        }

        /// <summary>A label part that wraps (<see cref="Wrap(UIText)"/>).</summary>
        public IPart Wrap(IPart label)
        {
            Wrap(ObjectOf(label).GetComponentInChildren<UIText>(true));
            return label;
        }

        /// <summary>Sets a label part's text, as <see cref="SetText(TMP_Text, string)"/> (a <c>#key</c> is localized).</summary>
        public static void SetText(IPart label, string text) => SetText(TextOf(label), text);

        /// <summary>The text a part shows (its label's, or its button's), for a tone or a read-back.</summary>
        public static TMP_Text TextOf(IPart part) => ObjectOf(part)?.GetComponentInChildren<TMP_Text>(true);

        /// <summary>A tooltip on a part (<see cref="Tooltips.Add(GameObject, string)"/>).</summary>
        public static TooltipTrigger Tooltip(IPart part, string textOrKey) => Tooltips.Add(ObjectOf(part), textOrKey);

        /// <summary>A tooltip on a part whose text changes (<see cref="Tooltips.Add(GameObject, Func{string})"/>).</summary>
        public static TooltipTrigger Tooltip(IPart part, Func<string> text) => Tooltips.Add(ObjectOf(part), text);
    }
}
