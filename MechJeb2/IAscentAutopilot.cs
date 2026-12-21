namespace MuMech
{
    public enum AscentStatusLevel { NORMAL, WARNING, ERROR }

    /// <summary>The status line an ascent autopilot shows in the ascent window and kOS.</summary>
    public sealed class AscentStatus
    {
        public string Text { get; private set; } = "";

        public AscentStatusLevel Severity { get; private set; }

        public void Set(string text, AscentStatusLevel severity = AscentStatusLevel.NORMAL)
        {
            Text = text;
            Severity = severity;
        }
    }

    /// <summary>
    ///     The ascent's phases, the same for both ascent types, in the order they are flown: the strip of the Ascent window. NONE
    ///     while the autopilot is off.
    /// </summary>
    public enum AscentPhase { NONE, LAUNCH, RISE, TURN, COAST, ORBIT }

    /// <summary>What the rest of MechJeb needs from whichever ascent autopilot is selected (see MechJebCore.Ascent).</summary>
    public interface IAscentAutopilot
    {
        bool Enabled { get; set; }

        UserPool Users { get; }

        AscentStatus Status { get; }

        /// <summary>The phase flown now.</summary>
        AscentPhase Phase { get; }

        /// <summary>
        ///     Whether this ascent, engaged, will not fly <paramref name="phase" /> (a plan with no coast, a skipped circularization).
        ///     False while it is off.
        /// </summary>
        bool Skips(AscentPhase phase);

        /// <summary>The autopilot's own state, for a bug report.</summary>
        string Diagnostics { get; }

        /// <summary>
        ///     What the ascent does now, in the player's words with its live numbers ("Gravity turn: apoapsis 48.2 of 80 km"), or null
        ///     where the status says it all. Made at each call: read it at the window's refresh rate.
        /// </summary>
        string Detail { get; }

        /// <summary>
        ///     The Ascent window's lines under the phase strip, each a whole statement short enough for one line: what the phase does
        ///     and when it ends, the number to watch in it, then what comes next. Fills <paramref name="lines" /> (AscentLines.COUNT
        ///     long) and leaves null the ones it has nothing for. Made at each call: read it at the window's refresh rate.
        /// </summary>
        void FillLines(string[] lines);
    }
}
