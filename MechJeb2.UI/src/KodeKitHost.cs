namespace KodeKit
{
    /// <summary>
    /// MechJeb's settings for its copy of KodeKit. KodeKit and KodeUI are shared as source, not as a DLL: each mod that uses them
    /// compiles its own copy into its own assembly and writes this class for it, outside the shared folders. KodeKit reads these and
    /// has no default, so a copy without this class doesn't build. Two copies in one game must differ in each of them.
    /// </summary>
    internal static class KodeKitHost
    {
        /// <summary>
        /// The start of KodeKit's own text keys (the "Cancel" of a dialog, a list's "Loading…"): this prefix and the key's name,
        /// in this mod's Localization/KodeKit-&lt;language&gt;.cfg. KSP keeps one text per key, so another copy uses its own prefix.
        /// </summary>
        public const string LocPrefix = "#MechJeb_NewUI_";

        /// <summary>
        /// The tag at the start of every line KodeKit writes to KSP's log (a dialog shown, a toast, an action that threw), so a
        /// log says which mod's copy wrote it. KodeUI's own lines keep their tags.
        /// </summary>
        public const string LogTag = "[MechJeb2.UI]";

        /// <summary>The launch argument that starts the agent bridge, followed by its port ("-arg 8765" or "-arg=8765").</summary>
        public const string AgentArgument = "-mechjeb-ui-agent";

        /// <summary>The environment variable that starts the agent bridge on its port when the launch argument isn't there.</summary>
        public const string AgentPortVariable = "MECHJEB_UI_AGENT_PORT";

        /// <summary>The environment variable that gives the agent bridge its token, instead of the file it writes.</summary>
        public const string AgentTokenVariable = "MECHJEB_UI_AGENT_TOKEN";

        /// <summary>
        /// Added to the order of every KodeKit overlay (drop-down lists, menus, the palette, toasts, dialogs, tooltips; from 100 to
        /// 110 above the windows' canvas), so that another copy's overlays never share an order with these. Keep the copies 20 apart.
        /// </summary>
        public const int OverlayOrderOffset = 0;
    }
}
