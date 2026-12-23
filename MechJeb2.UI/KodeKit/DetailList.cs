using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>What a <see cref="DetailList"/> shows on its rows: read each frame for the rows in view, with no allocation.</summary>
    public sealed class DetailListRows
    {
        /// <summary>How many rows can be read now (a row past it is left as it is).</summary>
        public Func<int> Count;

        /// <summary>A row's name, after its number: a string that changes rarely (the same one is returned until it does).</summary>
        public Func<int, string> Name;

        /// <summary>The rest of a row's first line, and its second line.</summary>
        public Action<CharText, int> First, Second;

        /// <summary>A click on a row.</summary>
        public Action<int> Click;

        /// <summary>The selected row, whose detail shows (-1: none), and the current row (-1: none).</summary>
        public Func<int> Selected, Current;

        /// <summary>Whether a row is marked (the warning tone).</summary>
        public Func<int, bool> Marked;

        /// <summary>The words for the selected and the current row where no colour says it (texts or '#keys').</summary>
        public string SelectedMark, CurrentMark;
    }

    /// <summary>
    /// A list of numbered two-line rows that change every frame (a route's waypoints with their distance and time), one of which is
    /// selected and shows a panel of controls, its detail.
    /// <list type="bullet">
    /// <item>Drawn: a virtual list (only the rows in view are built and written). The selected row is green, a marked one yellow,
    /// the current one filled; the detail sits under the selected row, which the list makes taller by it.</item>
    /// <item>Headless: a column with one row per item (a button that selects it, named by its number and name, then its two lines as
    /// one read-out and the words for selected and current), and the detail under the list. The rows are made for the items there
    /// are: <see cref="Sync"/> says when the window must be built again.</item>
    /// </list>
    /// </summary>
    public sealed class DetailList
    {
        /// <summary>A drawn row.</summary>
        public sealed class Row
        {
            public Layout Item;
            public TMP_Text Label;
            public CharText Text;
            internal StyledPart LabelTone, Background;
            internal int Tone = -1; // 0 normal, 1 selected, 2 marked
            internal bool Current;
        }

        sealed class Line
        {
            public SpecNode Button;
            public CharText Stats;
            public string Name;
        }

        readonly DetailListRows rows;
        readonly Func<int, bool> sync; // the form's that was built
        VirtualList<Row> list;
        Layout panel;
        float panelHeight = -1; // measured when first shown and after a restyle
        int panelFor = -2, panelVersion = -1;

        /// <summary>The drawn rows' virtual list (for tests); null in a headless window.</summary>
        public VirtualList<Row> Rows => list;

        /// <summary>
        /// Builds the list in <paramref name="parent"/> for <paramref name="count"/> items, <paramref name="height"/> high, and its
        /// detail with <paramref name="detail"/> (rows of labels, fields and buttons on the part it is given).
        /// </summary>
        public static DetailList On(KodeWindow w, IPart parent, float height, int count, DetailListRows rows, Action<IPart> detail) =>
            new DetailList(w, parent, height, count, rows, detail);

        DetailList(KodeWindow w, IPart parent, float height, int count, DetailListRows rows, Action<IPart> detail)
        {
            this.rows = rows ?? throw new ArgumentNullException(nameof(rows));
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            sync = KodeWindow.TwoForms<Func<int, bool>>(parent, () => BuildLines(w, parent, count, detail), () => BuildRows(w, parent, height, detail));
        }

        // the form a page draws: a line of parts per item, and the detail under them. Returns its sync.
        Func<int, bool> BuildLines(KodeWindow w, IPart parent, int count, Action<IPart> detail)
        {
            var lines = new List<Line>();
            IPart column = SpecRecorders.Container(parent, SpecKinds.Column);
            for (int i = 0; i < count; i++)
            {
                int index = i;
                IPart line = KodeWindow.Row(column);
                lines.Add(new Line
                {
                    Button = KodeWindow.Button(line, "[" + (i + 1) + "]", () => rows.Click(index), true).Node, Stats = KodeWindow.LiveText(line, "", true)
                });
                if (rows.SelectedMark != null) w.Visible(KodeWindow.Label(line, rows.SelectedMark), () => rows.Selected() == index);
                if (rows.CurrentMark != null) w.Visible(KodeWindow.Label(line, rows.CurrentMark), () => rows.Current() == index);
            }
            IPart under = KodeWindow.Panel(parent);
            w.Visible(under, HasDetail);
            detail(under);
            return n => SyncLines(lines, n);
        }

        // whether the detail shows: a row is selected and can be read
        bool HasDetail()
        {
            int s = rows.Selected();
            return s >= 0 && s < rows.Count();
        }

        // the form the game draws: a virtual list, and the detail among its rows. Returns its sync.
        Func<int, bool> BuildRows(KodeWindow w, IPart parent, float height, Action<IPart> detail)
        {
            list = new VirtualList<Row>(height, 0, Create, row => row.Item.rectTransform, Bind, 2);
            KodeWindow.Render(SpecRecorders.Container(parent, SpecKinds.List), new SpecArgs { Build = (ui, n) => list.DrawIn(w, ui, n) });
            // the detail is drawn in the list's content, under the selected row. A list owns its content, where nothing is
            // recorded: the panel's node is the list's next sibling, as the headless panel's is, and its controls are parts in it
            panel = list.Content.Add<Layout>("Detail");
            panel.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false);
            panel.FlexibleLayout(true, false);
            panel.Finish();
            panel.Spacing(1);
            RectTransform pr = panel.rectTransform;
            pr.anchorMin = new Vector2(0, 1);
            pr.anchorMax = new Vector2(1, 1);
            pr.pivot = new Vector2(0.5f, 1);
            KodeWindow.Styled(panel.gameObject, th => panelHeight = -1);
            w.Behaviour.AddRelocalize(() => panelHeight = -1);
            SpecNode node = w.RecordAt(parent, panel.gameObject, SpecKinds.Panel);
            node.AddVisible(HasDetail);
            detail(node);
            panel.gameObject.SetActive(false);
            return SyncRows;
        }

        Row Create(UIObject content)
        {
            var row = new Row();
            row.Item = content.Add<Layout>("Row");
            row.Item.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(1);
            row.Item.FlexibleLayout(true, false);
            row.Item.Finish();

#pragma warning disable CS0618 // a row of the virtual list, which owns its content: no parts there
            UIButton b = KodeWindow.Button(row.Item, "", () =>
            {
                int index = list.IndexOf(row);
                if (index >= 0) rows.Click(index);
            }, true);
#pragma warning restore CS0618
            row.Label = b.GetComponentInChildren<TMP_Text>();
            // the current row's button is filled: its part's On
            row.Background = b.GetComponent<StyledPart>().PaintFill(b.GetComponent<Image>());
            row.Background.Part = StyleParts.ButtonChosen;
            // a fixed-size cell with no layout group, so a text changing every frame doesn't lay the list out again
            UnityEngine.Object.DestroyImmediate(b.Content.layoutGroup);
            UnityEngine.Object.DestroyImmediate(b.GetComponent<AnchorLayoutGroup>());
            RectTransform lr = row.Label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(6, 1);
            lr.offsetMax = new Vector2(-6, -1);
            row.Label.alignment = TextAlignmentOptions.TopLeft;
            row.Label.enableWordWrapping = false;
            row.Label.overflowMode = TextOverflowModes.Overflow;
            KodeWindow.Styled(b.gameObject, th => b.PreferredHeight(TextMeasure.Measure("X\nX", th).y + 4));
            row.Text = new CharText(row.Label);
            row.LabelTone = KodeWindow.TonePart(row.Label, KodeWindow.Tone.Normal, true);
            return row;
        }

        // a row shows another item: forget what it showed and write it now
        void Bind(Row row, int index)
        {
            row.Tone = -1;
            if (index < rows.Count()) Write(row, index);
        }

        void Write(Row row, int i)
        {
            row.Text.Clear().Append('[').AppendInt(i + 1).Append("] - ").Append(rows.Name(i)).Append(" - ");
            rows.First(row.Text, i);
            row.Text.Append("\n       ");
            rows.Second(row.Text, i);
            row.Text.Commit();

            int tone = i == rows.Selected() ? 1 : rows.Marked != null && rows.Marked(i) ? 2 : 0;
            bool current = i == rows.Current();
            if (tone == row.Tone && current == row.Current) return;
            row.Tone = tone;
            row.Current = current;
            row.LabelTone.Part = StyleParts.Toned(StyleParts.ButtonToneText, tone == 1 ? StatusTone.Good : tone == 2 ? StatusTone.Warn : StatusTone.Normal);
            row.Background.Set(StyleFlags.On, current);
        }

        /// <summary>
        /// Shows <paramref name="count"/> items now: call it each frame the list shows. False when the rows can't follow the count
        /// (a headless window's, made for the items there were): the window must be built again.
        /// </summary>
        public bool Sync(int count) => sync(count);

        bool SyncLines(List<Line> lines, int count)
        {
            if (count != lines.Count) return false;
            for (int i = 0; i < count && i < rows.Count(); i++)
            {
                Line line = lines[i];
                string name = rows.Name(i);
                if (!ReferenceEquals(name, line.Name))
                {
                    line.Name = name;
                    line.Button.Text = "[" + (i + 1) + "] - " + name;
                }
                line.Stats.Clear();
                rows.First(line.Stats, i);
                line.Stats.Append(" - ");
                rows.Second(line.Stats, i);
                line.Stats.Commit();
            }
            return true;
        }

        bool SyncRows(int count)
        {
            list.SetCount(count);
            PlaceDetail();
            int last = Math.Min(list.Model.RenderLast, Math.Min(count, rows.Count()) - 1);
            for (int i = Math.Max(list.Model.RenderFirst, 0); i <= last; i++)
            {
                Row row = list.RowAt(i);
                if (row != null) Write(row, i);
            }
            return true;
        }

        /// <summary>Scrolls a row's top to <paramref name="fromTop"/> pixels down the list; nothing in a headless window.</summary>
        public void ScrollTo(int index, float fromTop) => list?.SetOffset(list.Model.RowTop(index) - fromTop);

        /// <summary>Scrolls to the first row; nothing in a headless window.</summary>
        public void ScrollToTop() => list?.SetOffset(0);

        // the detail sits under the selected row, 1 px below its button; the list makes that row taller by it
        void PlaceDetail()
        {
            int sel = rows.Selected();
            if (sel != panelFor)
            {
                panelFor = sel;
                panelVersion = -1;
                panel.gameObject.SetActive(sel >= 0);
            }
            if (sel < 0)
            {
                list.SetExpanded(-1, 0);
                return;
            }
            if (panelHeight < 0)
            {
                // a panel under an inactive page has no layout to measure: try again once the page shows
                if (!panel.gameObject.activeInHierarchy) return;
                RectTransform pr = panel.rectTransform;
                LayoutRebuilder.ForceRebuildLayoutImmediate(pr);
                panelHeight = LayoutUtility.GetPreferredHeight(pr);
                pr.sizeDelta = new Vector2(0, panelHeight);
                panelVersion = -1;
            }
            list.SetExpanded(sel, panelHeight + 1);
            if (panelVersion == list.Model.GeometryVersion) return;
            panelVersion = list.Model.GeometryVersion;
            panel.rectTransform.anchoredPosition = new Vector2(0, -(list.Model.RowTop(sel) + list.Model.RowHeight + 1));
            panel.transform.SetAsLastSibling();
        }
    }
}
