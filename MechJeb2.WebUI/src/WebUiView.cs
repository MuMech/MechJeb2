using KodeKit;
using KodeKit.Headless;
using KSP.Localization;
using MuMech.UI;

namespace MuMech.WebUI
{
    /// <summary>
    /// The Web UI window (<see cref="MechJebModuleWebUi"/>): the server's switch, its port and network access (fixed while it runs), where
    /// it runs or why it doesn't, and the buttons that open the page and copy its address.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleWebUi), Headless = true)]
    public class WebUiView : KodeView
    {
        public WebUiView(MechJebModuleWebUi module) : base(module) { }

        protected override float MinWidth => 300;

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;

            IPart on = w.Toggle(r, "#MechJeb_NewUI_WebUi_Server", () => WebServer.Running, WebServer.Set); //Web server
            KodeWindow.SwitchTooltip(on, "#MechJeb_NewUI_WebUi_Server_tooltip");

            IPart port = KodeWindow.Row(r);
            KodeWindow.Label(port, "#MechJeb_NewUI_WebUi_Port", true); //Port
            EditUi.Field(w, port, WebServer.Port, 60, WebServer.PortEdited, "#MechJeb_NewUI_WebUi_Port");
            w.Interactable(port, () => !WebServer.Running);
            KodeWindow.Tooltip(port, "#MechJeb_NewUI_WebUi_Port_tooltip");

            IPart network = w.Toggle(r, "#MechJeb_NewUI_WebUi_Network", () => WebServer.Network, v => WebServer.Network = v); //Allow other devices on the network
            w.Interactable(network, () => !WebServer.Running);
            KodeWindow.SwitchTooltip(network, "#MechJeb_NewUI_WebUi_Network_tooltip");
            IPart warning = KodeWindow.Paragraph(r, "#MechJeb_NewUI_WebUi_NetworkWarning");
            KodeWindow.ToneText(warning, KodeWindow.Tone.Warn);
            w.Visible(warning, () => WebServer.Network);

            // the state is read each frame, its text made only when it changes
            var shown = (WebServer.State)(-1);
            int shownVersion = -1;
            string text = "";
            IPart status = w.Wrap(w.BoundLabel(KodeWindow.Row(r), () =>
            {
                WebServer.State s = WebServer.Current;
                if (s == shown && shownVersion == WebServer.PlaceVersion) return text;
                shown = s;
                shownVersion = WebServer.PlaceVersion;
                text = Localizer.Format(StatusKey(s), WebServer.Place);
                return text;
            }, true));
            w.ToneText(status, () => StatusTone(WebServer.Current));

            IPart buttons = KodeWindow.Row(r);
            IPart open = KodeWindow.Button(buttons, "#MechJeb_NewUI_WebUi_Open", WebServer.Open, true); //Open in browser
            w.Interactable(open, () => WebServer.Running);
            KodeWindow.Tooltip(open, "#MechJeb_NewUI_WebUi_Open_tooltip");
            IPart copy = KodeWindow.Button(buttons, "#MechJeb_NewUI_WebUi_Copy", WebServer.Copy, true); //Copy address
            w.Interactable(copy, () => WebServer.Running);
            KodeWindow.Tooltip(copy, "#MechJeb_NewUI_WebUi_Copy_tooltip");
        }

        static string StatusKey(WebServer.State s)
        {
            switch (s)
            {
                case WebServer.State.Running: return "#MechJeb_NewUI_WebUi_Running";
                case WebServer.State.OnNetwork: return "#MechJeb_NewUI_WebUi_RunningNetwork";
                case WebServer.State.PortInUse: return "#MechJeb_NewUI_WebUi_PortInUse";
                case WebServer.State.Failed: return "#MechJeb_NewUI_WebUi_Failed";
                default: return "#MechJeb_NewUI_WebUi_Off";
            }
        }

        static KodeWindow.Tone StatusTone(WebServer.State s)
        {
            switch (s)
            {
                case WebServer.State.Running:
                case WebServer.State.OnNetwork: return KodeWindow.Tone.Good;
                case WebServer.State.PortInUse:
                case WebServer.State.Failed: return KodeWindow.Tone.Bad;
                default: return KodeWindow.Tone.Dim;
            }
        }
    }
}
