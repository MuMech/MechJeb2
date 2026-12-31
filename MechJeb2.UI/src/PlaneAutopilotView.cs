using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModulePlaneAutopilotWindow ("Plane Autopilot") in KodeKit: one choice for each hold with its target under it, the
    /// button that engages, what the plane does now, and the limits, folded.
    /// </summary>
    [KodeViewFor(typeof(MechJebModulePlaneAutopilotWindow), Headless = true)]
    public class PlaneAutopilotView : KodeView
    {
        readonly MechJebModulePlaneAutopilotWindow window;

        public PlaneAutopilotView(MechJebModulePlaneAutopilotWindow window) : base(window) => this.window = window;

        protected override float MinWidth => 280;

        MechJebModulePlaneAutopilot Ap => window.Autopilot;

        static readonly string[] verticalKeys =
        {
            "#MechJeb_NewUI_PlaneOff", "#MechJeb_NewUI_PlaneHeight", "#MechJeb_NewUI_PlaneVerticalSpeed", "#MechJeb_NewUI_PlaneClimbAtSpeed"
        };

        static readonly string[] lateralKeys = { "#MechJeb_NewUI_PlaneOff", "#MechJeb_NewUI_PlaneCourse", "#MechJeb_NewUI_PlaneBank" };

        static readonly string[] speedKeys =
        {
            "#MechJeb_NewUI_PlaneOff", "#MechJeb_NewUI_PlaneEquivalent", "#MechJeb_NewUI_PlaneTrue", "#MechJeb_NewUI_PlaneMach"
        };

        static readonly string[] statusKeys =
        {
            "#MechJeb_NewUI_PlaneStatusOff", "#MechJeb_NewUI_PlaneStatusFlying", "#MechJeb_NewUI_PlaneStatusPlayer", "#MechJeb_NewUI_PlaneStatusStalled",
            "#MechJeb_NewUI_PlaneStatusSlow", "#MechJeb_NewUI_PlaneStatusUnstable"
        };

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            GroundAhead(w, r);
            Vertical(w, r);
            Lateral(w, r);
            Speed(w, r);
            Engage(w, r);
            Now(w, r);
            w.SectionPart(r, "#MechJeb_NewUI_PlaneLimits", false, s => Limits(w, s)); //Limits
        }

        void GroundAhead(KodeWindow w, IPart r)
        {
            IPart bar = w.StatusBar(r, () => KodeWindow.Tone.Bad);
            w.Visible(bar, () => Ap.GroundIsAhead);
            GuidanceUi.Pair(w, bar, "#MechJeb_NewUI_PlaneGroundAhead", "123 s", ct => ct.Append(Ap.TimeToGround, 0).Append(" s"), () => Ap.GroundIsAhead); //Ground ahead in
        }

        void Vertical(KodeWindow w, IPart r)
        {
            KodeWindow.Header(r, "#MechJeb_NewUI_PlaneVertical"); //Climb
            w.Segmented(r, verticalKeys, () => (int)Ap.Vertical, i => Ap.SetVertical((PlaneVerticalHold)i), label: "#MechJeb_NewUI_PlaneVertical");

            IPart height = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneTargetHeight", () => Ap.TargetHeight, "m", 80); //Height to hold
            w.Visible(height, () => Ap.Vertical == PlaneVerticalHold.HEIGHT);
            IPart above = w.SwitchRow(r, "#MechJeb_NewUI_PlaneAboveGround", () => Ap.AboveGround, Ap.SetAboveGround); //Count it from the ground
            w.Visible(above, () => Ap.Vertical == PlaneVerticalHold.HEIGHT);
            IPart rate = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneClimbRateLimit", () => Ap.ClimbRateLimit, "m/s", 60); //Climb or descend at up to
            w.Visible(rate, () => Ap.Vertical == PlaneVerticalHold.HEIGHT);
            IPart speed = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneTargetVerticalSpeed", () => Ap.TargetVerticalSpeed, "m/s", 60); //Vertical speed
            w.Visible(speed, () => Ap.Vertical == PlaneVerticalHold.VERTICAL_SPEED);
            IPart throttle = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneClimbThrottle", () => Ap.ClimbThrottle, "%", 60); //Throttle
            w.Visible(throttle, () => Ap.Vertical == PlaneVerticalHold.CLIMB_AT_SPEED);
        }

        void Lateral(KodeWindow w, IPart r)
        {
            KodeWindow.Header(r, "#MechJeb_NewUI_PlaneLateral"); //Turn
            IPart hold = w.Segmented(r, lateralKeys, () => (int)Ap.Lateral, i => Ap.SetLateral((PlaneLateralHold)i), label: "#MechJeb_NewUI_PlaneLateral");
            w.InteractableAll(hold, () => Ap.CanLeaveTheProcedure);

            IPart course = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneTargetCourse", () => Ap.TargetCourse, "°", 60); //Course over the ground
            w.Visible(course, () => Ap.Lateral == PlaneLateralHold.COURSE);
            IPart bank = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneTargetBank", () => Ap.TargetBank, "°", 60); //Bank (right is positive)
            w.Visible(bank, () => Ap.Lateral == PlaneLateralHold.BANK);
        }

        void Speed(KodeWindow w, IPart r)
        {
            KodeWindow.Header(r, "#MechJeb_NewUI_PlaneSpeed"); //Speed
            w.Segmented(r, speedKeys, () => (int)Ap.Speed, i => Ap.SetSpeed((PlaneSpeedHold)i), label: "#MechJeb_NewUI_PlaneSpeed");

            IPart speed = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneTargetSpeed", () => Ap.TargetSpeed, "m/s", 60); //Airspeed
            w.Visible(speed, () => Ap.HoldsAirspeed);
            IPart mach = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneTargetMach", () => Ap.TargetMach, null, 60); //Mach number
            w.Visible(mach, () => Ap.Speed == PlaneSpeedHold.MACH);
        }

        void Engage(KodeWindow w, IPart r)
        {
            IPart buttons = KodeWindow.Row(r);
            IPart engage = KodeWindow.Button(buttons, "#MechJeb_NewUI_PlaneEngage", window.Engage, ButtonRole.Primary, true); //Engage autopilot
            w.BindRole(engage, () => Ap.Obstacle() == null ? ButtonRole.Primary : ButtonRole.Normal);
            w.Interactable(engage, () => Ap.Obstacle() == null);
            w.Visible(engage, () => !Ap.Enabled);
            IPart disengage = KodeWindow.Button(buttons, "#MechJeb_NewUI_PlaneDisengage", Ap.Disengage, ButtonRole.Danger, true); //Disengage autopilot
            w.Visible(disengage, () => Ap.Enabled);

            IPart why = w.BoundLabel(r, Memo.Of(Ap.Obstacle, key => key == null ? "" : Localizer.Format(key)), true);
            KodeWindow.ToneText(why, KodeWindow.Tone.Dim);
            w.Visible(why, () => window.ShowsObstacle);
        }

        void Now(KodeWindow w, IPart r)
        {
            KodeWindow.PropertyGrid g = w.Properties(r);
            g.Value("#MechJeb_NewUI_PlaneStatus", Memo.Of(() => (int)Ap.Status, i => Localizer.Format(statusKeys[i]))); //Autopilot
            g.Value("#MechJeb_NewUI_PlaneFlaps", Memo.Of(() => Ap.FlapsAreOut, FlapsText)); //Flaps
            w.Visible(g.LastRow, () => Ap.HasFlaps);

            GuidanceUi.Pair(w, r, "#MechJeb_NewUI_PlaneNowHeight", "-12345 m", ct => ct.Append(Ap.PresentHeight, 0).Append(" m"));
            GuidanceUi.Pair(w, r, "#MechJeb_NewUI_PlaneNowSpeed", "1234 m/s", ct => ct.Append(Ap.EquivalentAirspeed(), 0).Append(" m/s"));
            GuidanceUi.Pair(w, r, "#MechJeb_NewUI_PlaneNowCourse", "359.9°", Course);
        }

        static string FlapsText(bool areOut) => Localizer.Format(areOut ? "#MechJeb_NewUI_PlaneFlapsOut" : "#MechJeb_NewUI_PlaneFlapsIn");

        /// <summary>The course over the ground, or a dash for a craft on the ground, which may stand still.</summary>
        void Course(CharText text)
        {
            if (Ap.InFlight)
                text.Append(Ap.PresentCourse(), 1).Append('°');
            else
                text.Append('-');
        }

        void Limits(KodeWindow w, IPart s)
        {
            EditUi.Row(w, s, "#MechJeb_NewUI_PlaneBankLimit", () => Ap.BankLimit, "°", 60); //Highest bank
            EditUi.Row(w, s, "#MechJeb_NewUI_PlaneLoadLimit", () => Ap.LoadLimit, "g", 60); //Highest load
            w.SwitchRow(s, "#MechJeb_NewUI_PlaneLimitSpeed", () => Ap.LimitSpeed, v => Ap.LimitSpeed = v); //Limit the speed
            IPart highest = EditUi.Row(w, s, "#MechJeb_NewUI_PlaneHighestSpeed", () => Ap.HighestSpeed, "m/s", 60); //Highest equivalent airspeed
            w.Visible(highest, () => Ap.LimitSpeed);
            w.SwitchRow(s, "#MechJeb_NewUI_PlaneUseFlaps", () => Ap.UseFlaps, v => Ap.UseFlaps = v); //Use the flaps
            w.SwitchRow(s, "#MechJeb_NewUI_PlaneTouch", () => Ap.TouchDisengages, v => Ap.TouchDisengages = v); //Moving the stick disengages
        }
    }
}
