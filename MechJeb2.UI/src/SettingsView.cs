using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleSettings ("Settings") in KodeKit. Shown in flight and in the editor.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleSettings))]
    public class SettingsView : KodeView
    {
        readonly MechJebModuleSettings settings;

        public SettingsView(MechJebModuleSettings settings) : base(settings) => this.settings = settings;

        protected override float MinWidth => 200;

        MechJebCore Core => settings.Core;

        void Changed()
        {
            settings.Dirty = true;
            settings.ApplySettings();
        }

        // four groups: how the windows look, how they behave, the menu, and the two flight options; the restore button last
        protected override void BuildContents(KodeWindow w)
        {
            IPart r = KodeWindow.PartOf(w.Root);
            MechJebModuleCustomWindowEditor editor = Core.GetComputerModule<MechJebModuleCustomWindowEditor>();
            MechJebModuleMenu menu = Core.GetComputerModule<MechJebModuleMenu>();

            IPart look = w.Group(r, "#MechJeb_NewUI_Appearance"); //Appearance
            IPart scale = KodeWindow.Row(look);
            KodeWindow.Label(scale, "#MechJeb_Settings_label2", true); //"UI Scale:"
            for (int i = 0; i < MechJebModuleSettings.UiScalePresets.Length; i++)
            {
                double preset = MechJebModuleSettings.UiScalePresets[i];
                string name = MechJebModuleSettings.UiScaleNames[i];
                IPart b = KodeWindow.Button(scale, name, () =>
                {
                    settings.UIScale.Text = name;
                    Changed();
                });
                // ReSharper disable once CompareOfFloatsByEqualityOperator
                w.BindRole(KodeWindow.ObjectOf(b).GetComponent<UIButton>(), () => settings.UIScale.Val == preset ? ButtonRole.Selected : ButtonRole.Normal);
            }
            // the typed scale reaches the setting when the edit ends: applied per keystroke, "1.5" would rescale every window at
            // the "1" (the number model writes at the end, and a scale out of its range not at all)
            NumberRange scaleRange = EditUi.Range(settings.UIScale);
            scaleRange.WriteAtEnd = true;
            EditFields.Field(w, KodeWindow.UI(scale), () => settings.UIScale.Text, s =>
            {
                settings.UIScale.Text = s;
                Changed();
            }, 60, () => settings.UIScale.IsParsed, label: "#MechJeb_Settings_label2", range: scaleRange); //"UI Scale:"

            // the new UI's look: its skin, spacing and section headers (KodeHost rebuilds the windows when the headers change)
            IPart skin = KodeWindow.Row(look);
            KodeWindow.Label(skin, "#MechJeb_NewUI_Skin");
            string[] skins = Locs("#MechJeb_NewUI_SkinClassic", "#MechJeb_NewUI_SkinFlat", "#MechJeb_NewUI_SkinGlass", "#MechJeb_NewUI_SkinZTheme");
            new ComboBox(w, KodeWindow.UI(skin), () => settings.UiSkin, i =>
            {
                settings.UiSkin = i;
                Changed();
            }, () => skins);

            // the new UI's window opacity (KodeHost applies it to the theme)
            IPart opacity = KodeWindow.Row(look);
            KodeWindow.Label(opacity, "#MechJeb_NewUI_Opacity");
            w.Slider(opacity, () => settings.UiOpacity, v =>
            {
                settings.UiOpacity = v;
                Changed();
            }, 0.3f, 1f);
            int shownPct = -1;
            string pctText = "";
            // the part is the label's cell, which holds its width
            KodeWindow.ObjectOf(w.BoundLabel(opacity, () =>
            {
                int pct = Mathf.RoundToInt(settings.UiOpacity * 100);
                if (pct != shownPct)
                {
                    shownPct = pct;
                    pctText = pct + "%";
                }
                return pctText;
            })).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 40;

            w.Toggle(look, "#MechJeb_NewUI_Compact", () => settings.UiCompact, v =>
            {
                settings.UiCompact = v;
                Changed();
            });

            w.Toggle(look, "#MechJeb_NewUI_SectionHeaders", () => settings.UiSectionHeaders, v =>
            {
                settings.UiSectionHeaders = v;
                Changed();
            });

            IPart windows = w.Group(r, "#MechJeb_NewUI_Windows"); //Windows
            RoverUi.ToggleRow(w, KodeWindow.UI(windows), editor, "Toggle:Settings.UseTitlebarDragging");
            w.Toggle(windows, "#MechJeb_Settings_checkbox1", () => settings.DontUseDropDownMenu, v => //"Replace drop down menu with arrow selector"
            {
                settings.DontUseDropDownMenu = v;
                Changed();
            });
            // it shows the refresh rate of Ascent Guidance and the custom windows, nothing else: named for that
            IPart refresh = w.Toggle(windows, "#MechJeb_NewUI_ShowRefreshRate", () => settings.ShowAdvancedWindowSettings, v => //Show refresh-rate settings
            {
                settings.ShowAdvancedWindowSettings = v;
                Changed();
            });
            Tooltips.Add(SwitchOf(refresh), "#MechJeb_NewUI_ShowRefreshRate_tooltip");
            IPart snap = w.Toggle(windows, "#MechJeb_NewUI_SnapWindows", () => settings.UiSnapWindows, v => //Snap windows to edges
            {
                settings.UiSnapWindows = v;
                Changed();
            });
            Tooltips.Add(SwitchOf(snap), "#MechJeb_NewUI_SnapWindows_tooltip");
            // off by default: a hovered planner operation draws its ghost orbit on the map (no node is placed)
            IPart preview = w.Toggle(windows, "#MechJeb_NewUI_PlannerPreview", () => settings.UiPlannerPreview, v => //Preview maneuvers on the map
            {
                settings.UiPlannerPreview = v;
                Changed();
            });
            Tooltips.Add(SwitchOf(preview), "#MechJeb_NewUI_PlannerPreview_tooltip");
            // off by default: Utilities draws the throttle and the acceleration as meters against their limits (display only)
            IPart meters = w.Toggle(windows, "#MechJeb_NewUI_ShowMeters", () => settings.UiMeters, v => //Show throttle and acceleration meters
            {
                settings.UiMeters = v;
                Changed();
            });
            Tooltips.Add(SwitchOf(meters), "#MechJeb_NewUI_ShowMeters_tooltip");

            RoverUi.ToggleRow(w, KodeWindow.UI(windows), editor, "Toggle:Settings.HideBrakeOnEject");

            IPart menuGroup = w.Group(r, "#MechJeb_MenuHeader"); //Menu
            RoverUi.ToggleRow(w, KodeWindow.UI(menuGroup), editor, "Toggle:Menu.useAppLauncher");
            GameObject hideButton = RoverUi.ToggleRow(w, KodeWindow.UI(menuGroup), editor, "Toggle:Menu.hideButton");
            if (hideButton != null) w.Visible(KodeWindow.PartOf(hideButton), () => ToolbarManager.ToolbarAvailable || menu.useAppLauncher);
            MenuView.BuildMenuPosition(w, KodeWindow.UI(menuGroup), menu);
            // how long the menu takes to slide open or closed
            IPart anim = KodeWindow.Row(menuGroup);
            KodeWindow.Label(anim, "#MechJeb_MenuAnimationTime");
            w.Slider(anim, () => settings.MenuAnimationTime, v => settings.MenuAnimationTime = Mathf.Round(v * 20) / 20, 0f, 1f);
            float shownTime = -1;
            string timeText = "";
            // the part is the label's cell, which holds its width
            KodeWindow.ObjectOf(w.BoundLabel(anim, () =>
            {
                if (settings.MenuAnimationTime != shownTime)
                {
                    shownTime = settings.MenuAnimationTime;
                    timeText = shownTime.ToString("0.00") + " s";
                }
                return timeText;
            })).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 40;
            KodeWindow.Tooltip(anim, "#MechJeb_MenuAnimationTime_tooltip");


            IPart flight = w.Group(r, "#MechJeb_NewUI_Flight"); //Flight
            RoverUi.ToggleRow(w, KodeWindow.UI(flight), editor, "Toggle:Settings.RssMode");
            w.Toggle(flight, "#MechJeb_Settings_checkbox2", () => Core.Warp.activateSASOnWarp, v => Core.Warp.activateSASOnWarp = v); //"Activate SAS on Warp"

            BuildShortcuts(w, r);

            BuildRestore(w, r);
        }

        // ---- keyboard shortcuts ----

        /// <summary>
        /// The Shortcuts group: how many keys are bound, and the button that opens the Keyboard shortcuts window, where every window
        /// and flight command gets its key and options (<see cref="ShortcutsView"/>). None is bound by default.
        /// </summary>
        void BuildShortcuts(KodeWindow w, IPart r)
        {
            IPart keys = w.Group(r, "#MechJeb_NewUI_Shortcuts"); //Keyboard shortcuts
            MechJebModuleShortcutsWindow window = Core.GetComputerModule<MechJebModuleShortcutsWindow>();
            IPart row = KodeWindow.Row(keys);
            int countAt = -1;
            string countText = "";
            w.BoundLabel(row, () =>
            {
                if (countAt == Shortcuts.Map.Version) return countText;
                countAt = Shortcuts.Map.Version;
                countText = Localizer.Format("#MechJeb_NewUI_ShortcutCount", Shortcuts.Map.Count); //<<1>> keys bound
                return countText;
            }, true);
            if (window == null) return;
            IPart open = KodeWindow.Button(row, "#MechJeb_NewUI_ShortcutsOpen", () => window.Enabled = !window.Enabled); //Keyboard shortcuts…
            KodeWindow.Tooltip(open, "#MechJeb_NewUI_ShortcutsHint");
        }

        /// <summary>
        /// "Restore factory default settings" deletes the global settings and this vessel type's, and can't be undone: it is the
        /// last row, and asks in a dialog (the confirm button in the Danger colour, Cancel the default) before it does.
        /// </summary>
        void BuildRestore(KodeWindow w, IPart r)
        {
            IPart ask = null;
            ask = KodeWindow.Button(r, "#MechJeb_NewUI_RestoreDefaults", () => //Restore factory default settings…
                Dialogs.Confirm(KodeWindow.ObjectOf(ask), "#MechJeb_NewUI_RestoreTitle", //Restore factory default settings?
                    "#MechJeb_NewUI_RestoreWarning", //This deletes all MechJeb settings, ...
                    "#MechJeb_NewUI_RestoreConfirm", () => //Delete all MechJeb settings
                    {
                        settings.RestoreFactoryDefaults();
                        Toasts.Show("#MechJeb_NewUI_Toast_DefaultsRestored", ToastSeverity.Warning);
                    }), true);
        }

        // a switch row's switch, where its tooltip goes (the part is the row)
        static GameObject SwitchOf(IPart row) => KodeWindow.ObjectOf(row).GetComponentInChildren<UnityEngine.UI.Toggle>(true).gameObject;

        static string[] Locs(params string[] keys)
        {
            var r = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++) r[i] = Localizer.Format(keys[i]);
            return r;
        }
    }
}
