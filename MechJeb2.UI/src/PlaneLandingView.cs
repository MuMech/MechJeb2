using System;
using KodeKit;
using KodeKit.Headless;
using KSP.Localization;
using MechJebLib.Planes.Procedures;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModulePlaneLandingWindow ("Plane Takeoff &amp; Landing") in KodeKit: the runway, the buttons that start a takeoff or a
    /// landing, and while one runs what it does now, with the buttons that end it.  Warnings are in one bar at the top.
    /// </summary>
    [KodeViewFor(typeof(MechJebModulePlaneLandingWindow), Headless = true)]
    public class PlaneLandingView : KodeView
    {
        readonly MechJebModulePlaneLandingWindow window;

        public PlaneLandingView(MechJebModulePlaneLandingWindow window) : base(window) => this.window = window;

        protected override float MinWidth => 300;

        MechJebModulePlaneAutopilot Ap => window.Core.Plane;
        MechJebModulePlaneTakeoff Takeoff => window.Core.PlaneTakeoff;
        MechJebModulePlaneLanding Landing => window.Core.PlaneLanding;

        static string KeyOf(TakeoffPhase phase)
        {
            switch (phase)
            {
                case TakeoffPhase.CHECK: return "#MechJeb_NewUI_PlaneLandCheck"; //Checks the engines
                case TakeoffPhase.ROLL: return "#MechJeb_NewUI_PlaneLandRoll"; //Rolls
                case TakeoffPhase.ROTATE: return "#MechJeb_NewUI_PlaneLandRotate"; //Lifts the nose
                case TakeoffPhase.CLIMB_OUT:
                case TakeoffPhase.DONE: return "#MechJeb_NewUI_PlaneLandClimbOut"; //Climbs away
                case TakeoffPhase.COMES_DOWN: return "#MechJeb_NewUI_PlaneLandComesDown"; //Lands straight ahead
                case TakeoffPhase.ABORT:
                case TakeoffPhase.STOPPED: return "#MechJeb_NewUI_PlaneLandAborted"; //Aborted: brakes
                default: throw new ArgumentOutOfRangeException(nameof(phase), phase, null);
            }
        }

        static string KeyOf(PlaneLandingStatus status)
        {
            switch (status)
            {
                case PlaneLandingStatus.LEARNS_THE_GLIDE: return "#MechJeb_NewUI_PlaneLandLearns"; //Works out how the plane glides
                case PlaneLandingStatus.TOO_SLOW: return "#MechJeb_NewUI_PlaneLandTooSlow"; //Too slow: gains speed
                case PlaneLandingStatus.PLANS: return "#MechJeb_NewUI_PlaneLandPlans"; //Plans its path
                case PlaneLandingStatus.TOO_HIGH: return "#MechJeb_NewUI_PlaneLandTooHigh"; //Too high: loses height
                case PlaneLandingStatus.FLIES_TO_THE_FINAL: return "#MechJeb_NewUI_PlaneLandApproach"; //Flies to the final
                case PlaneLandingStatus.GLIDES_TO_THE_FINAL: return "#MechJeb_NewUI_PlaneLandGlide"; //Glides to the final
                case PlaneLandingStatus.TURNS: return "#MechJeb_NewUI_PlaneLandTurns"; //Turns onto its path
                case PlaneLandingStatus.SPIRALS: return "#MechJeb_NewUI_PlaneLandSpirals"; //Spirals down
                case PlaneLandingStatus.LAST_TURN: return "#MechJeb_NewUI_PlaneLandLastTurn"; //Turns onto the final
                case PlaneLandingStatus.CIRCLES: return "#MechJeb_NewUI_PlaneLandCircles"; //Circles: land it yourself, or stop the landing
                case PlaneLandingStatus.GOES_STRAIGHT_IN: return "#MechJeb_NewUI_PlaneLandStraightIn"; //Goes straight in
                case PlaneLandingStatus.SHORT: return "#MechJeb_NewUI_PlaneLandShort"; //Falls short
                case PlaneLandingStatus.FINAL: return "#MechJeb_NewUI_PlaneLandFinal"; //On the final
                case PlaneLandingStatus.FLARE: return "#MechJeb_NewUI_PlaneLandFlare"; //Flares
                case PlaneLandingStatus.ROLLOUT: return "#MechJeb_NewUI_PlaneLandRollout"; //Brakes on the runway
                case PlaneLandingStatus.BRAKES_OFF_THE_RUNWAY: return "#MechJeb_NewUI_PlaneLandBrakes"; //Brakes
                case PlaneLandingStatus.GOES_AROUND: return "#MechJeb_NewUI_PlaneLandGoesAround"; //Goes around
                default: throw new ArgumentOutOfRangeException(nameof(status), status, null);
            }
        }

        static string WhyItWentAround(GoAroundReason reason)
        {
            switch (reason)
            {
                case GoAroundReason.NONE: return "";
                case GoAroundReason.ASKED: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhyAsked"); //You asked for it
                case GoAroundReason.BESIDE_THE_RUNWAY: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhyBeside"); //Beside the runway
                case GoAroundReason.WRONG_COURSE: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhyCourse"); //Not along the runway
                case GoAroundReason.BANKED: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhyBanked"); //Wings not level
                case GoAroundReason.MISSES_THE_RUNWAY: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhyMisses"); //Would miss the runway
                case GoAroundReason.CANT_STOP: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhyStop"); //Would stop too late
                case GoAroundReason.WRONG_HEIGHT: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhyHeight"); //Too high or too low
                case GoAroundReason.WRONG_SPEED: return Localizer.Format("#MechJeb_NewUI_PlaneLandWhySpeed"); //Too fast or too slow
                default: throw new ArgumentOutOfRangeException(nameof(reason), reason, null);
            }
        }

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            Warnings(w, r);
            RunwayRows(w, r);
            StartButtons(w, r);
            Running(w, r);
        }

        void Warnings(KodeWindow w, IPart r)
        {
            IPart bar = w.StatusBar(r, () => KodeWindow.Tone.Warn);
            w.Visible(bar, () => window.HasWarning);
            w.Visible(GuidanceUi.Wrapped(bar, "#MechJeb_NewUI_PlaneLandTooShort"), () => window.RunwayIsTooShortToLand); //This runway is too short to stop the plane with room to spare.
            GuidanceUi.PairWhile(w, bar, () => window.KnowsTheMissingRunway, "#MechJeb_NewUI_PlaneLandMissingRunway", "12345 m", //Runway missing
                ct => ct.Append(window.MissingRunway, 0).Append(" m"));
            w.Visible(GuidanceUi.Wrapped(bar, "#MechJeb_NewUI_PlaneLandShortTakeoff"), () => window.RunwayIsShortToTakeOff); //The plane needs most of this runway to take off, or more.
            w.Visible(GuidanceUi.Wrapped(bar, "#MechJeb_NewUI_PlaneLandTooSteep"), () => window.GlidesTooSteeply); //The plane glides too steeply to land without engines.
            w.Visible(GuidanceUi.Wrapped(bar, "#MechJeb_NewUI_PlaneLandFallsShort"), () => window.FallsShort); //The plane can't reach this runway. Pick another one, or land with engines if they work.
            GuidanceUi.PairWhile(w, bar, () => window.KnowsTheMissingDistance, "#MechJeb_NewUI_PlaneLandMissing", "1234.5 km", //Short by
                ct => ct.Append(window.MissingDistance / 1000, 1).Append(" km"));
            w.Visible(GuidanceUi.Wrapped(bar, "#MechJeb_NewUI_PlaneLandBlocked"), () => window.FinalIsBlocked); //Something solid is in the way before the runway. Stop the landing, then use the other direction or a steeper path with engines.
            GuidanceUi.PairWhile(w, bar, () => window.FinalIsBlocked, "#MechJeb_NewUI_PlaneLandBlockedAt", "1234.5 km", ct => ct.Append(window.BlockedDistance / 1000, 1).Append(" km")); //Before the runway
        }

        void RunwayRows(KodeWindow w, IPart r)
        {
            IPart choice = KodeWindow.Panel(r);
            w.Visible(choice, () => window.CanChooseRunway);
            IPart runway = KodeWindow.Row(choice);
            KodeWindow.Label(runway, "#MechJeb_NewUI_PlaneLandRunway"); //Runway
            w.Combo(runway, () => window.SiteIndex, i => window.SiteIndex = i, () => window.SiteNames, out _, "#MechJeb_NewUI_PlaneLandRunway", filter: true);
            IPart direction = KodeWindow.Row(choice);
            KodeWindow.Label(direction, "#MechJeb_NewUI_PlaneLandDirection"); //Land on course
            w.Combo(direction, () => window.DirectionIndex, i => window.DirectionIndex = i, () => window.DirectionNames, out _,
                "#MechJeb_NewUI_PlaneLandDirection");
            EditUi.Row(w, choice, "#MechJeb_NewUI_PlaneLandGlideAngle", () => Landing.GlideAngle, "°", 60); //Glide path with engines

            GuidanceUi.PairWhile(w, r, () => window.HasRunways, "#MechJeb_NewUI_PlaneLandDistance", "12345.6 km", //Distance to the runway
                ct => ct.Append(window.DistanceToTheRunway / 1000, 1).Append(" km"));
        }

        void StartButtons(KodeWindow w, IPart r)
        {
            IPart start = KodeWindow.Panel(r);
            w.Visible(start, () => !window.IsRunning);

            IPart takeOff = KodeWindow.Button(start, "#MechJeb_NewUI_PlaneLandTakeOff", window.TakeOff, ButtonRole.Primary, true); //Take off
            w.Visible(takeOff, () => window.IsOnTheGround);
            Enable(w, takeOff, window.ObstacleToTakeoff);

            IPart land = KodeWindow.Row(start);
            w.Visible(land, () => !window.IsOnTheGround);
            Enable(w, KodeWindow.Button(land, "#MechJeb_NewUI_PlaneLandLand", window.LandWithEngines, ButtonRole.Primary, true), window.ObstacleToLanding); //Land
            IPart glide = KodeWindow.Button(land, "#MechJeb_NewUI_PlaneLandWithout", window.LandWithoutEngines, true); //Land without engines
            w.Interactable(glide, () => window.ObstacleToLanding() == null);

            IPart why = KodeWindow.WrapToWidth(w.BoundLabel(start, Memo.Of(window.Obstacle, key => key == null ? "" : Localizer.Format(key)), true));
            KodeWindow.ToneText(why, KodeWindow.Tone.Dim);
            w.Visible(why, () => window.Obstacle() != null);
        }

        // a button that starts something: in the main colour only while it can be pressed
        static void Enable(KodeWindow w, IPart button, Func<string> obstacle)
        {
            w.BindRole(button, () => obstacle() == null ? ButtonRole.Primary : ButtonRole.Normal);
            w.Interactable(button, () => obstacle() == null);
        }

        void Running(KodeWindow w, IPart r)
        {
            IPart running = KodeWindow.Panel(r);
            w.Visible(running, () => window.IsRunning);

            TextRow(w, running, "#MechJeb_NewUI_PlaneLandNow", Memo.Of(NowKey, Localizer.Format)); //Now

            IPart goArounds = KodeWindow.Panel(running);
            w.Visible(goArounds, () => window.HasGoneAround);
            GuidanceUi.Pair(w, goArounds, "#MechJeb_NewUI_PlaneLandGoArounds", "123", //Go-arounds
                ct => ct.Append(window.GoArounds, 0), () => window.HasGoneAround);
            TextRow(w, goArounds, "#MechJeb_NewUI_PlaneLandWhy", //Last go-around
                Memo.Of(() => (int)window.LastReason, reason => WhyItWentAround((GoAroundReason)reason)));

            GuidanceUi.PairWhile(w, running, () => window.IsSpiralling, "#MechJeb_NewUI_PlaneLandRounds", "12.3", //Rounds left
                ct => ct.Append(window.RoundsLeft, 1));
            GuidanceUi.PairWhile(w, running, () => window.KnowsTheTouchdownSpeed, "#MechJeb_NewUI_PlaneLandTouchdownSpeed", "1234 m/s", //Touchdown speed
                ct => ct.Append(window.TouchdownSpeed, 0).Append(" m/s"));
            GuidanceUi.PairWhile(w, running, () => window.IsOnTheGlidePath, "#MechJeb_NewUI_PlaneLandAbovePath", "-1234 m", //Above the glide path
                ct => ct.Append(window.AboveTheGlidePath, 0).Append(" m"));
            GuidanceUi.PairWhile(w, running, () => window.GlidesToTheFinal, "#MechJeb_NewUI_PlaneLandUse", "-1234 %", //Spare height, of the most it can lose
                ct => ct.Append(window.SpareHeight * 100, 0).Append(" %"));

            IPart abort = KodeWindow.Button(running, "#MechJeb_NewUI_PlaneLandAbort", Takeoff.Abort, ButtonRole.Danger, true); //Abort the takeoff
            w.Visible(abort, () => window.CanAbortTakeoff);
            IPart leave = KodeWindow.Row(running);
            w.Visible(leave, () => window.IsLanding);
            IPart goAround = KodeWindow.Button(leave, "#MechJeb_NewUI_PlaneLandGoAround", Landing.GoAround, true); //Go around
            w.Visible(goAround, () => window.LandsWithEngines);
            w.Interactable(goAround, () => window.CanGoAround);
            IPart stop = KodeWindow.Button(leave, "#MechJeb_NewUI_PlaneLandStop", Landing.Stop, true); //Stop the landing
            KodeWindow.Tooltip(stop, "#MechJeb_NewUI_PlaneStop_tooltip"); //The autopilot flies on with the wings level.
            w.Interactable(stop, () => window.CanStopLanding);
            KodeWindow.Button(running, "#MechJeb_NewUI_PlaneDisengage", Ap.Disengage, ButtonRole.Danger, true); //Disengage autopilot
        }

        // a label on the left, and on the right a text that goes on in a second line rather than being cut
        static void TextRow(KodeWindow w, IPart parent, string key, Func<string> text)
        {
            IPart row = KodeWindow.Row(parent);
            KodeWindow.Label(row, key);
            KodeWindow.AlignRight(w.Wrap(w.BoundLabel(row, text, true)));
        }

        string NowKey() => Takeoff.IsTakingOff ? KeyOf(Takeoff.Phase) : KeyOf(Landing.Status);
    }
}
