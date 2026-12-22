using System;
using MechJebLib.Utils;

namespace MuMech
{
    /// <summary>The Map window camera's settings that depend on the view. No Unity type: tested in MechJebLibTest.</summary>
    internal static class MapCamera
    {
        /// <summary>
        /// The near plane (scaled units) for a camera <paramref name="distance"/> from its focus. The window renders in a frame centred on its
        /// focus (MapRender.Origin), so the camera's coordinates stay small wherever the focus is, and Vectrosity's Camera.ScreenToWorldPoint,
        /// which makes each line's vertices, keeps its precision. The plane grows with the distance (a thousandth of it), which keeps the depth
        /// buffer's range; the camera never comes that close to anything drawn: the zoom keeps it 1.2 radii from a body's centre (0.2 radii
        /// from its surface), or 0.08 of its body's radius from a vessel, both well past a thousandth of the distance.
        /// </summary>
        internal static float NearPlane(double distance) => (float)Math.Max(MIN_NEAR, distance * 1e-3);

        /// <summary>The stock map camera's near plane, kept close to scaled space's origin.</summary>
        internal const float MIN_NEAR = 0.3f;

        /// <summary>
        /// The far plane for a near plane: the depth range the near plane of 0.3 had with a far plane of 1e7 (never less than that), so a
        /// view zoomed far out (a fit to a solar orbit, 4.7e7 units from its focus) still draws what it frames.
        /// </summary>
        internal static float FarPlane(float near) => Math.Max(MIN_FAR, near * (MIN_FAR / MIN_NEAR));

        internal const float MIN_FAR = 1e7f;

        /// <summary>
        /// The view (degrees) that looks down on an orbit: the camera on its normal, given in the focus body's axes (<paramref name="along0"/>
        /// toward yaw 0, <paramref name="along90"/> toward yaw 90, <paramref name="north"/>). Always from the north side of the plane, a
        /// retrograde orbit as a prograde one in the same plane. An orbit in the equator's plane keeps <paramref name="currentYaw"/>. False
        /// without a normal.
        /// </summary>
        internal static bool LookDown(double along0, double along90, double north, double currentYaw, out double yaw, out double pitch)
        {
            yaw = currentYaw;
            pitch = 0;
            double length = Math.Sqrt(along0 * along0 + along90 * along90 + north * north);
            if (!(length > 1e-12)) return false;
            double s = north < 0 ? -1 / length : 1 / length;
            along0 *= s;
            along90 *= s;
            north *= s;
            pitch = Statics.SafeAsin(north) * 180 / Math.PI;
            if (along0 * along0 + along90 * along90 > 1e-12) yaw = Math.Atan2(along90, along0) * 180 / Math.PI;
            return true;
        }

        /// <summary>How much room a fitted view leaves round what it frames.</summary>
        internal const double FIT_MARGIN = 1.1;

        /// <summary>
        /// The distance from the focus at which a sphere of <paramref name="radius"/> round it fills the narrower of the picture's angles, with
        /// <see cref="FIT_MARGIN"/>: <paramref name="verticalFov"/> in degrees, <paramref name="aspect"/> the width over the height.
        /// </summary>
        internal static double FitDistance(double radius, double verticalFov, double aspect)
        {
            double halfV = verticalFov * Math.PI / 360;
            double halfH = Math.Atan(Math.Tan(halfV) * aspect);
            return radius / Math.Sin(Math.Min(halfV, halfH)) * FIT_MARGIN;
        }
    }
}
