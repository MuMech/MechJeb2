/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     A craft in stock air: its wings one by one, its other parts in a table, and what turns it without air.  Its owner
    ///     fills it from the game.
    /// </summary>
    public sealed class StockPlaneModel : IPlaneAerodynamics
    {
        private const double SMALL_ACTION = 0.05;

        /// <summary>A split rudder has to keep this share of its yawing moment when it is open.</summary>
        private const double LEAST_YAW_WHEN_OPEN = 0.5;

        /// <summary>The angle of attack at which the brakes are looked at [rad].</summary>
        private static readonly double _usualAngle = Deg2Rad(5);

        private readonly List<StockWing> _wings = new List<StockWing>();

        /// <summary>
        ///     Set while <see cref="DragOfBrakes" /> looks at the split rudders and the spoilers: they are then all open or all shut
        ///     as asked, whatever stands now, and the airbrakes are shut.
        /// </summary>
        private bool _looksAtBrakingSurfaces;

        public readonly BodyLoads       Body    = new BodyLoads();
        public readonly AirlessControls Airless = new AirlessControls();

        public IReadOnlyList<StockWing> Wings => _wings;

        public List<Effector> Effectors { get; } = new List<Effector>();

        public V3 InverseInertia { get; set; }

        /// <summary>Stock lift depends on the present angle alone.</summary>
        public double StalledShare => 0;

        public bool HasFlaps
        {
            get
            {
                for (int i = 0; i < Effectors.Count; i++)
                    if (Effectors[i].IsFlap)
                        return true;
                return false;
            }
        }

        public Deployment Present { get; set; }

        public bool Knows(Deployment deployment) => true;

        public StockPlaneModel()
        {
            Clear();
        }

        /// <summary>Forgets the wings, for a craft whose parts have changed.</summary>
        public void Clear()
        {
            _wings.Clear();
            Effectors.Clear();
            Airless.AddTo(Effectors);
        }

        public void Add(StockWing wing)
        {
            _wings.Add(wing);
            if (wing.Control != null)
                Effectors.Add(wing.Control);
        }

        /// <summary>
        ///     The drag that the split rudders and the spoilers add in air from ahead, for each kilopascal of dynamic pressure [m²].
        ///     0 for a craft without any, for brakes that would turn it, and for those with which it hardly steers.  The airbrakes
        ///     have no part in it.
        /// </summary>
        public double DragOfBrakes(double mach)
        {
            const double SPEED_OF_SOUND = 340;
            double speed = mach * SPEED_OF_SOUND;
            var velocity = new V3(speed * Cos(_usualAngle), 0, speed * Sin(_usualAngle));
            var air = new AirState(velocity, V3.zero, AirState.REFERENCE_DENSITY, SPEED_OF_SOUND);

            var open = new Deployment(Present.Flaps, true);
            var closed = new Deployment(Present.Flaps, false);
            _looksAtBrakingSurfaces = true;
            SettledLoads(air, V3.zero, open, out V3 forceOpen, out V3 momentOpen);
            double yawOpen = CraftModel.YawOfHalfTheCommand(this, air, open);
            SettledLoads(air, V3.zero, closed, out V3 forceClosed, out V3 momentClosed);
            double yawClosed = CraftModel.YawOfHalfTheCommand(this, air, closed);
            bool isBalanced = Balance.IsKept(this, air, closed, momentOpen - momentClosed);
            _looksAtBrakingSurfaces = false;

            bool stillSteers = yawOpen >= LEAST_YAW_WHEN_OPEN * yawClosed;
            if (!isBalanced || !stillSteers)
                return 0;

            double added = -V3.Dot(forceOpen - forceClosed, velocity) / speed;
            return Max(added / air.DynamicPressure, 0);
        }

        public void SettledLoads(in AirState air, V3 command, Deployment deployment, out V3 force, out V3 moment)
        {
            force  = V3.zero;
            moment = Airless.Moment(command);
            Body.AddLoads(air, ref force, ref moment);
            for (int i = 0; i < _wings.Count; i++)
            {
                StockWing wing = _wings[i];
                Effector? control = wing.Control;
                double action = control != null
                    ? control.Target(command, DeployedAngle(control, deployment))
                    : ActionWithoutEffector(wing, deployment);
                wing.AddLoads(air, action, ref force, ref moment);
            }
        }

        /// <summary>
        ///     The present one, except for a flap or a brake where the position asked about differs from the present one: that is
        ///     all the way out, or in [ranges].  Flaps asked partly out stand as they do.
        /// </summary>
        private double DeployedAngle(Effector effector, Deployment deployment)
        {
            bool movesTheFlaps = deployment.Flaps != Present.Flaps && deployment.Flaps != FlapPosition.PARTLY_OUT;
            if (effector.IsFlap && movesTheFlaps)
                return deployment.Flaps == FlapPosition.OUT ? effector.DeployedWhenOut : 0;

            bool movesTheBrakes = deployment.BrakesOpen != Present.BrakesOpen || _looksAtBrakingSurfaces;
            if (effector.IsBrake && movesTheBrakes)
                return deployment.BrakesOpen ? effector.DeployedWhenOut : 0;

            return effector.Deployed;
        }

        /// <summary>The same for an airbrake, and where any other surface without an effector stands.</summary>
        private double ActionWithoutEffector(StockWing wing, Deployment deployment)
        {
            if (!wing.IsAirbrake)
                return wing.FixedAction;
            if (_looksAtBrakingSurfaces)
                return 0;
            if (deployment.BrakesOpen == Present.BrakesOpen)
                return wing.FixedAction;
            return deployment.BrakesOpen ? wing.ActionWhenOpen : 0;
        }

        /// <summary>The loads as the craft is now, to compare with what the game applied.</summary>
        public void PresentLoads(in AirState air, out V3 force, out V3 moment)
        {
            force  = V3.zero;
            moment = V3.zero;
            Body.AddLoads(air, ref force, ref moment);
            for (int i = 0; i < _wings.Count; i++)
            {
                StockWing wing = _wings[i];
                double action = wing.Control?.Action ?? wing.FixedAction;
                wing.AddLoads(air, action, ref force, ref moment);
            }
        }

        public void RefreshSlopes(in AirState air)
        {
            Airless.RefreshSlopes(InverseInertia);

            for (int i = 0; i < _wings.Count; i++)
            {
                StockWing wing = _wings[i];
                if (wing.Control == null)
                    continue;

                wing.FindUsefulActions(air);
                double action = wing.Control.ActionToMeasure(SMALL_ACTION);
                V3 more = MomentOf(wing, air, action + SMALL_ACTION);
                V3 less = MomentOf(wing, air, action - SMALL_ACTION);
                wing.Control.SetMeasuredSlope(V3.Scale(more - less, InverseInertia) / (2 * SMALL_ACTION));
            }
        }

        private static V3 MomentOf(StockWing wing, in AirState air, double action)
        {
            V3 force = V3.zero;
            V3 moment = V3.zero;
            wing.AddLoads(air, action, ref force, ref moment);
            return moment;
        }
    }
}
