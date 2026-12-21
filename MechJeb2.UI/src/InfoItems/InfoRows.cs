using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>Formatting that MechJeb's strings do (MuUtils.PadPositive / PrettyPrint) into a CharText, without allocating.</summary>
    internal static class InfoText
    {
        static readonly Dictionary<int, string> ints = new Dictionary<int, string>();

        /// <summary>An int's text, made once per value (column counts, small indices): no string per frame.</summary>
        public static string Int(int n)
        {
            if (!ints.TryGetValue(n, out string s)) ints[n] = s = n.ToString();
            return s;
        }

        /// <summary>MuUtils.PadPositive(v, "F" + decimals): a leading space unless the number starts with '-'.</summary>
        public static CharText PadPositive(this CharText ct, double v, int decimals)
        {
            // the rule CharText.Append uses to print '-': the value rounded through decimal is not zero. A value at or under
            // -1e15 can't round to zero at any number of decimals, and skipping the conversion for it keeps (decimal)v from
            // overflowing past decimal's range (about 7.9e28).
            bool negative = v < 0 && (v <= -1e15 || Math.Round(-(decimal)v, decimals, MidpointRounding.AwayFromZero) > 0);
            if (!negative) ct.Append(' ');
            return ct.Append(v, decimals);
        }

        /// <summary>MuUtils.PrettyPrint(Vector3d): "[ x, y, z ]" with padded components.</summary>
        public static CharText PrettyPrint(this CharText ct, Vector3d v, int decimals = 3)
        {
            ct.Append('[').PadPositive(v.x, decimals).Append(", ");
            ct.PadPositive(v.y, decimals).Append(", ");
            return ct.PadPositive(v.z, decimals).Append(" ]");
        }

        /// <summary>A static-looking text that wraps to the window width and is refilled when the string changes.</summary>
        public static IPart WrappedLive(KodeWindow w, IPart parent, Func<string> text)
        {
            IPart part = GuidanceUi.Wrapped(parent, " ");
            // a headless window's paragraph is its node's text
            TMP_Text t = KodeWindow.InHeadless(part) ? null : KodeWindow.TextOf(part);
            string shown = null;
            w.AddSync(() =>
            {
                string s = text() ?? "";
                if (shown != null && s == shown) return;
                shown = s;
                if (t == null) part.Node.Text = s.Length == 0 ? " " : s;
                else t.text = s.Length == 0 ? " " : s; // not through SetText: the string may start with '#'
            });
            return part;
        }

        /// <summary>A wrapping text filled every frame from a char buffer (long lists of numbers); the text only reaches TMP when it changes.</summary>
        public static CharText WrappedChars(IPart parent, out IPart label)
        {
            label = GuidanceUi.Wrapped(parent, " ");
            if (!KodeWindow.InHeadless(label)) return new CharText(KodeWindow.TextOf(label));
            // a headless paragraph reads the buffer's characters
            var chars = new CharText(null);
            label.Node.ReadsChars(chars.Chars);
            return chars;
        }

        /// <summary>
        /// A vertical group that does not stretch its children (a column of a table): a uGUI object of its own, recorded as a column;
        /// in a headless window, a column node.
        /// </summary>
        public static IPart Column(IPart parent, bool flexible)
        {
            if (KodeWindow.InHeadless(parent)) return SpecRecorders.Container(parent, SpecKinds.Column);
            Layout l = KodeWindow.UI(parent).Add<Layout>("Column");
            l.Vertical().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(0);
            if (flexible) l.FlexibleLayout(true, false);
            l.Finish();
            KodeWindow.RecordIn(KodeWindow.UI(parent), l.gameObject, SpecKinds.Column);
            return KodeWindow.PartOf(l);
        }
    }

    /// <summary>
    /// A list of "name ... value" rows whose length changes at runtime (phase angles per body, pools). Rows come from a
    /// pool: created the first time they are needed, then only shown or hidden. Use Begin(), Add(name) per row writing the
    /// value into the returned buffer, then End().
    /// </summary>
    internal sealed class LabelValueRows
    {
        sealed class Row
        {
            // drawn: the row's object and its name's text; headless: the row's node and its name's node
            public GameObject Root;
            public TMP_Text Name;
            public IPart NamePart;
            public CharText Value;
            public string NameShown;
        }

        readonly IPart container;
        readonly Func<bool> shown;
        readonly bool headless;
        readonly string template;
        readonly List<Row> rows = new List<Row>();
        int used;

        public LabelValueRows(IPart container, string valueTemplate)
        {
            this.container = container;
            headless = KodeWindow.InHeadless(container);
            shown = KodeWindow.ShownOf(container);
            template = valueTemplate;
        }

        /// <summary>False while the container is hidden: rows are only created under an active parent (TMP needs its Awake).</summary>
        public bool CanBuild => shown();

        public void Begin() => used = 0;

        public CharText Add(string name)
        {
            if (used == rows.Count) rows.Add(Create());
            Row r = rows[used++];
            if (!ReferenceEquals(name, r.NameShown))
            {
                r.NameShown = name;
                if (headless) r.NamePart.Node.Text = name;
                else r.Name.text = name;
            }

            return r.Value.Clear();
        }

        Row Create()
        {
            IPart root = KodeWindow.Row(container);
            if (headless)
            {
                // a pooled row is shown while it is in use
                int index = rows.Count;
                root.Node.AddVisible(() => index < used);
                return new Row { NamePart = KodeWindow.Label(root, " ", true), Value = KodeWindow.LiveText(root, template, false) };
            }
            var r = new Row { Root = KodeWindow.ObjectOf(root) };
            r.Name = KodeWindow.TextOf(KodeWindow.Label(root, " ", true));
            TMP_Text value = KodeWindow.TextOf(KodeWindow.LiveLabel(root, template, false));
            value.alignment = TextAlignmentOptions.Right;
            r.Value = new CharText(value);
            return r;
        }

        public void End()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                bool on = i < used;
                if (!headless)
                {
                    GameObject go = rows[i].Root;
                    if (go.activeSelf != on) go.SetActive(on);
                }
                if (on) rows[i].Value.Commit();
            }
        }
    }
}
