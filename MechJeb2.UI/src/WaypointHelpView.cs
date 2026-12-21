using KodeKit;
using KodeKit.Headless;
using KodeUI;
using UnityEngine.UI;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleWaypointHelpWindow ("Waypoint Help") in KodeKit: the topic grid, and for each topic its sections
    /// (a button, and the text under it while selected). The texts come from the module, so both UIs show the same.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleWaypointHelpWindow))]
    public class WaypointHelpView : KodeView
    {
        const float TextWidth = 400;

        readonly MechJebModuleWaypointHelpWindow help;

        public WaypointHelpView(MechJebModuleWaypointHelpWindow help) : base(help) => this.help = help;

        protected override float MinWidth => TextWidth + 16;

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = KodeWindow.PartOf(w.Root);
            IPart grid = KodeWindow.Row(r);
            w.Segmented(grid, help.Topics, () => help.SelTopic, i => help.SelTopic = i, ChoiceStyle.Tabs, "#MechJeb_NewUI_Label_Topic"); // navigation; Topic

            for (int t = 0; t < help.Topics.Length; t++)
            {
                int topic = t;
                IPart panel = KodeWindow.ListBox(r);
                w.Visible(panel, () => help.SelTopic == topic);
                help.HelpContent(help.Topics[t], (title, text) =>
                {
                    IPart section = KodeWindow.Panel(panel);
                    RoverUi.StateButton(w, KodeWindow.UI(section), title, () => help.ToggleSubTopic(title), () => help._selSubTopic == title);
                    IPart body = KodeWindow.Paragraph(section, text);
                    KodeWindow.UI(body).PreferredWidth(TextWidth);
                    w.Visible(body, () => help._selSubTopic == title);
                });
            }
        }
    }
}
