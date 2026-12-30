using MechJebLib.Parachutes;

namespace MuMech
{
    /// <summary>
    ///     A parachute part of a mod, whose canopies are not in the part's drag cubes. The derived classes read and arm their mod's module,
    ///     by reflection. Main thread only.
    /// </summary>
    public abstract class ModParachute : IParachute
    {
        protected readonly PartModule Module;

        protected ModParachute(PartModule module)
        {
            Module = module;
        }

        /// <summary>
        ///     Its canopies as they are now, for a simulation that starts at <paramref name="time" />. The object belongs to this parachute,
        ///     which fills it again to answer the questions below: a simulation makes a parachute of its own.
        /// </summary>
        public abstract ICanopies CanopiesAt(double time);

        /// <summary>
        ///     Its canopies for their altitudes: also those something shields from the air, which may be out of their fairing when they are
        ///     due.
        /// </summary>
        protected abstract ICanopies CanopiesWithShielded();

        // the time only counts for canopies that are stepped
        private ICanopies CanopiesNow() => CanopiesAt(0);

        public Part Part => Module.part;

        public bool IsEnabled => Module.isEnabled;

        public abstract bool IsStowed { get; }

        public abstract bool IsOpen { get; }

        public abstract double OpeningDelay { get; }

        public abstract void Open();

        public double FullDeployAltitude => CanopiesWithShielded().FullDeployAltitude;

        public double HighestOpeningAltitude(CelestialBody body)
        {
            double AltitudeForPressure(double pressureAtm) => body.AltitudeForPressure(pressureAtm / PhysicsGlobals.KpaToAtmospheres);

            return CanopiesWithShielded().HighestOpeningAltitude(AltitudeForPressure);
        }

        // the mods open an armed canopy hot or not, so it is armed only when a canopy opens at once
        public bool IsSafeToOpen => CanopiesNow().WouldOpenSafely(ConditionsNow());

        // open canopies are not in the vessel's average drag either
        public double AddedDragArea() => CanopiesNow().LandingDragArea / PhysicsGlobals.DragMultiplier;

        // as RealChute and FAR read them
        private ChuteConditions ConditionsNow()
        {
            Vessel vessel = Part.vessel;
            double altitudeASL = FlightGlobals.getAltitudeAtPos(Part.transform.position, vessel.mainBody);
            double terrainAltitude = vessel.mainBody.pqsController == null ? 0 : vessel.pqsAltitude;
            bool overWater = vessel.mainBody.ocean && terrainAltitude <= 0;

            return new ChuteConditions
            {
                Altitude      = overWater ? altitudeASL : altitudeASL - terrainAltitude,
                AltitudeASL   = altitudeASL,
                PressurekPa   = vessel.staticPressurekPa,
                PressureAtm   = vessel.staticPressurekPa * PhysicsGlobals.KpaToAtmospheres,
                Temperature   = vessel.externalTemperature,
                VerticalSpeed = vessel.verticalSpeed,
                Mach          = vessel.mach,
                Density       = vessel.atmDensity
            };
        }
    }
}
