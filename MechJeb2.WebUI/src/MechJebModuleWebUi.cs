using KSP.Localization;

namespace MuMech.WebUI
{
    /// <summary>
    /// The Web UI window: turns the web page's server on, sets its port and who reaches it, and opens the page. MechJeb finds the module
    /// in this DLL, so the window is in its menu only while the DLL is installed. The settings are <see cref="WebServer"/>'s, one copy
    /// for the game, saved in this module's global node.
    /// </summary>
    public class MechJebModuleWebUi : DisplayModule
    {
        public MechJebModuleWebUi(MechJebCore core) : base(core)
        {
            ShowInEditor = true;
            ShowInFlight = true;
        }

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);
            WebServer.Load(global);
        }

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnSave(local, type, global);
            WebServer.Save(global);
        }

        public override string GetName() => Localizer.Format("#MechJeb_NewUI_WebUi_Title"); //Web UI

        public override string IconName() => "Web UI";
    }
}
