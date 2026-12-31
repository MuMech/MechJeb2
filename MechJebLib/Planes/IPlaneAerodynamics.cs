/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     What the autopilot must know about the craft it flies.  Stock, FAR and the simulator of the tests each have one.
    /// </summary>
    public interface IPlaneAerodynamics
    {
        /// <summary>Everything that turns the craft.  Its owner keeps the actions up to date, each tick.</summary>
        List<Effector> Effectors { get; }

        /// <summary>Angular acceleration for a moment, about each axis: 1 over the inertia [1/(t m²)].</summary>
        V3 InverseInertia { get; }

        /// <summary>
        ///     The share of the wing area on which the flow has separated, and stays so until the angle of attack is well below
        ///     the stall.  0 where the lift depends on the present angle alone, as in stock.
        /// </summary>
        double StalledShare { get; }

        /// <summary>
        ///     Force of the air [kN], and moment of the air and the other effectors [kN m], once all of them have settled on
        ///     a command, with the flaps and brakes where <paramref name="deployment" /> has them.  Where that is as
        ///     <see cref="Present" /> says they stand as they do, and else all of them are out or open, or in or shut.  Flaps
        ///     asked <see cref="FlapPosition.PARTLY_OUT" /> always stand as they do.
        /// </summary>
        void SettledLoads(in AirState air, V3 command, Deployment deployment, out V3 force, out V3 moment);

        /// <summary>The craft has flaps that the autopilot may move.</summary>
        bool HasFlaps { get; }

        /// <summary>
        ///     Where the flaps and brakes are now.  The brakes are open when any of them is.  Those on their way count as there.
        /// </summary>
        Deployment Present { get; }

        /// <summary>The settled loads can be worked out for this position.</summary>
        bool Knows(Deployment deployment);

        /// <summary>Computes the slope of every effector around its present action.</summary>
        void RefreshSlopes(in AirState air);
    }
}
