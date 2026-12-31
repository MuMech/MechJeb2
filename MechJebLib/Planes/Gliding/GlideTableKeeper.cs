/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Gliding
{
    /// <summary>
    ///     Keeps the table of a landing up to date.  To fill one takes many steps, so the loads go into a second one, and the landing
    ///     has the old loads until all of the new ones are there.  Its owner looks at <see cref="NeedsLoads" /> each step, fills
    ///     <see cref="Next" /> while that is true, and calls <see cref="TakeNext" /> when it is full.
    /// </summary>
    public sealed class GlideTableKeeper
    {
        /// <summary>Where the loads change with the height, a table is good for this much of it [m].</summary>
        private const double HEIGHT_FOR_ONE_TABLE = 1500;

        private readonly bool _isForFar;

        /// <summary>The loads in use are for other flaps or another height, or may be.</summary>
        private bool _isOld = true;

        private bool          _hasLostParts;
        private double        _heightOfTable;
        private FlapPosition? _flaps;
        private double        _flapsMovedAt = double.NegativeInfinity;

        /// <summary>The one to fly by, always the same.  Empty until <see cref="IsReady" />.</summary>
        public readonly GlideTable Table;

        /// <summary>The one to fill.</summary>
        public readonly GlideTable Next;

        public bool IsReady { get; private set; }

        /// <param name="usesFlaps">The landing may move the flaps, so it needs the loads with them in and out.</param>
        /// <param name="isForFar">The drag for a speed isn't the same at another height, and the flaps move slowly.</param>
        public GlideTableKeeper(bool usesFlaps, bool isForFar)
        {
            Table     = new GlideTable { WithFlaps = usesFlaps ? new GlideTable() : null };
            Next      = new GlideTable { WithFlaps = usesFlaps ? new GlideTable() : null };
            _isForFar = isForFar;
        }

        /// <summary>The plane may have lost parts.</summary>
        public void ForgetLoads() => _hasLostParts = true;

        /// <summary>
        ///     To call each step while new loads are wanted when the plane has moved its flaps or is much lower.  With FAR the flaps may
        ///     be on the move when the landing begins, and nothing tells it.
        /// </summary>
        /// <param name="time">[s]</param>
        /// <param name="height">[m]</param>
        /// <param name="flaps">Where they are.</param>
        public void Follow(double time, double height, FlapPosition flaps)
        {
            bool mayMoveAtTheStart = _flaps == null && _isForFar;
            bool haveMoved = _flaps != null && _flaps != flaps;
            if (mayMoveAtTheStart || haveMoved)
                _flapsMovedAt = time;
            _flaps = flaps;

            bool isMuchLower = _isForFar && _heightOfTable - height > HEIGHT_FOR_ONE_TABLE;
            if (IsReady && (isMuchLower || !Table.IsFor(flaps)))
                _isOld = true;
        }

        /// <summary>
        ///     The loads in use are not those of the present plane.  For other flaps they wait until these have stopped.  The first loads
        ///     and those after a lost part can't wait for that.
        /// </summary>
        /// <param name="time">[s]</param>
        public bool NeedsLoads(double time)
        {
            bool cannotWait = !IsReady || _hasLostParts;
            return cannotWait || (_isOld && !FlapsMayMove(time));
        }

        private bool FlapsMayMove(double time) => time - _flapsMovedAt < Flaps.TIME_TO_MOVE;

        /// <summary>The next table is full.  When the flaps may have moved meanwhile, it is only good until they have stopped.</summary>
        /// <param name="time">[s]</param>
        /// <param name="height">[m]</param>
        public void TakeNext(double time, double height)
        {
            Table.TakeLoadsOf(Next);
            IsReady        =  true;
            _isOld         &= FlapsMayMove(time);
            _hasLostParts  =  false;
            _heightOfTable =  height;
        }
    }
}
