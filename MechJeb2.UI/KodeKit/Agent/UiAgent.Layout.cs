using System.Collections.Generic;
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
        /// </summary>
        static void WriteLayout(JsonWriter j, KodeWindow w, List<Control> list, bool readouts)
        {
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
            j.OpenArray("layout");
            Transform title = w.TitleRow != null ? w.TitleRow.transform : null;
            if (title != null)
            {
                // the title bar's controls (Close, the undo icons); its title is the window's "title"
                j.Open().OpenArray("bar");
                for (int i = 0; i < title.childCount; i++)
                    if (title.GetChild(i).gameObject.activeSelf && layoutAnchors.TryGetValue(title.GetChild(i).gameObject, out Control c))
                        j.Value(c.Ref);
                j.CloseArray().Close();
            }
            Transform root = w.Root.transform;
            for (int i = 0; i < root.childCount; i++)
                if (root.GetChild(i) != title)
                    LayoutNode(j, root.GetChild(i), false);
            for (int p = 0; p < w.popovers.Count; p++)
            {
                if (w.popovers[p] == null || w.popovers[p].Panel == null || !w.popovers[p].IsOpen) continue;
                j.Open().OpenArray("popover");
                LayoutChildren(j, w.popovers[p].Panel, false);
                j.CloseArray().Close();
            }
            j.CloseArray();
            // its width on the canvas, for a client that draws it as wide as the game does
            j.Prop("width", Mathf.Round(w.Root.rectTransform.rect.width));
            // the style part each control is painted as (the skin's rules for it in /theme)
            j.Open("styles");
            foreach (KeyValuePair<GameObject, Control> a in layoutAnchors)
            {
                string part = StyleOf(a.Value, layoutAbove.Contains(a.Key));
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
        }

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
                    for (int i = 0; i < row.childCount; i++)
                    {
                        j.OpenArray();
                        if (row.GetChild(i).gameObject.activeSelf) LayoutNode(j, row.GetChild(i), true);
                        j.CloseArray();
                    }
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
