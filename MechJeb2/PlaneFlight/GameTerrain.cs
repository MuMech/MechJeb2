#nullable enable

using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>The ground of the body below, without buildings.</summary>
    internal sealed class GameTerrain : ITerrain
    {
        private readonly MechJebCore _core;

        public GameTerrain(MechJebCore core)
        {
            _core = core;
        }

        public double HeightAt(V3 place)
        {
            CelestialBody body = _core.vessel.mainBody;
            double latitude = Rad2Deg(Globe.Latitude(place));
            double longitude = Rad2Deg(Globe.Longitude(place));
            bool belowZeroIsGround = !body.ocean;
            return body.TerrainAltitude(latitude, longitude, belowZeroIsGround);
        }
    }
}
