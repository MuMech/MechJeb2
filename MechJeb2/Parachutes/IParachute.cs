namespace MuMech
{
    /// <summary>A parachute part as MechJeb uses it, stock or from a mod.</summary>
    public interface IParachute
    {
        Part Part { get; }

        /// <summary>Its module is in use: a mod can turn a module off.</summary>
        bool IsEnabled { get; }

        /// <summary>Neither open, nor armed, nor cut: the autopilot may open it.</summary>
        bool IsStowed { get; }

        /// <summary>Open, partly or fully.</summary>
        bool IsOpen { get; }

        /// <summary>
        ///     The altitude it opens fully at, in m above the ground; 0 with no canopy left to slow the descent. The autopilot opens it at a
        ///     multiple of this altitude, which it chooses to correct the landing point.
        /// </summary>
        double FullDeployAltitude { get; }

        /// <summary>How long it waits, once the autopilot opens it, before a canopy comes out, in s.</summary>
        double OpeningDelay { get; }

        /// <summary>The highest altitude it can open at, in m.</summary>
        double HighestOpeningAltitude(CelestialBody body);

        /// <summary>Whether the autopilot may open it now. The simulated parachutes open by the same rule.</summary>
        bool IsSafeToOpen { get; }

        void Open();

        /// <summary>The drag area it still adds once fully open, in the unit of the vessel's average drag (CelestialBody.DragLength).</summary>
        double AddedDragArea();
    }
}
