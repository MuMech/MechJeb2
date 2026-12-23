using System;
using System.Net;
using System.Net.Sockets;
using KodeKit;
using KodeKit.Agent;
using UnityEngine;

namespace MuMech.WebUI
{
    /// <summary>
    /// The web page's server as the player sets it: on or off, its port, and whether other devices on the network reach it. One copy for
    /// the game, saved with the global settings by <see cref="MechJebModuleWebUi"/>: a copy per vessel would write an old value back.
    /// The server is the agent bridge's (<see cref="AgentServer"/>), which the launch argument can also start: these settings then stay
    /// as they were saved.
    /// </summary>
    static class WebServer
    {
        public enum State
        {
            Off,
            Running,
            OnNetwork,
            PortInUse,
            Failed
        }

        const int DefaultPort = 8765;

        /// <summary>The port, from the first one an ordinary account may listen on under Linux and macOS.</summary>
        public static readonly EditableInt Port = EditableRanges.Of(new EditableInt(DefaultPort), 1024, 65535);

        // the server starts with the next flight or editor session too
        static bool autoStart;
        static bool network;

        // the global settings were read once; changed since they were last saved
        static bool read, unsaved;

        /// <summary>MechJeb loaded its global settings, these with them.</summary>
        public static bool SettingsRead => read;

        // the network address the running server is given out at; null when none was found
        static string networkAddress;

        public static bool Running => AgentServer.Running && !AgentServer.Stopping;

        /// <summary>Other devices may reach the server: the running one's, else the setting for the next start.</summary>
        public static bool Network
        {
            get => Running ? AgentServer.OnNetwork : network;
            set
            {
                network = value;
                unsaved = true;
            }
        }

        public static State Current
        {
            get
            {
                if (Running) return AgentServer.OnNetwork ? State.OnNetwork : State.Running;
                switch (AgentServer.Failure)
                {
                    case AgentServer.StartFailure.None: return State.Off;
                    case AgentServer.StartFailure.PortInUse: return State.PortInUse;
                    default: return State.Failed;
                }
            }
        }

        /// <summary>The address and port to show for <see cref="Current"/>, with no token; the port alone for a failed start.</summary>
        public static string Place
        {
            get
            {
                switch (Current)
                {
                    case State.Running: return "127.0.0.1:" + AgentServer.Port;
                    case State.OnNetwork: return (networkAddress ?? "127.0.0.1") + ":" + AgentServer.Port;
                    default: return AgentServer.AskedPort.ToString();
                }
            }
        }

        /// <summary>
        /// Turns the server on or off for this session and the next ones. A server that can't start isn't kept on. Off, it stops once the
        /// act that asked for it is answered: the page itself may have.
        /// </summary>
        public static void Set(bool on)
        {
            unsaved = true;
            autoStart = on && Start();
            if (!on) AgentServer.StopSoon();
        }

        /// <summary>Starts the server when it was left on and doesn't run: in each flight and editor session.</summary>
        public static void AutoStart()
        {
            if (autoStart && !AgentServer.Running) Start();
        }

        /// <summary>Changes when <see cref="Place"/> may have, the state staying the same (a second start that failed on another port).</summary>
        public static int PlaceVersion { get; private set; }

        static bool Start()
        {
            PlaceVersion++;
            networkAddress = network ? FindNetworkAddress() : null;
            return AgentServer.Start(Port.Val, network);
        }

        /// <summary>Opens the page in the player's browser, with the token.</summary>
        public static void Open()
        {
            if (Running) Application.OpenURL(Url("127.0.0.1"));
        }

        /// <summary>Copies the page's address, with the token: the network's when other devices may reach it.</summary>
        public static void Copy()
        {
            if (!Running) return;
            // the machine may have changed network since the server started
            if (AgentServer.OnNetwork) networkAddress = FindNetworkAddress();
            PlaceVersion++;
            MuUtils.SystemClipboard = Url(networkAddress ?? "127.0.0.1");
            Toasts.Show("#MechJeb_NewUI_Toast_WebUiCopied"); //Web UI address copied to the clipboard.
        }

        // the token in the fragment, which a browser never sends
        static string Url(string host) =>
            "http://" + host + ":" + AgentServer.Port + WebUi.Prefix + "/#token=" + Uri.EscapeDataString(AgentServer.Token);

        // the address of the network card the default route goes through. Connecting a UDP socket only picks the route, it sends nothing
        // (192.0.2.1 is kept for documentation: no machine has it)
        static string FindNetworkAddress()
        {
            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.1"), 9));
                    return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
                }
            }
            catch (SocketException)
            {
                return null; // no network
            }
        }

        // ---- the global settings ----

        /// <summary>
        /// Reads the settings the first time only. With no node after that, the player restored the factory defaults (the file is gone),
        /// unless a change is still to be saved: the settings go back to theirs, and the server stops.
        /// </summary>
        public static void Load(ConfigNode global)
        {
            if (global == null)
            {
                if (read && !unsaved) Reset();
                return;
            }
            if (read) return;
            read = true;
            if (bool.TryParse(global.GetValue("serverOn"), out bool on)) autoStart = on;
            if (bool.TryParse(global.GetValue("serverNetwork"), out bool net)) network = net;
            if (int.TryParse(global.GetValue("serverPort"), out int port) && port >= 1024 && port <= 65535) Port.Val = port;
        }

        public static void Save(ConfigNode global)
        {
            if (global == null) return;
            global.AddValue("serverOn", autoStart);
            global.AddValue("serverNetwork", network);
            global.AddValue("serverPort", Port.Val);
            read = true;
            unsaved = false;
        }

        static void Reset()
        {
            if (autoStart) AgentServer.StopSoon();
            autoStart = network = false;
            Port.Val = DefaultPort;
        }

        /// <summary>The port was edited: saved before a vessel without the settings may reset it.</summary>
        public static void PortEdited() => unsaved = true;
    }
}
