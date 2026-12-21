using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MuMech.UI
{
    /// <summary>
    /// Builds the KodeKit widget of one InfoItem, for custom info windows and
    /// any other window that shows registry items. Values are refreshed by the owner through Refresh() at its rate.
    /// </summary>
    public class InfoItemWidgets
    {
        readonly KodeWindow w;
        readonly List<Action> refresh = new List<Action>();

        /// <summary>Text colour override for value and label texts (custom windows' text colour); null = theme.</summary>
        public Func<Color?> TextColor;

        public InfoItemWidgets(KodeWindow w) => this.w = w;

        // refreshes that threw, logged once each
        HashSet<Action> failed;

        /// <summary>Refresh every value (call at the window's refresh rate). An item that throws doesn't stop the ones after it.</summary>
        public void Refresh()
        {
            for (int i = 0; i < refresh.Count; i++)
            {
                try
                {
                    refresh[i]();
                }
                catch (Exception e)
                {
                    if (failed == null) failed = new HashSet<Action>();
                    if (!failed.Add(refresh[i])) continue;
                    Debug.LogError($"[MechJeb2.UI] an item of window \"{w.TitleText?.tmpText.text}\" threw (logged once, the others still update):");
                    Debug.LogException(e);
                }
            }
        }

        // each run of toggles and fields goes in one property grid, so their labels and fields line up
        KodeWindow.PropertyGrid grid;
        IPart gridParent;

        public void Add(IPart parent, InfoItem item)
        {
            if (item is ToggleInfoItem || item is EditableInfoItem)
            {
                AddOption(parent, item);
                return;
            }

            grid = null;
            switch (item)
            {
                case HeaderInfoItem h:
                    AddHeader(parent, h);
                    break;
                case ValueInfoItem v:
                    AddValue(parent, v);
                    break;
                case ActionInfoItem a:
                    IPart button = KodeWindow.Button(parent, item.localizedName, a.Invoke, true);
                    if (KodeWindow.InHeadless(button))
                    {
                        ActionHeadless(button, a);
                        break;
                    }
                    UIButton b = KodeWindow.ObjectOf(button).GetComponent<UIButton>();
                    Tooltip(b.gameObject, item);
                    if (a.EngagedModule != null) EngageForm(b, a);
                    else ApplyColor(b.GetComponentInChildren<TMP_Text>(), true);
                    break;
                case GeneralInfoItem g:
                    // another mod's item has no builder: its IMGUI method can't be shown, so its name only
                    if (!GeneralItemBuilders.TryBuild(w, parent, g, refresh))
                        KodeWindow.Label(parent, item.localizedName);
                    break;
                default:
                    KodeWindow.Label(parent, item.localizedName);
                    break;
            }
        }

        /// <summary>An item this scene can't show: its name only, like IMGUI. It ends a run of options (the next ones go below it).</summary>
        public void AddUnavailable(IPart parent, InfoItem item)
        {
            grid = null;
            KodeWindow.Label(parent, item.localizedName);
        }

        // an action that engages its module: Primary with its name while the module is off, Danger with the engaged name
        // while it is on. The role's colours, not the window's text colour: the role says what the button does
        void EngageForm(UIButton b, ActionInfoItem a)
        {
            TMP_Text label = b.GetComponentInChildren<TMP_Text>();
            w.BindRole(b, () => a.EngagedModule.Enabled ? ButtonRole.Danger : ButtonRole.Primary);
            w.AddSync(() =>
            {
                string text = a.EngagedModule.Enabled ? a.LocalizedEngagedName : a.localizedName;
                if (!ReferenceEquals(label.text, text)) label.text = text;
            });
        }

        // the same action in a headless window: its tip on its node, and the engaged form's role and text
        void ActionHeadless(IPart button, ActionInfoItem a)
        {
            Tooltip(button, a);
            if (a.EngagedModule == null) return;
            w.BindRole(button, () => a.EngagedModule.Enabled ? ButtonRole.Danger : ButtonRole.Primary);
            w.AddSync(() =>
            {
                string text = a.EngagedModule.Enabled ? a.LocalizedEngagedName : a.localizedName;
                if (!ReferenceEquals(button.Node.Text, text)) button.Node.Text = text;
            });
        }

        static void Tooltip(GameObject go, InfoItem item)
        {
            if (!string.IsNullOrEmpty(item.localizedTooltip)) Tooltips.Add(go, item.localizedTooltip);
        }

        static void Tooltip(IPart part, InfoItem item)
        {
            if (!string.IsNullOrEmpty(item.localizedTooltip)) KodeWindow.Tooltip(part, item.localizedTooltip);
        }

        /// <summary>A header item: its text (the header style) over a hairline, or the line alone.</summary>
        void AddHeader(IPart parent, HeaderInfoItem h)
        {
            IPart header = KodeWindow.Header(parent, h.Text, true);
            // a headless header's text is its node's
            TMP_Text text = KodeWindow.InHeadless(header) ? null : KodeWindow.TextOf(header);
            // the editor changes the text in place (the header drops a trailing colon, as when it was built); no text, no header
            string shown = h.Text;
            w.AddSync(() =>
            {
                if (ReferenceEquals(h.Text, shown)) return;
                shown = h.Text;
                if (text == null) header.Node.Text = shown.TrimEnd(':', ' ', '\u00A0');
                else text.text = shown.TrimEnd(':', ' ', ' ');
            });
            w.Visible(header, () => shown.Length > 0);
            KodeWindow.Rule(parent);
        }

        /// <summary>The option row of a toggle ([switch] label) or an editable value (label [read-out, edited in place] unit).</summary>
        void AddOption(IPart parent, InfoItem item)
        {
            if (grid == null || gridParent != parent)
            {
                grid = w.Properties(parent);
                gridParent = parent;
            }

            Layout row;
            if (item is ToggleInfoItem t)
                row = grid.Switch(item.localizedName, () => t.Value, x => t.Value = x);
            else
            {
                var e = (EditableInfoItem)item;
                IEditable ed = e.Editable;
                if (ed == null) return;
                // a custom window is a read-out: its editable values show as text in the window's colour, edited in place when clicked
                row = EditUi.Inline(grid, item.localizedName, ed, e.rightLabel, e.width, TextColor);
                // the item's id names its field: a window rebuilt with items added or moved gives an edit in progress back to it
                if (item.id != null && row != null) row.GetComponentInChildren<TMP_InputField>(true).Named("item:" + item.id);
            }

            // a headless grid's row is a node (its colour a look): the item's tip goes on it
            if (row == null)
            {
                Tooltip(grid.LastRow, item);
                return;
            }

            // cells: switch (or an empty cell), label, then a field row's field and unit
            Transform cells = row.transform;
            Tooltip(cells.GetChild(1).gameObject, item);
            ApplyColor(cells.GetChild(1).GetComponentInChildren<TMP_Text>());
            if (cells.childCount > 3) ApplyColor(cells.GetChild(3).GetComponentInChildren<TMP_Text>());
        }

        // ---- values ----

        void AddValue(IPart parent, ValueInfoItem item)
        {
            IPart row = KodeWindow.Row(parent);
            if (KodeWindow.InHeadless(row))
            {
                AddValueHeadless(row, item);
                return;
            }
            UIText label = KodeWindow.ObjectOf(KodeWindow.Label(row, item.localizedName, true)).GetComponent<UIText>();
            Tooltip(label.gameObject, item);

            Func<CharText, int> native = NativeString(item);
            Func<double> number = native == null ? NumberGetter(item) : null;
            bool chars = native != null || number != null && Formattable(item, out _);
            // the cell's height is measured from its first text: native items start from MechJeb's string (Coordinates has two lines)
            string first = chars && native == null ? null : item.StringValue;
            UIText value = KodeWindow.TextOf(KodeWindow.LiveLabel(row, first ?? "0", false)).GetComponent<UIText>();
            value.tmpText.alignment = TextAlignmentOptions.Right;
            var size = value.transform.parent.GetComponent<LayoutElement>();
            if (item.Width > 0) size.preferredWidth = item.Width;

            ApplyColor(label.tmpText);
            ApplyColor(value.tmpText);

            // a fixed-width window: the value takes the room the label leaves, on one line, and ends in "..." when it doesn't fit
            bool fixedCell = FixedWidth && item.Width <= 0;
            void FixCell()
            {
                size.minWidth = 0;
                size.preferredWidth = 0;
                size.flexibleWidth = 1;
                label.GetComponent<LayoutElement>().flexibleWidth = 0; // or the label takes half the room
                value.tmpText.enableWordWrapping = false;
                value.tmpText.overflowMode = TextOverflowModes.Ellipsis;
            }
            if (fixedCell)
            {
                FixCell();
                w.Behaviour.AddRestyle(FixCell);
            }

            int widest = 0, recent = 0;
            float template = size.preferredWidth, shrinkAt = 0;
            void Apply() => size.preferredWidth = Mathf.Max(template, TextMeasure.Measure(new string('0', widest), Theme.Current).x + 8);
            // a theme change re-sizes the cell from its template: re-apply the grown width at once, measured in the new theme
            w.Behaviour.AddRestyle(() =>
            {
                if (fixedCell || item.Width > 0) return;
                template = size.preferredWidth;
                if (widest > 0) Apply();
            });
            void Grow(int length)
            {
                // the value cell grows at once and shrinks back only to the widest value of the last ShrinkDelay seconds, so
                // changing numbers don't re-lay out the window every frame, yet a value that was briefly very long (a period
                // in millions of years as the orbit passes e = 1, #2447) doesn't keep the window wide for good
                if (fixedCell || item.Width > 0) return;
                float now = Time.unscaledTime;
                if (length > widest)
                {
                    widest = recent = length;
                    shrinkAt = now + ShrinkDelay;
                    Apply();
                    return;
                }
                recent = Math.Max(recent, length);
                if (now < shrinkAt) return;
                shrinkAt = now + ShrinkDelay;
                if (recent < widest)
                {
                    widest = recent;
                    Apply();
                }
                recent = length;
            }

            // a value cut off with "..." in a fixed-width window shows its whole text on hover
            System.Func<string> fullText;
            if (native != null)
            {
                var ct = new CharText(value.tmpText);
                fullText = ct.ToString;
                refresh.Add(() =>
                {
                    Grow(native(ct.Clear()));
                    ct.Commit();
                });
            }
            else if (chars)
            {
                var ct = new CharText(value.tmpText);
                fullText = ct.ToString;
                refresh.Add(() =>
                {
                    Format(ct.Clear(), item, number());
                    Grow(ct.Length);
                    ct.Commit();
                });
            }
            else
            {
                // strings, and numbers MechJeb formats with a .NET format CharText doesn't do: MechJeb's own string
                string shown = first;
                fullText = () => shown;
                // IMGUI keeps the window's width and wraps a long value (biomes, orbit summaries): when the row would be wider
                // than RowWidth, the cell keeps the room left by the label and grows in height instead of widening the window
                void Fit(string s)
                {
                    if (fixedCell) return;
                    if (RowWidth <= 0 || item.Width > 0)
                    {
                        Grow(s?.Length ?? 0);
                        return;
                    }
                    Theme th = w.Behaviour.Theme; // the window's: a custom window can have its own Compact
                    float room = Mathf.Max(60, RowWidth - TextMeasure.Measure(item.localizedName, th).x - 12);
                    Vector2 natural = TextMeasure.Measure(s ?? "", th);
                    // the text fills its cell (no inner margin): it wraps only when it doesn't fit the room itself
                    bool wrap = natural.x > room;
                    value.tmpText.enableWordWrapping = wrap;
                    value.tmpText.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
                    size.preferredWidth = wrap ? room : Mathf.Min(room, Mathf.Max(natural.x + 8, Mathf.Min(size.preferredWidth, room)));
                    size.preferredHeight = Mathf.Max(th.LineHeight, wrap ? TextMeasure.Measure(s, th, room).y : natural.y);
                }
                Fit(first);
                // a theme change re-sizes the cell from its template: fit the shown text again
                w.Behaviour.AddRestyle(() => Fit(shown));
                refresh.Add(() =>
                {
                    item.UpdateItem();
                    string s = item.StringValue;
                    if (s == shown) return;
                    shown = s;
                    Fit(s);
                    value.tmpText.text = s;
                });
            }
            if (fixedCell && ValueTooltips) Tooltips.Add(value.gameObject, () => value.tmpText.isTextTruncated ? fullText() : null);
            shownTexts[item] = fullText;
            // a right-click on the row: its context menu (the row catches the pointer only where a menu exists)
            if (ValueMenu != null)
            {
                Func<ValueInfoItem, Func<string>, List<KodeKit.Headless.MenuEntry>> menu = ValueMenu;
                KodeWindow.ContextMenu(KodeWindow.ObjectOf(row), () => item.localizedName, () => menu(item, fullText));
            }
        }

        // a value row in a headless window: its label and its read-out, refreshed as drawn; the cell's width and wrap are looks
        void AddValueHeadless(IPart row, ValueInfoItem item)
        {
            Tooltip(KodeWindow.Label(row, item.localizedName, true), item);
            Func<CharText, int> native = NativeString(item);
            Func<double> number = native == null ? NumberGetter(item) : null;
            Func<string> fullText;
            if (native != null || number != null && Formattable(item, out _))
            {
                CharText ct = KodeWindow.LiveText(row, "0", false);
                fullText = ct.ToString;
                if (native != null)
                    refresh.Add(() =>
                    {
                        native(ct.Clear());
                        ct.Commit();
                    });
                else
                    refresh.Add(() =>
                    {
                        Format(ct.Clear(), item, number());
                        ct.Commit();
                    });
            }
            else
            {
                string shown = item.StringValue;
                IPart value = KodeWindow.LiveLabel(row, shown ?? "0", false);
                value.Node.ReadsValue(() => shown);
                fullText = () => shown;
                refresh.Add(() =>
                {
                    item.UpdateItem();
                    shown = item.StringValue;
                });
            }
            shownTexts[item] = fullText;
        }

        /// <summary>
        /// A value row's context menu (a right-click on the row), given the item and its shown text; null: no menu, and the rows
        /// catch no pointer of their own. Off for a window that lets the pointer through.
        /// </summary>
        public Func<ValueInfoItem, Func<string>, List<KodeKit.Headless.MenuEntry>> ValueMenu;

        readonly Dictionary<ValueInfoItem, Func<string>> shownTexts = new Dictionary<ValueInfoItem, Func<string>>();

        /// <summary>The text a value row shows now (its last refresh), or null when the item has no row here.</summary>
        public string ShownText(ValueInfoItem item) => shownTexts.TryGetValue(item, out Func<string> f) ? f() : null;

        /// <summary>
        /// Width of a row in the window (the IMGUI window's width minus its margins): string values longer than the room left
        /// wrap instead of widening the window. 0 = no limit.
        /// </summary>
        public float RowWidth;

        /// <summary>Seconds a value cell keeps its width after its value got shorter.</summary>
        const float ShrinkDelay = 5;

        /// <summary>The window has a fixed width: value cells fill the room their label leaves and never resize the window.</summary>
        public bool FixedWidth;

        /// <summary>Cut-off values show their whole text on hover; off for an overlay, which must not catch the pointer.</summary>
        public bool ValueTooltips = true;

        void ApplyColor(TMP_Text t, bool button = false)
        {
            if (TextColor == null) return;
            // the window's own colour (data) over the skin's text, or a button's text; the skin's again when it has none
            StyledPart part = KodeWindow.TonePart(t, KodeWindow.Tone.Normal, button);
            part.OwnText = TextColor();
            w.AddSync(() => part.OwnText = TextColor());
        }

        /// <summary>
        /// Writes <paramref name="item"/>'s value into a cleared <see cref="CharText"/> as its window's cell shows it: from its
        /// numbers without garbage where the cell does that (<see cref="NativeString"/>, a number in a format CharText reproduces),
        /// else MechJeb's own string. Calling it runs the item's getter: a hover card calls it only for an item that is computed
        /// anyway (<see cref="InfoItemCard.Computed"/>).
        /// </summary>
        public static Action<CharText> ValueWriter(ValueInfoItem item)
        {
            Func<CharText, int> native = NativeString(item);
            if (native != null) return ct => native(ct);
            Func<double> number = NumberGetter(item);
            if (number != null && Formattable(item, out _)) return ct => Format(ct, item, number());
            return ct =>
            {
                item.UpdateItem();
                ct.Append(item.StringValue);
            };
        }

        /// <summary>
        /// Items whose member returns a string MechJeb builds from numbers, written from those numbers without garbage. Same
        /// text as ValueInfoItem's ("{value} {units}", so a trailing space when there are no units). Returns the length of
        /// the widest line, for the cell width.
        /// </summary>
        static Func<CharText, int> NativeString(ValueInfoItem item)
        {
            if (!(item.Target is MechJebModuleInfoItems info)) return null;
            string units = item.Units;
            switch (item.id)
            {
                case "Value:InfoItems.GetCoordinateString":
                    // Coordinates.ToStringDMS(latitude, longitude, newline: true)
                    return ct =>
                    {
                        double lat = info.VesselState.Latitude, lon = MechJebLib.Utils.Statics.Clamp180(info.VesselState.Longitude);
                        ct.AppendDMS(lat).Append(lat > 0 ? " N" : " S");
                        int first = ct.Length;
                        ct.Append('\n').AppendDMS(lon).Append(lon > 0 ? " E" : " W").Append(' ').Append(units);
                        return Math.Max(first, ct.Length - first - 1);
                    };
                case "Value:InfoItems.StageDeltaVAtmosphereAndVac":
                    return ct =>
                    {
                        info.StageDeltaVPair(out double atm, out double vac);
                        ct.Append(atm, 0).Append(", ").Append(vac, 0).Append(' ').Append(units);
                        return ct.Length;
                    };
                case "Value:InfoItems.TotalDeltaVAtmosphereAndVac":
                    return ct =>
                    {
                        info.TotalDeltaVPair(out double atm, out double vac);
                        ct.Append(atm, 0).Append(", ").Append(vac, 0).Append(' ').Append(units);
                        return ct.Length;
                    };
            }
            return null;
        }

        /// <summary>The formats CharText reproduces exactly (see ValueInfoItem.GetStringValue).</summary>
        static bool Formattable(ValueInfoItem item, out int decimals)
        {
            decimals = 0;
            string f = item.Format;
            if (f == ValueInfoItem.SI || f == ValueInfoItem.TIME || f == ValueInfoItem.ANGLE || f == ValueInfoItem.ANGLE_NS ||
                f == ValueInfoItem.ANGLE_EW)
                return true;
            if (f != null && f.Length == 2 && (f[0] == 'F' || f[0] == 'f') && char.IsDigit(f[1]))
            {
                decimals = f[1] - '0';
                return true;
            }
            // no format: only ints print the same way ("{i} {units}")
            return string.IsNullOrEmpty(f) && ReturnType(item.Member) == typeof(int);
        }

        static void Format(CharText ct, ValueInfoItem item, double d)
        {
            string f = item.Format;
            if (f == ValueInfoItem.TIME)
                ct.AppendDHMS(d, item.TimeDecimalPlaces);
            else if (f == ValueInfoItem.ANGLE) ct.AppendDMS(d);
            else if (f == ValueInfoItem.ANGLE_NS) ct.AppendDMS(d).Append(d > 0 ? " N" : " S");
            else if (f == ValueInfoItem.ANGLE_EW) ct.AppendDMS(d).Append(d > 0 ? " E" : " W");
            else if (f == ValueInfoItem.SI) ct.AppendSI(d, item.SiSigFigs, item.SiMaxPrecision).Append(item.Units);
            else if (string.IsNullOrEmpty(f)) ct.AppendInt((long)d).Append(' ').Append(item.Units);
            else ct.Append(d, f[1] - '0').Append(' ').Append(item.Units);
        }

        static Type ReturnType(MemberInfo m) => m switch
        {
            FieldInfo f    => f.FieldType,
            PropertyInfo p => p.PropertyType,
            MethodInfo mi  => mi.ReturnType,
            _              => null
        };

        static readonly Dictionary<MemberInfo, Func<object, double>> numberGetters = new Dictionary<MemberInfo, Func<object, double>>();

        /// <summary>A non-boxing getter for members returning double, float or int (others: null, use the string).</summary>
        static Func<double> NumberGetter(ValueInfoItem item)
        {
            MemberInfo m = item.Member;
            Type t = ReturnType(m);
            if (m == null || item.Target == null || (t != typeof(double) && t != typeof(float) && t != typeof(int))) return null;
            if (m is MethodInfo mi && mi.GetParameters().Length != 0) return null;

            if (!numberGetters.TryGetValue(m, out Func<object, double> g))
            {
                Type owner = m.DeclaringType; // cache is per member, so cast to the declaring type
                var dm = new DynamicMethod("num_" + m.Name, typeof(double), new[] { typeof(object) }, owner, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, owner);
                switch (m)
                {
                    case FieldInfo f:
                        il.Emit(OpCodes.Ldfld, f);
                        break;
                    case PropertyInfo p:
                        il.Emit(OpCodes.Callvirt, p.GetGetMethod(true));
                        break;
                    case MethodInfo method:
                        il.Emit(OpCodes.Callvirt, method);
                        break;
                }
                if (t != typeof(double)) il.Emit(OpCodes.Conv_R8);
                il.Emit(OpCodes.Ret);
                g = (Func<object, double>)dm.CreateDelegate(typeof(Func<object, double>));
                numberGetters[m] = g;
            }

            object target = item.Target;
            double scale = item.Scale;
            if (scale != 1) return () => scale * g(target);
            return () => g(target);
        }
    }
}
