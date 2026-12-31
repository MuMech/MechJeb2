#nullable enable

using MechJebLib.Primitives;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     Between KSP's axes and those of MechJebLib.Planes.  The reference transform of a plane has the nose up, the belly
    ///     forward and the right wing right; the library's body axes are nose, right wing, belly.  One set is left-handed and the
    ///     other right-handed, so torques and turning rates change their sign on the way.
    /// </summary>
    internal static class PlaneAxes
    {
        /// <summary>A direction or a place in the reference transform's axes, in body axes.</summary>
        public static V3 ToBody(Vector3d local) => new V3(local.y, local.x, local.z);

        /// <summary>A torque or a turning rate in the reference transform's axes, about the body axes.</summary>
        public static V3 TurnToBody(Vector3d local) => new V3(-local.y, -local.x, -local.z);

        /// <summary>Sizes given by axis of the reference transform (pitch, roll, yaw), such as an inertia: roll, pitch, yaw.</summary>
        public static V3 SizesToBody(Vector3d pitchRollYaw) => new V3(pitchRollYaw.y, pitchRollYaw.x, pitchRollYaw.z);

        /// <summary>The commands in a control state: roll right, pitch up, yaw right.</summary>
        public static V3 CommandOf(FlightCtrlState s) => new V3(s.roll, s.pitch, s.yaw);

        /// <summary>A world direction in north, east, down at the vessel.</summary>
        public static V3 ToNorthEastDown(VesselState vesselState, Vector3d world) =>
            new V3(Vector3d.Dot(world, vesselState.North), Vector3d.Dot(world, vesselState.East), -Vector3d.Dot(world, vesselState.Up));
    }
}
