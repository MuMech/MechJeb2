using UnityEngine;

namespace MuMech
{
    /// <summary>What the Map window's camera turns round: a body, or a vessel.</summary>
    internal sealed class MapFocus
    {
        /// <summary>The body focused on, or null for a vessel.</summary>
        public readonly CelestialBody Body;

        /// <summary>The vessel focused on, or null for a body.</summary>
        public readonly Vessel Vessel;

        MapFocus(CelestialBody body, Vessel vessel)
        {
            Body   = body;
            Vessel = vessel;
        }

        public static MapFocus Of(CelestialBody body) => body == null ? null : new MapFocus(body, null);
        public static MapFocus Of(Vessel vessel) => vessel == null ? null : new MapFocus(null, vessel);

        /// <summary>Still there: the body, or the vessel not destroyed.</summary>
        public bool Valid => Body != null ? Body.scaledBody != null : Vessel != null && Vessel.mainBody != null;

        /// <summary>The body whose axes the camera's yaw and pitch are measured on: the body itself, or the vessel's.</summary>
        public CelestialBody ReferenceBody => Body != null ? Body : Vessel != null ? Vessel.mainBody : null;

        /// <summary>Where it is in scaled space now.</summary>
        public Vector3 Scaled => (Vector3)At;

        /// <summary>Where it is in scaled space now, in doubles: the Map window's frame is centred on it (MapRender.Origin).</summary>
        public Vector3d At => ScaledSpace.LocalToScaledSpace(Body != null ? Body.position : Vessel.GetWorldPos3D());
    }
}
