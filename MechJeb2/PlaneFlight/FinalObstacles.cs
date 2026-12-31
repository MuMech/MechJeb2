#nullable enable

using System;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>
    ///     Looks for solid things in the way of a final: buildings, masts, hills.  The game has them only near the plane, so the
    ///     look goes on for the whole landing, a few pieces of the final at each physics step.
    /// </summary>
    internal sealed class FinalObstacles
    {
        private const int   SCENERY_LAYER   = 1 << 15;
        private const int   PIECES_PER_STEP = 3;
        private const float PIECE           = 200;

        /// <summary>Around the path of the centre of mass [m].</summary>
        private const float CLEARANCE = 10;

        /// <summary>Nearer to the ground than this the ground itself would be in the way [m].</summary>
        private const double LOWEST = 15;

        private readonly MechJebCore _core;

        // the look that goes on, outwards from the start of the runway
        private double _before;
        private double _foundInThisLook;

        public FinalObstacles(MechJebCore core)
        {
            _core = core;
            Start();
        }

        public bool Found => !double.IsNaN(Distance);

        /// <summary>From the obstacle nearest to the runway to the start of the runway [m].  NaN when nothing is in the way.</summary>
        public double Distance { get; private set; }

        /// <summary>Forgets what it saw, before a new landing.</summary>
        public void Start()
        {
            Distance = double.NaN;
            StartLook();
        }

        private void StartLook()
        {
            _before          = 0;
            _foundInThisLook = double.NaN;
        }

        /// <summary>Call it each physics step.</summary>
        public void Update(Runway runway, IFinal final)
        {
            for (int i = 0; i < PIECES_PER_STEP; i++)
            {
                bool isDone = _before >= final.FinalLeft || !double.IsNaN(_foundInThisLook);
                if (isDone)
                {
                    Distance = _foundInThisLook;
                    StartLook();
                    return;
                }

                LookAtPiece(runway, final);
                _before += PIECE;
            }
        }

        private void LookAtPiece(Runway runway, IFinal final)
        {
            double aboveTheRunway = final.HeightOnFinal(-_before) - runway.StartHeight;
            if (aboveTheRunway < LOWEST)
                return;

            Vector3 near = PlaceOnFinal(runway, final, _before);
            Vector3 far = PlaceOnFinal(runway, final, Math.Min(_before + PIECE, final.FinalLeft));
            Vector3 way = far - near;
            if (Physics.SphereCast(near, CLEARANCE, way.normalized, out RaycastHit hit, way.magnitude, SCENERY_LAYER, QueryTriggerInteraction.Ignore))
                _foundInThisLook = _before + hit.distance;
        }

        private Vector3 PlaceOnFinal(Runway runway, IFinal final, double before)
        {
            V3 place = runway.PlaceAt(-before);
            double latitude = Rad2Deg(Globe.Latitude(place));
            double longitude = Rad2Deg(Globe.Longitude(place));
            return _core.vessel.mainBody.GetWorldSurfacePosition(latitude, longitude, final.HeightOnFinal(-before));
        }
    }
}
