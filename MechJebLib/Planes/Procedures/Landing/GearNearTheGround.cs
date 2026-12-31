/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Says when a plane before its flare is so low that its gear must be down, whatever its phase wants.  Behind high ground the gear
    ///     may go in again, for its drag would cost a glider kilometres.
    /// </summary>
    public sealed class GearNearTheGround
    {
        /// <summary>
        ///     It goes in again only this much higher than where it goes down [m].  Hills, and a sink that swings by some 10 m/s, would move
        ///     it all the time otherwise.
        /// </summary>
        private const double HIGHER_TO_GO_IN = 100;

        private bool _isLow, _isNearTheEnd;

        public bool MustBeDown => _isLow || _isNearTheEnd;

        /// <param name="height">Of the wheels over the ground [m].</param>
        /// <param name="lowest">Below this height the gear must be down [m].</param>
        public void LookAtTheHeight(double height, double lowest)
        {
            double highEnough = lowest + HIGHER_TO_GO_IN;
            if (height < lowest)
                _isLow = true;
            else if (height > highEnough)
                _isLow = false;
        }

        /// <summary>A glide by a plan counts on the gear from here on: it stays down until the touchdown.</summary>
        public void KeepItDown() => _isNearTheEnd = true;

        /// <summary>The plane isn't at the end of a glide by a plan.</summary>
        public void ForgetTheEnd() => _isNearTheEnd = false;
    }
}
