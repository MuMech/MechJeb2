#nullable enable

using System;
using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Primitives;

namespace MuMech
{
    /// <summary>Fills the library's model of a plane from a vessel.  Stock and FAR each have one.</summary>
    internal abstract class PlaneAerodynamics
    {
        private readonly MechJebCore               _core;
        private readonly List<ModuleReactionWheel> _wheels = new List<ModuleReactionWheel>();
        private readonly double?                   _altitudeAhead;

        /// <param name="core"></param>
        /// <param name="altitudeAhead">
        ///     Where a glide will begin, for a craft that isn't there yet [m]: its table is for the air and the gravity there.  The plan of
        ///     an entry gives it, before the hand-over.  Null for the craft where it is, as the plane autopilot has it.
        /// </param>
        protected PlaneAerodynamics(MechJebCore core, double? altitudeAhead)
        {
            _core          = core;
            _altitudeAhead = altitudeAhead;
        }

        protected Vessel      Vessel      => _core.vessel;
        protected VesselState VesselState => _core.VesselState;

        /// <summary>The craft is not yet where its glide will begin.</summary>
        protected bool IsAhead => _altitudeAhead != null;

        /// <summary>Above the sea, where the craft is or where its glide will begin [m].</summary>
        protected double Altitude => _altitudeAhead ?? Vessel.altitude;

        public abstract IPlaneAerodynamics Model { get; }

        /// <summary>The model describes the craft as it is.  Without that nothing may fly by it.</summary>
        public abstract bool IsReady { get; }

        /// <summary>Looks at the vessel anew: after it changed, or is controlled from another part.</summary>
        /// <param name="command">The command the craft follows now: roll, pitch, yaw.</param>
        public abstract void Rebuild(V3 command);

        /// <summary>Call it each physics step, before the laws.</summary>
        /// <param name="lastCommand">The command the craft follows now: roll, pitch, yaw.</param>
        public abstract void ReadStep(V3 lastCommand);

        /// <summary>Puts all the flaps out or in, and remembers how the player had them.</summary>
        public virtual void MoveFlaps(bool areOut) { }

        /// <summary>
        ///     Puts the flaps back as the player had them, on the ground.  In the air they stay where they are: a plane that flies slowly
        ///     with them may stall without.
        /// </summary>
        public virtual void GiveFlapsBack() { }

        /// <summary>Opens or closes the split rudders and the spoilers.</summary>
        public virtual void MoveTwoPositionBrakes(bool areOpen) { }

        /// <summary>Puts them back as the player had them.</summary>
        /// <param name="brakesKey">The Brakes group is on, and may have them in it.</param>
        public virtual void GiveTwoPositionBrakesBack(bool brakesKey) { }

        /// <summary>What they add [m²].</summary>
        protected virtual double DragOfTwoPositionBrakes(double mach) => 0;

        /// <summary>The autopilot is off: nothing needs to be kept.</summary>
        public abstract void Release();

        /// <summary>
        ///     The share of the lift that goes along the axis taken as up, and not to the side.  Near 0 the craft is controlled from
        ///     a part that lies on its side.
        /// </summary>
        public abstract double ShareLiftingUp();

        /// <summary>
        ///     Fills in the loads of a glide at every Mach number, spread over many steps: call it again each step until it gives
        ///     true.  With FAR they take about a second of predictions on another thread.  A table that is full asks nothing of the
        ///     game any more, so it can be read on any thread.
        /// </summary>
        public abstract bool FillGlideLoads(GlideTable table);

        /// <summary>For a new landing: a table that was left half filled is from another height, and isn't gone on with.</summary>
        public virtual void ForgetGlideLoads() { }

        /// <summary>
        ///     The craft has control surfaces, stock's or FAR's, and each of them is set to ignore the pitch.  A craft without any may
        ///     still turn with reaction wheels.
        /// </summary>
        public bool AllSurfacesIgnorePitch()
        {
            bool hasSurfaces = false;
            foreach (Part part in Vessel.parts)
            foreach (PartModule module in part.Modules)
            {
                bool isOfFar = FARMod.IsControlSurface(module);
                if (!isOfFar && !IsStockSurface(module))
                    continue;

                hasSurfaces = true;
                bool followsPitch = isOfFar ? FARMod.FollowsPitch(module) : !((ModuleControlSurface)module).ignorePitch;
                if (followsPitch)
                    return false;
            }

            return hasSurfaces;
        }

        /// <summary>A control surface of stock that isn't an airbrake.</summary>
        private static bool IsStockSurface(PartModule module) => module is ModuleControlSurface && !(module is ModuleAeroSurface);

        /// <summary>
        ///     The height over which the air is too thin for wings [m].  It is about 30 km over the usual Kerbin, and more or less over
        ///     other planets and at other scales.
        /// </summary>
        private double TopOfTheGlide()
        {
            const double TOO_THIN = 0.01;
            const double LOWEST_TOP = 10000;
            const double STEP = 500;

            double height = LOWEST_TOP;
            double density = double.PositiveInfinity;
            while (density > TOO_THIN && height < Vessel.mainBody.atmosphereDepth)
            {
                height += STEP;
                PlaneSensors.AirAt(Vessel.mainBody, height, out density, out _);
            }

            return height;
        }

        /// <summary>
        ///     The craft has control surfaces, but FAR has data for none of them, as when a parts mod has no configs for FAR.  FAR's
        ///     predictions then leave them out.
        /// </summary>
        public bool IsUnknownToFar()
        {
            if (!FARMod.IsInstalled)
                return false;

            bool hasStockSurfaces = false;
            foreach (Part part in Vessel.parts)
            foreach (PartModule module in part.Modules)
            {
                if (FARMod.IsControlSurface(module))
                    return false;
                if (IsStockSurface(module))
                    hasStockSurfaces = true;
            }

            return hasStockSurfaces;
        }

        /// <summary>The air of the planet, and what the airbrakes add.  FAR leaves the airbrakes to stock.</summary>
        protected void FillAirAndBrakes(GlideTable table)
        {
            table.SetTop(TopOfTheGlide());
            for (int row = 0; row < GlideTable.HEIGHTS; row++)
            {
                PlaneSensors.AirAt(Vessel.mainBody, row * table.HeightStep, out double density, out double speedOfSound);
                table.SetAir(row, density, speedOfSound);
            }

            for (int row = 0; row < GlideTable.MachCount; row++)
            {
                double drag = DragOfTwoPositionBrakes(GlideTable.Mach(row));
                foreach (Part part in Vessel.parts)
                foreach (PartModule module in part.Modules)
                    if (module is ModuleAeroSurface airbrake && !part.ShieldedFromAirstream)
                        drag += AirbrakeDrag.Added(airbrake, GlideTable.Mach(row));
                table.SetBrakeDrag(row, drag);
            }
        }

        protected V3 InverseInertia()
        {
            V3 inertia = PlaneAxes.SizesToBody(VesselState.MoI);
            return new V3(1 / Math.Max(inertia.x, 1e-3), 1 / Math.Max(inertia.y, 1e-3), 1 / Math.Max(inertia.z, 1e-3));
        }

        /// <summary>At the height the glide is for.</summary>
        protected double GlideGravity()
        {
            if (!IsAhead)
                return VesselState.LocalGravity;
            double radius = Vessel.mainBody.Radius + Altitude;
            return Vessel.mainBody.gravParameter / (radius * radius);
        }

        protected void FindWheels()
        {
            _wheels.Clear();
            foreach (Part part in Vessel.parts)
            foreach (PartModule module in part.Modules)
                if (module is ModuleReactionWheel wheel)
                    _wheels.Add(wheel);
        }

        /// <summary>For a full command about each axis, from reaction wheels, gimbals and thrusters [kN m].</summary>
        protected V3 AirlessTorque() => WheelTorque() + GimbalTorque() + ThrusterTorque();

        /// <summary>Wheels in the Normal mode: those for the SAS are off with it, those for the pilot don't follow an autopilot.</summary>
        private V3 WheelTorque()
        {
            V3 torque = V3.zero;
            if (_wheels.Count == 0 || Vessel.TotalResourceAmount(PartResourceLibrary.ElectricityHashcode) <= 0)
                return torque;

            for (int i = 0; i < _wheels.Count; i++)
            {
                ModuleReactionWheel wheel = _wheels[i];
                bool turns = wheel.moduleIsEnabled && wheel.wheelState == ModuleReactionWheel.WheelState.Active;
                bool follows = wheel.actuatorModeCycle == (int)VesselActuatorMode.Normal;
                if (turns && follows)
                    torque += 0.01 * wheel.authorityLimiter * new V3(wheel.RollTorque, wheel.PitchTorque, wheel.YawTorque);
            }

            return torque;
        }

        private V3 GimbalTorque() => PlaneAxes.SizesToBody(MeanOf(VesselState.TorqueGimbal));

        private V3 ThrusterTorque()
        {
            bool turnTheCraft = Vessel.ActionGroups[KSPActionGroup.RCS] && _core.RCS.rcsForRotation;
            return turnTheCraft ? PlaneAxes.SizesToBody(MeanOf(VesselState.RCSTorqueAvailable)) : V3.zero;
        }

        /// <summary>Of the torque one way and the other: a slope is the same both ways.</summary>
        private static Vector3d MeanOf(Vector6 torque) => 0.5 * (torque.Positive + torque.Negative);
    }
}
