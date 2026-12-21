using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>What an operation builder gets: the window, the panel to fill, the operation and the planner it belongs to.</summary>
    internal sealed class OpContext
    {
        public KodeWindow W;
        public IPart Panel;
        public Operation Op;
        public MechJebModuleManeuverPlanner Planner;

        public MechJebModuleTargetController Target => Planner.Core.Target;

        /// <summary>The target is a celestial body (getters run every frame, so no target is not an error).</summary>
        public bool TargetIsCelestial => Target != null && Target.Target is CelestialBody;
    }

    /// <summary>
    /// The pieces the maneuver operations share: label/field/unit rows, the burn time choice and angle fields. They bind to getters (not to the editable itself) because Persistent loading and some
    /// operations replace the editable objects.
    /// </summary>
    internal static class OpUi
    {
        /// <summary>A horizontal group that does not take the free width of its row.</summary>
        public static IPart Group(IPart parent)
        {
            // a headless window's group is a row node (taking no free width is its look)
            if (KodeWindow.InHeadless(parent)) return SpecRecorders.Container(parent, SpecKinds.Row);
            UIObject parentObject = KodeWindow.UI(parent);
            Layout g = parentObject.Add<Layout>("Group");
            g.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(4).ChildAlignment(TextAnchor.MiddleLeft);
            g.Finish();
            KodeWindow.RecordIn(parentObject, g.gameObject, KodeKit.Headless.SpecKinds.Row);
            return KodeWindow.PartOf(g);
        }

        /// <summary>
        /// label [field] unit. <paramref name="stacked"/> puts a long label on its own line. <paramref name="history"/>: the field's input
        /// history key (null: none).
        /// </summary>
        public static void LabeledField(KodeWindow w, IPart parent, string label, Func<EditableDoubleMult> ed, string unit = null, bool stacked = false,
            float width = 100, Action edited = null, string history = null) =>
            EditUi.Row(w, parent, label, ed, unit, width, stacked, edited, history);

        /// <summary>[x] label [field] unit</summary>
        public static void ToggledField(KodeWindow w, IPart parent, string label, Func<bool> get, Action<bool> set, Func<EditableDoubleMult> ed, string unit,
            float width = 100)
        {
            IPart row = KodeWindow.Row(parent);
            w.Toggle(row, label, get, set);
            EditUi.Field(w, row, ed, width, label: label);
            if (!string.IsNullOrEmpty(unit)) KodeWindow.Label(row, unit);
        }

        static bool Is(TimeSelector ts, TimeReference r)
        {
            int i = ts._currentTimeRef;
            return i >= 0 && i < ts.TimeRefNames.Length && ts.TimeReference == r;
        }

        /// <summary>A TimeSelector: "Schedule the burn" [reference v] [of] [field]</summary>
        public static void TimeSelectorRows(KodeWindow w, IPart parent, TimeSelector ts)
        {
            KodeWindow.Label(parent, "#MechJeb_Maneu_STB"); //Schedule the burn
            IPart row = KodeWindow.Row(parent);
            w.Combo(row, () => ts._currentTimeRef, i => ts._currentTimeRef = i, () => ts.TimeRefNames, out _, "#MechJeb_Maneu_STB"); //Schedule the burn

            IPart lead = Group(row);
            KodeWindow.Label(lead, "#MechJeb_of"); //"of"
            // the burn's time: its recent values with Up and Down, shared by every operation
            EditUi.Field(w, lead, () => ts.LeadTime, label: "#MechJeb_NewUI_Label_TimeFromNow").History("planner.leadTime"); //Time from now
            w.Visible(lead, () => Is(ts, TimeReference.X_FROM_NOW));

            IPart altitude = Group(row);
            KodeWindow.Label(altitude, "#MechJeb_of");
            EditUi.Field(w, altitude, () => ts.CircularizeAltitude, label: "#MechJeb_NewUI_Label_BurnAltitude").History("planner.burnAltitude"); //Burn altitude
            KodeWindow.Label(altitude, "km");
            w.Visible(altitude, () => Is(ts, TimeReference.ALTITUDE));
        }

        /// <summary>An EditableAngle: [deg]° [min]' [sec]" [N/S/E/W]</summary>
        static readonly string[] northSouth = { "N", "S" }, eastWest = { "E", "W" };

        /// <param name="label">The angle's name (null: the label right before the row, or before the fields in <paramref name="parent"/>); its
        /// fields are named "name °", "name '", "name \"" and its hemisphere "name N/S" (or E/W).</param>
        public static void AngleRow(KodeWindow w, IPart parent, Func<EditableAngle> angle, EditableAngle.Direction direction, bool ownRow = true,
            string label = null)
        {
            string name = KodeWindow.ShownLabel(label ?? (KodeWindow.InHeadless(parent) ? SpecRecorders.LabelBefore(parent) : KodeWindow.LabelBefore(KodeWindow.UI(parent))));
            // with no name, the parts' own names (degrees, minutes, ...): never a bare unit
            string Named(string unit, string key) => name != null ? name + " " + unit : key;
            IPart row = ownRow ? KodeWindow.Row(parent) : parent;
            EditUi.Field(w, row, () => angle().Degrees, 30, label: Named("°", "#MechJeb_NewUI_Label_Degrees"));
            KodeWindow.Label(row, "°");
            EditUi.Field(w, row, () => angle().Minutes, 30, label: Named("'", "#MechJeb_NewUI_Label_Minutes"));
            KodeWindow.Label(row, "'");
            EditUi.Field(w, row, () => angle().Seconds, 30, label: Named("\"", "#MechJeb_NewUI_Label_Seconds"));
            KodeWindow.Label(row, "\"");

            string[] hemispheres = direction == EditableAngle.Direction.NS ? northSouth : eastWest;
            IPart hemisphere = w.Segmented(row, hemispheres, () => angle().Negative ? 1 : 0, i => angle().Negative = i == 1,
                label: Named(direction == EditableAngle.Direction.NS ? "N/S" : "E/W", "#MechJeb_NewUI_Label_Hemisphere"));
            if (!KodeWindow.InHeadless(hemisphere)) KodeWindow.UI(hemisphere).FlexibleLayout(0f, 0f);
        }

        /// <summary>A wrapping text that changes (warnings, descriptions); re-laid out only when the text changes.</summary>
        public static IPart DynamicParagraph(KodeWindow w, IPart parent, Func<string> text, bool warn = false)
        {
            string shown = text();
            IPart part = KodeWindow.Paragraph(parent, string.IsNullOrEmpty(shown) ? " " : shown);
            if (warn) KodeWindow.ToneText(part, KodeWindow.Tone.Warn);
            // a headless window's paragraph is its node's text
            UIText p = KodeWindow.InHeadless(part) ? null : KodeWindow.TextOf(part).GetComponent<UIText>();

            w.AddSync(() =>
            {
                string s = text();
                if ((object)s == shown || s == shown) return;
                shown = s;
                if (p != null) p.Text(s);
                else part.Node.Text = s;
            });
            return part;
        }
    }
}
