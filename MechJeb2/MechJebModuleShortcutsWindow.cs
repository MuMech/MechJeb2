using KSP.Localization;

namespace MuMech
{
    /// <summary>
    /// The Keyboard shortcuts window: every window and flight command a key can be bound to, with its key and options. The drawing is
    /// MechJeb2.UI's ShortcutsView; the bindings are kept with the global settings (MechJebModuleSettings.Shortcuts).
    /// </summary>
    public class MechJebModuleShortcutsWindow : DisplayModule
    {
        public MechJebModuleShortcutsWindow(MechJebCore core) : base(core)
        {
            ShowInEditor = true;
            ShowInFlight = true;
        }

        public override string GetName() => Localizer.Format("#MechJeb_NewUI_Shortcuts"); //Keyboard shortcuts

        public override string IconName() => "Keyboard Shortcuts";
    }
}
