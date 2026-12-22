using UnityEngine;

namespace MuMech.WebUI
{
    /// <summary>
    /// Starts the server the player left on, once in each flight and editor session: after the scene's objects started (the launch
    /// argument's server comes first) and MechJeb read its settings.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.FlightAndEditor, false)]
    public class WebUiAutoStart : MonoBehaviour
    {
        void Update()
        {
            if (!WebServer.SettingsRead) return;
            WebServer.AutoStart();
            Destroy(gameObject);
        }
    }
}
