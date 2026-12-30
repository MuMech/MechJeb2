#nullable enable

using System;
using UnityEngine;

namespace MuMech
{
    /// <summary>Keeps the shape of a vessel in FAR up to date for the landing simulation. Main thread only.</summary>
    public sealed class CurrentFARShape
    {
        // In seconds of real time, which the physics warp doesn't stretch: how long the simulations wait for FAR to work out a new shape, and
        // how long FAR is left alone after an error
        private const float LONGEST_WAIT = 10;
        private const float RETRY_DELAY  = 10;

        // kept while FAR works out the next one
        private FARShape? _last;

        // when FAR was first asked for the shape it is working out; NaN when it has answered since
        private float _waitingSince = float.NaN;

        private float   _nextTry;
        private string? _loggedReason;

        /// <summary>FAR can't be used now: the simulation has an estimate from stock's drag cubes.</summary>
        public bool HasFailed { get; private set; }

        /// <summary>
        ///     The shape for a simulation that starts now. False while FAR works it out: the simulation waits. The shape is null when the
        ///     simulation goes on without it: when FAR isn't installed or can't be used, and for another body than the one the vessel is at.
        /// </summary>
        /// <param name="vessel">The vessel</param>
        /// <param name="body">The body of the landing</param>
        /// <param name="shape">The vessel's shape</param>
        public bool TryGet(Vessel vessel, CelestialBody body, out FARShape? shape)
        {
            shape = null;
            bool isInItsAir = body.atmosphere && vessel.mainBody == body;
            if (!FARMod.IsUsable || !isInItsAir)
                return true;

            if (_last != null && _last.PredictionFailed)
                Fail("it could not predict the vessel's aerodynamics");

            bool upToDate = _last != null && _last.IsOf(vessel, body) && _last.IsCurrent;
            if (!upToDate)
            {
                if (Time.realtimeSinceStartup < _nextTry)
                    return true;

                Update(vessel);
                if (HasFailed)
                    return true;

                bool isWaiting = !float.IsNaN(_waitingSince);
                if (isWaiting)
                    return false;
            }

            shape = _last;
            return true;
        }

        // an exception here would stop every landing prediction, not only FAR's part of it
        private void Update(Vessel vessel)
        {
            try
            {
                FARShape? shape = HasAShapeOfItsParts(vessel) ? FARShape.Of(vessel) : null;
                if (shape == null)
                {
                    Wait();
                    return;
                }

                _last         = shape;
                _waitingSince = float.NaN;
                HasFailed     = false;
            }
            catch (Exception e)
            {
                Fail(e.GetBaseException().Message);
            }
        }

        // Until FAR has worked out a new shape it predicts with the one before. That one is good as long as the parts are the same: only what
        // moves or glows is a little behind, and with something that changes all the time FAR may never be done. After a stage drop or a
        // docking it has other parts.
        private bool HasAShapeOfItsParts(Vessel vessel)
        {
            bool sameParts = _last != null && _last.HasThePartsOf(vessel);
            return sameParts || FARMod.HasFinishedTheShapeOf(vessel);
        }

        // FAR is still at work: past the longest wait the simulations go on with the estimate, but each one asks again as it starts, and gets
        // FAR's shape as soon as there is one.
        private void Wait()
        {
            if (float.IsNaN(_waitingSince))
                _waitingSince = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - _waitingSince > LONGEST_WAIT)
                UseTheEstimate("it has not worked out the vessel's shape yet");
        }

        // FAR gave an error, and would likely give it again: it is left alone for a while.
        private void Fail(string reason)
        {
            UseTheEstimate(reason);
            _last    = null;
            _nextTry = Time.realtimeSinceStartup + RETRY_DELAY;
        }

        // each reason is in the log once, not at every try
        private void UseTheEstimate(string reason)
        {
            if (reason != _loggedReason)
                Debug.Log($"[MechJeb] FAR can't be used: {reason}. The landing simulation uses an estimate from stock's drag cubes, and tries again.");

            _loggedReason = reason;
            HasFailed     = true;
        }
    }
}
