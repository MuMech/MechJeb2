using KodeKit;
using KodeKit.Headless;
using KodeUI;

namespace MuMech.UI
{
    /// <summary>MechJebModuleSmartRcs ("SmartRcs") in KodeKit.</summary>
    [KodeViewFor(typeof(MechJebModuleSmartRcsWindow))]
    internal class SmartRcsView : KodeView
    {
        readonly MechJebModuleSmartRcs smart;

        public SmartRcsView(MechJebModuleSmartRcsWindow window) : base(window) => smart = window.SmartRcs;

        protected override float MinWidth => 180;

        MechJebCore Core => smart.Core;

        // another module uses the RCS controller, as the module found on its last tick
        bool blocked;

        protected override void BeforeSync() => blocked = smart.RcsUsedByOtherModule;

        bool NoTarget() => Core.Target == null || !Core.Target.NormalTargetExists;

        // The two targets as tiles, switches, and the AUTO status bar (the body stays in view, greyed)
        protected override void BuildContents(KodeWindow w)
        {
            IPart r = KodeWindow.PartOf(w.Root);
            IPart body = KodeWindow.Panel(r);

            IPart choose = KodeWindow.Label(body, "#MechJeb_SmartRcs_label1"); //"No target: select a vessel."
            KodeWindow.ToneText(choose, KodeWindow.Tone.Dim);
            w.Visible(choose, NoTarget);
            IPart targets = KodeWindow.UniformGrid(body, 2);
            w.Visible(targets, () => !NoTarget());
            Tile(w, targets, "#MechJeb_SmartRcs_button1", MechJebModuleSmartRcs.Target.OFF); //"OFF"
            Tile(w, targets, "#MechJeb_SmartRcs_button2", MechJebModuleSmartRcs.Target.ZERO_RVEL); //"ZERO RVEL"

            w.SwitchRow(body, "#MechJeb_SmartRcs_checkbox2", () => Core.RCS.rcsThrottle, v => Core.RCS.rcsThrottle = v); //" RCS throttle when engines are offline"
            IPart throttleNote = KodeWindow.Paragraph(body, "#MechJeb_SmartRcs_rcsThrottleNote");
            w.Visible(throttleNote, () => Core.RCS.rcsThrottle);
            w.SwitchRow(body, "#MechJeb_SmartRcs_checkbox3", () => Core.RCS.rcsForRotation, v => Core.RCS.rcsForRotation = v); // " Use RCS for rotation"
            w.SwitchRow(body, "#MechJeb_rcsGimbalOnly", () => Core.RCS.rcsGimbalOnly, v => Core.RCS.rcsGimbalOnly = v); // "Gimbals before RCS"

            GuidanceUi.AutoBar(w, KodeWindow.UI(r), KodeWindow.ObjectOf(body), "#MechJeb_SmartRcs_button3", () => blocked, () => GuidanceUi.OtherUser(Core.RCS.VelocityUsers, smart)); //"AUTO"
        }

        void Tile(KodeWindow w, IPart parent, string key, MechJebModuleSmartRcs.Target bt)
        {
            IPart tile = KodeWindow.Button(parent, key, () =>
            {
                smart.target = bt;
                smart.Engage();
            }, true);
            UIButton b = KodeWindow.Padded(KodeWindow.ObjectOf(tile).GetComponent<UIButton>(), 6);
            w.BindRole(b, () => smart.target == bt ? ButtonRole.Selected : ButtonRole.Normal);
        }

    }
}
