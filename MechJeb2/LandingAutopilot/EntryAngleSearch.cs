using System.Collections;
using System.Collections.Generic;
using MechJebLib.Aerodynamics;
using UnityEngine;

namespace MuMech
{
    namespace Landing
    {
        /// <summary>
        ///     The player's button beside the angle of attack: sets it to the closest angle the vessel holds from the top of the atmosphere to
        ///     the parachutes or the deceleration burn, whether or not the landing is engaged. Each angle tried is a whole landing simulated on
        ///     the thread pool.
        /// </summary>
        internal sealed class EntryAngleSearch
        {
            public enum State
            {
                IDLE,
                SEARCHING,
                ALREADY_HOLDS, // the player's angle
                CHANGED,       // to the closest one that holds
                NO_ANGLE,
                NO_ENTRY,   // the orbit, or the one after a deorbit burn, doesn't end on the ground
                NOT_CHECKED // the simulations couldn't tell which angles hold
            }

            // in seconds of real time, for a simulation to start: longer than FAR may take to work out the vessel's shape (CurrentFARShape)
            private const float LONGEST_WAIT = 20;

            // how many simulations of one search may end without an answer
            private const int MOST_UNANSWERED = 5;

            private readonly MechJebCore _core;

            private bool _running;

            // the entry attitude the search and its state are about
            private EntryAttitude _attitude;
            private State         _state = State.IDLE;

            public EntryAngleSearch(MechJebCore core) => _core = core;

            private MechJebModuleLandingAutopilot Landing => _core.Landing;

            /// <summary>What the last search gave, as long as the entry attitude is the one it left.</summary>
            public State Current => Landing.EntryAttitude == _attitude ? _state : State.IDLE;

            /// <summary>There is an entry to check the angle of attack on, and the simulation knows what turns the vessel.</summary>
            public bool CanStart
            {
                get
                {
                    if (_running || !Landing.BodyHasAtmosphere)
                        return false;
                    if (_core.vessel.LandedOrSplashed || _core.VesselState.ParachuteDeployed)
                        return false;
                    if (Landing.Predictor.FARIsOnlyEstimated)
                        return false;

                    // FAR doesn't know what a stage drop will leave of the vessel
                    bool dropIsEstimated = FARMod.IsInstalled && Landing.EntryDropStage >= 0;
                    return !dropIsEstimated;
                }
            }

            /// <summary>Sets the angle of attack to the closest one that holds all the way down, once it is found.</summary>
            public void Start()
            {
                if (CanStart)
                    _core.StartCoroutine(Search());
            }

            // a coroutine of the core: the landing has no ticks while it isn't engaged
            private IEnumerator Search()
            {
                _running  = true;
                _attitude = Landing.EntryAttitude;
                _state    = State.SEARCHING;
                try
                {
                    var search = new StableAngleSearch(_attitude.AngleOfAttack);
                    int unanswered = 0;
                    float waitEnd = Time.realtimeSinceStartup + LONGEST_WAIT;

                    while (_state == State.SEARCHING)
                    {
                        var path = new Path();
                        bool started = Simulate(search.Angle, path);

                        // no answer comes once the vessel is gone
                        while (started && !path.Ended && _core.vessel != null)
                            yield return null;

                        bool playerChangedTheAttitude = Landing.EntryAttitude != _attitude;
                        if (playerChangedTheAttitude)
                        {
                            _state = State.IDLE;
                        }
                        else if (path.HasAnswer)
                        {
                            _state = Record(search, path);
                            waitEnd = Time.realtimeSinceStartup + LONGEST_WAIT;
                        }
                        else if (started)
                        {
                            unanswered++;
                            if (unanswered == MOST_UNANSWERED)
                                _state = State.NOT_CHECKED;
                            waitEnd = Time.realtimeSinceStartup + LONGEST_WAIT;
                        }
                        else if (Time.realtimeSinceStartup < waitEnd)
                        {
                            yield return null;
                        }
                        else
                        {
                            _state = State.NOT_CHECKED;
                        }
                    }
                }
                finally
                {
                    _running = false;

                    // ended by an exception, which is in the log: a degenerate orbit
                    if (_state == State.SEARCHING)
                        _state = State.NOT_CHECKED;
                }
            }

            // false when it can't start yet
            private bool Simulate(double angle, Path path)
            {
                List<double> angles = StableAngleSearch.AnglesByCloseness(_attitude.AngleOfAttack);
                return Landing.Predictor.Simulate(Landing.EntryOrbit(), _attitude.WithAngle(angle), path.End, anglesToCheck: angles);
            }

            // takes what a path gave, and sets the angle once it is found; SEARCHING when there is another path to fly
            private State Record(StableAngleSearch search, Path path)
            {
                // one that leaves the atmosphere again says nothing of the way down to the ground
                if (!path.Lands)
                    return State.NO_ENTRY;
                if (path.HoldingAngles == null)
                    return State.NOT_CHECKED;

                search.Record(path.HoldingAngles);
                if (!search.Done)
                    return State.SEARCHING;
                if (!search.Found)
                    return State.NO_ANGLE;
                if (search.Angle == _attitude.AngleOfAttack)
                    return State.ALREADY_HOLDS;

                Landing.SetEntryAoA(search.Angle);
                _attitude = Landing.EntryAttitude;
                return State.CHANGED;
            }

            // the landing simulated at one angle
            private sealed class Path
            {
                public bool Ended;
                public bool HasAnswer;
                public bool Lands;

                // null when they couldn't be checked
                public List<double> HoldingAngles;

                // on the main thread; null when the simulation gave no answer
                public void End(ReentrySimulation.Result result)
                {
                    Ended = true;
                    if (result == null)
                        return;

                    HasAnswer     = true;
                    Lands         = result.Outcome == ReentrySimulation.Outcome.LANDED;
                    HoldingAngles = result.HoldingAngles;
                }
            }
        }
    }
}
