#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest, whose build would fail on
// a Unity type. Widgets' behaviour lives here and is tested without KSP; KodeKit's factories only draw it.
namespace KodeKit.Headless
{
    /// <summary>A camera's place round its target: yaw and pitch in degrees, and a zoom factor of the host's default distance.</summary>
    public readonly struct OrbitView : IEquatable<OrbitView>
    {
        public readonly double Yaw, Pitch, Zoom;

        public OrbitView(double yaw, double pitch, double zoom)
        {
            Yaw = yaw;
            Pitch = pitch;
            Zoom = zoom;
        }

        public bool Equals(OrbitView o) => Yaw.Equals(o.Yaw) && Pitch.Equals(o.Pitch) && Zoom.Equals(o.Zoom);
        public override bool Equals(object o) => o is OrbitView v && Equals(v);
        public override int GetHashCode() => Yaw.GetHashCode() ^ (Pitch.GetHashCode() * 397) ^ (Zoom.GetHashCode() * 7919);
        public static bool operator ==(OrbitView a, OrbitView b) => a.Equals(b);
        public static bool operator !=(OrbitView a, OrbitView b) => !a.Equals(b);

        /// <summary>"yaw pitch zoom", invariant: the agent's value and the <c>set</c> verb's arguments.</summary>
        public override string ToString() =>
            Yaw.ToString("0.##", CultureInfo.InvariantCulture) + " " + Pitch.ToString("0.##", CultureInfo.InvariantCulture) + " " +
            Zoom.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>The zoom factors the host allows at a view (they can depend on the pitch and the plot's shape).</summary>
    public delegate void OrbitZoomLimits(OrbitView view, out double min, out double max);

    /// <summary>
    /// A camera that orbits a target (ui-sdk's viewport, in 3D), without Unity: what a 3D figure shows (the Topographic Map), and
    /// how the pointer, the keys and an agent turn, tilt and zoom it. View state: nothing here is a commit; the host keeps the view
    /// where it likes (a module's settings) through <see cref="ValueChanged"/>.
    /// <list type="bullet">
    /// <item>The yaw wraps to [0, 360); the pitch is held to [<see cref="MinPitch"/>, <see cref="MaxPitch"/>]; the zoom to
    /// [<see cref="MinZoom"/>, <see cref="MaxZoom"/>], and on the wheel and the keys also to the host's limits at the view
    /// (<see cref="ZoomLimits"/>). A non-finite part of a view asked for keeps the current one.</item>
    /// <item>A drag of (dx, dy) px, y up: the ground follows the pointer, so a drag to the right lowers the yaw (the camera goes
    /// left round the target) and a drag down raises the pitch (toward straight down).</item>
    /// <item>A wheel notch toward the figure multiplies the zoom by <see cref="ZoomPerNotch"/> (closer); away divides by it.</item>
    /// <item>Keys: Left and Right turn by <see cref="KeyYaw"/>, Up and Down tilt by <see cref="KeyPitch"/> (Up: toward straight
    /// down), PageUp and PageDown zoom a notch in and out, Home goes back to <see cref="Home"/>.</item>
    /// <item>A click (no drag) at a point of the figure is told through <see cref="Clicked"/>, as fractions of its size; it changes no view.</item>
    /// <item><see cref="Reset"/> goes back to <see cref="Home"/>. <see cref="ValueChanged"/> fires after each change, with its
    /// source and reason, and not when the view stays the same. A disabled model changes nothing.</item>
    /// </list>
    /// </summary>
    public sealed class OrbitModel : IDescribeParts, IAgentControl
    {
        // ---- the agent bridge: a 3D view's camera, "yaw pitch zoom" as the value; set <yaw> <pitch> <zoom> (held to the limits), drag <dx>
        // <dy> in px, y up, wheel <notches> (positive: closer), key <part key>, reset and click <u> <v> (fractions of the figure from its
        // bottom-left corner), each the model's own call as the agent. A view that is already there is not an error ----

        static readonly string[] AgentActions = { "set", "drag", "wheel", "key", "reset", "click" };

        const string AgentUsage =
            "a 3D view takes set <yaw> <pitch> <zoom>, drag <dx> <dy>, wheel <notches>, key left|right|up|down|pageup|pagedown|home, reset or click <u> <v>";

        string IAgentControl.Kind(CommitTarget target) => "orbit";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "orbit";
            into.Label = AgentControl.Clean(Label ?? "");
            into.Enabled = Enabled;
            into.Value = Value.ToString();
            into.Actions = AgentActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = AgentRun(action, args ?? AgentControl.NoActions, source);
            return true;
        }

        string AgentRun(string action, string[] args, ChangeSource source)
        {
            if (Array.IndexOf(AgentActions, action) < 0) return AgentUsage;
            if (!Enabled) return "the 3D view is disabled";
            switch (action)
            {
                case "set":
                    if (args.Length < 3 || !Number(args[0], out double yaw) || !Number(args[1], out double pitch) || !Number(args[2], out double zoom))
                        return "set takes yaw, pitch and zoom";
                    Set(new OrbitView(yaw, pitch, zoom), source);
                    return null;
                case "drag":
                    if (args.Length < 2 || !Number(args[0], out double dx) || !Number(args[1], out double dy)) return "drag takes dx and dy in px";
                    Drag(dx, dy, source);
                    return null;
                case "wheel":
                    if (args.Length < 1 || !Number(args[0], out double notches)) return "wheel takes a number of notches (positive: closer)";
                    Wheel(notches, source);
                    return null;
                case "key":
                    if (args.Length < 1 || !Enum.TryParse(args[0], true, out PartKey key)) return AgentUsage;
                    Key(key, source);
                    return null;
                case "click":
                    if (args.Length < 2 || !Number(args[0], out double u) || !Number(args[1], out double v))
                        return "click takes u and v, fractions of the view from its bottom-left corner";
                    return Click(u, v, source) ? null : "click takes u and v between 0 and 1";
                default:
                    Reset(source);
                    return null;
            }
        }

        static bool Number(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && Finite(v);

        public OrbitModel(OrbitView home, double minPitch, double maxPitch, double minZoom, double maxZoom)
        {
            MinPitch = minPitch;
            MaxPitch = Math.Max(minPitch, maxPitch);
            MinZoom = minZoom;
            MaxZoom = Math.Max(minZoom, maxZoom);
            Home = Held(home, new OrbitView(0, minPitch, minZoom));
            Value = Home;
        }

        public readonly double MinPitch, MaxPitch, MinZoom, MaxZoom;

        /// <summary>The view a reset (and Home) goes back to.</summary>
        public OrbitView Home { get; }

        /// <summary>The view shown.</summary>
        public OrbitView Value { get; private set; }

        /// <summary>A drag's turn and tilt (degrees per px), a wheel notch's zoom factor, and the keys' steps (degrees).</summary>
        public double YawPerPx = 0.3, PitchPerPx = 0.25, ZoomPerNotch = 0.9, KeyYaw = 15, KeyPitch = 5;

        /// <summary>The host's zoom limits at a view, asked on each wheel notch and zoom key (null: <see cref="MinZoom"/> to <see cref="MaxZoom"/>).</summary>
        public OrbitZoomLimits ZoomLimits;

        public bool Enabled { get; set; } = true;

        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>Raised after the view changed.</summary>
        public event Action<ValueChange<OrbitView>> ValueChanged;

        /// <summary>What the figure is called, for <see cref="IDescribeParts"/> (null: none given).</summary>
        public string Label { get; set; }

        /// <summary>The figure: the pointer and the keys turn, tilt and zoom it.</summary>
        public void Describe(List<PartDescription> into) =>
            into.Add(new PartDescription
            {
                Name = "view", Role = PartRole.Figure, Label = Label, Flags = Enabled ? PartFlags.None : PartFlags.Disabled, Focusable = true,
                Keys = FigureKeys
            });

        static readonly PartKey[] FigureKeys = { PartKey.Left, PartKey.Right, PartKey.Up, PartKey.Down, PartKey.PageUp, PartKey.PageDown, PartKey.Home };

        /// <summary>Shows <paramref name="view"/>, held to the limits (a non-finite part keeps the current one). True when the view changed.</summary>
        public bool Set(OrbitView view, ChangeSource source, ChangeReason reason = ChangeReason.Programmatic) =>
            Enabled && Change(Held(view, Value), source, reason);

        /// <summary>A drag of (<paramref name="dx"/>, <paramref name="dy"/>) px, y up.</summary>
        public bool Drag(double dx, double dy, ChangeSource source) =>
            Finite(dx) && Finite(dy) && Set(new OrbitView(Value.Yaw - dx * YawPerPx, Value.Pitch - dy * PitchPerPx, Value.Zoom), source, ChangeReason.Drag);

        /// <summary><paramref name="notches"/> wheel notches, positive toward the figure (closer).</summary>
        public bool Wheel(double notches, ChangeSource source) => Finite(notches) && Zoomed(notches, source, ChangeReason.Wheel);

        /// <summary>Back to <see cref="Home"/>.</summary>
        public bool Reset(ChangeSource source) => Set(Home, source, ChangeReason.Programmatic);

        /// <summary>
        /// Raised by <see cref="Click"/>: a click on the figure (a press and release with no drag between them) at (u, v), fractions of its
        /// width and height from its bottom-left corner. The view stays as it is; what a click does is the host's.
        /// </summary>
        public event Action<double, double, ChangeSource> Clicked;

        /// <summary>
        /// A click at (<paramref name="u"/>, <paramref name="v"/>), fractions of the figure from its bottom-left corner: raises
        /// <see cref="Clicked"/>. False when disabled or when the point is not on the figure (each in [0, 1]).
        /// </summary>
        public bool Click(double u, double v, ChangeSource source)
        {
            if (!Enabled || !(u >= 0 && u <= 1 && v >= 0 && v <= 1)) return false;
            Clicked?.Invoke(u, v, source);
            return true;
        }

        /// <summary>A key (see the class's rules). False for a key it doesn't read, or when nothing changed.</summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            OrbitView v = Value;
            switch (key)
            {
                case PartKey.Left: return Set(new OrbitView(v.Yaw + KeyYaw, v.Pitch, v.Zoom), source, ChangeReason.KeyPress);
                case PartKey.Right: return Set(new OrbitView(v.Yaw - KeyYaw, v.Pitch, v.Zoom), source, ChangeReason.KeyPress);
                case PartKey.Up: return Set(new OrbitView(v.Yaw, v.Pitch + KeyPitch, v.Zoom), source, ChangeReason.KeyPress);
                case PartKey.Down: return Set(new OrbitView(v.Yaw, v.Pitch - KeyPitch, v.Zoom), source, ChangeReason.KeyPress);
                case PartKey.PageUp: return Zoomed(1, source, ChangeReason.KeyPress);
                case PartKey.PageDown: return Zoomed(-1, source, ChangeReason.KeyPress);
                case PartKey.Home: return Set(Home, source, ChangeReason.KeyPress);
                default: return false;
            }
        }

        bool Zoomed(double notches, ChangeSource source, ChangeReason reason)
        {
            if (!Enabled) return false;
            double min = MinZoom, max = MaxZoom;
            ZoomLimits?.Invoke(Value, out min, out max);
            double z = Value.Zoom * Math.Pow(ZoomPerNotch, notches);
            z = Math.Max(min, Math.Min(max, z));
            return Set(new OrbitView(Value.Yaw, Value.Pitch, z), source, reason);
        }

        bool Change(OrbitView view, ChangeSource source, ChangeReason reason)
        {
            if (view == Value) return false;
            OrbitView old = Value;
            Value = view;
            LastSource = source;
            LastReason = reason;
            ValueChanged?.Invoke(new ValueChange<OrbitView>(old, view, source, reason));
            return true;
        }

        // the view held to the limits, a non-finite part taken from the fallback
        OrbitView Held(OrbitView v, OrbitView fallback)
        {
            double yaw = Finite(v.Yaw) ? v.Yaw : fallback.Yaw;
            double pitch = Finite(v.Pitch) ? v.Pitch : fallback.Pitch;
            double zoom = Finite(v.Zoom) ? v.Zoom : fallback.Zoom;
            yaw %= 360;
            if (yaw < 0) yaw += 360;
            if (yaw >= 360) yaw = 0;
            return new OrbitView(yaw, Math.Max(MinPitch, Math.Min(MaxPitch, pitch)), Math.Max(MinZoom, Math.Min(MaxZoom, zoom)));
        }

        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
    }
}
