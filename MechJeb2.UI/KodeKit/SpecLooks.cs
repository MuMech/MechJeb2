using System;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// Puts a node's looks on the uGUI object drawn for it. A view's helper writes the look on the node; the node tells its window
    /// (<see cref="WindowSpec.LookTouched"/>), and <see cref="Touched"/> writes that look on the object at once. A node drawn by a
    /// renderer has the looks its recorder gave it written by <see cref="Rendered"/>, once its object is built.
    /// A look of the object's place (its widths, what it takes of the room left) is written property by property: one the node says
    /// nothing of stays as the object was built, and goes back to that when the node's look is taken back.
    /// </summary>
    public static class SpecLooks
    {
        // a layout element's properties as built, and what was last written over each (null: nothing)
        sealed class Placed
        {
            public bool Noted;
            public float BuiltFlexibleWidth, BuiltFlexibleHeight, BuiltPreferredWidth, BuiltMinWidth, BuiltPreferredHeight, BuiltMinHeight;
            public float? FlexibleWidth, FlexibleHeight, PreferredWidth, MinWidth, PreferredHeight, MinHeight;
        }

        sealed class Applied
        {
            public readonly Placed Own = new Placed(), Cell = new Placed();
            public bool GroupNoted, TextNoted;
            public float BuiltSpacing;
            public Vector2 BuiltGridSpacing;
            public TextAnchor BuiltAnchor;
            public TextAlignmentOptions BuiltTextAlignment;
            public bool BuiltWraps;
            public StyledPart Role;
        }

        static Applied StateOf(SpecNode node)
        {
            if (node.RenderState is Applied a) return a;
            a = new Applied();
            node.RenderState = a;
            return a;
        }

        /// <summary>
        /// For a node its renderer just drew as <paramref name="go"/>: writes the looks its recorder gave it (a width, a side, a
        /// wrap), which the renderer's object doesn't have yet.
        /// </summary>
        public static void Rendered(GameObject go, SpecNode node)
        {
            if (!node.Stretch || node.Width != 0 || node.MinWidth != 0 || node.TakesWidth != null) Place(go, node);
            if (node.Spacing != -1 || node.VAlign != null) Group(go, node);
            if (node.Align != null) Align(go, node);
            if (node.Wraps) Wrap(go, node);
        }

        /// <summary>Writes the look <paramref name="look"/> of <paramref name="node"/>, just set, on the object drawn for it in <paramref name="w"/>.</summary>
        internal static void Touched(KodeWindow w, SpecNode node, Look look)
        {
            if (!(node.View is GameObject go) || go == null) return;
            switch (look)
            {
                case Look.Place:
                    Place(go, node);
                    break;
                case Look.Group:
                    Group(go, node);
                    break;
                case Look.Align:
                    Align(go, node);
                    break;
                case Look.Wrap:
                    Wrap(go, node);
                    break;
                case Look.WrapKind:
                    UIText wrapped = go.GetComponentInChildren<UIText>(true);
                    if (node.WrapKind == WrapKind.ToWidth) KodeWindow.WrapToWidth(wrapped);
                    else w.Wrap(wrapped);
                    break;
                case Look.Text:
                    TMP_Text text = KodeWindow.TextIn(go);
                    if (node.Overflows) text.overflowMode = TextOverflowModes.Overflow;
                    if (node.CatchesPointer) text.raycastTarget = true;
                    break;
                case Look.Tone:
                    Tone(w, go, node);
                    break;
                case Look.Strike:
                    Strike(w, go, node.Struck);
                    break;
                case Look.Color:
                    Color(w, go, (Func<Color?>)node.TextColor, node.TextOfButton);
                    break;
                case Look.Tip:
                    Tip(go, node);
                    break;
                case Look.Visible:
                    if (node.ShownWhenText) w.Show(KodeWindow.TextIn(go).gameObject, node.ShownWhen);
                    else w.ShowPart(node, go, node.ShownWhen);
                    break;
                case Look.Gate:
                    GateOn(w, go, node);
                    break;
                case Look.Padding:
                    if (node.Padding >= 0) KodeWindow.Padded(go.GetComponent<UIButton>(), node.Padding);
                    break;
                case Look.ShownText:
                    ShownText(go, node);
                    break;
                case Look.Clear:
                    KodeWindow.TextIn(go).GetComponent<UIText>().Text("");
                    break;
                case Look.WidthOfTexts:
                    WidthOfTexts(go, node.WidthTextsPadding, node.WidthTexts);
                    break;
                case Look.Ellipsis:
                    Ellipsis(go, node.EllipsisTip);
                    break;
                case Look.LeadIcon:
                    LeadIcon(go, (Sprite)node.LeadIcon, (Func<Color>)node.LeadIconColor, node.LeadIconName);
                    break;
                case Look.ScrollTop:
                    ScrollView scroll = go.GetComponentInChildren<ScrollView>(true);
                    if (scroll != null) scroll.Content.rectTransform.anchoredPosition = Vector2.zero;
                    break;
                case Look.Role:
                    Role(go, node);
                    break;
                case Look.Name:
                    KodeWindow.Rename(go, node.Name);
                    break;
                case Look.EditEnd:
                    Action ended = node.EditEnded;
                    go.GetComponentInChildren<TMP_InputField>().onEndEdit.AddListener(_ => ended());
                    break;
                case Look.ObjectName:
                    go.name = node.ObjectName;
                    break;
                case Look.Shown:
                    if (go.activeSelf != node.ShownByHand) go.SetActive(node.ShownByHand);
                    break;
                case Look.ToneOfTexts:
                    foreach (UIText t in go.GetComponentsInChildren<UIText>(true)) KodeWindow.ToneText(t, (KodeWindow.Tone)node.FixedTone);
                    break;
                case Look.Theme:
                    w.Behaviour.ThemeOverride = (Func<Theme>)node.Theme;
                    w.Behaviour.Restyle(); // the frame and title bar were styled before the override existed
                    break;
                case Look.Title:
                    Title(w, node.Title);
                    break;
                case Look.Order:
                    if (node.DrawnBefore.View is GameObject before && before != null && before.transform.parent == go.transform.parent)
                        go.transform.SetSiblingIndex(SpecNode.IndexBefore(go.transform.GetSiblingIndex(), before.transform.GetSiblingIndex()));
                    break;
                case Look.Insets:
                    int[] room = node.Insets;
                    Layout padded = go.GetComponent<Layout>();
                    if (padded == null)
                        throw new InvalidOperationException($"the insets of a \"{node.Kind}\" node: its object \"{go.name}\" has no Layout to pad (only a row, a column or a panel has)");
                    padded.Padding(room[0], room[1], room[2], room[3]);
                    break;
                case Look.ThemedWidth:
                    var width = (Func<Theme, float>)node.ThemedWidth;
                    LayoutElement cell = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
                    KodeWindow.Styled(go, th => cell.preferredWidth = cell.minWidth = width(th));
                    break;
                case Look.Labels:
                    Labels(w, go.GetComponent<UIButton>(), node.Labels);
                    break;
                case Look.Float:
                    Float(go, node.Floats);
                    break;
                case Look.SideArrows:
                    SideArrows(w, go.GetComponent<UIButton>(), (Func<Sprites.Direction>)node.SideArrows);
                    break;
                case Look.Behaviour:
                    SpecGestures.Attach(w, node);
                    break;
            }
        }

        // the title bar's text, written when what it is read from changes
        static void Title(KodeWindow w, Func<string> title)
        {
            TMP_Text text = w.TitleRow.GetComponentInChildren<TMP_Text>();
            string shown = title();
            w.AddSync(() =>
            {
                string s = title();
                if (s == shown) return;
                shown = s;
                text.text = s;
            });
        }

        // ---- its place in its parent's layout ----

        static void Place(GameObject go, SpecNode node)
        {
            Applied a = StateOf(node);
            bool own = node.Width > 0 && node.WidthIn == null, fixedOwn = own && !node.WidthLoose;
            Write(go, a.Own,
                // 0, not -1: a grid itself asks for flexible width
                fixedOwn || node.KeepsWidth || !node.Stretch ? 0 : node.TakesWidth is bool tw ? (tw ? 1 : -1) : (float?)null,
                !node.Stretch ? 0 : node.TakesHeight is bool th ? (th ? 1 : -1) : (float?)null,
                own ? node.Width : node.HasSize ? node.SizeWidth : node.Share ? 0 : (float?)null,
                fixedOwn ? node.Width : node.HasSize ? node.SizeWidth : node.MinWidth > 0 ? node.MinWidth : (float?)null,
                node.HasSize ? node.SizeHeight : (float?)null,
                node.HasSize ? node.SizeHeight : (float?)null);
            if (node.WidthIn == null || !(node.WidthIn.Body.View is GameObject row) || row == null) return;
            // the cell that stands for it in the row: its ancestor that is the row's own child (the one the row's layout sizes)
            Transform cell = go.transform, rowObject = row.transform;
            while (cell.parent != null && cell.parent != rowObject) cell = cell.parent;
            bool given = node.Width > 0, fixedCell = given && !node.WidthLoose;
            Write(cell.gameObject, a.Cell, fixedCell ? 0 : (float?)null, null, given ? node.Width : (float?)null,
                fixedCell ? node.Width : (float?)null, null, null);
        }

        static void Write(GameObject go, Placed p, float? flexibleWidth, float? flexibleHeight, float? preferredWidth, float? minWidth,
            float? preferredHeight, float? minHeight)
        {
            if (flexibleWidth == p.FlexibleWidth && flexibleHeight == p.FlexibleHeight && preferredWidth == p.PreferredWidth
                && minWidth == p.MinWidth && preferredHeight == p.PreferredHeight && minHeight == p.MinHeight)
                return;
            LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (!p.Noted)
            {
                p.Noted = true;
                p.BuiltFlexibleWidth = le.flexibleWidth;
                p.BuiltFlexibleHeight = le.flexibleHeight;
                p.BuiltPreferredWidth = le.preferredWidth;
                p.BuiltMinWidth = le.minWidth;
                p.BuiltPreferredHeight = le.preferredHeight;
                p.BuiltMinHeight = le.minHeight;
            }
            if (flexibleWidth != p.FlexibleWidth) le.flexibleWidth = (p.FlexibleWidth = flexibleWidth) ?? p.BuiltFlexibleWidth;
            if (flexibleHeight != p.FlexibleHeight) le.flexibleHeight = (p.FlexibleHeight = flexibleHeight) ?? p.BuiltFlexibleHeight;
            if (preferredWidth != p.PreferredWidth) le.preferredWidth = (p.PreferredWidth = preferredWidth) ?? p.BuiltPreferredWidth;
            if (minWidth != p.MinWidth) le.minWidth = (p.MinWidth = minWidth) ?? p.BuiltMinWidth;
            if (preferredHeight != p.PreferredHeight) le.preferredHeight = (p.PreferredHeight = preferredHeight) ?? p.BuiltPreferredHeight;
            if (minHeight != p.MinHeight) le.minHeight = (p.MinHeight = minHeight) ?? p.BuiltMinHeight;
        }

        // ---- a row's or a column's gap and where its parts stand ----

        // false: the object lays nothing out (its look is its text's)
        static bool Group(GameObject go, SpecNode node)
        {
            LayoutGroup group = go.GetComponent<LayoutGroup>();
            var line = group as HorizontalOrVerticalLayoutGroup;
            var grid = group as GridLayoutGroup;
            if (line == null && grid == null) return false;
            Applied a = StateOf(node);
            if (!a.GroupNoted)
            {
                a.GroupNoted = true;
                a.BuiltAnchor = group.childAlignment;
                if (line != null) a.BuiltSpacing = line.spacing;
                else a.BuiltGridSpacing = grid.spacing;
            }
            int gap = Mathf.RoundToInt(node.Spacing);
            if (line != null) line.spacing = node.Spacing >= 0 ? gap : a.BuiltSpacing;
            else grid.spacing = node.Spacing >= 0 ? new Vector2(gap, gap) : a.BuiltGridSpacing;
            // a side or a height given: the other is the middle of its height, the left of its width
            if (node.VAlign == null && node.Align == null) group.childAlignment = a.BuiltAnchor;
            else
            {
                int row = node.VAlign == VerticalAlign.Top ? 0 : node.VAlign == VerticalAlign.Bottom ? 2 : 1;
                int column = node.Align == TableAlignment.Right ? 2 : node.Align == TableAlignment.Center ? 1 : 0;
                group.childAlignment = (TextAnchor)(row * 3 + column);
            }
            return true;
        }

        // a row's parts at a side, or a text's side; a button's text on the left has its content on the left too
        static void Align(GameObject go, SpecNode node)
        {
            // a field lines its own text up, for what it holds and whether the text fits (EditFields.Align)
            if (go.GetComponent<TMP_InputField>() != null) return;
            UIButton button = go.GetComponent<UIButton>();
            if (button == null && Group(go, node)) return;
            if (button != null && node.Align == TableAlignment.Left) button.Content.ChildAlignment(TextAnchor.MiddleLeft);
            TMP_Text text = Text(go, StateOf(node));
            if (text == null) return;
            text.alignment = node.Align == TableAlignment.Right ? TextAlignmentOptions.Right
                : node.Align == TableAlignment.Center ? TextAlignmentOptions.Center
                : node.Align == TableAlignment.Left ? TextAlignmentOptions.Left : StateOf(node).BuiltTextAlignment;
        }

        static void Wrap(GameObject go, SpecNode node)
        {
            Applied a = StateOf(node);
            TMP_Text text = Text(go, a);
            if (text != null) text.enableWordWrapping = node.Wraps || a.BuiltWraps;
        }

        // the object's text, its alignment and wrap as built noted the first time
        static TMP_Text Text(GameObject go, Applied a)
        {
            TMP_Text text = KodeWindow.TextIn(go);
            if (text != null && !a.TextNoted)
            {
                a.TextNoted = true;
                a.BuiltTextAlignment = text.alignment;
                a.BuiltWraps = text.enableWordWrapping;
            }
            return text;
        }

        // a button painted as the role its style part names: the first one makes its part, with the labels and icons it has then
        static void Role(GameObject go, SpecNode node)
        {
            Applied a = StateOf(node);
            if (a.Role != null) a.Role.Part = node.Part;
            else a.Role = KodeWindow.RolePart(go.GetComponent<UIButton>(), node.Part);
        }

        // ---- what a text shows ----

        static void Tone(KodeWindow w, GameObject go, SpecNode node)
        {
            TMP_Text text = KodeWindow.TextIn(go);
            if (node.FixedTone is StatusTone tone)
            {
                KodeWindow.ToneText(text, (KodeWindow.Tone)tone);
                return;
            }
            Func<StatusTone> read = node.Tone;
            w.ToneText(text, () => (KodeWindow.Tone)read(), node.TextOfButton);
        }

        // read against the text's own style each frame, so a restyle that resets it is struck again
        static void Strike(KodeWindow w, GameObject go, Func<bool> struck)
        {
            TMP_Text text = KodeWindow.TextIn(go);
            w.AddSync(() =>
            {
                bool s = struck();
                if (s == ((text.fontStyle & FontStyles.Strikethrough) != 0)) return;
                if (s) text.fontStyle |= FontStyles.Strikethrough;
                else text.fontStyle &= ~FontStyles.Strikethrough;
            });
        }

        static void Color(KodeWindow w, GameObject go, Func<Color?> color, bool button)
        {
            StyledPart styled = KodeWindow.TonePart(go.GetComponentInChildren<TMP_Text>(), KodeWindow.Tone.Normal, button);
            styled.OwnText = color();
            w.AddSync(() => styled.OwnText = color());
        }

        // the tooltip on the object the pointer is over; the node then reads the text its object shows
        static void Tip(GameObject go, SpecNode node)
        {
            GameObject on = go;
            switch (node.TipPlace)
            {
                case TipPlace.Text:
                    TMP_Text text = KodeWindow.TextIn(go);
                    text.raycastTarget = true;
                    on = text.gameObject;
                    break;
                case TipPlace.GridLabel:
                    if (go.transform.childCount < 2)
                        throw new InvalidOperationException($"the tooltip of a \"{node.Kind}\" node: its object \"{go.name}\" has no label cell (a property grid's row has it second)");
                    on = go.transform.GetChild(1).gameObject;
                    break;
                case TipPlace.Switch:
                case TipPlace.SwitchLabel:
                case TipPlace.SwitchAround:
                    Toggle t = go.GetComponentInChildren<Toggle>(true);
                    on = node.TipPlace == TipPlace.SwitchAround ? t.transform.parent.gameObject
                        : node.TipPlace == TipPlace.SwitchLabel ? KodeWindow.LabelOf(t).gameObject : t.gameObject;
                    break;
            }
            TooltipTrigger trigger = node.TipSource is Func<string> read ? Tooltips.Add(on, read) : Tooltips.Add(on, (string)node.TipSource);
            if (trigger != null) node.ReadsTip(trigger.Text);
        }

        // a button's, a header's or a label's text; a raw text is shown as it is, a '#' at its start included
        static void ShownText(GameObject go, SpecNode node)
        {
            string shown = node.Text;
            TMP_Text t = KodeWindow.TextIn(go);
            if (!node.TextIsRaw)
            {
                KodeWindow.SetText(t, shown);
                return;
            }
            UIButton b = go.GetComponent<UIButton>();
            if (b != null)
            {
                b.Text(shown);
                return;
            }
            UIText ui = t.GetComponent<UIText>();
            if (ui != null) ui.Text(shown);
            else t.text = shown;
        }

        // measured again on a restyle
        static void WidthOfTexts(GameObject go, float padding, string[] texts)
        {
            LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            KodeWindow.Styled(go, th =>
            {
                float width = 0;
                foreach (string t in texts) width = Mathf.Max(width, TextMeasure.Measure(t, th).x);
                le.minWidth = le.preferredWidth = Mathf.Ceil(width + padding);
            });
        }

        // a button's text gets the width of its longest label, measured again when the theme changes the font or its size, and on a
        // language change
        static void Labels(KodeWindow w, UIButton b, string[] labels)
        {
            TMP_Text t = b.ChildText.tmpText;
            LayoutElement le = b.ChildText.GetComponent<LayoutElement>() ?? b.ChildText.gameObject.AddComponent<LayoutElement>();
            float size = -1;
            TMP_FontAsset font = null;
            Theme theme = null;
            KodeWindow.Styled(b.gameObject, th =>
            {
                theme = th;
                size = -1;
            });
            w.Behaviour.AddRelocalize(() => size = -1);
            w.AddSync(() =>
            {
                if (theme == null || t.fontSize == size && t.font == font) return;
                size = t.fontSize;
                font = t.font;
                float widest = 0;
                for (int i = 0; i < labels.Length; i++)
                    widest = Mathf.Max(widest, TextMeasure.MeasureStyled(KodeWindow.Loc(labels[i]), theme, t.fontSize, t.fontStyle).x);
                le.minWidth = Mathf.Ceil(widest);
            });
        }

        // out of its parent's layout, by its corner; Unity lays a child out unless all its layout elements ignore layout, and what
        // KodeKit draws has one at most
        static void Float(GameObject go, FloatPlace place)
        {
            var rt = (RectTransform)go.transform;
            if (place.Over?.View is GameObject over && over != null) rt.SetParent(over.transform, false);
            (go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>()).ignoreLayout = true;
            bool sized = place.Width > 0;
            if (!sized)
            {
                ContentSizeFitter fitter = go.AddComponent<ContentSizeFitter>();
                fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(place.AnchorX, place.AnchorY);
            rt.anchoredPosition = new Vector2(place.X, place.Y);
            if (sized) rt.sizeDelta = new Vector2(place.Width, place.Height);
        }

        // sprites, not characters: KSP's fonts have no arrows
        static void SideArrows(KodeWindow w, UIButton b, Func<Sprites.Direction> direction)
        {
            b.Content.Spacing(4);
            Sprites.Direction shown = direction();
            Image before = KodeWindow.AddIcon(b, Sprites.Arrow(shown), true), after = KodeWindow.AddIcon(b, Sprites.Arrow(shown), false);
            w.AddSync(() =>
            {
                Sprites.Direction d = direction();
                if (d == shown) return;
                shown = d;
                before.sprite = after.sprite = Sprites.Arrow(d);
            });
        }

        // a text that ends in "..." where it has no room, and shows the whole in its tooltip then
        static void Ellipsis(GameObject go, string full)
        {
            TMP_Text text = KodeWindow.TextIn(go);
            text.overflowMode = TextOverflowModes.Ellipsis;
            Tooltips.Add(go, () => text.isTextTruncated ? full : null);
        }

        // as high as the text, its colour read again on a restyle
        static void LeadIcon(GameObject go, Sprite icon, Func<Color> color, string name)
        {
            UIButton b = go.GetComponent<UIButton>();
            b.Content.Spacing(4);
            Image image = KodeWindow.AddIcon(b, icon, true);
            if (name != null) image.name = name;
            LayoutElement le = image.GetComponent<LayoutElement>();
            KodeWindow.Styled(image.gameObject, th =>
            {
                if (color != null) image.color = color();
                le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = th.FontSize + 4;
            });
        }

        // ---- whether it takes input ----

        static void GateOn(KodeWindow w, GameObject go, SpecNode node)
        {
            Func<bool> enabled = node.GatedWhen;
            switch (node.Gate)
            {
                case Gate.Group:
                case Gate.Lock:
                    // a lock keeps catching the pointer, so its tooltips still show
                    bool blocks = node.Gate == Gate.Group;
                    CanvasGroup group = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
                    bool shown = enabled();
                    group.interactable = shown;
                    if (blocks) group.blocksRaycasts = shown;
                    w.AddSync(() =>
                    {
                        bool on = enabled();
                        if (on == shown) return;
                        shown = on;
                        group.interactable = on;
                        if (blocks) group.blocksRaycasts = on;
                    });
                    break;
                case Gate.Control:
                    Selectable s = node.GateControl as Selectable;
                    if (s == null) s = go.GetComponentInChildren<Selectable>(true);
                    if (s == null) throw new ArgumentException("no Selectable in the part");
                    One(w, s, enabled);
                    break;
                case Gate.Buttons:
                    foreach (UIButton b in go.GetComponentsInChildren<UIButton>(true)) One(w, b.GetComponent<Button>(), enabled);
                    break;
            }
        }

        static void One(KodeWindow w, Selectable s, Func<bool> enabled)
        {
            s.interactable = enabled();
            w.AddSync(() =>
            {
                bool e = enabled();
                if (s.interactable != e) s.interactable = e;
            });
        }
    }
}
