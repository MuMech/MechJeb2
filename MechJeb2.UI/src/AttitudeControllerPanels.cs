using System;
using System.Collections.Generic;
using MuMech.AttitudeControllers;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace MuMech.UI
{
    /// <summary>
    /// The tuning panels of the attitude controllers, row for row with each controller's GUI().
    /// One builder per controller type; each builds its panel once (the view shows the one of the active controller).
    /// Every getter finds the live controller through the attitude module (so it keeps working if the controller
    /// objects are replaced) and does nothing when that controller is not the active one.
    /// </summary>
    internal static class AttitudeControllerPanels
    {
        internal static readonly Dictionary<Type, Action<KodeWindow, IPart, MechJebModuleAttitudeController>> Builders =
            new Dictionary<Type, Action<KodeWindow, IPart, MechJebModuleAttitudeController>>
            {
                { typeof(MJAttitudeController), (w, p, att) => BuildMJ(new Panel<MJAttitudeController>(w, p, att)) },
                { typeof(KosAttitudeController), (w, p, att) => BuildKos(new Panel<KosAttitudeController>(w, p, att)) },
                { typeof(HybridController), (w, p, att) => BuildHybrid(new Panel<HybridController>(w, p, att)) },
                { typeof(BetterController), (w, p, att) => BuildBetter(new Panel<BetterController>(w, p, att)) },
            };

        // ---- number formatting without allocation (also used by the window's own readouts) ----

        // MuUtils.PadPositive(x, "F3") without allocating: a space in front of non-negative numbers
        internal static void Padded(CharText t, double v, int decimals) => t.PadPositive(v, decimals);

        // MuUtils.PadPositiveSci(x, "F3"): above 1e6 "G3" (rare, allocates)
        internal static void PaddedSci(CharText t, double v)
        {
            if (v > 1000000) t.Append(' ').Append(v.ToString("G3"));
            else Padded(t, v, 3);
        }

        // MuUtils.PrettyPrint(vector): "[ x, y, z ]" with F3
        internal static void Plain(CharText t, Vector3d v) => t.PrettyPrint(v);

        // MuUtils.PrettyPrintSci(vector)
        internal static void PlainSci(CharText t, Vector3d v)
        {
            t.Append('[');
            PaddedSci(t, v.x);
            t.Append(", ");
            PaddedSci(t, v.y);
            t.Append(", ");
            PaddedSci(t, v.z);
            t.Append(" ]");
        }

        // "|" + magnitude F3 + "| " + MuUtils.PrettyPrint(vector)
        internal static void WithMagnitude(CharText t, Vector3d v)
        {
            t.Append('|').Append(v.magnitude, 3).Append("| ");
            Plain(t, v);
        }

        internal const string VectorTemplate = "|9999.999| [-9999.999, -9999.999, -9999.999 ]";

        /// <summary>
        /// The vector read-outs: label | X | Y | Z (| |v|) in one table for consecutive rows, instead of
        /// "[ x, y, z ]" strings, so the axes line up and differences between them stand out.
        /// </summary>
        internal sealed class VectorGrid
        {
            readonly KodeWindow w;
            public readonly IPart Parent;
            KodeWindow.PropertyGrid grid;

            readonly bool magnitudeColumn;

            /// <param name="magnitudeColumn">a |v| column even when the first row has no magnitude</param>
            public VectorGrid(KodeWindow w, IPart parent, bool magnitudeColumn = false)
            {
                this.w = w;
                Parent = parent;
                this.magnitudeColumn = magnitudeColumn;
            }

            // a column's heading, drawn in a cell as wide as the numbers' template, flush right and dim
            static void HeadCell(IPart row, string text)
            {
                if (KodeWindow.InHeadless(row))
                {
                    KodeWindow.Label(row, text);
                    return;
                }
                UIText t = KodeWindow.TextOf(KodeWindow.LiveLabel(row, text, false)).GetComponent<UIText>();
                t.tmpText.alignment = TMPro.TextAlignmentOptions.Right;
                t.Text(text);
                KodeWindow.ToneText(t, KodeWindow.Tone.Dim);
            }

            // a number's cell, sized from its template, flush right, empty until the first fill
            static CharText Cell(IPart row, string template)
            {
                CharText text = KodeWindow.LiveText(row, template, false, out IPart cell);
                if (KodeWindow.InHeadless(row)) return text;
                KodeWindow.AlignRight(cell);
                KodeWindow.TextOf(cell).GetComponent<UIText>().Text("");
                return text;
            }

            /// <summary>A row; its numbers are refilled every frame while <paramref name="active"/> holds.</summary>
            public void Row(string label, Func<bool> active, Func<Vector3d> get, bool sci, bool magnitude)
            {
                // a new table when something else was added after the last one
                if (grid == null || !KodeWindow.IsLastIn(grid.Part, Parent))
                {
                    grid = w.Properties(Parent);
                    grid.FlexibleColumn = 0;
                    IPart head = grid.RowPart();
                    KodeWindow.Label(head, "");
                    // the columns take the width of the numbers below
                    foreach (string axis in new[] { "X", "Y", "Z" }) HeadCell(head, axis);
                    if (magnitude || magnitudeColumn) HeadCell(head, "|v|");
                }

                IPart row = grid.RowPart();
                KodeWindow.Label(row, label);
                string t = sci ? "-9.99E+07" : "-9999.999";
                CharText x = Cell(row, t);
                CharText y = Cell(row, t);
                CharText z = Cell(row, t);
                CharText m = magnitude ? Cell(row, "9999.999") : null;
                w.AddSync(() =>
                {
                    if (!active()) return;
                    Vector3d v = get();
                    Fill(x, v.x, sci);
                    Fill(y, v.y, sci);
                    Fill(z, v.z, sci);
                    if (m == null) return;
                    m.Clear().Append(v.magnitude, 3).Commit();
                });
            }

            static void Fill(CharText t, double v, bool sci)
            {
                t.Clear();
                if (sci) PaddedSci(t, v);
                else Padded(t, v, 3);
                t.Commit();
            }
        }
        const string PlainTemplate = "[-9999.999, -9999.999, -9999.999 ]";
        const string SciTemplate = "[-9.99E+07, -9.99E+07, -9.99E+07 ]";

        // ---- building blocks ----

        sealed class Panel<T> where T : BaseAttitudeController
        {
            readonly KodeWindow w;
            readonly MechJebModuleAttitudeController att;
            public readonly IPart Parent;

            public Panel(KodeWindow w, IPart parent, MechJebModuleAttitudeController att)
            {
                this.w = w;
                Parent = parent;
                this.att = att;
            }

            public KodeWindow W => w;
            public MechJebModuleAttitudeController Att => att;

            /// <summary>The controller when it is the active one, otherwise null.</summary>
            public T C => att.Controller as T;

            public IPart Row(IPart parent = null) => KodeWindow.Row(parent ?? Parent);

            public Func<bool> When(Func<T, bool> condition) => () =>
            {
                T c = C;
                return c != null && condition(c);
            };

            public void Hide(IPart o, Func<T, bool> condition) => w.Visible(o, When(condition));

            public IPart Indented(Func<T, bool> condition)
            {
                IPart row = Row();
                KodeWindow.Space(row, 20);
                IPart panel = KodeWindow.Panel(row);
                if (condition != null) Hide(row, condition);
                return panel;
            }

            public void Button(string text, Action<T> action) => KodeWindow.Button(Parent, text, () =>
            {
                T c = C;
                if (c != null) action(c);
            });

            Func<bool> Getter(Func<T, bool> get) => () =>
            {
                T c = C;
                return c != null && get(c);
            };

            Action<bool> Setter(Action<T, bool> set) => v =>
            {
                T c = C;
                if (c != null) set(c, v);
            };

            public IPart Tog(IPart parent, string text, Func<T, bool> get, Action<T, bool> set) =>
                w.Toggle(parent, text, Getter(get), Setter(set));

            /// <summary>
            /// A switch alone in a fixed-width column of a grid row (<see cref="Column"/>), named <paramref name="name"/>: drawn in a uGUI
            /// object with no node of its own, in a headless window in a row node of its own.
            /// </summary>
            public void ColumnTog(IPart row, float width, string name, Func<T, bool> get, Action<T, bool> set)
            {
                if (KodeWindow.InHeadless(row))
                {
                    w.Named(Tog(KodeWindow.Row(row), "", get, set), name);
                    return;
                }
#pragma warning disable CS0618 // a column made by Column has no node of its own: its part would be the row
                w.Named(w.Toggle(Column(row, width), "", Getter(get), Setter(set)), name);
#pragma warning restore CS0618
            }

            public void Tog(string text, Func<T, bool> get, Action<T, bool> set) => Tog(Parent, text, get, set);

            /// <summary>[field] on the active controller's editable; <paramref name="label"/> names it (null: the label right before it).</summary>
            public void Fld(IPart row, Func<T, EditableDoubleMult> ed, float width, string label = null)
            {
                EditFields.Field(w, row, () =>
                {
                    T c = C;
                    return c == null ? "" : ed(c).Text;
                }, s =>
                {
                    T c = C;
                    if (c != null) ed(c).Text = s;
                }, width, () =>
                {
                    T c = C;
                    return c == null || ed(c).IsParsed;
                }, label: label, range: RangeOf(ed));
            }

            // the field's range, read on this panel's controller: the panel is built while another controller may be the active one
            KodeKit.Headless.NumberRange RangeOf(Func<T, EditableDoubleMult> ed)
            {
                foreach (BaseAttitudeController c in att.Controllers)
                    if (c is T t) return EditUi.Range(ed(t));
                return null;
            }

            /// <summary>label (flexible)... [field]</summary>
            public void Edit(string label, Func<T, EditableDoubleMult> ed, float width, bool flexibleLabel = false)
            {
                IPart row = Row();
                KodeWindow.Label(row, label, flexibleLabel);
                Fld(row, ed, width);
            }

            /// <summary>[x] label [field]</summary>
            public void ToggleEdit(string label, Func<T, bool> get, Action<T, bool> set, Func<T, EditableDoubleMult> ed, float width)
            {
                IPart row = Row();
                Tog(row, label, get, set);
                Fld(row, ed, width, label);
            }

            /// <summary>label (flexible) + a live vector, committed only while this controller is the active one.</summary>
            VectorGrid vectors;

            public void Vec(string label, Func<T, Vector3d> get, Action<CharText, Vector3d> format = null, string template = null,
                IPart parent = null)
            {
                // the plain, scientific and magnitude vectors as X, Y, Z columns; the other formats on a row of their own
                bool plain = format == null || format == Plain, sci = format == PlainSci, magnitude = format == WithMagnitude;
                if (plain || sci || magnitude)
                {
                    IPart into = parent ?? Parent;
                    if (vectors == null || vectors.Parent != into) vectors = new VectorGrid(w, into);
                    vectors.Row(label, () => C != null, () =>
                    {
                        T c = C;
                        return c == null ? Vector3d.zero : get(c);
                    }, sci, magnitude);
                    return;
                }

                IPart row = Row(parent);
                KodeWindow.Label(row, label, true);
                Value(row, get, format, template);
            }

            public void Value(IPart row, Func<T, Vector3d> get, Action<CharText, Vector3d> format = null, string template = null)
            {
                format ??= Plain;
                CharText text = KodeWindow.LiveText(row, template ?? PlainTemplate, false, out IPart value);
                KodeWindow.AlignRight(value);
                w.AddSync(() =>
                {
                    T c = C;
                    if (c == null) return;
                    text.Clear();
                    format(text, get(c));
                    text.Commit();
                });
            }

            public void Sync(Action<T> action) => w.AddSync(() =>
            {
                T c = C;
                if (c != null) action(c);
            });
        }

        static void Magnitude<T>(Panel<T> p, string label, Func<T, Vector3d> get, IPart parent = null) where T : BaseAttitudeController =>
            p.Vec(label, get, WithMagnitude, VectorTemplate, parent);

        static Vector3d Moi(Vessel v) => v == null ? Vector3d.zero : (Vector3d)v.MOI;

        // ---- MJAttitudeController ----

        static void BuildMJ(Panel<MJAttitudeController> p)
        {
            p.Button("#MechJeb_adv_reset_button", c => c.ResetConfig()); //"Reset"
            p.Tog("#MechJeb_AttitudeController_checkbox1", c => c.TfAutoTune, (c, v) => c.TfAutoTune = v); //" Auto-tuning"

            IPart tf = p.Indented(null);

            IPart manual = KodeWindow.Panel(tf);
            KodeWindow.Paragraph(manual, "#MechJeb_AttitudeController_label1"); //"Larger ship do better with a larger Tf"
            IPart row = p.Row(manual);
            KodeWindow.Label(row, "#MechJeb_AttitudeController_label2", true); //"Tf (s)"
            KodeWindow.Label(row, "#MechJeb_AttitudeController_label3"); //"P"
            p.Fld(row, c => c._uiTfX, 40);
            KodeWindow.Label(row, "#MechJeb_AttitudeController_label4"); //"Y"
            p.Fld(row, c => c._uiTfY, 40);
            KodeWindow.Label(row, "#MechJeb_AttitudeController_label5"); //"R"
            p.Fld(row, c => c._uiTfZ, 40);
            p.Hide(manual, c => !c.TfAutoTune);

            IPart auto = KodeWindow.Panel(tf);
            p.Vec("#MechJeb_AttitudeController_label6", c => c._tfV, parent: auto); //"Tf"
            IPart range = p.Row(auto);
            KodeWindow.Label(range, "#MechJeb_AttitudeController_label7", true); //"Tf range"
            KodeWindow.Label(range, "#MechJeb_AttitudeController_label8"); //"min"
            p.Fld(range, c => c._uiTfMin, 50);
            KodeWindow.Label(range, "#MechJeb_AttitudeController_label9"); //"max"
            p.Fld(range, c => c._uiTfMax, 50);
            p.Hide(auto, c => c.TfAutoTune);

            // the clamps GUI() applies after each text box
            p.Sync(c =>
            {
                if (c.TfAutoTune) c.ClampTfRange();
                else c.ClampTf();
            });

            p.Tog("#MechJeb_AttitudeController_checkbox2", c => c.LowPassFilter, (c, v) => c.SetLowPassFilter(v)); //" Low Pass Filter"

            KodeWindow.Label(p.Parent, "#MechJeb_AttitudeController_PIDF"); //"PID factors"
            Factor(p, "Kd = ", c => c._uiKdFactor, " / Tf");
            Factor(p, "Kp = pid.Kd / (", c => c._uiKpFactor, " * Math.Sqrt(2) * Tf)");
            Factor(p, "Ki = pid.Kp / (", c => c._uiKiFactor, " * Math.Sqrt(2) * Tf)");
            Factor(p, "#MechJeb_AttitudeController_PIDFactor1", c => c._uiDeadband, ""); //"Deadband = "

            Factor(p, "#MechJeb_AttitudeController_label11", c => c.KWlimit, ""); //"Maximum Relative Angular Velocity"
            p.W.Slider(p.Parent, () => p.C != null ? (float)p.C.KWlimit.Val : 0, v =>
            {
                MJAttitudeController c = p.C;
                if (c != null && Math.Round(Math.Abs(v - c.KWlimit), 3) > 0) c.KWlimit.Val = Math.Round(v, 3);
            }, 0, 1);

            p.Sync(c =>
            {
                c.ClampFactors();
                c.ClampDeadband();
                c.ApplyUiValues();
            });
        }

        static void Factor(Panel<MJAttitudeController> p, string left, Func<MJAttitudeController, EditableDoubleMult> ed, string unit)
        {
            IPart row = p.Row();
            KodeWindow.Label(row, left);
            p.Fld(row, ed, 50);
            if (unit.Length > 0) KodeWindow.Label(row, unit);
        }


        // ---- KosAttitudeController ----

        static void BuildKos(Panel<KosAttitudeController> p)
        {
            p.Edit("#MechJeb_HybridController_label1", c => c.MaxStoppingTime, 40); //Max stopping time
            p.Edit("#MechJeb_HybridController_checkbox2", c => c.RollControlRange, 40); //Roll control range
            IPart diag = Diagnostics(p, "KosControllerDiagnostics");
            p.Vec("#MechJeb_HybridController_label2", c => c._actuation, parent: diag); //Actuation
            p.Vec("#MechJeb_HybridController_label3", c => c._phiVector, parent: diag); //Phi vector
            p.Vec("#MechJeb_HybridController_label4", c => c._targetTorque, parent: diag); //Target torque
            p.Vec("#MechJeb_HybridController_label5", c => c._controlTorque, parent: diag); //Control torque
        }

        // ---- HybridController ----

        static void BuildHybrid(Panel<HybridController> p)
        {
            p.Tog("#MechJeb_HybridController_checkbox1", c => c.UseInertia, (c, v) => c.UseInertia = v); //"useInertia"
            p.Edit("#MechJeb_HybridController_label1", c => c.MaxStoppingTime, 60); //"MaxStoppingTime"
            p.ToggleEdit("#MechJeb_HybridController_checkbox2", c => c.UseControlRange, (c, v) => c.UseControlRange = v, //"RollControlRange"
                c => c.RollControlRange, 60);
            IPart diag = Diagnostics(p, "HybridControllerDiagnostics");
            p.Vec("#MechJeb_HybridController_label2", c => c._actuation, parent: diag); //"Actuation"
            p.Vec("#MechJeb_HybridController_label3", c => c._phiVector, parent: diag); //"Phi vector"
            p.Vec("#MechJeb_NewUI_AttOmega", c => c._omega, parent: diag); //Omega
            p.Vec("#MechJeb_NewUI_AttMaxOmega", c => c._maxOmega, parent: diag); //Max omega
            p.Vec("#MechJeb_HybridController_label4", c => c._targetTorque, parent: diag); //"Target torque"
            p.Vec("#MechJeb_HybridController_label5", c => c._controlTorque, parent: diag); //"Control torque"
            Magnitude(p, "#MechJeb_HybridController_label6", c => p.Att.Inertia, diag); //"Inertia"
        }

        // ---- BetterController ----

        static void BuildBetter(Panel<BetterController> p)
        {
            p.ToggleEdit("#MechJeb_NewUI_BetterMaxStoppingTime", c => c.UseStoppingTime, (c, v) => c.UseStoppingTime = v, c => c.MaxStoppingTime, 60); //Maximum Stopping Time
            p.Edit("#MechJeb_NewUI_BetterMaxStoppingAngle", c => c.MaxStoppingAngle, 60); //Maximum Stopping Angle
            p.ToggleEdit("#MechJeb_NewUI_BetterMinFlipTime", c => c.UseFlipTime, (c, v) => c.UseFlipTime = v, c => c.MinFlipTime, 60); //Minimum Flip Time
            p.ToggleEdit("#MechJeb_HybridController_checkbox2", c => c.UseControlRange, (c, v) => c.UseControlRange = v, //"RollControlRange"
                c => c.RollControlRange, 60);
            p.Sync(c => c.FixFlipTime());

            const float COL1 = 100;
            const float COL = 56;

            IPart head = p.Row();
            Cell(head, "", COL1, true);
            Cell(head, "#MechJeb_NewUI_BetterVelocity", COL, false); //Velocity
            Cell(head, "#MechJeb_NewUI_BetterPosition", COL, false); //Position

            // the fields keep their English names: an agent's name for a control is the same in every language
            Grid(p, "#MechJeb_NewUI_BetterKp", "Gain (Kp)", c => c.VelKp, c => c.PosKp);
            Grid(p, "#MechJeb_NewUI_BetterTi", "Integral time (Ti)", c => c.VelTi, c => c.PosTi);
            Grid(p, "#MechJeb_NewUI_BetterTd", "Derivative time (Td)", c => c.VelTd, c => c.PosTd);
            Grid(p, "#MechJeb_NewUI_BetterN", "Filter (N)", c => c.VelN, c => c.PosN);
            Grid(p, "#MechJeb_NewUI_BetterB", "P weight (B)", c => c.VelB, c => c.PosB);
            Grid(p, "#MechJeb_NewUI_BetterC", "D weight (C)", c => c.VelC, c => c.PosC);
            Grid(p, "#MechJeb_NewUI_BetterDeadband", "Deadband", c => c.VelDeadband, c => c.PosDeadband);
            Grid(p, "#MechJeb_NewUI_BetterSmoothIn", "Smooth in", c => c.VelSmoothIn, c => c.PosSmoothIn);
            Grid(p, "#MechJeb_NewUI_BetterSmoothOut", "Smooth out", c => c.VelSmoothOut, c => c.PosSmoothOut);

            // "Clegg" once, as the row's label, a toggle under each of the Velocity and Position fields
            IPart clegg = p.Row();
            Cell(clegg, "#MechJeb_NewUI_BetterClegg", COL1, true); //Clegg
            p.ColumnTog(clegg, COL, "Clegg (velocity)", c => c.VelClegg, (c, v) => c.VelClegg = v);
            p.ColumnTog(clegg, COL, "Clegg (position)", c => c.PosClegg, (c, v) => c.PosClegg = v);

            p.Edit("#MechJeb_NewUI_BetterSmoothTorque", c => c.SmoothTorque, 50); //Smooth torque
            p.Edit("#MechJeb_NewUI_BetterSoften", c => c.Soften, 50); //Soften
            p.Button("#MechJeb_NewUI_BetterResetTuning", c => c.Defaults()); //Reset tuning values

            IPart options = p.W.Section(p.Parent, "#MechJeb_NewUI_BetterOptions", true, "BetterControllerOptions"); //Options
            var s = new Panel<BetterController>(p.W, options, p.Att);
            s.Tog(options, "#MechJeb_NewUI_BetterNoseFirst", c => c.UseNosePointing, (c, v) => c.UseNosePointing = v); //Nose first, roll blended in
            s.Edit("#MechJeb_NewUI_BetterRollFade", c => c.RollFadeAngle, 50); //Roll fade angle

            IPart diag = Diagnostics(p, "BetterControllerDiagnostics");
            p.Vec("#MechJeb_NewUI_BetterPosP", c => new Vector3d(c._posPID[0].PTerm, c._posPID[1].PTerm, c._posPID[2].PTerm), PlainSci, SciTemplate, diag);
            p.Vec("#MechJeb_NewUI_BetterPosI", c => new Vector3d(c._posPID[0].ITerm, c._posPID[1].ITerm, c._posPID[2].ITerm), PlainSci, SciTemplate, diag);
            p.Vec("#MechJeb_NewUI_BetterPosD", c => new Vector3d(c._posPID[0].DTerm, c._posPID[1].DTerm, c._posPID[2].DTerm), PlainSci, SciTemplate, diag);
            p.Vec("#MechJeb_NewUI_BetterVelP", c => new Vector3d(c._velPID[0].PTerm, c._velPID[1].PTerm, c._velPID[2].PTerm), PlainSci, SciTemplate, diag);
            p.Vec("#MechJeb_NewUI_BetterVelI", c => new Vector3d(c._velPID[0].ITerm, c._velPID[1].ITerm, c._velPID[2].ITerm), PlainSci, SciTemplate, diag);
            p.Vec("#MechJeb_NewUI_BetterVelD", c => new Vector3d(c._velPID[0].DTerm, c._velPID[1].DTerm, c._velPID[2].DTerm), PlainSci, SciTemplate, diag);

            // a second grid under the first, in the same fold
            IPart state = KodeWindow.Panel(diag);
            p.Vec("#MechJeb_NewUI_BetterCurrent", c => c._current, parent: state); //Current
            p.Vec("#MechJeb_NewUI_BetterDesired", c => c._desired, parent: state); //Desired
            p.Vec("#MechJeb_AttitudeController_label15", c => c._error, parent: state); //Error
            p.Vec("#MechJeb_NewUI_BetterTargetOmega", c => c._targetOmega, parent: state); //Target omega
            p.Vec("#MechJeb_NewUI_AttOmega", c => c._vessel == null ? Vector3d.zero : c._vessel.angularVelocityD, parent: state); //Omega
            p.Vec("#MechJeb_HybridController_label2", c => c._actuation, parent: state); //"Actuation"
            p.Vec("#MechJeb_HybridController_label4", c => c._targetTorque, parent: state); //"Target torque"
            p.Vec("#MechJeb_HybridController_label5", c => c._controlTorque, parent: state); //"Control torque"
            p.Vec("#MechJeb_NewUI_BetterTargetAlpha", c => c._targetAlpha, parent: state); //Target alpha
            p.Vec("#MechJeb_NewUI_BetterMaxAlpha", c => c._maxAlpha, parent: state); //Max alpha
            p.Vec("MOI", c => Moi(c._vessel), parent: state);
            p.Vec("#MechJeb_NewUI_BetterResponseSpeed", c => p.Att.VesselState == null ? Vector3d.zero : p.Att.VesselState.TorqueResponseSpeed, parent: state); //Response speed
            p.Vec("#MechJeb_NewUI_BetterRollWeight", c => new Vector3d(0, c._rollWeight, 0), parent: state); //Roll weight
        }

        /// <summary>A text in a cell of fixed width (or a flexible one), so the columns of a grid line up with its fields.</summary>
        static IPart Cell(IPart row, string text, float width, bool flexible)
        {
            IPart t = KodeWindow.Label(row, text, flexible);
            // its width is the drawn grid's look only
            if (KodeWindow.InHeadless(t)) return t;
            GameObject go = KodeWindow.ObjectOf(t);
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.minWidth = flexible ? 60 : width;
            if (!flexible) le.preferredWidth = width;
            return t;
        }

        /// <summary>The controller's live read-outs, folded under "Diagnostics" (closed at first, remembered for the session per key).</summary>
        static IPart Diagnostics<T>(Panel<T> p, string key) where T : BaseAttitudeController =>
            p.W.Section(p.Parent, KSP.Localization.Localizer.Format("#MechJeb_NewUI_Diagnostics"), false, key); //Diagnostics

        /// <summary>A fixed-width column in a grid row, for a widget that would otherwise stretch (a toggle row); a uGUI object of the view's, recorded as a row.</summary>
        static Layout Column(IPart row, float width)
        {
            Layout col = KodeWindow.UI(row).Add<Layout>("Column");
            col.Horizontal().ControlChildSize(true, true).ChildForceExpand(true, false);
            col.Finish();
            // a row in the description, so the widget in it stays one cell of the grid row
            KodeWindow.RecordIn(KodeWindow.UI(row), col.gameObject, KodeKit.Headless.SpecKinds.Row);
            var le = col.gameObject.GetComponent<LayoutElement>() ?? col.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = width;
            le.flexibleWidth = 0;
            return col;
        }

        /// <summary>
        /// A label ('#key', its tooltip the key's _tooltip) and the velocity and position fields, named "<paramref name="name"/> (velocity)"
        /// and "(position)".
        /// </summary>
        static void Grid(Panel<BetterController> p, string key, string name, Func<BetterController, EditableDoubleMult> vel,
            Func<BetterController, EditableDoubleMult> pos)
        {
            IPart row = p.Row();
            Cell(row, key, 100, true);
            p.Fld(row, vel, 56, name + " (velocity)");
            p.Fld(row, pos, 56, name + " (position)");
        }
    }
}
