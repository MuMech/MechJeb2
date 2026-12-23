using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit.Agent
{
    public static partial class UiAgent
    {
        // ---- a window's layout, for a client that draws the window (/snapshot?layout=true) ----

        /// <summary>
        /// A window's outline in screen order, as "layout", from its description alone (<see cref="SpecOutline"/>), the same for a
        /// drawn, a hidden and a headless window: the controls written in "controls" (by ref), and what joins them on screen:
        /// <c>{"text": t}</c> a plain label, <c>{"header": t}</c> a section header, <c>{"rule": true}</c> a hairline,
        /// <c>{"row": [...]}</c> side by side (a horizontal group, or a flow that wraps), <c>{"table": [{"cells": [[...], ...]}, ...], "flex": n}</c>
        /// rows of cells in shared columns (a property grid), <c>{"col": [...]}</c> stacked inside a row, <c>{"frame": [...]}</c> a box,
        /// <c>{"fold": ref, "items": [...]}</c> a folding header and its open content, <c>{"bar": [...]}</c> the title bar's controls (first),
        /// and <c>{"popover": [...]}</c> an open popover's panel (last). A row that wraps adds <c>"wrap": true</c>, a grid its columns
        /// <c>"cols": n</c>; <c>{"space": true}</c> is room in a row or an empty cell, <c>{"sources": ref}</c> a list's add sources. A switch or a
        /// check box drawn with its text is a row of the two. A text, a space and a row or column inside a row add how they sit
        /// (<see cref="SpecOutline.WriteLook"/>: grow, w, align, wrap, tone).
        /// Then "parts", the controls that are part of another one (a table's cells and headers, a list's rows), which a client that
        /// draws that one whole leaves out; "styles", each control's style part by ref; "looks", by ref, <c>grow</c> (it takes the width
        /// left in its row), <c>align</c> and <c>wrap</c>; and "icons", each icon button's icon by ref, an index in /icons
        /// (<see cref="IconsAnswer"/>). No measured size: a client sizes the window and its parts by what they hold; "w" is a width
        /// a view gave a cell of a hand-made column.
        /// A drawn part's node holds what its factory recorded. Where it says nothing of how the part sits, its view does: whether it
        /// takes the width left or was given a width (its layout element), and a text's side, wrap and tone.
        /// </summary>
        static void WriteLayout(JsonWriter j, KodeWindow w, List<Control> list, bool readouts)
        {
            outline.Clear();
            placed.Clear();
            parts.Clear();
            // a drawn part says on its node how its view placed it in its row, as a headless one's factory and handles do: it takes the
            // width left, or it was given a width (a cell of a hand-made column)
            if (!w.IsHeadlessWindow)
                foreach (SpecNode d in w.Spec.Root.Descendants())
                {
                    if (!(d.View is GameObject go) || go == null) continue;
                    LayoutElement le = PlacedBy(go, d.Parent?.View as GameObject);
                    if (le == null) continue;
                    bool grows = le.flexibleWidth > 0;
                    d.Measure(grows, !grows && le.preferredWidth >= 1 && le.minWidth >= 1 ? le.preferredWidth : 0);
                }
            for (int i = 0; i < list.Count; i++)
            {
                Control c = list[i];
                if (c.Anchor != null && !c.Anchor.activeInHierarchy || !readouts && c.Kind == "readout") continue;
                SpecNode n = NodeOfControl(w, c);
                // a control with no node of its own is part of what the node it sits in draws (a table's cell, a list's row)
                if (n == null || outline.RefOf(n) != null)
                {
                    parts.Add(c.Ref);
                    continue;
                }
                // a switch or a check box drawn in a row with its text: the row's node is the control, its text beside it
                if (c.Anchor != null && n.View is GameObject row && row != c.Anchor && IsToggle(n) && !string.IsNullOrEmpty(n.Text)
                    && row.GetComponentInChildren<TMP_Text>() is TMP_Text shown && !string.IsNullOrEmpty(shown.text))
                {
                    n.ShowsText = true;
                    n.Measure(true, n.PlacedWidth);
                }
                outline.Anchor(n, c.Ref);
                placed.Add(new KeyValuePair<SpecNode, Control>(n, c));
            }
            outlineJson.J = j;
            outline.Write(outlineJson, w.Spec.Root, w.IsHeadlessWindow ? null : w.TitleNode, outlineSource);
            outlineJson.J = null;
            // the controls that are part of another one's picture: a client that draws that one whole leaves them out
            j.OpenArray("parts");
            foreach (string r in parts) j.Value(r);
            j.CloseArray();
            parts.Clear();
            // the style part each control is painted as (the skin's rules for it in /theme)
            j.Open("styles");
            foreach (KeyValuePair<SpecNode, Control> a in placed)
            {
                string part = StyleOf(a.Value, outline.Holds(a.Key), a.Key);
                if (part != null) j.Prop(a.Value.Ref, part);
            }
            j.Close();
            // how each control sits: it takes the width left in its row, its text's side, its text wraps
            j.Open("looks");
            foreach (KeyValuePair<SpecNode, Control> a in placed)
            {
                SpecNode n = a.Key;
                string side = n.Align is TableAlignment given ? SpecOutline.SideName(given) : null;
                bool wraps = n.Wraps;
                // a drawn text the node says nothing of: as its view shows it
                bool button = a.Value.Kind == "button";
                if (side == null && !wraps && a.Value.Anchor != null && (button || a.Value.Kind == "readout"))
                {
                    TMP_Text tx = a.Value.Anchor.GetComponentInChildren<TMP_Text>();
                    side = tx != null ? SideOf(tx) : null;
                    if (button) side = side == "center" || tx == null ? null : side ?? "left";
                    wraps = tx != null && WrapsNow(tx);
                }
                if (!n.Grows && !wraps && side == null) continue;
                j.Open(a.Value.Ref);
                if (n.Grows) j.Prop("grow", true);
                if (side != null) j.Prop("align", side);
                if (wraps) j.Prop("wrap", true);
                j.Close();
            }
            j.Close();
            // each icon button's icon (Close, Undo, Edit…), an index in /icons: its node's, else its view's
            j.Open("icons");
            foreach (KeyValuePair<SpecNode, Control> a in placed)
            {
                Sprite s = a.Key.Icon as Sprite;
                if (s == null && a.Value.Anchor != null) s = IconSprite(a.Value.Anchor);
                int k = s != null ? IconIndex(s) : -1;
                if (k >= 0) j.Prop(a.Value.Ref, k);
            }
            j.Close();
            placed.Clear();
            outline.Clear();
        }

        // the controls the layout places, each with the node it is
        static readonly List<KeyValuePair<SpecNode, Control>> placed = new List<KeyValuePair<SpecNode, Control>>();

        static readonly List<string> parts = new List<string>();

        // the layout element that places a node's view in its row: its own, or that of the object between it and its parent's view
        static LayoutElement PlacedBy(GameObject go, GameObject parent)
        {
            for (Transform t = go.transform; t != null && t.gameObject != parent; t = t.parent)
            {
                LayoutElement le = t.GetComponent<LayoutElement>();
                if (le != null && (le.flexibleWidth > 0 || le.preferredWidth >= 1)) return le;
                if (parent == null) break;
            }
            return null;
        }

        static bool IsToggle(SpecNode n) => n.Kind == "Switch" || n.Kind == "CheckBox";

        // ---- how a drawn text sits in its cell ----

        // "right" or "center" (null: left), from the text's horizontal alignment (TMP: a bit each, left 1, centre 2, right 4)
        static string SideOf(TMP_Text tx) => ((int)tx.alignment & 4) != 0 ? "right" : ((int)tx.alignment & 2) != 0 ? "center" : null;

        // on more than one line now, at the width it has
        static bool WrapsNow(TMP_Text tx) => tx.enableWordWrapping && tx.textInfo != null && tx.textInfo.lineCount > 1;

        // a drawn text's width on the canvas, side, wrap and tone, in the object open now (SpecOutline.WriteLook's names)
        static void TextLook(JsonWriter j, TMP_Text tx)
        {
            string side = SideOf(tx);
            if (side != null) j.Prop("align", side);
            if (WrapsNow(tx)) j.Prop("wrap", true);
            string tone = ToneOf(tx.GetComponent<StyledPart>());
            // its tone's part is on a holder under it (KodeWindow.TonePart)
            for (int i = 0; tone == null && i < tx.transform.childCount; i++) tone = ToneOf(tx.transform.GetChild(i).GetComponent<StyledPart>());
            if (tone != null) j.Prop("tone", tone);
        }

        /// <summary>
        /// The controls of a headless window, from its shown nodes in the description's order: its commit targets (acted on through
        /// <see cref="ControlActions"/>), its buttons and folding headers (through their models), read-outs, meters and a mod's kinds.
        /// </summary>
        static List<Control> CollectHeadless(KodeWindow w)
        {
            var list = new List<Control>();
            string wref = RefOf(w);
            NameHeadlessButtons(w);
            CollectShown(w, wref, w.Spec.Root, list);
            headlessButtonIds.Clear();
            return list;
        }

        // the shown nodes under n, in the description's order: a hidden node's subtree is skipped whole, so each node's own conditions
        // are asked once (not once per node below it)
        static void CollectShown(KodeWindow w, string wref, SpecNode parent, List<Control> list)
        {
            IReadOnlyList<SpecNode> kids = parent.Children;
            for (int i = 0; i < kids.Count; i++)
            {
                SpecNode n = kids[i];
                if (n.Removed) continue;
                // a getter of this window's view that throws: this node shows the error, the other windows and controls are listed
                // (what is inside a node whose visibility threw is left out with it)
                Control c = null;
                bool inside = true;
                try
                {
                    if (!n.VisibleNow) continue;
                }
                catch (Exception e)
                {
                    inside = false;
                    c = FailedNode(w, n, e);
                }
                if (inside)
                    try
                    {
                        c = HeadlessControl(w, wref, n);
                    }
                    catch (Exception e)
                    {
                        c = FailedNode(w, n, e);
                    }
                if (c != null)
                {
                    c.Part = n;
                    c.Module = w.ModuleName;
                    // a headless window's fold is drawn by the page: its title keeps the normal tone
                    if (c.Error == null && n.Tone != null) c.Tone = SpecOutline.ToneName(n.ToneNow);
                    list.Add(c);
                }
                if (inside) CollectShown(w, wref, n, list);
            }
        }

        // the nodes whose read threw, logged once each (forgotten in bulk: a window rebuilt makes new nodes)
        static readonly HashSet<SpecNode> failedNodes = new HashSet<SpecNode>();

        static Control FailedNode(KodeWindow w, SpecNode n, Exception e)
        {
            if (failedNodes.Count > 256) failedNodes.Clear();
            if (failedNodes.Add(n)) KodeLog.Error($"agent: reading a control of the headless window \"{TitleOf(w)}\" threw (logged once; it shows as an error):", e);
            return new Control
            {
                Ref = refs.Of(w.Serial, 'r', n.Serial), Kind = "readout", Window = w, Label = Clean(n.Name ?? n.TextKey ?? n.Text ?? ""),
                Error = "this control could not be read: " + e.Message, Enabled = false, Actions = NoActions
            };
        }

        // each button node's id in a headless window, numbered as the drawn window numbers its buttons (ControlMatch.ButtonIds): in the
        // description's order, hidden ones included, so a button has one id in both forms and a hidden row changes none
        static readonly Dictionary<SpecNode, string> headlessButtonIds = new Dictionary<SpecNode, string>();
        static readonly List<SpecNode> headlessButtons = new List<SpecNode>();

        static void NameHeadlessButtons(KodeWindow w)
        {
            headlessButtonIds.Clear();
            headlessButtons.Clear();
            buttonNames.Clear();
            AddButtonNodes(w.Spec.Root);
            NumberButtons(w);
            for (int i = 0; i < headlessButtons.Count; i++) headlessButtonIds[headlessButtons[i]] = buttonIds[i];
            headlessButtons.Clear();
            buttonNames.Clear();
        }

        // the button nodes under parent, in the description's order, hidden ones too (not the removed ones)
        static void AddButtonNodes(SpecNode parent)
        {
            IReadOnlyList<SpecNode> kids = parent.Children;
            for (int i = 0; i < kids.Count; i++)
            {
                SpecNode n = kids[i];
                if (n.Removed) continue;
                if (n.Kind == SpecKinds.Button)
                {
                    headlessButtons.Add(n);
                    buttonNames.Add(n.Name ?? n.TextKey);
                }
                AddButtonNodes(n);
            }
        }

        static Control HeadlessControl(KodeWindow w, string wref, SpecNode n)
        {
            if (AgentKinds.Lists(n)) return FromNode(w, n, new Control(), new ControlInfo());
            if (n.Target != null)
            {
                if (n.Target.Removed) return null;
                ControlInfo info = ControlInfo.Of(n.Target);
                var t = new Control
                {
                    Ref = wref + "." + n.Target.Key, Kind = info.Kind, Label = Clean(KodeWindow.ShownLabel(info.Label)), Description = info.Description,
                    Value = info.Value, Items = info.Items, Sources = info.Sources, Id = n.Target.Id, Window = w, Target = n.Target,
                    Actions = info.Actions, Error = info.Error, Enabled = info.Enabled && n.EnabledNow, Range = info.Range, Invalid = info.Invalid
                };
                return t;
            }
            if (n.Model is IAgentControl m)
            {
                // the model's, asked with its node's title as the label (which stays where the model holds none: a folding header; a
                // meter takes it over its own); a label still empty: the tooltip, else the text near it
                ControlInfo info = modelScratch;
                info.Clear();
                info.Description = null;
                info.Label = KodeWindow.ShownLabel(n.Value != null ? n.Value() : n.Text);
                m.Read(null, info);
                string tip = n.Tip != null ? Clean(n.Tip()) : null;
                string label = Clean(info.Label);
                if (string.IsNullOrEmpty(label)) label = tip ?? SpecOutline.LabelNear(n, nodeText);
                return new Control
                {
                    Ref = refs.Of(w.Serial, RefLetter(info.Kind), n.Serial), Kind = info.Kind, Label = label, Description = info.Description ?? tip,
                    Id = headlessButtonIds.TryGetValue(n, out string bid) ? bid : n.Name, Window = w, Model = m, Value = info.Value, Items = info.Items, Sources = info.Sources, Range = info.Range,
                    Invalid = info.Invalid, Error = info.Error, Enabled = info.Enabled && n.EnabledNow, Busy = info.Busy,
                    Actions = info.Actions ?? NoActions, Mark = m is TableModel table ? table.Highlight : -1
                };
            }
            if (n.Kind == SpecKinds.Readout && n.Value != null)
                return new Control
                {
                    Ref = refs.Of(w.Serial, 'r', n.Serial), Kind = "readout", Window = w, Label = SpecOutline.LabelNear(n, nodeText),
                    Value = Clean(n.Value()), Actions = new string[0]
                };
            return null;
        }

        // ---- the outline from the window's description ----

        static readonly SpecOutline outline = new SpecOutline();
        static readonly OutlineJson outlineJson = new OutlineJson();
        static readonly OutlineSource outlineSource = new OutlineSource();

        /// <summary>
        /// The node a listed control is: its own, a mod's, the node recorded for its anchor, else the node that carries its target or
        /// its model (a switch in its row). Null: none, a control that is part of what another node draws (a button a table draws).
        /// </summary>
        static SpecNode NodeOfControl(KodeWindow w, Control c) =>
            c.Part ?? c.Node ?? w.NodeOf(c.Anchor) ?? (c.Target != null ? w.NodeOfTarget(c.Target) : c.Model != null ? w.NodeOfModel(c.Model) : null);

        /// <summary>A node's text as shown (its value, else its localized text), cleaned; a folding header's title without its colon.</summary>
        static string NodeText(SpecNode n)
        {
            string s = n.Value != null ? n.Value() : n.Text != null ? KodeWindow.Loc(n.Text) : null;
            if (s != null && SpecOutline.HeaderOpen(n).HasValue) s = s.TrimEnd(':', ' ', '\u00A0');
            return Clean(s);
        }

        // a headless window's control's ref letter, by its kind as the model lists it (b, d, m as a drawn window's; n: any other)
        static char RefLetter(string kind) => kind == "button" ? 'b' : kind == "disclosure" ? 'd' : kind == "meter" ? 'm' : 'n';

        static readonly System.Func<SpecNode, string> nodeText = NodeText;

        sealed class OutlineJson : IOutlineWriter
        {
            public JsonWriter J;
            public void Value(string s) => J.Value(s);
            public void OpenObject() => J.Open();
            public void CloseObject() => J.Close();

            public void OpenArray(string name)
            {
                if (name == null) J.OpenArray();
                else J.OpenArray(name);
            }

            public void CloseArray() => J.CloseArray();
            public void Prop(string name, string value) => J.Prop(name, value);
            public void Prop(string name, bool value) => J.Prop(name, value);
            public void Prop(string name, int value) => J.Prop(name, value);
        }

        // what only a node's GameObjects hold: its text as shown, whether its object is active, and the cells of a property grid's row
        sealed class OutlineSource : IOutlineSource
        {
            public string TextOf(SpecNode n) => NodeText(n);

            // a view hidden by SetActive (a pooled row) is left out
            public bool Shown(SpecNode n) => !(n.View is GameObject go) || go == null || go.activeSelf;

            // the node's own looks; a drawn text the node says nothing of, as its view shows it
            public void Look(IOutlineWriter j, SpecNode n)
            {
                if (n.Align == null && !n.Wraps && n.Tone == null && n.View is GameObject go && go != null)
                {
                    TMP_Text tx = go.GetComponentInChildren<TMP_Text>(true);
                    if (tx != null)
                    {
                        if (n.Grows) j.Prop("grow", true);
                        if (n.PlacedWidth >= 1) j.Prop("w", (int)Math.Round(n.PlacedWidth));
                        TextLook(((OutlineJson)j).J, tx);
                        return;
                    }
                }
                SpecOutline.WriteLook(j, n);
            }
        }
    }
}
