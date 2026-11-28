using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using TMPro;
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
            UIObject r = w.Root;
            MechJebModuleCustomWindowEditor editor = Core.GetComputerModule<MechJebModuleCustomWindowEditor>();
            MechJebModuleMenu menu = Core.GetComputerModule<MechJebModuleMenu>();

            UIObject look = w.Group(r, "#MechJeb_NewUI_Appearance"); //Appearance
            Layout scale = KodeWindow.Row(look);
            KodeWindow.Label(scale, "#MechJeb_Settings_label2", true); //"UI Scale:"
            for (int i = 0; i < MechJebModuleSettings.UiScalePresets.Length; i++)
            {
                double preset = MechJebModuleSettings.UiScalePresets[i];
                string name = MechJebModuleSettings.UiScaleNames[i];
                UIButton b = KodeWindow.Button(scale, name, () =>
                {
                    settings.UIScale.Text = name;
                    Changed();
                });
                // ReSharper disable once CompareOfFloatsByEqualityOperator
                w.BindRole(b, () => settings.UIScale.Val == preset ? ButtonRole.Selected : ButtonRole.Normal);
            }
            // the typed scale reaches the setting when the edit ends: applied per keystroke, "0.9" would shrink every window
            // to the smallest scale at the "0"
            var typedScale = new EditableDouble(settings.UIScale.Val);
            bool scaleTyped = false;
            TMP_InputField scaleField = EditFields.Field(w, scale, () => scaleTyped ? typedScale.Text : settings.UIScale.Text, s =>
            {
                typedScale.Text = s;
                scaleTyped = true;
            }, 60, () => scaleTyped ? typedScale.IsParsed : settings.UIScale.IsParsed, label: "#MechJeb_Settings_label2"); //"UI Scale:"
            scaleField.onEndEdit.AddListener(_ =>
            {
                if (!scaleTyped) return;
                scaleTyped = false;
                settings.UIScale.Text = typedScale.Text;
                Changed();
            });

            // the new UI's look: its skin, spacing and section headers (KodeHost rebuilds the windows when the headers change)
            Layout skin = KodeWindow.Row(look);
            KodeWindow.Label(skin, "#MechJeb_NewUI_Skin");
            string[] skins = Locs("#MechJeb_NewUI_SkinClassic", "#MechJeb_NewUI_SkinFlat", "#MechJeb_NewUI_SkinGlass", "#MechJeb_NewUI_SkinZTheme");
            new ComboBox(w, skin, () => settings.UiSkin, i =>
            {
                settings.UiSkin = i;
                Changed();
            }, () => skins);

            // the new UI's window opacity (KodeHost applies it to the theme)
            Layout opacity = KodeWindow.Row(look);
            KodeWindow.Label(opacity, "#MechJeb_NewUI_Opacity");
            w.Slider(opacity, () => settings.UiOpacity, v =>
            {
                settings.UiOpacity = v;
                Changed();
            }, 0.3f, 1f);
            int shownPct = -1;
            string pctText = "";
            w.BoundLabel(opacity, () =>
            {
                int pct = Mathf.RoundToInt(settings.UiOpacity * 100);
                if (pct != shownPct)
                {
                    shownPct = pct;
                    pctText = pct + "%";
                }
                return pctText;
            }).transform.parent.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 40;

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

            UIObject windows = w.Group(r, "#MechJeb_NewUI_Windows"); //Windows
            RoverUi.ToggleRow(w, windows, editor, "Toggle:Settings.UseTitlebarDragging");
            w.Toggle(windows, "#MechJeb_Settings_checkbox1", () => settings.DontUseDropDownMenu, v => //"Replace drop down menu with arrow selector"
            {
                settings.DontUseDropDownMenu = v;
                Changed();
            });
            // it shows the refresh rate of Ascent Guidance and the custom windows, nothing else: named for that
            UnityEngine.UI.Toggle refresh = w.Toggle(windows, "#MechJeb_NewUI_ShowRefreshRate", () => settings.ShowAdvancedWindowSettings, v => //Show refresh-rate settings
            {
                settings.ShowAdvancedWindowSettings = v;
                Changed();
            });
            Tooltips.Add(refresh.gameObject, "#MechJeb_NewUI_ShowRefreshRate_tooltip");
            UnityEngine.UI.Toggle snap = w.Toggle(windows, "#MechJeb_NewUI_SnapWindows", () => settings.UiSnapWindows, v => //Snap windows to edges
            {
                settings.UiSnapWindows = v;
                Changed();
            });
            Tooltips.Add(snap.gameObject, "#MechJeb_NewUI_SnapWindows_tooltip");
            // off by default: a hovered planner operation draws its ghost orbit on the map (no node is placed)
            UnityEngine.UI.Toggle preview = w.Toggle(windows, "#MechJeb_NewUI_PlannerPreview", () => settings.UiPlannerPreview, v => //Preview maneuvers on the map
            {
                settings.UiPlannerPreview = v;
                Changed();
            });
            Tooltips.Add(preview.gameObject, "#MechJeb_NewUI_PlannerPreview_tooltip");
            // off by default: Utilities draws the throttle and the acceleration as meters against their limits (display only)
            UnityEngine.UI.Toggle meters = w.Toggle(windows, "#MechJeb_NewUI_ShowMeters", () => settings.UiMeters, v => //Show throttle and acceleration meters
            {
                settings.UiMeters = v;
                Changed();
            });
            Tooltips.Add(meters.gameObject, "#MechJeb_NewUI_ShowMeters_tooltip");

            RoverUi.ToggleRow(w, windows, editor, "Toggle:Settings.HideBrakeOnEject");

            UIObject menuGroup = w.Group(r, "#MechJeb_MenuHeader"); //Menu
            RoverUi.ToggleRow(w, menuGroup, editor, "Toggle:Menu.useAppLauncher");
            GameObject hideButton = RoverUi.ToggleRow(w, menuGroup, editor, "Toggle:Menu.hideButton");
            if (hideButton != null) w.Visible(hideButton, () => ToolbarManager.ToolbarAvailable || menu.useAppLauncher);
            MenuView.BuildMenuPosition(w, menuGroup, menu);
            // how long the menu takes to slide open or closed
            Layout anim = KodeWindow.Row(menuGroup);
            KodeWindow.Label(anim, "#MechJeb_MenuAnimationTime");
            w.Slider(anim, () => settings.MenuAnimationTime, v => settings.MenuAnimationTime = Mathf.Round(v * 20) / 20, 0f, 1f);
            float shownTime = -1;
            string timeText = "";
            w.BoundLabel(anim, () =>
            {
                if (settings.MenuAnimationTime != shownTime)
                {
                    shownTime = settings.MenuAnimationTime;
                    timeText = shownTime.ToString("0.00") + " s";
                }
                return timeText;
            }).transform.parent.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 40;
            Tooltips.Add(anim.gameObject, "#MechJeb_MenuAnimationTime_tooltip");


            UIObject flight = w.Group(r, "#MechJeb_NewUI_Flight"); //Flight
            RoverUi.ToggleRow(w, flight, editor, "Toggle:Settings.RssMode");
            w.Toggle(flight, "#MechJeb_Settings_checkbox2", () => Core.Warp.activateSASOnWarp, v => Core.Warp.activateSASOnWarp = v); //"Activate SAS on Warp"

            BuildShortcuts(w, r);

            BuildRestore(w, r);
        }

        // ---- keyboard shortcuts ----

        /// <summary>
        /// The Shortcuts group: how many keys are bound, and the button that opens the Keyboard shortcuts window, where every window
        /// and flight command gets its key and options (<see cref="ShortcutsView"/>). None is bound by default.
        /// </summary>
        void BuildShortcuts(KodeWindow w, UIObject r)
        {
            UIObject keys = w.Group(r, "#MechJeb_NewUI_Shortcuts"); //Keyboard shortcuts
            MechJebModuleShortcutsWindow window = Core.GetComputerModule<MechJebModuleShortcutsWindow>();
            Layout row = KodeWindow.Row(keys);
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
            UIButton open = KodeWindow.Button(row, "#MechJeb_NewUI_ShortcutsOpen", () => window.Enabled = !window.Enabled); //Keyboard shortcuts…
            Tooltips.Add(open.gameObject, "#MechJeb_NewUI_ShortcutsHint");
        }

        /// <summary>
        /// "Restore factory default settings" deletes the global settings and this vessel type's, and can't be undone: it is the
        /// last row, and asks in a dialog (the confirm button in the Danger colour, Cancel the default) before it does.
        /// </summary>
        void BuildRestore(KodeWindow w, UIObject r)
        {
            UIButton ask = null;
            ask = KodeWindow.Button(r, "#MechJeb_NewUI_RestoreDefaults", () => //Restore factory default settings…
                Dialogs.Confirm(ask.gameObject, "#MechJeb_NewUI_RestoreTitle", //Restore factory default settings?
                    "#MechJeb_NewUI_RestoreWarning", //This deletes all MechJeb settings, ...
                    "#MechJeb_NewUI_RestoreConfirm", () => //Delete all MechJeb settings
                    {
                        settings.RestoreFactoryDefaults();
                        Toasts.Show("#MechJeb_NewUI_Toast_DefaultsRestored", ToastSeverity.Warning);
                    }), true);
        }

        static string[] Locs(params string[] keys)
        {
            var r = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++) r[i] = Localizer.Format(keys[i]);
            return r;
        }
    }
}
