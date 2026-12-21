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

        // the controls written for the window, by the GameObject that anchors each, and the fold contents already written at their header
        static readonly Dictionary<GameObject, Control> layoutAnchors = new Dictionary<GameObject, Control>();
        static readonly HashSet<GameObject> layoutFolded = new HashSet<GameObject>();
        static readonly HashSet<GameObject> layoutAbove = new HashSet<GameObject>();

        /// <summary>
        /// The window's outline in screen order, as "layout": the controls written in "controls" (by ref), and what joins them on
        /// screen: <c>{"text": t}</c> a plain label, <c>{"header": t}</c> a section header, <c>{"rule": true}</c> a hairline,
        /// <c>{"row": [...]}</c> side by side (a horizontal group, or a flow that wraps), <c>{"table": [{"cells": [[...], ...]}, ...], "flex": n}</c> rows of cells in shared columns (a property grid; a hidden cell empty, keeping its column; column n takes the width left), <c>{"col": [...]}</c> stacked inside a row, <c>{"frame": [...]}</c> a boxed group (drawn in the skin's box), <c>{"grid": [...]}</c> a grid of cells,
        /// <c>{"fold": ref, "head": [...], "items": [...]}</c> a folding header, the controls in its header row (a summary; "head" left out when none) and its open content, <c>{"bar": [...]}</c> the title bar's
        /// controls (first), and <c>{"popover": [...]}</c> an open popover's panel (last); then "width", the window's width on the canvas, "styles", each control's style part by ref, "widths", each control's width on the canvas by ref (<see cref="ThemeAnswer"/>), and "icons", each icon button's icon by ref, an index in /icons (<see cref="IconsAnswer"/>). Shown objects only. Walked when the window
        /// is written whole: a text that changes without its window's list of controls changing is the one written then.
        /// The outline, its texts and the styles come from the window's description (<see cref="WriteOutline"/>); the inside of a node
        /// that has none of its own (a property grid's cells, what a widget is made of) from its objects. "width", "widths" and
        /// "icons" are the uGUI view's own, read from its objects: the description holds no sizes or sprites.
        /// </summary>
        static void WriteLayout(JsonWriter j, KodeWindow w, List<Control> list, bool readouts)
        {
            if (w.IsHeadlessWindow)
            {
                WriteHeadlessLayout(j, w, list, readouts);
                return;
            }
            layoutAnchors.Clear();
            layoutFolded.Clear();
            layoutAbove.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                Control c = list[i];
                if (c.Anchor == null || !c.Anchor.activeInHierarchy || (!readouts && c.Kind == "readout")) continue;
                if (!layoutAnchors.ContainsKey(c.Anchor)) layoutAnchors.Add(c.Anchor, c);
            }
            // what holds a control: a control holding others (a split's panels, a list's rows, a table grid's cells) is written as a box
            // with its contents, and a selectable the bridge doesn't list (an item list's row) is walked rather than skipped
            Transform stop = w.Root.transform;
            foreach (KeyValuePair<GameObject, Control> a in layoutAnchors)
                for (Transform p = a.Key.transform.parent; p != null && p != stop; p = p.parent)
                    if (!layoutAbove.Add(p.gameObject))
                        break;
            WriteOutline(j, w);
            // its width on the canvas, for a client that draws it as wide as the game does
            j.Prop("width", Mathf.Round(w.Root.rectTransform.rect.width));
            // the style part each control is painted as (the skin's rules for it in /theme)
            j.Open("styles");
            foreach (KeyValuePair<GameObject, Control> a in layoutAnchors)
            {
                SpecNode n = NodeOfControl(w, a.Value);
                string part = StyleOf(a.Value, n != null ? outline.Holds(n) : layoutAbove.Contains(a.Key), n);
                if (part != null) j.Prop(a.Value.Ref, part);
            }
            j.Close();
            // each control's width on the canvas (a field as narrow as the game draws it)
            j.Open("widths");
            foreach (KeyValuePair<GameObject, Control> a in layoutAnchors)
                if (a.Key.transform is RectTransform rt)
                    j.Prop(a.Value.Ref, Mathf.Round(rt.rect.width));
            j.Close();
            // each icon button's icon (Close, Undo, Edit…), an index in /icons
            WriteIcons(j, layoutAnchors);
            outline.Clear();
        }

        // ---- a headless window (KodeWindow.HeadlessSpec): its nodes only ----

        static readonly List<Control> headlessAnchored = new List<Control>();

        /// <summary>
        /// A headless window's "layout" and "styles", from its nodes alone (<see cref="SpecOutline"/>): it has no title bar, no width,
        /// no "widths" and no "icons" (no uGUI view to measure). A page lays it out with its own CSS.
        /// </summary>
        static void WriteHeadlessLayout(JsonWriter j, KodeWindow w, List<Control> list, bool readouts)
        {
            outline.Clear();
            headlessAnchored.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                Control c = list[i];
                SpecNode n = c.Part ?? c.Node;
                if (n == null || !readouts && c.Kind == "readout") continue;
                outline.Anchor(n, c.Ref);
                headlessAnchored.Add(c);
            }
            outlineJson.J = j;
            outline.Write(outlineJson, w.Spec.Root, null, outlineSource);
            outlineJson.J = null;
            j.Open("styles");
            foreach (Control c in headlessAnchored)
            {
                SpecNode n = c.Part ?? c.Node;
                string part = StyleOf(c, outline.Holds(n), n);
                if (part != null) j.Prop(c.Ref, part);
            }
            j.Close();
            headlessAnchored.Clear();
            outline.Clear();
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
                    Actions = info.Actions ?? NoActions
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
        /// The node a listed control is: a mod's own node, else the node recorded for its anchor itself (null: none, a control drawn
        /// inside a node, as a check box in its row or a button a table draws).
        /// </summary>
        static SpecNode NodeOfControl(KodeWindow w, Control c) => c.Node ?? w.NodeOf(c.Anchor);

        /// <summary>
        /// "layout" from the window's nodes (<see cref="SpecOutline"/>): each listed control placed by its node, the texts and the shapes
        /// from the nodes' kinds, texts and visibility. What the description doesn't hold, the inside of a node no node describes (a
        /// widget made of parts, a list's pooled rows, a control with no node of its own), comes from that node's GameObjects as before.
        /// </summary>
        static void WriteOutline(JsonWriter j, KodeWindow w)
        {
            outline.Clear();
            foreach (KeyValuePair<GameObject, Control> a in layoutAnchors)
            {
                SpecNode n = NodeOfControl(w, a.Value);
                if (n != null) outline.Anchor(n, a.Value.Ref);
                else outline.Inside(w.NodeAt(a.Key.transform));
            }
            outlineJson.J = j;
            outline.Write(outlineJson, w.Spec.Root, w.TitleNode, outlineSource);
            outlineJson.J = null;
        }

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

            public bool Interior(IOutlineWriter j, SpecNode n, bool inRow, bool asNode)
            {
                if (!(n.View is GameObject go) || go == null) return false;
                JsonWriter jw = ((OutlineJson)j).J;
                if (asNode) LayoutNode(jw, go.transform, inRow);
                else if (SpecOutline.IsPopover(n)) LayoutChildren(jw, go.transform, false);
                else LayoutGroup(jw, go.transform, false);
                return true;
            }

            public bool Cells(IOutlineWriter j, SpecNode row)
            {
                if (!(row.View is GameObject go) || go == null) return false;
                RowCells(((OutlineJson)j).J, go.transform);
                return true;
            }
        }

        // ---- the inside of a node the description doesn't break down, from its objects ----

        // the controls inside a folding header's row, depth first (a summary read-out), opening "head" at the first
        static void HeadRefs(JsonWriter j, Transform t, ref bool head)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                Transform x = t.GetChild(i);
                if (!x.gameObject.activeSelf) continue;
                if (layoutAnchors.TryGetValue(x.gameObject, out Control hc))
                {
                    if (!head) j.OpenArray("head");
                    head = true;
                    j.Value(hc.Ref);
                }
                HeadRefs(j, x, ref head);
            }
        }

        static void LayoutChildren(JsonWriter j, Transform t, bool inRow)
        {
            for (int i = 0; i < t.childCount; i++) LayoutNode(j, t.GetChild(i), inRow);
        }

        static void LayoutNode(JsonWriter j, Transform t, bool inRow)
        {
            GameObject go = t.gameObject;
            if (!go.activeSelf || layoutFolded.Contains(go)) return;
            if (layoutAnchors.TryGetValue(go, out Control c))
            {
                if (c.Disclosure == null)
                {
                    if (!layoutAbove.Contains(go))
                    {
                        j.Value(c.Ref);
                        return;
                    }
                    // its contents in its own group (a table grid's row of columns, a split's panels)
                    j.Open().Prop("box", c.Ref).OpenArray("items");
                    LayoutGroup(j, t, false);
                    j.CloseArray().Close();
                    return;
                }
                // a folding header: the controls in its header row (a summary read-out), then its content when open (a sibling panel,
                // written here and skipped where it lies)
                j.Open().Prop("fold", c.Ref);
                bool head = false;
                HeadRefs(j, t, ref head);
                if (head) j.CloseArray();
                j.OpenArray("items");
                GameObject content = c.Disclosure.Content;
                if (content != null)
                {
                    layoutFolded.Add(content);
                    if (content.activeSelf) LayoutChildren(j, content.transform, false);
                }
                j.CloseArray().Close();
                return;
            }
            if (go.name == "Rule")
            {
                j.Open().Prop("rule", true).Close();
                return;
            }
            // a label: what isn't a control and holds text (a control's own texts are under its anchor, never reached)
            TMP_Text tx = go.GetComponent<TMP_Text>();
            if (tx != null)
            {
                // what TMP shows (a CharText value, SetCharArray, never reaches .text); a text not drawn yet has only .text
                string s = Clean(tx.GetParsedText());
                if (s.Length == 0) s = Clean(tx.text);
                if (s.Length > 0) j.Open().Prop(go.name == KodeWindow.HeaderName ? "header" : "text", s).Close();
                return;
            }
            if (!layoutAbove.Contains(go) && go.GetComponent<Selectable>() != null) return; // a selectable the bridge doesn't list, holding none
            if (go.name == "Box" && go.GetComponent<LayoutPanel>() != null)
            {
                // a boxed group (KodeWindow.Box): its contents inside the skin's box
                j.Open().OpenArray("frame");
                LayoutGroup(j, t, false);
                j.CloseArray().Close();
                return;
            }
            LayoutGroup(j, t, inRow);
        }

        // a property grid row's cells, each its children in an array (a hidden cell empty)
        static void RowCells(JsonWriter j, Transform row)
        {
            for (int i = 0; i < row.childCount; i++)
            {
                j.OpenArray();
                if (row.GetChild(i).gameObject.activeSelf) LayoutNode(j, row.GetChild(i), true);
                j.CloseArray();
            }
        }

        // an object's children in the node of its layout group: a table, a row, a grid, a column inside a row, else spliced in its parent's
        static void LayoutGroup(JsonWriter j, Transform t, bool inRow)
        {
            GameObject go = t.gameObject;
            TableLayout table = go.GetComponent<TableLayout>();
            if (table != null)
            {
                // rows of cells in shared columns (a property grid): each shown row's cells, a hidden one empty, as TableLayout keeps its column
                j.Open().Prop("flex", table.FlexibleColumn).OpenArray("table");
                for (int r = 0; r < t.childCount; r++)
                {
                    Transform row = t.GetChild(r);
                    if (!row.gameObject.activeSelf) continue;
                    j.Open();
                    // a row that is a control itself (a meter's bar row): its ref, its cells the label and value around it
                    if (layoutAnchors.TryGetValue(row.gameObject, out Control rc)) j.Prop("control", rc.Ref);
                    j.OpenArray("cells");
                    RowCells(j, row);
                    j.CloseArray().Close();
                }
                j.CloseArray().Close();
                return;
            }
            if (go.GetComponent<HorizontalLayoutGroup>() != null || go.GetComponent<FlowLayout>() != null)
            {
                j.Open().OpenArray("row");
                LayoutChildren(j, t, true);
                j.CloseArray().Close();
            }
            else if (go.GetComponent<GridLayoutGroup>() != null || go.GetComponent<UniformGridLayout>() != null)
            {
                j.Open().OpenArray("grid");
                LayoutChildren(j, t, false);
                j.CloseArray().Close();
            }
            else if (inRow && go.GetComponent<VerticalLayoutGroup>() != null)
            {
                j.Open().OpenArray("col");
                LayoutChildren(j, t, false);
                j.CloseArray().Close();
            }
            else LayoutChildren(j, t, inRow);
        }
    }
}
