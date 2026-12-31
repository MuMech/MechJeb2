#nullable enable

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>
    ///     Takes a plane off from the runway it stands on, or from open ground straight ahead.  The plane autopilot flies it, and
    ///     goes on with its holds once the plane is high enough.  Until then a touch of the stick gives the plane back to the player
    ///     for good.
    /// </summary>
    public class MechJebModulePlaneTakeoff : ComputerModule, IPlaneProcedure
    {
        /// <summary>A plane counts as on a runway this far before its start [m], and turned this far off its course.</summary>
        private const double BEFORE_THE_RUNWAY = 50;
        private static readonly double _farthestOffCourse = Deg2Rad(30);

        /// <summary>What is taken for a runway on open ground [m].</summary>
        private const double OPEN_GROUND_LENGTH = 3000;
        private const double OPEN_GROUND_WIDTH  = 60;

        private Takeoff?     _takeoff;
        private AbortReason  _reasonSaid;

        /// <summary>What was said about it: a text key.</summary>
        private string _abortText = "";

        public MechJebModulePlaneTakeoff(MechJebCore core) : base(core) { }

        private MechJebModulePlaneAutopilot Autopilot => Core.Plane;

        /// <summary>The runway in use, in the direction of the takeoff, or null.</summary>
        internal Runway? Runway { get; private set; }

        /// <summary>The takeoff that runs now, or the last one.</summary>
        internal Takeoff? Takeoff => _takeoff;

        public bool IsTakingOff => _takeoff != null && Autopilot.Enabled && Autopilot.Procedure == this;

        public TakeoffPhase Phase => _takeoff?.Phase ?? TakeoffPhase.CHECK;

        /// <summary>Why the last takeoff was broken off.</summary>
        public AbortReason Reason => _takeoff?.Reason ?? AbortReason.NONE;

        /// <summary>
        ///     From where the plane stands.  Its engines have to run.  Does nothing, and says nothing, in the air and while a takeoff or a
        ///     landing still runs.
        /// </summary>
        public void TakeOff(object user)
        {
            if (!Vessel.LandedOrSplashed || Vessel.packed || !Autopilot.CanLeaveTheProcedure)
                return;

            Runway      = RunwayBelow() ?? OpenGroundAhead();
            _takeoff    = new Takeoff(Runway);
            _reasonSaid = AbortReason.NONE;
            Autopilot.Follow(this, user);
            if (!IsTakingOff)
                return;

            // the takeoff works the brakes of each wheel itself
            Vessel.ActionGroups.SetGroup(KSPActionGroup.Brakes, false);
            Autopilot.TakeThrottleForProcedure();
        }

        /// <summary>Brakes to a stop, as long as the plane is on the ground.</summary>
        public void Abort()
        {
            if (IsTakingOff)
                _takeoff!.Abort();
        }

        private V3 Place() => Globe.Place(Deg2Rad(Vessel.mainBody.GetLatitude(VesselState.CoM)), Deg2Rad(Vessel.mainBody.GetLongitude(VesselState.CoM)));

        private Runway? RunwayBelow()
        {
            foreach (RunwaySite site in RunwaySite.On(Vessel.mainBody))
            {
                Runway forwards = site.InDirection(false);
                if (StandsOn(forwards))
                    return forwards;
                Runway backwards = site.InDirection(true);
                if (StandsOn(backwards))
                    return backwards;
            }

            return null;
        }

        private bool StandsOn(Runway runway)
        {
            V3 place = Place();
            double along = runway.Along(place);
            bool isAlongIt = along > -BEFORE_THE_RUNWAY && along < runway.Length;
            bool isAcrossIt = Math.Abs(runway.Across(place)) < runway.Width / 2;
            double offCourse = ClampPi(Deg2Rad(VesselState.Heading) - runway.Course(place));
            return isAlongIt && isAcrossIt && Math.Abs(offCourse) < _farthestOffCourse;
        }

        private Runway OpenGroundAhead()
        {
            double height = VesselState.AltitudeASL;
            double radius = Vessel.mainBody.Radius;
            V3 start = Place();
            V3 end = Globe.Move(start, Globe.Direction(start, Deg2Rad(VesselState.Heading)), OPEN_GROUND_LENGTH / (radius + height));
            return new Runway("", start, end, height, height, OPEN_GROUND_WIDTH, radius);
        }

        PlaneConfiguration? IPlaneProcedure.Configuration => _takeoff!.Configuration;

        bool IPlaneProcedure.IsNearTheGround => _takeoff!.IsNearTheGround;

        void IPlaneProcedure.Restart() => _takeoff!.Restart();

        void IPlaneProcedure.Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            bool cameDown = _takeoff!.Phase == TakeoffPhase.COMES_DOWN;
            _takeoff.Update(state, autopilot, ref targets);

            bool comesDown = _takeoff.Phase == TakeoffPhase.COMES_DOWN;
            if (comesDown && !cameDown)
            {
                MechJebModulePlaneAutopilot.Say("#MechJeb_PlaneAp_ComesDown");

                // an engine that comes back has to push at once
                Autopilot.TakeThrottleForProcedure();
            }

            bool climbsAgain = cameDown && _takeoff.Phase == TakeoffPhase.CLIMB_OUT;
            if (climbsAgain)
                Autopilot.TakeThrottleForProcedure();

            if (_takeoff.Reason != _reasonSaid)
            {
                _reasonSaid = _takeoff.Reason;
                _abortText  = cameDown ? "#MechJeb_PlaneAp_AbortCameDown" : TextOf(_reasonSaid);
                MechJebModulePlaneAutopilot.Say(_abortText);

                // the engines must not push against the brakes
                Autopilot.TakeThrottleForProcedure();
            }

            if (_takeoff.Phase == TakeoffPhase.DONE)
                Autopilot.GoOnWithTheHolds();
            if (_takeoff.Phase != TakeoffPhase.STOPPED)
                return;

            Vessel.ActionGroups.SetGroup(KSPActionGroup.Brakes, true);
            Autopilot.EndAfterThisStep(_abortText);
        }

        private static string TextOf(AbortReason reason)
        {
            switch (reason)
            {
                case AbortReason.NO_THRUST:
                    return "#MechJeb_PlaneAp_AbortNoThrust";
                case AbortReason.TOO_SLOW:
                    return "#MechJeb_PlaneAp_AbortTooSlow";
                case AbortReason.ENGINE_DIED:
                    return "#MechJeb_PlaneAp_AbortEngine";
                case AbortReason.BESIDE_THE_LINE:
                    return "#MechJeb_PlaneAp_AbortBeside";
                case AbortReason.DOES_NOT_LIFT:
                    return "#MechJeb_PlaneAp_AbortNoLift";
                default:
                    return "#MechJeb_PlaneAp_AbortAsked";
            }
        }
    }
}
