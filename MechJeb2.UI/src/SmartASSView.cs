using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MuMech.MechJebModuleSmartASS;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleSmartASSWindow in KodeKit. MechJebModuleSmartASS keeps the state and the Engage logic;
    /// the "other autopilot is using the attitude controller" check and the per-frame side effects are shared methods on the module.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleSmartASSWindow), Headless = true)]
    public class SmartASSView : KodeView
    {
        readonly MechJebModuleSmartASS ss;

        // another module drives the attitude controller, as the module found on its last tick
        bool otherUsers;

        public SmartASSView(MechJebModuleSmartASSWindow window) : base(window) => ss = window.Core.SmartASS;

        protected override float MinWidth => 180;

        // the IMGUI window ran this before drawing
        protected override void BeforeSync()
        {
            otherUsers = ss.OtherUsersControlAttitude;
        }

        static string TargetKey(Target t) => "#MechJeb_SmartASS_button" + (11 + (int)t);
        static string ModeKey(Mode m) => "#MechJeb_SmartASS_button" + (1 + (int)m);

        bool PatchedConics => ss.Vessel != null && ss.Vessel.patchedConicsUnlocked();

        // ---- private helpers ----

        /// <summary>GUILayout.Toggle(value, "", NoExpandWidth): a switch with no label.</summary>
        static void CheckBox(KodeWindow w, IPart parent, Func<bool> get, Action<bool> set, string label)
        {
            w.Switch(parent, get, set, label);
        }

        // ---- rows ----

        /// <summary>ForceRoll(): [x] Force Roll : [rol] °</summary>
        void ForceRoll(KodeWindow w, IPart parent)
        {
            IPart row = KodeWindow.Row(parent);
            void Set(bool v)
            {
                if (v == ss.forceRol) return;
                ss.forceRol = v;
                ss.Engage();
            }
            w.Toggle(row, "#MechJeb_SmartASS_checkbox3", () => ss.forceRol, Set);
            EditUi.Field(w, row, () => ss.rol, 30, label: "#MechJeb_SmartASS_checkbox3");
            KodeWindow.Label(row, "°");
        }

        class Extra
        {
            public string Text;
            public Func<double> Value;
            public Extra(string text, Func<double> value)
            {
                Text = text;
                Value = value;
            }
        }

        /// <summary>
        /// [force] LABEL [value] ° [--] [-] [+] [++] extras...
        /// Every button sets the value and re-engages without a PID reset, like the IMGUI "changed" flag.
        /// </summary>
        void AngleRow(KodeWindow w, IPart parent, string label, Func<EditableDouble> get, Action<EditableDouble> set,
            Func<bool> force, Action<bool> setForce, params Extra[] extras)
        {
            IPart row = KodeWindow.Row(parent);
            CheckBox(w, row, force, setForce, label);
            // the label and the extra buttons get fixed widths, so the fields and buttons line up from row to row
            FixedWidth(KodeWindow.Label(row, label), 0, "HDG", "PIT", "ROL", "YAW");
            EditUi.Field(w, row, get, 37);
            KodeWindow.Label(row, "°");

            // change by 5 if the mod_key is held down, else by 1
            Func<double> val = () => GameSettings.MODIFIER_KEY.GetKey() ? 5 : 1;
            Action<double> apply = v =>
            {
                set(v);
                ss.Engage(false);
            };
            KodeWindow.Button(row, "--", () => apply(get() - LARGE_INCREMENT));
            KodeWindow.Button(row, "-", () => apply(get() - val()));
            KodeWindow.Button(row, "+", () => apply(get() + val()));
            KodeWindow.Button(row, "++", () => apply(get() + LARGE_INCREMENT));
            foreach (Extra e in extras)
            {
                Extra x = e;
                FixedWidth(KodeWindow.Button(row, x.Text, () => apply(x.Value())), 12, "180", "CUR"); // 12: the button's padding
            }
        }

        /// <summary>Make a widget as wide as the widest of <paramref name="texts"/> plus <paramref name="padding"/>, measured in the window's theme.</summary>
        static void FixedWidth(IPart part, float padding, params string[] texts)
        {
            // a width is a look: a headless window has none
            if (KodeWindow.InHeadless(part)) return;
            GameObject go = KodeWindow.ObjectOf(part);
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            KodeWindow.Styled(go, th =>
            {
                float width = 0;
                foreach (string t in texts) width = Mathf.Max(width, TextMeasure.Measure(t, th).x);
                le.minWidth = le.preferredWidth = Mathf.Ceil(width + padding);
            });
        }

        /// <summary>The surface targets' angle rows, smooth control and EXECUTE.</summary>
        void SurfaceAngles(KodeWindow w, IPart p)
        {
            // target == SURFACE: heading, pitch, roll
            IPart hpr = KodeWindow.Panel(p);
            AngleRow(w, hpr, "HDG", () => ss.srfHdg, v => ss.srfHdg = v, () => ss.forceYaw, v => ss.forceYaw = v,
                new Extra("0", () => 0), new Extra("90", () => 90));
            AngleRow(w, hpr, "PIT", () => ss.srfPit, v => ss.srfPit = v, () => ss.forcePitch, v => ss.forcePitch = v,
                new Extra("0", () => 0), new Extra("90", () => 90));
            AngleRow(w, hpr, "ROL", () => ss.srfRol, v => ss.srfRol = v, () => ss.forceRol, v => ss.forceRol = v,
                new Extra("0", () => 0), new Extra("180", () => 180));
            w.Visible(hpr, () => ss.target == Target.SURFACE);

            // target == SURFACE_PROGRADE / SURFACE_RETROGRADE: roll, pitch, yaw relative to the surface velocity
            IPart vel = KodeWindow.Panel(p);
            AngleRow(w, vel, "ROL", () => ss.srfVelRol, v => ss.srfVelRol = v, () => ss.forceRol, v => ss.forceRol = v,
                new Extra("CUR", () => ss.VesselState.Roll), new Extra("0", () => 0));
            AngleRow(w, vel, "PIT", () => ss.srfVelPit, v => ss.srfVelPit = v, () => ss.forcePitch, v => ss.forcePitch = v,
                new Extra("CUR", () => ss.VesselState.AoA), new Extra("0", () => 0));
            AngleRow(w, vel, "YAW", () => ss.srfVelYaw, v => ss.srfVelYaw = v, () => ss.forceYaw, v => ss.forceYaw = v,
                new Extra("CUR", () => -ss.VesselState.AoS), new Extra("0", () => 0));
            w.Visible(vel, () => ss.target == Target.SURFACE_PROGRADE || ss.target == Target.SURFACE_RETROGRADE);

            // DisplaySmoothControlUI + EXECUTE, common to both
            IPart common = KodeWindow.Panel(p);
            IPart smooth = KodeWindow.Row(common);
            w.Toggle(smooth, "#MechJeb_NewUI_SmartAssSmooth", () => ss.smoothControl, v => ss.smoothControl = v); //Smooth Control:
            EditUi.Field(w, smooth, () => ss.degreesPerSecond, 40, label: "#MechJeb_NewUI_SmartAssSmooth");
            KodeWindow.Label(smooth, "°/s");
            KodeWindow.Button(common, "#MechJeb_SmartASS_button58", () => ss.Engage(), ButtonRole.Primary, true); // "EXECUTE"
            w.Visible(common, () => ss.ShowsSurfaceAngles);
        }

        bool TargetExists() => ss.Core.Target != null && ss.Core.Target.NormalTargetExists;

        // ---- Tiles with navball markers, the navball cross, a joined mode bar, an AUTO status bar ----

        /// <summary>A target tile, selected while it is SmartASS's target; with its navball marker when it has one.</summary>
        // in a uGUI parent and on the UIButton: a compass slot has no part of its own, and the tile pads its content and adds its icon
        UIButton Tile(KodeWindow w, UIObject parent, Target bt, Sprites.Marker? marker = null, bool engage = true)
        {
#pragma warning disable CS0618 // a compass slot is not a part
            UIButton b = KodeWindow.Button(parent, TargetKey(bt), () =>
            {
                ss.target = bt;
                if (engage) ss.Engage();
            }, true);
#pragma warning restore CS0618
            b.Content.Padding(5, 5, 5, 5);
            if (marker.HasValue)
            {
                Sprites.Marker m = marker.Value;
                b.Content.Spacing(4);
                Image icon = KodeWindow.AddIcon(b, Sprites.NavballMarker(m), true);
                icon.name = "Marker"; // keeps its navball colour when the tile is selected
                var le = icon.GetComponent<LayoutElement>();
                KodeWindow.Styled(icon.gameObject, th =>
                {
                    icon.color = Sprites.MarkerColor(m);
                    le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = th.FontSize + 4;
                });
            }
            w.BindRole(b, () => ss.target == bt ? ButtonRole.Selected : ButtonRole.Normal);
            return b;
        }

        /// <summary>A target tile in a part: in a headless window, a button selected while it is the target (its marker is a look).</summary>
        IPart Tile(KodeWindow w, IPart parent, Target bt, Sprites.Marker? marker = null, bool engage = true)
        {
            if (!KodeWindow.InHeadless(parent)) return KodeWindow.PartOf(Tile(w, KodeWindow.UI(parent), bt, marker, engage));
            IPart b = KodeWindow.Button(parent, TargetKey(bt), () =>
            {
                ss.target = bt;
                if (engage) ss.Engage();
            }, true);
            w.BindRole(b, () => ss.target == bt ? ButtonRole.Selected : ButtonRole.Normal);
            return b;
        }

        // the orbital tiles as on the navball (a compass); in a headless window, which has no places, in the compass's order
        void OrbitalTiles(KodeWindow w, IPart obt)
        {
            if (KodeWindow.InHeadless(obt))
            {
                IPart grid = KodeWindow.UniformGrid(obt, 3);
                Tile(w, grid, Target.NORMAL_PLUS, Sprites.Marker.Normal);
                Tile(w, grid, Target.RADIAL_MINUS, Sprites.Marker.RadialIn);
                Tile(w, grid, Target.PROGRADE, Sprites.Marker.Prograde);
                Tile(w, grid, Target.RADIAL_PLUS, Sprites.Marker.RadialOut);
                Tile(w, grid, Target.NORMAL_MINUS, Sprites.Marker.AntiNormal);
                Tile(w, grid, Target.RETROGRADE, Sprites.Marker.Retrograde);
                return;
            }
            KodeWindow.CompassGrid c = KodeWindow.Compass(obt);
            Tile(w, c[Dir.N], Target.NORMAL_PLUS, Sprites.Marker.Normal);
            Tile(w, c[Dir.W], Target.RADIAL_MINUS, Sprites.Marker.RadialIn);
            Tile(w, c[Dir.C], Target.PROGRADE, Sprites.Marker.Prograde);
            Tile(w, c[Dir.E], Target.RADIAL_PLUS, Sprites.Marker.RadialOut);
            Tile(w, c[Dir.S], Target.NORMAL_MINUS, Sprites.Marker.AntiNormal);
            Tile(w, c[Dir.SE], Target.RETROGRADE, Sprites.Marker.Retrograde);
        }

        static readonly string[] modeKeys = { ModeKey(Mode.ORBITAL), ModeKey(Mode.SURFACE), ModeKey(Mode.TARGET), ModeKey(Mode.ADVANCED) };

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            IPart body = KodeWindow.Panel(r);

            IPart top = KodeWindow.UniformGrid(body, 3);
            Tile(w, top, Target.OFF);
            Tile(w, top, Target.KILLROT);
            IPart node = Tile(w, top, Target.NODE);
            w.Visible(node, () => PatchedConics);

            KodeWindow.Header(body, "#MechJeb_SmartASS_label1"); //"Mode:"
            // navigation: the mode only changes which targets the window shows
            w.Segmented(body, modeKeys, () => (int)ss.mode, i => ss.mode = (Mode)i, ChoiceStyle.Tabs);

            // orbital: placed as on the navball, normal up, radial left and right, prograde in the centre
            w.LazyPanelPart(body, () => ss.mode == Mode.ORBITAL, obt =>
            {
                OrbitalTiles(w, obt);
                ForceRoll(w, obt);
            });

            w.LazyPanelPart(body, () => ss.mode == Mode.SURFACE, srf =>
            {
                IPart sg = KodeWindow.UniformGrid(srf, 3);
                Tile(w, sg, Target.SURFACE_PROGRADE, Sprites.Marker.Prograde);
                Tile(w, sg, Target.SURFACE_RETROGRADE, Sprites.Marker.Retrograde);
                Tile(w, sg, Target.SURFACE, null, false); // TargetButtonNoEngage
                Tile(w, sg, Target.HORIZONTAL_PLUS);
                Tile(w, sg, Target.HORIZONTAL_MINUS);
                Tile(w, sg, Target.VERTICAL_PLUS);
                SurfaceAngles(w, srf);
            });

            w.LazyPanelPart(body, () => ss.mode == Mode.TARGET, tgt =>
            {
                IPart has = KodeWindow.Panel(tgt);
                IPart tg = KodeWindow.UniformGrid(has, 3);
                Tile(w, tg, Target.TARGET_PLUS);
                Tile(w, tg, Target.RELATIVE_PLUS);
                Tile(w, tg, Target.PARALLEL_PLUS);
                Tile(w, tg, Target.TARGET_MINUS);
                Tile(w, tg, Target.RELATIVE_MINUS);
                Tile(w, tg, Target.PARALLEL_MINUS);
                ForceRoll(w, has);
                w.Visible(has, TargetExists);
                IPart none = KodeWindow.Label(tgt, "#MechJeb_SmartASS_label2"); //"Please select a target"
                w.Visible(none, () => !TargetExists());
            });

            w.LazyPanelPart(body, () => ss.mode == Mode.ADVANCED, adv =>
            {
                KodeWindow.Header(adv, "#MechJeb_SmartASS_label3"); //"Reference:"
                w.Combo(adv, () => (int)ss.advReference, i => ss.advReference = (AttitudeReference)i, () => ReferenceTexts, out _);
                KodeWindow.Header(adv, "#MechJeb_SmartASS_label4"); //"Direction:"
                w.Combo(adv, () => (int)ss.advDirection, i => ss.advDirection = (Vector6.Direction)i, () => directionTexts, out _);
                ForceRoll(w, adv);
                KodeWindow.Button(adv, "#MechJeb_SmartASS_button58", () => //"EXECUTE"
                {
                    ss.target = Target.ADVANCED;
                    ss.Engage();
                }, ButtonRole.Primary, true);
            });

            // another autopilot steers: the body stays in view, greyed, and the bar says who
            GuidanceUi.AutoBar(w, r, body, "#MechJeb_SmartASS_button57", () => otherUsers, //"AUTO"
                ss.OtherAttitudeUser);
        }

    }
}
