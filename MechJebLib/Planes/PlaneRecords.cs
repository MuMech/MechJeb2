/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     What the autopilot reads each tick.  World axes: north, east, down at the plane.  Body axes: forward, right, down.
    ///     Units: m, s, t, kN, rad.
    /// </summary>
    public struct PlaneState
    {
        public double Time, Step;
        public double Height;

        /// <summary>The direction from the planet's centre, in axes that turn with the planet: see <see cref="Paths.Globe" />.</summary>
        public V3 Place;

        /// <summary>At sea level [m].</summary>
        public double PlanetRadius;

        /// <summary>Velocity over the surface, in world axes.</summary>
        public V3 Velocity;

        /// <summary>Turns body axes into world axes.</summary>
        public Q3 Attitude;

        /// <summary>Turning rate in body axes: roll right, pitch up, yaw right.</summary>
        public V3 Rate;

        /// <summary>All forces but gravity over the mass, in body axes.</summary>
        public V3 SpecificForce;

        public double Mass;

        /// <summary>
        ///     What pulls down a craft that keeps its climb angle and its speed over the ground.  The ground turns with the planet and
        ///     is round, so it is less than the pull of the planet, and changes with the speed and the direction of flight.
        /// </summary>
        public double Gravity;

        /// <summary>
        ///     The same for a slow craft at sea level: what it will be at the touchdown, however fast and high the plane is now.
        /// </summary>
        public double GravityNearTheGround;

        /// <summary>What the turning planet does to the velocity over the ground, to the right of it [m/s²].</summary>
        public double SidePull;

        public double Density, SpeedOfSound;

        /// <summary>The height over which the density falls by e.</summary>
        public double DensityScaleHeight;

        /// <summary>Change of the speed of sound with height [1/s].</summary>
        public double SpeedOfSoundGradient;

        /// <summary>Thrust now, and at full throttle at this speed.  FullThrust is 0 without a working engine.</summary>
        public double Thrust, FullThrust;

        /// <summary>The engines push backwards.</summary>
        public bool ThrustIsReversed;

        /// <summary>How fast the engines follow the throttle, up and down [1/s].</summary>
        public double SpoolUp, SpoolDown;

        /// <summary>Of the lowest wheel above the ground or the water below [m].</summary>
        public double WheelHeight;

        /// <summary>A wheel carries some of the weight.</summary>
        public bool WheelsTouch, NoseWheelTouches;
    }

    /// <summary>The air as the plane meets it, in body axes.</summary>
    public readonly struct AirState
    {
        /// <summary>Density at sea level on Kerbin: equivalent airspeed refers to it.</summary>
        public const double REFERENCE_DENSITY = 1.225;

        public readonly V3     Velocity, Rate;
        public readonly double Density,  SpeedOfSound;

        public AirState(V3 velocity, V3 rate, double density, double speedOfSound)
        {
            Velocity     = velocity;
            Rate         = rate;
            Density      = density;
            SpeedOfSound = speedOfSound;
        }

        /// <summary>Dynamic pressure [kPa].</summary>
        public double DynamicPressure => 0.5 * Density * Velocity.sqrMagnitude / 1000;
    }

    public enum VerticalMode
    {
        CLIMB_ANGLE,
        VERTICAL_SPEED,
        HEIGHT,

        /// <summary>Pitch holds the speed, the throttle stays where the targets put it.</summary>
        SPEED,

        /// <summary>A pull or a push, for manoeuvres that shape the path themselves.  It doesn't look at the speed limits.</summary>
        LOAD_FACTOR
    }

    public enum LateralMode
    {
        BANK,
        COURSE
    }

    public enum SpeedMode
    {
        OFF,
        TRUE,
        EQUIVALENT,
        MACH
    }

    /// <summary>What a hold or a procedure asks for.</summary>
    public struct GuidanceTargets
    {
        /// <summary>A procedure moves the flaps.  Without one they follow the speed.</summary>
        public bool ProcedureMovesFlaps;

        public VerticalMode Vertical;
        public double       ClimbAngle, VerticalSpeed, Height, LoadFactor;

        /// <summary>Largest vertical speed on the way to a height [m/s].</summary>
        public double ClimbRateLimit;

        public LateralMode Lateral;
        public double      Bank, Course;

        /// <summary>How fast the course itself changes, in a turn that the path asks for [rad/s].</summary>
        public double CourseRate;

        public SpeedMode SpeedMode;

        /// <summary>True or equivalent airspeed [m/s], or Mach number.</summary>
        public double Speed;

        /// <summary>The throttle when the autopilot doesn't hold the speed with it.</summary>
        public double Throttle;

        /// <summary>The plane rolls on its wheels: the nose at an angle, a course, and the throttle.  Nothing else counts.</summary>
        public bool OnWheels;

        /// <summary>Of the nose above the horizon [rad], and how fast to go there [rad/s].  Only on the wheels.</summary>
        public double PitchAngle, PitchRateLimit;

        /// <summary>The nose is on the ground, though no wheel tells that it touches.  Only on the wheels.</summary>
        public bool NoseRests;

        /// <summary>The wheels don't steer, because they have shown that they do it wrong.  Only on the wheels.</summary>
        public bool WheelsStraight;
    }

    /// <summary>The limits the autopilot keeps to.</summary>
    public struct PlaneLimits
    {
        public double Bank;
        public double LoadFactor, NegativeLoadFactor;
        public double RollRate;

        /// <summary>Highest equivalent airspeed [m/s].</summary>
        public double HighestSpeed;

        /// <summary>The lowest speed over the stall speed.</summary>
        public double LowestOverStall;

        /// <summary>The share of the elevator that may be spent on holding an angle of attack.  The rest is for control.</summary>
        public double PitchShare;

        public static PlaneLimits Default => new PlaneLimits
        {
            Bank               = 45 * System.Math.PI / 180,
            LoadFactor         = 3,
            NegativeLoadFactor = -0.5,
            RollRate           = 40 * System.Math.PI / 180,
            HighestSpeed       = 1e4,
            LowestOverStall    = 1.2,
            PitchShare         = CraftModel.PITCH_SHARE
        };
    }

    public struct PlaneCommands
    {
        /// <summary>Roll right, pitch up, yaw right, -1..1.</summary>
        public V3 Controls;

        /// <summary>Of the wheels, to the right, -1..1.</summary>
        public double Steering;

        public double Throttle;
    }
}
