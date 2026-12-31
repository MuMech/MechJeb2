#nullable enable

extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>
    ///     The window of the plane's takeoff and landing: which runway, and in which direction.  The takeoff and the landing are
    ///     modules of their own, and fly with the window open or closed.
    /// </summary>
    public class MechJebModulePlaneLandingWindow : DisplayModule
    {
        /// <summary>The runway to land on, by its name.</summary>
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.LOCAL)]
        public string RunwayName = "";

        /// <summary>To land towards the runway's first end.</summary>
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.LOCAL)]
        public bool Reversed;

        private List<RunwaySite> _sites          = new List<RunwaySite>();
        private string[]         _siteNames      = Array.Empty<string>();
        private string[]         _directionNames = Array.Empty<string>();
        private CelestialBody?   _bodyOfSites;
        private Runway?          _chosen;

        public MechJebModulePlaneLandingWindow(MechJebCore core) : base(core) { }

        private MechJebModulePlaneAutopilot Autopilot => Core.Plane;
        private MechJebModulePlaneTakeoff   Takeoff   => Core.PlaneTakeoff;
        private MechJebModulePlaneLanding   Landing   => Core.PlaneLanding;

        // gated by the autopilot's part cfg entry (unlockTechs)
        public override string LogicModuleName => nameof(MechJebModulePlaneAutopilot);

        public override bool IsActive() => IsRunning;

        public override string GetName() => Localizer.Format("#MechJeb_NewUI_PlaneLandTitle"); //"Plane Takeoff & Landing"

        public override string IconName() => "Aircraft_Approach_&_Autoland";

        protected override void OnModuleEnabled() => _bodyOfSites = null;

        // ---- the runway ----

        private void FindTheRunways()
        {
            if (Vessel == null || Vessel.mainBody == _bodyOfSites)
                return;

            _bodyOfSites = Vessel.mainBody;
            _sites       = RunwaySite.On(_bodyOfSites);
            _siteNames   = _sites.Select(site => site.Name).ToArray();
            Choose();
        }

        private void Choose()
        {
            _chosen         = null;
            _directionNames = Array.Empty<string>();
            if (_sites.Count == 0)
                return;

            RunwaySite site = _sites[SiteIndex];
            _chosen         = site.InDirection(Reversed);
            _directionNames = new[] { CourseOf(site.InDirection(false)), CourseOf(site.InDirection(true)) };
        }

        private static string CourseOf(Runway runway) => Clamp360(Rad2Deg(runway.Course(runway.Start))).ToString("F0") + "°";

        internal string[] SiteNames
        {
            get
            {
                FindTheRunways();
                return _siteNames;
            }
        }

        /// <summary>The courses of a landing in both directions.</summary>
        internal string[] DirectionNames
        {
            get
            {
                FindTheRunways();
                return _directionNames;
            }
        }

        internal bool HasRunways => SiteNames.Length > 0;

        /// <summary>The first runway when the one of the settings isn't on this body.</summary>
        internal int SiteIndex
        {
            get => Math.Max(_sites.FindIndex(site => site.Name == RunwayName), 0);
            set
            {
                RunwayName = _sites[value].Name;
                Choose();
            }
        }

        internal int DirectionIndex
        {
            get => Reversed ? 1 : 0;
            set
            {
                Reversed = value == 1;
                Choose();
            }
        }

        /// <summary>From the plane to the start of the runway that is chosen, or in use [m].</summary>
        internal double DistanceToTheRunway
        {
            get
            {
                FindTheRunways();
                Runway? runway = IsLanding ? Landing.Runway : _chosen;
                if (runway == null || Vessel == null)
                    return 0;

                CelestialBody body = Vessel.mainBody;
                double latitude = Deg2Rad(body.GetLatitude(VesselState.CoM));
                double longitude = Deg2Rad(body.GetLongitude(VesselState.CoM));
                return body.Radius * Globe.Angle(Globe.Place(latitude, longitude), runway.Start);
            }
        }

        // ---- what can be done now ----

        internal bool IsRunning => Takeoff.IsTakingOff || IsLanding;

        internal bool IsLanding => Landing.IsLanding;

        /// <summary>The runway for the next landing can be chosen.</summary>
        internal bool CanChooseRunway => !IsRunning && HasRunways;

        internal bool IsOnTheGround => Vessel != null && Vessel.LandedOrSplashed;

        /// <summary>Why it can't take off now, as a text key, or null when it can.</summary>
        internal string? ObstacleToTakeoff() => Autopilot.ObstacleOnTheGround();

        /// <summary>Why it can't land now, as a text key, or null when it can.</summary>
        internal string? ObstacleToLanding() => HasRunways ? Autopilot.Obstacle() : "#MechJeb_NewUI_PlaneLandNoRunway";

        /// <summary>The one of the two that counts now.</summary>
        internal string? Obstacle() => IsOnTheGround ? ObstacleToTakeoff() : ObstacleToLanding();

        internal bool CanAbortTakeoff
        {
            get
            {
                TakeoffPhase phase = Takeoff.Phase;
                bool isOnTheGround = phase == TakeoffPhase.CHECK || phase == TakeoffPhase.ROLL || phase == TakeoffPhase.ROTATE;
                return Takeoff.IsTakingOff && isOnTheGround;
            }
        }

        /// <summary>The landing may use the engines, so it can come back for another try.</summary>
        internal bool LandsWithEngines => IsLanding && Landing.MayUseEngine;

        internal bool CanGoAround
        {
            get
            {
                LandingPhase phase = Landing.Phase;
                bool isNearTheRunway = phase == LandingPhase.FINAL || phase == LandingPhase.FLARE;
                return LandsWithEngines && isNearTheRunway;
            }
        }

        internal bool CanStopLanding => IsLanding && Autopilot.CanLeaveTheProcedure;

        internal void TakeOff() => Takeoff.TakeOff(this);

        internal void LandWithEngines() => Landing.Land(_sites[SiteIndex], Reversed, true, this);

        internal void LandWithoutEngines() => Landing.Land(_sites[SiteIndex], Reversed, false, this);

        // ---- how the landing goes ----

        internal bool IsSpiralling => IsLanding && Landing.Status == PlaneLandingStatus.SPIRALS;

        /// <summary>How many times the plane still goes round before the final.</summary>
        internal double RoundsLeft => IsSpiralling ? Landing.Landing!.RoundsLeft : 0;

        internal bool KnowsTheTouchdownSpeed => TouchdownSpeed > 0;

        /// <summary>See <see cref="MechJebModulePlaneLanding.TouchdownSpeed" /> [m/s].</summary>
        internal double TouchdownSpeed => IsLanding ? Landing.TouchdownSpeed : 0;

        internal bool IsOnTheGlidePath => IsLanding && Landing.Phase == LandingPhase.FINAL && !Landing.IsGliding;

        /// <summary>How far above it a plane with engines is [m].</summary>
        internal double AboveTheGlidePath => IsOnTheGlidePath ? Landing.Landing!.AbovePath : 0;

        internal bool GlidesToTheFinal => IsLanding && Landing.Phase == LandingPhase.TO_THE_FINAL && Landing.IsGliding;

        /// <summary>How much of what a gliding plane can lose on purpose it has to, 0..1.  Below 0 height is missing.</summary>
        internal double SpareHeight => GlidesToTheFinal ? Landing.Landing!.Use : 0;

        internal bool HasGoneAround => GoArounds > 0;

        internal int GoArounds => IsLanding ? Landing.Landing!.GoArounds : 0;

        /// <summary>Why it went around the last time.</summary>
        internal GoAroundReason LastReason => IsLanding ? Landing.Landing!.LastReason : GoAroundReason.NONE;

        // ---- warnings ----

        internal bool RunwayIsTooShortToLand => IsLanding && Landing.Landing!.RunwayIsTooShort;

        internal bool KnowsTheMissingRunway => MissingRunway > 0 && IsFinite(MissingRunway);

        /// <summary>
        ///     How much longer the runway would have to be to stop with some room to spare [m].  0 when it is long enough, infinite when
        ///     it is too short and the landing can't say by how much.
        /// </summary>
        internal double MissingRunway => IsLanding ? Landing.Landing!.MissingRunway : 0;

        internal bool RunwayIsShortToTakeOff => Takeoff.IsTakingOff && Takeoff.Takeoff!.RunwayIsShort;

        internal bool GlidesTooSteeply => IsLanding && Landing.Landing!.IsTooSteep;

        /// <summary>The plane doesn't reach the runway.  Not for one that glides too steeply to land on any: the window says that alone.</summary>
        internal bool FallsShort => IsLanding && Landing.Status == PlaneLandingStatus.SHORT && !GlidesTooSteeply;

        internal bool KnowsTheMissingDistance => MissingDistance > 0;

        /// <summary>From where the plane comes down to the runway, along its path [m].  0 when it isn't known.</summary>
        internal double MissingDistance => FallsShort ? Landing.Landing!.MissingDistance : 0;

        /// <summary>Something solid stands in the way of the final.</summary>
        internal bool FinalIsBlocked => IsLanding && Landing.Obstacles.Found;

        /// <summary>From there to the start of the runway [m].</summary>
        internal double BlockedDistance => FinalIsBlocked ? Landing.Obstacles.Distance : 0;

        internal bool HasWarning => RunwayIsTooShortToLand || RunwayIsShortToTakeOff || GlidesTooSteeply || FallsShort || FinalIsBlocked;
    }
}
