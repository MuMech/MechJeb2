#nullable enable

using System;
using System.Collections.Generic;
using KSP.Localization;
using MechJebLib.Aerodynamics;
using MechJebLib.Planes;
using ModuleWheels;

namespace MuMech
{
    /// <summary>
    ///     Works the gear, the brakes, the airbrakes and the thrust reversers for a procedure, and gives them back as the player
    ///     had them.  Wheel brakes and airbrakes are worked one by one: the Brakes group would lock the wheels when it opens the
    ///     airbrakes in the air.
    /// </summary>
    internal sealed class PlaneEquipment
    {
        /// <summary>It is worked by its Deploy toggle alone: open at the angle the player set, or shut.</summary>
        private readonly struct Airbrake
        {
            public readonly ModuleAeroSurface Module;

            private readonly HeatedAirbrake _heated;
            private readonly bool           _wasOpen;

            public Airbrake(ModuleAeroSurface module)
            {
                Module   = module;
                _heated  = new HeatedAirbrake(module.uncasedTemp);
                _wasOpen = module.deploy;
            }

            public bool IsOn(Vessel vessel) => Module != null && Module.vessel == vessel;

            public void Follow(bool wantedOpen)
            {
                _heated.Follow(wantedOpen, Module.vessel.externalTemperature, Module.part.skinTemperature);
                Module.deploy = _heated.IsOpen;
            }

            /// <summary>As the player had it, or as the Brakes key is once that has moved.</summary>
            public void GiveBack(bool brakesKeyMoved, bool brakesKey) => Module.deploy = brakesKeyMoved ? brakesKey : _wasOpen;
        }

        private readonly MechJebCore                _core;
        private readonly PlaneAerodynamics          _aerodynamics;
        private readonly TwoPositionBrakes          _airbrakeLatch = new TwoPositionBrakes();

        /// <summary>Of the split rudders and of the spoilers.</summary>
        private readonly TwoPositionBrakes _splitRudderLatch = new TwoPositionBrakes();

        private readonly List<ModuleWheelBrakes>    _brakes    = new List<ModuleWheelBrakes>();
        private readonly List<Airbrake>             _airbrakes = new List<Airbrake>();
        private readonly List<ModuleAnimateGeneric> _reversers = new List<ModuleAnimateGeneric>();

        /// <summary>Below this speed the wheels ahead of the centre of mass brake as the others do [m/s].</summary>
        private const double SLOW = 5;

        /// <summary>The same for a plane that has brakes on no other wheels [m/s].</summary>
        private const double SLOW_WITH_NOSE_BRAKES_ONLY = 25;

        /// <summary>The most a wheel gets while the plane rolls, as KSP counts it: with its brake setting included.</summary>
        private const double MOST_WHILE_ROLLING = 0.95;

        /// <summary>Below this speed the wheels may be locked [m/s].</summary>
        private const double SLOW_ENOUGH_TO_LOCK = 2;

        /// <summary>
        ///     Above the ground [m].  When a procedure begins higher than this with the Gear key on, and doesn't want the gear yet, the
        ///     gear goes up: after an entry the air is still hot, and its drag shortens a glide.  Lower down the player may have put it
        ///     out to land, and there may be no time to put it out again.
        /// </summary>
        private const double LEAST_HEIGHT_TO_TAKE_GEAR_IN = 1000;

        private bool _taken;
        private bool _gearDown, _reversed;
        private bool _splitRuddersAreOpen, _splitRuddersMoved;

        /// <summary>The Brakes key was pressed or released since the parts were taken.</summary>
        private bool _brakesKeyMoved;

        private bool _brakesKeyWasOn;

        public PlaneEquipment(MechJebCore core, PlaneAerodynamics aerodynamics)
        {
            _core         = core;
            _aerodynamics = aerodynamics;
        }

        private Vessel Vessel => _core.vessel;

        private bool BrakesKey => Vessel.ActionGroups[KSPActionGroup.Brakes];

        /// <summary>The vessel changed: the parts are looked for again at the next step.</summary>
        public void Rebuild()
        {
            if (_taken)
                FindParts();
        }

        /// <summary>Gear and reversers are only moved when the procedure changes its mind, so that the player can too.</summary>
        public void Apply(in PlaneConfiguration wanted)
        {
            if (!_taken)
            {
                _taken          = true;
                _brakesKeyWasOn = BrakesKey;
                _brakesKeyMoved = false;

                // one that counts as up here is left alone until the procedure wants it down
                bool isHigh = _core.VesselState.AltitudeTrue > LEAST_HEIGHT_TO_TAKE_GEAR_IN;
                bool mustNotBeDown = isHigh && !wanted.GearDown;
                _gearDown = mustNotBeDown && Vessel.ActionGroups[KSPActionGroup.Gear];
                FindParts();
            }

            WatchTheBrakesKey();

            if (wanted.GearDown != _gearDown)
            {
                _gearDown = wanted.GearDown;
                Vessel.ActionGroups.SetGroup(KSPActionGroup.Gear, _gearDown);
                if (_gearDown)
                    LowerWheelsThatAreStillUp();
            }

            if (wanted.ReverseThrust != _reversed)
                Reverse(wanted.ReverseThrust);

            double wheelBrakes = BrakesKey ? 1 : wanted.WheelBrakes;
            double slow = HasBrakesBehindTheCentre() ? SLOW : SLOW_WITH_NOSE_BRAKES_ONLY;
            bool allBrake = BrakesKey || Vessel.srfSpeed < slow;
            for (int i = 0; i < _brakes.Count; i++)
            {
                bool brakesAsAMainWheel = allBrake || IsBehindTheCentre(_brakes[i].part);
                double wantedHere = brakesAsAMainWheel ? wheelBrakes : wanted.NoseWheelBrakes;
                _brakes[i].brakeInput = (float)InputFor(_brakes[i], wantedHere);
            }

            MoveAirbrakes(wanted.Airbrakes);
            MoveSplitRudders(wanted.Airbrakes, wanted.SplitRuddersStayClosed);
        }

        /// <summary>
        ///     The key does nothing when it is on already, though the player may have raised the wheels one by one.  Those that are down
        ///     or on their way stay as they are.
        /// </summary>
        private void LowerWheelsThatAreStillUp()
        {
            foreach (Part part in Vessel.parts)
            foreach (PartModule module in part.Modules)
                if (module is ModuleWheelDeployment wheel && !IsLeg(part))
                    wheel.ActionToggle(KSPActionType.Activate);
        }

        private static bool IsLeg(Part part)
        {
            ModuleWheelBase? wheel = part.FindModuleImplementing<ModuleWheelBase>();
            return wheel != null && wheel.wheelType == WheelType.LEG;
        }

        /// <summary>
        ///     At a full input KSP brakes with a torque that holds a parked craft.  It locks a rolling wheel at once, and tyres that slide
        ///     don't keep the plane straight.
        /// </summary>
        private double InputFor(ModuleWheelBrakes brake, double wheelBrakes)
        {
            bool mayLock = BrakesKey || Vessel.srfSpeed < SLOW_ENOUGH_TO_LOCK;
            if (mayLock || brake.brakeTweakable <= 0)
                return wheelBrakes;

            double setting = brake.brakeTweakable / 100;
            return Math.Min(wheelBrakes, MOST_WHILE_ROLLING / setting);
        }

        private bool HasBrakesBehindTheCentre()
        {
            foreach (ModuleWheelBrakes brake in _brakes)
                if (IsBehindTheCentre(brake.part))
                    return true;
            return false;
        }

        /// <summary>A plane that brakes with the wheels ahead of its centre of mass spins round.</summary>
        private bool IsBehindTheCentre(Part part) =>
            Vector3d.Dot(part.transform.position - _core.VesselState.CoM, Vessel.ReferenceTransform.up) < 0;

        public void Release()
        {
            if (!_taken)
                return;

            _taken = false;
            if (_reversed)
                Reverse(false);
            if (Vessel != null)
                WatchTheBrakesKey();
            bool brakesKey = Vessel != null && BrakesKey;
            foreach (ModuleWheelBrakes brake in _brakes)
                brake.brakeInput = brakesKey ? 1 : 0;
            foreach (Airbrake airbrake in _airbrakes)
                airbrake.GiveBack(_brakesKeyMoved, brakesKey);
            if (_splitRuddersMoved && Vessel != null)
                _aerodynamics.GiveTwoPositionBrakesBack(brakesKey);
            _splitRuddersMoved   = false;
            _splitRuddersAreOpen = false;
            _airbrakeLatch.Reset();
            _splitRudderLatch.Reset();
            _brakes.Clear();
            _airbrakes.Clear();
            _reversers.Clear();
        }

        /// <summary>The airbrakes that are still on the vessel stay as they are known: how the player had them, and shut by the heat.</summary>
        private void FindParts()
        {
            GiveBackLostAirbrakes();
            _brakes.Clear();
            _reversers.Clear();
            foreach (Part part in Vessel.parts)
            foreach (PartModule module in part.Modules)
                switch (module)
                {
                    case ModuleWheelBrakes brake:
                        _brakes.Add(brake);
                        break;
                    case ModuleAeroSurface airbrake when !IsKnown(airbrake):
                        _airbrakes.Add(new Airbrake(airbrake));
                        break;
                    case ModuleAnimateGeneric animation when IsReverser(animation):
                        _reversers.Add(animation);
                        break;
                }
        }

        private void GiveBackLostAirbrakes()
        {
            for (int i = _airbrakes.Count - 1; i >= 0; i--)
            {
                if (_airbrakes[i].IsOn(Vessel))
                    continue;

                _airbrakes[i].GiveBack(_brakesKeyMoved, BrakesKey);
                _airbrakes.RemoveAt(i);
            }
        }

        private bool IsKnown(ModuleAeroSurface module)
        {
            foreach (Airbrake airbrake in _airbrakes)
                if (airbrake.Module == module)
                    return true;
            return false;
        }

        /// <summary>The stock engines have an animation that turns the thrust round, with no mark but its name and its label.</summary>
        private static bool IsReverser(ModuleAnimateGeneric animation)
        {
            if (animation.part.FindModuleImplementing<ModuleEngines>() == null)
                return false;

            bool hasTheName = animation.animationName.IndexOf("Reverse", StringComparison.OrdinalIgnoreCase) >= 0;
            bool hasTheLabel = animation.startEventGUIName == Localizer.Format("#autoLOC_502015");
            return hasTheName || hasTheLabel;
        }

        private void Reverse(bool reverse)
        {
            _reversed = reverse;
            foreach (ModuleAnimateGeneric reverser in _reversers)
            {
                bool isReversed = !reverser.animSwitch;
                if (isReversed != reverse)
                    reverser.Toggle();
            }
        }

        private void MoveAirbrakes(double share)
        {
            _airbrakeLatch.Follow(share, false);
            bool open = _airbrakeLatch.AreOpenWith(BrakesKey);

            // at every step, since the heat may shut one at any time
            for (int i = 0; i < _airbrakes.Count; i++)
                _airbrakes[i].Follow(open);
        }

        private void MoveSplitRudders(double share, bool stayClosed)
        {
            _splitRudderLatch.Follow(share, stayClosed);
            bool open = _splitRudderLatch.AreOpenWith(BrakesKey);
            if (open == _splitRuddersAreOpen)
                return;

            _splitRuddersAreOpen = open;
            _splitRuddersMoved   = true;
            _aerodynamics.MoveTwoPositionBrakes(open);
        }

        private void WatchTheBrakesKey()
        {
            bool isOn = BrakesKey;
            if (isOn != _brakesKeyWasOn)
                _brakesKeyMoved = true;
            _brakesKeyWasOn = isOn;
        }
    }
}
