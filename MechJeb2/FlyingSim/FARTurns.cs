#nullable enable

using System.Threading;

namespace MuMech
{
    /// <summary>
    ///     Whose turn it is to ask FAR, where <see cref="FARWingStates" /> corrects the answers. It reads what a prediction worked out from
    ///     FAR's wing modules, which all the snapshots share, so there is one turn for all of them. The main thread has the next turn when it
    ///     asks for one: it waits for the end of one other at most.
    /// </summary>
    internal static class FARTurns
    {
        private static readonly object _turn = new object();

        private static volatile bool _mainThreadWaits;

        /// <summary>
        ///     Waits for a turn. The main thread can take it again while it has it, and ends it as many times. Another thread must not: it
        ///     would let the main thread into the middle of its turn.
        /// </summary>
        public static void Take(bool isMainThread)
        {
            if (isMainThread)
            {
                _mainThreadWaits = true;
                Monitor.Enter(_turn);
                _mainThreadWaits = false;
                return;
            }

            Monitor.Enter(_turn);

            // lets the main thread in, until the end of its turn
            while (_mainThreadWaits)
                Monitor.Wait(_turn);
        }

        public static void End()
        {
            Monitor.PulseAll(_turn);
            Monitor.Exit(_turn);
        }
    }
}
