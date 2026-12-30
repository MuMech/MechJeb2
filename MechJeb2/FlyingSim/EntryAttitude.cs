using System;
using MechJebLib.Utils;

namespace MuMech
{
    /// <summary>
    ///     How a vessel meets the air on its way down: nose first (a spaceplane) or heat shield first (a capsule), at an angle of attack.
    ///     The default value follows the airflow heat shield first.
    /// </summary>
    public readonly struct EntryAttitude : IEquatable<EntryAttitude>
    {
        public readonly bool NoseFirst;

        /// <summary>In degrees, nose up.</summary>
        public readonly double AngleOfAttack;

        public EntryAttitude(bool noseFirst, double angleOfAttack)
        {
            NoseFirst     = noseFirst;
            AngleOfAttack = angleOfAttack;
        }

        public EntryAttitude WithAngle(double angleOfAttack) => new EntryAttitude(NoseFirst, angleOfAttack);

        /// <summary>The direction the vessel flies in, in its own frame: x to the right, y up the nose, z out of the belly.</summary>
        public Vector3d FlowDirection
        {
            get
            {
                double angle = Statics.Deg2Rad(AngleOfAttack);
                var alongTheNose = new Vector3d(0, Math.Cos(angle), Math.Sin(angle));
                return NoseFirst ? alongTheNose : -alongTheNose;
            }
        }

        /// <summary>The vessel's nose and top in the world, at the roll that has the top up.</summary>
        /// <param name="airVelocity">The vessel's velocity through the air</param>
        /// <param name="up">The local vertical</param>
        /// <param name="nose">A unit vector</param>
        /// <param name="top">A unit vector, against the belly</param>
        public void Axes(Vector3d airVelocity, Vector3d up, out Vector3d nose, out Vector3d top)
        {
            Vector3d flight = airVelocity.normalized;
            Vector3d across = UpAcross(flight, up);

            double angle = Statics.Deg2Rad(AngleOfAttack);
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            if (NoseFirst)
            {
                nose = cos * flight + sin * across;
                top  = cos * across - sin * flight;
            }
            else
            {
                nose = -cos * flight + sin * across;
                top  = cos * across + sin * flight;
            }
        }

        // falling straight down there is no "up" across the airflow: any direction across it will do
        private static Vector3d UpAcross(Vector3d flight, Vector3d up)
        {
            Vector3d across = Vector3d.Exclude(flight, up);
            if (across.sqrMagnitude > 1e-8)
                return across.normalized;

            Vector3d other = Math.Abs(flight.x) < 0.9 ? Vector3d.right : Vector3d.forward;
            return Vector3d.Exclude(flight, other).normalized;
        }

        public bool Equals(EntryAttitude other) => NoseFirst == other.NoseFirst && AngleOfAttack.Equals(other.AngleOfAttack);

        public override bool Equals(object obj) => obj is EntryAttitude other && Equals(other);

        public override int GetHashCode() => AngleOfAttack.GetHashCode() ^ NoseFirst.GetHashCode();

        public static bool operator ==(EntryAttitude a, EntryAttitude b) => a.Equals(b);

        public static bool operator !=(EntryAttitude a, EntryAttitude b) => !a.Equals(b);
    }
}
