/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes
{
    /// <summary>The shape of a plane that stands on its wheels.</summary>
    public struct Undercarriage
    {
        /// <summary>From the main wheels to the wheels that steer [m].</summary>
        public double Wheelbase;

        /// <summary>How far the wheels turn for a steering command of 1 when the plane hardly moves [rad].  0 when none does.</summary>
        public double SteeringRange;

        /// <summary>
        ///     The most that they turn at the present speed [rad].  A command turns them by its share of the whole range, up to this
        ///     angle: at a high speed a small part of the command is enough for it.
        /// </summary>
        public double LargestSteeringAngle;

        /// <summary>From the ground to the centre of mass when the plane stands level [m].</summary>
        public double StandingHeight;

        /// <summary>The angle of the nose above the horizon when the plane stands on all its wheels [rad].  0 when it isn't known.</summary>
        public double StandingAngle;

        /// <summary>The angle of the nose above the horizon at which the tail touches the ground [rad].</summary>
        public double TailAngle;

        /// <summary>Of the main wheels together with the brakes fully on [kN].  0 when they have none.</summary>
        public double MainBrakingForce;

        /// <summary>The same for the wheels ahead of the centre of mass.</summary>
        public double NoseBrakingForce;
    }

    /// <summary>What a procedure does with the parts that aren't flight controls.</summary>
    public struct PlaneConfiguration
    {
        public bool GearDown;
        public bool ReverseThrust;

        /// <summary>
        ///     0..1.  Airbrakes, split rudders and spoilers are open or closed: <see cref="TwoPositionBrakes" /> says which for this share.
        /// </summary>
        public double WheelBrakes, Airbrakes;

        /// <summary>Split rudders and spoilers stay closed, but not the airbrakes: the plane is about to touch down.</summary>
        public bool SplitRuddersStayClosed;

        /// <summary>Of the wheels ahead of the centre of mass, 0..1.  The others get <see cref="WheelBrakes" />.</summary>
        public double NoseWheelBrakes;
    }
}
