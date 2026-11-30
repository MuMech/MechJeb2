using KodeKit;
using KodeUI;
using KSP.Localization;
using TMPro;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleWarpHelper ("Warp Helper") in KodeKit.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleWarpHelperWindow))]
    public class WarpHelperView : KodeView
    {
        readonly MechJebModuleWarpHelper helper;

        public WarpHelperView(MechJebModuleWarpHelperWindow window) : base(window) => helper = window.Helper;

        protected override float MinWidth => 240;

        MechJebCore Core => helper.Core;

        bool TargetExists() => Core.Target != null && Core.Target.NormalTargetExists;

        // "Warping to [lead time before ]target.", rebuilt only when the lead time or the target changes
        double shownLead = double.NaN;
        int shownTarget = -1;
        string warpingText;

        string WarpingText()
        {
            double lead = helper.leadTime;
            int target = (int)helper.warpTarget;
            if (warpingText == null || lead != shownLead || target != shownTarget)
            {
                shownLead = lead;
                shownTarget = target;
                warpingText = Localizer.Format("#MechJeb_WarpHelper_label6") + (lead > 0 ? GuiUtils.TimeToDHMS(lead) + " before " : "") +
                    MechJebModuleWarpHelper.warpTargetStrings[target] + "."; //"Warping to "
            }

            return warpingText;
        }

        void LockWhileWarping(KodeWindow w, TMP_InputField field)
        {
            CanvasGroup dim = field.gameObject.AddComponent<CanvasGroup>();
            w.AddSync(() =>
            {
                bool on = !helper.warping;
                if (field.interactable == on) return;
                field.interactable = on;
                dim.alpha = on ? 1 : ComboBox.LockedAlpha;
            });
        }

        protected override void BuildContents(KodeWindow w)
        {
            UIObject r = w.Root;

            Layout warpTo = KodeWindow.Row(r);
            KodeWindow.Label(warpTo, "#MechJeb_WarpHelper_label1"); //"Warp to: "
            // a warp keeps the time it started with, so the target and what sets its time are fixed until the warp ends or is
            // aborted (the lead time is read on every tick)
            new ComboBox(w, warpTo, () => (int)helper.warpTarget, i => helper.warpTarget = (MechJebModuleWarpHelper.WarpTarget)i,
                () => MechJebModuleWarpHelper.warpTargetStrings)
            {
                Enabled = () => !helper.warping
            };

            Layout time = KodeWindow.Row(r);
            KodeWindow.Label(time, "#MechJeb_WarpHelper_label2", true); //"Warp for: "
            LockWhileWarping(w, EditUi.Field(w, time, () => helper.timeOffset, 100).History("warp.time"));
            w.Visible(time.gameObject, () => helper.warpTarget == MechJebModuleWarpHelper.WarpTarget.Time);

            // the hoverslam burn is the simulation's: the Hoverslam window's prediction switch, here where it is needed (a warp to the
            // burn keeps the simulation running by itself, so switching it off then changes nothing until the warp ends)
            MechJebModuleHoverslamWindow hoverslam = Core.GetComputerModule<MechJebModuleHoverslamWindow>();
            if (hoverslam != null)
            {
                Layout prediction = KodeWindow.Row(r);
                w.Toggle(prediction, "#MechJeb_NewUI_HoverslamShowPrediction", () => hoverslam.ShowPrediction, v => hoverslam.ShowPrediction = v); //Show hoverslam prediction
                w.Visible(prediction.gameObject, () => helper.warpTarget == MechJebModuleWarpHelper.WarpTarget.HoverslamBurn);
            }

            // I wonder if I should check for target that don't make sense
            UIText needTarget = KodeWindow.Label(r, "#MechJeb_WarpHelper_label3"); //"No target: select one to warp to a phase angle."
            KodeWindow.ToneText(needTarget, KodeWindow.Tone.Dim);
            w.Visible(needTarget.gameObject, () => helper.warpTarget == MechJebModuleWarpHelper.WarpTarget.PhaseAngleT && !TargetExists());
            Layout phase = KodeWindow.Row(r);
            KodeWindow.Label(phase, "#MechJeb_WarpHelper_label4"); //"Phase Angle:"
            LockWhileWarping(w, EditUi.Field(w, phase, () => helper.phaseAngle, 60));
            KodeWindow.Label(phase, "°");
            w.Visible(phase.gameObject, () => helper.warpTarget == MechJebModuleWarpHelper.WarpTarget.PhaseAngleT && TargetExists());

            Layout lead = KodeWindow.Row(r);
            KodeWindow.Label(lead, "#MechJeb_WarpHelper_label5"); //"Lead time: "
            EditUi.Field(w, lead, () => helper.leadTime, 100).History("warp.leadTime");

            // useQuickWarpInfoItem()
            w.Toggle(r, "#MechJeb_WarpHelper_checkbox1", () => Core.Warp.useQuickWarp, v => Core.Warp.useQuickWarp = v); //"Quick warp"

            // the main action, and MechJeb's warp pause (ControlWarpButton) beside it as a small secondary button
            Layout actions = KodeWindow.Row(r);
            MechJebModuleWarpController warpController = Core.Warp;
            UIButton resume = KodeWindow.Button(actions, "#MechJeb_WarpHelper_button3", () => warpController.ResumeWarp()); //"Resume MJ Warp"
            w.Visible(resume.gameObject, () => warpController.WarpPaused);
            UIButton pauseWarp = KodeWindow.Button(actions, "#MechJeb_WarpHelper_button4", () => warpController.PauseWarp()); //"Pause MJ Warp"
            w.Visible(pauseWarp.gameObject, () => !warpController.WarpPaused);
            UIButton abort = KodeWindow.Button(actions, "#MechJeb_WarpHelper_button1", helper.AbortWarp, ButtonRole.Danger, true); //"Abort"
            w.Visible(abort.gameObject, () => helper.warping);
            UIButton warp = KodeWindow.Button(actions, "#MechJeb_WarpHelper_button2", helper.StartWarp, ButtonRole.Primary, true); //"Warp"
            w.Visible(warp.gameObject, () => !helper.warping);

            UIText warping = w.BoundLabel(r, "Warping to 99y 999d 99h 99m 99s before atmospheric entry.", WarpingText, true);
            w.Visible(warping, () => helper.warping);
        }
    }
}
