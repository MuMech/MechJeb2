#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>The channels of a colour a host sets by name (<see cref="ColorModel.SetChannel"/>).</summary>
    public enum ColorChannel
    {
        /// <summary>The red channel, 0 to 1.</summary>
        Red,

        /// <summary>The green channel, 0 to 1.</summary>
        Green,

        /// <summary>The blue channel, 0 to 1.</summary>
        Blue,

        /// <summary>The alpha channel, 0 to 1.</summary>
        Alpha,

        /// <summary>The hue, 0 to 1, with saturation and brightness as the model has them.</summary>
        Hue,

        /// <summary>The saturation, 0 to 1, with hue and brightness as the model has them.</summary>
        Saturation,

        /// <summary>The brightness (HSV's value), 0 to 1, with hue and saturation as the model has them.</summary>
        Brightness
    }

    /// <summary>The parts of a colour picker that a drag or a key moves (<see cref="ColorModel.Pick"/>).</summary>
    public enum ColorPart
    {
        /// <summary>No part: nothing is dragged.</summary>
        None,

        /// <summary>The square: saturation along x, brightness along y.</summary>
        Area,

        /// <summary>The hue bar: hue along y.</summary>
        Hue,

        /// <summary>The red bar: the channel along x.</summary>
        Red,

        /// <summary>The green bar.</summary>
        Green,

        /// <summary>The blue bar.</summary>
        Blue,

        /// <summary>The alpha bar.</summary>
        Alpha
    }

    /// <summary>
    /// A colour edited by a saturation-and-brightness square, a hue bar and red, green, blue and alpha bars, without Unity: the
    /// behaviour of KodeKit's <c>ColorPicker</c>, on a <see cref="ValueModel{T}"/> of a <see cref="StyleColor"/>.
    /// <list type="bullet">
    /// <item>The colour is the host's (the getter and setter); the model keeps its hue, saturation and brightness
    /// (<see cref="Hue"/>, <see cref="Saturation"/>, <see cref="Brightness"/>), which a colour does not always carry: they are read from
    /// the colour whenever it changes, but the hue is kept while the colour is grey or black (saturation or brightness 0.001 or less),
    /// so dragging the brightness to nothing and back keeps the hue.</item>
    /// <item><see cref="Pick"/> is a pointer or a key on a part: the square sets saturation and brightness, the hue bar the hue (both
    /// keep the colour's alpha, which only the alpha bar changes), a bar its channel with the others as the colour has them.
    /// <see cref="SetChannel"/> and <see cref="SetText"/> are for a host that sets by name: a program, an agent.</item>
    /// <item>A drag is one gesture: <see cref="BeginDrag"/> (the press) opens the host's group, <see cref="EndDrag"/> (the release, or
    /// the picker hidden) closes it, so the whole drag is one commit. The part held reads Grabbed.</item>
    /// <item>The colour is compared as Unity's <c>Color ==</c> does, to 1e-5 in the four channels: a change smaller than that is not a
    /// change (<see cref="ValueChanged"/> doesn't fire). A pick that leaves the colour as it was still keeps the picked hue, saturation
    /// and brightness; a pick the colour refuses (<see cref="ValueModel{T}.Allow"/>) leaves them as they were.</item>
    /// <item>A change's reason: a pointer's during a drag is <see cref="ChangeReason.Drag"/>, the program's and an undo's are the
    /// ones their source implies (<see cref="ChangeReasons.Of"/>), any other (a press, a key, an agent) is
    /// <see cref="ChangeReason.ItemPress"/>.</item>
    /// <item>Parts (<see cref="IPartProps"/>): the picker (a group, the root), its square, its hue bar, the swatch and the four bars;
    /// keys move the square, the hue bar and the bars by a hundredth, a tenth with the page keys, to their ends with Home and End.</item>
    /// <item>Presets and recent colours (opt-in; none by default, and every rule above is unchanged without them).
    /// <see cref="SetPresets"/> hands in a host's list of swatches, and <see cref="PickPreset"/> sets the colour to one, as one commit
    /// with the reason <see cref="ChangeReason.ItemPress"/> (the whole colour, alpha included). <see cref="SetRecent"/> hands in an
    /// <see cref="InputHistory"/> the host keeps (per key, so pickers that share a key share their recent colours), and
    /// <see cref="PickRecent"/> sets the colour to one of its entries the same way. A colour is remembered (as <c>#RRGGBBAA</c>,
    /// first) when a drag that changed it ends (a plain click is a drag too: the pointer's pick of the press that began it counts), when a preset or a recent one is picked, and when <see cref="SetText"/> sets one, each
    /// only for a player's source (not an agent's, the program's or an undo's): a key step is not a pick. The parts gain <c>preset.i</c> and <c>recent.i</c> (buttons labelled
    /// with the swatch's name or its hex text, there only while there are swatches); they take a press, which picks.</item>
    /// </list>
    /// </summary>
    public sealed class ColorModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: colour, the live colour as RGBA(...); set #rrggbb, #rrggbbaa or r,g,b[,a] (also as several arguments; no
        // alpha keeps the colour's), channel name value (one channel from 0 to 1) ----

        string IAgentControl.Kind(CommitTarget target) => "colour";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "colour";
            into.Label = Label;
            // the live colour (the target's getter, not the model's last sync), written as Unity's Color writes it, which "set" takes back
            object v = target?.Read();
            into.Value = v is StyleColor sc ? ToText(sc) : AgentControl.Text(v);
            into.Actions = AgentControl.ColourActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            switch (action)
            {
                case "set":
                    // "r,g,b" given as several arguments is one text
                    string text = string.Join(",", args);
                    refusal = !TryParse(text, Value.Value.A, out _) ? "set takes #rrggbb, #rrggbbaa or r,g,b[,a] from 0 to 1" : AgentControl.Refused(SetText(text, source));
                    return true;
                case "channel":
                    if (args.Length != 2) refusal = "channel takes a name (r, g, b, a, h, s, v) and a number from 0 to 1, and nothing else";
                    else if (!TryChannel(args[0], out ColorChannel ch)) refusal = $"no channel \"{args[0]}\" (r, g, b, a, h, s, v)";
                    else if (!double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsNaN(d) || double.IsInfinity(d) || d < 0 || d > 1)
                        refusal = "channel takes a number from 0 to 1";
                    else refusal = AgentControl.Refused(SetChannel(ch, (float)d, source));
                    return true;
                default:
                    return false;
            }
        }

        readonly Action beginGroup, endGroup;
        float h, s, v;

        /// <summary>
        /// A colour picker on <paramref name="get"/> and <paramref name="set"/>, editable while <paramref name="enabled"/> holds (always
        /// when null). <paramref name="beginGroup"/> and <paramref name="endGroup"/> make a drag one commit (null: none).
        /// </summary>
        public ColorModel(Func<StyleColor> get, Action<StyleColor, ChangeSource> set, Func<bool> enabled = null, Action beginGroup = null, Action endGroup = null)
        {
            Value = new ValueModel<StyleColor>(get, set, enabled, Same.Instance);
            this.beginGroup = beginGroup;
            this.endGroup = endGroup;
            Take(Value.Shown);
            // before any subscriber of the view: it reads the hue, saturation and brightness the colour has now
            Value.ValueChanged += c =>
            {
                Take(c.New);
                if (Dragging) dragChanged = true;
                else if (c.Source == ChangeSource.Pointer) pressPicked = true;
            };
            Touch();
        }

        /// <summary>The colour, its source and its refusals.</summary>
        public ValueModel<StyleColor> Value { get; }

        /// <summary>The colour drawn, as last read.</summary>
        public StyleColor Shown => Value.Shown;

        /// <summary>The hue, 0 to 1: kept while the colour is grey or black.</summary>
        public float Hue => h;

        /// <summary>The saturation, 0 to 1.</summary>
        public float Saturation => s;

        /// <summary>The brightness (HSV's value), 0 to 1.</summary>
        public float Brightness => v;

        /// <summary>Whether the colour can be changed now (<see cref="ValueModel{T}.Enabled"/>).</summary>
        public bool Enabled => Value.Enabled;

        /// <summary>Whether the colour is read-only now (<see cref="ValueModel{T}.ReadOnly"/>).</summary>
        public bool ReadOnly => Value.ReadOnly;

        /// <summary>The source of the last set that reached the setter.</summary>
        public ChangeSource LastSource => Value.LastSource;

        /// <summary>
        /// The reason of the last set that reached the setter: Drag for a move while dragging, ItemPress for one outside a drag (a
        /// click, an agent's set), Step and ListNavigation for the keys.
        /// </summary>
        public ChangeReason LastReason => Value.LastReason;

        /// <summary>The drawn colour changed (<see cref="ValueModel{T}.ValueChanged"/>), once per move of a drag.</summary>
        public event Action<ValueChange<StyleColor>> ValueChanged
        {
            add => Value.ValueChanged += value;
            remove => Value.ValueChanged -= value;
        }

        /// <summary>Whether a drag is open.</summary>
        public bool Dragging => DragPart != ColorPart.None;

        /// <summary>The part a drag holds (<see cref="ColorPart.None"/>: no drag).</summary>
        public ColorPart DragPart { get; private set; }

        readonly string[] labels = new string[7];
        string label;

        /// <summary>What the picker is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label
        {
            get => label;
            set
            {
                label = value;
                // made here, not when read: a label is read by a binder on every change and allocates nothing
                string[] names = { "saturation and brightness", "hue", "red", "green", "blue", "alpha", "preview" };
                for (int i = 0; i < labels.Length; i++) labels[i] = value == null ? null : names[i] + " " + value;
                Touch();
            }
        }

        // ---- the colour ----

        // Unity's Color.RGBToHSV, and the rule that keeps the hue of a grey or black colour
        void Take(StyleColor c)
        {
            RgbToHsv(c, out float nh, out float ns, out float nv);
            if (ns > 0.001f && nv > 0.001f) h = nh;
            s = ns;
            v = nv;
        }

        /// <summary>The colour from its hue, saturation and brightness, opaque: Unity's <c>Color.HSVToRGB</c> (unclamped).</summary>
        public static StyleColor FromHsv(float h, float s, float v)
        {
            float r, g, b;
            if (s == 0f) r = g = b = v;
            else if (v == 0f) r = g = b = 0f;
            else
            {
                float x = h * 6f;
                int k = (int)Math.Floor(x);
                float f = x - k;
                float p = v * (1f - s);
                float q = v * (1f - s * f);
                float t = v * (1f - s * (1f - f));
                switch (k)
                {
                    case 0: r = v; g = t; b = p; break;
                    case 1: r = q; g = v; b = p; break;
                    case 2: r = p; g = v; b = t; break;
                    case 3: r = p; g = q; b = v; break;
                    case 4: r = t; g = p; b = v; break;
                    case 5: r = v; g = p; b = q; break;
                    case 6: r = v; g = t; b = p; break;
                    case -1: r = v; g = p; b = q; break;
                    default: r = g = b = 0f; break;
                }
            }
            return new StyleColor(r, g, b);
        }

        /// <summary>The hue, saturation and brightness of <paramref name="c"/>, as Unity's <c>Color.RGBToHSV</c>.</summary>
        public static void RgbToHsv(StyleColor c, out float h, out float s, out float v)
        {
            if (c.B > c.G && c.B > c.R) Hsv(4f, c.B, c.R, c.G, out h, out s, out v);
            else if (c.G > c.R) Hsv(2f, c.G, c.B, c.R, out h, out s, out v);
            else Hsv(0f, c.R, c.G, c.B, out h, out s, out v);
        }

        static void Hsv(float offset, float dominant, float one, float two, out float h, out float s, out float v)
        {
            v = dominant;
            if (v == 0f)
            {
                s = 0f;
                h = 0f;
                return;
            }
            float least = one > two ? two : one;
            float range = v - least;
            if (range != 0f)
            {
                s = range / v;
                h = offset + (one - two) / range;
            }
            else
            {
                s = 0f;
                h = offset + (one - two);
            }
            h /= 6f;
            if (h < 0f) h += 1f;
        }

        // ---- picking ----

        // the reason of a move: a pointer's while a drag is open is the drag's, the program's and an undo's their own, any other
        // maker's (a press, a key, an agent) a press's
        ChangeReason ReasonOf(ChangeSource source)
        {
            if (Dragging && source == ChangeSource.Pointer) return ChangeReason.Drag;
            if (source == ChangeSource.Program || source == ChangeSource.Undo) return ChangeReasons.Of(source);
            return ChangeReason.ItemPress;
        }

        /// <summary>
        /// The hue, saturation or brightness changed by a pick or a set that left the colour as it was (a hue picked on a grey): the
        /// colour's <see cref="ValueChanged"/> doesn't fire then, and a view draws the markers and the square again.
        /// </summary>
        public event Action HsvChanged;

        bool Push(StyleColor c, ChangeSource source, ChangeReason reason) => Value.Set(c, source, reason);

        /// <summary>
        /// A pointer on <paramref name="part"/> at (<paramref name="x"/>, <paramref name="y"/>), each 0 to 1 over the part: the square
        /// takes both, the hue bar y, a bar x. False when the colour can't be changed now.
        /// </summary>
        public bool Pick(ColorPart part, float x, float y, ChangeSource source) => Pick(part, x, y, source, ReasonOf(source));

        bool Pick(ColorPart part, float x, float y, ChangeSource source, ChangeReason reason)
        {
            switch (part)
            {
                case ColorPart.Area: return PickHsv(h, x, y, source, reason);
                case ColorPart.Hue: return PickHsv(y, s, v, source, reason);
                case ColorPart.Red: return PickRgb(ColorChannel.Red, x, source, reason);
                case ColorPart.Green: return PickRgb(ColorChannel.Green, x, source, reason);
                case ColorPart.Blue: return PickRgb(ColorChannel.Blue, x, source, reason);
                case ColorPart.Alpha: return PickRgb(ColorChannel.Alpha, x, source, reason);
                default: return false;
            }
        }

        // the picked hue, saturation and brightness are kept even when the colour comes out as it was (a grey that is picked another
        // hue); a refused pick puts them back
        bool PickHsv(float nh, float ns, float nv, ChangeSource source, ChangeReason reason)
        {
            if (float.IsNaN(nh) || float.IsNaN(ns) || float.IsNaN(nv)) return false;
            // HSVToRGB's colour is opaque: the colour's alpha stays (only the alpha bar changes it)
            StyleColor c = FromHsv(nh, ns, nv);
            c.A = Value.Value.A;
            if (!Value.CanSet(c, source)) return false;
            float oh = h, os = s, ov = v;
            int version = Value.Version;
            // set before the push: the colour's change (Take) keeps this hue when the colour comes out grey
            h = nh;
            s = ns;
            v = nv;
            bool ok = Push(c, source, reason);
            if (!ok)
            {
                h = oh;
                s = os;
                v = ov;
            }
            // a changed colour has told the view; one that came out as it was has not
            if (ok && Value.Version == version && (oh != h || os != s || ov != v)) HsvChanged?.Invoke();
            return ok;
        }

        bool PickRgb(ColorChannel channel, float x, ChangeSource source, ChangeReason reason)
        {
            if (float.IsNaN(x)) return false;
            StyleColor c = Value.Value;
            switch (channel)
            {
                case ColorChannel.Red: c.R = x; break;
                case ColorChannel.Green: c.G = x; break;
                case ColorChannel.Blue: c.B = x; break;
                default: c.A = x; break;
            }
            return Push(c, source, reason);
        }

        /// <summary>
        /// Sets one channel, 0 to 1 (a value outside is brought into it): a red, green, blue or alpha channel with the others as they
        /// are; hue, saturation or brightness with the other two as the model has them. False when it is not a number or refused.
        /// </summary>
        public bool SetChannel(ColorChannel channel, float value, ChangeSource source)
        {
            if (float.IsNaN(value)) return false;
            value = value < 0f ? 0f : value > 1f ? 1f : value;
            switch (channel)
            {
                case ColorChannel.Hue: return PickHsv(value, s, v, source, ReasonOf(source));
                case ColorChannel.Saturation: return PickHsv(h, value, v, source, ReasonOf(source));
                case ColorChannel.Brightness: return PickHsv(h, s, value, source, ReasonOf(source));
                default: return PickRgb(channel, value, source, ReasonOf(source));
            }
        }

        /// <summary>
        /// Sets the colour from text (<see cref="TryParse"/>): the colour as it is shown, a hex colour or its channels. A text with no
        /// alpha keeps the colour's alpha. False, nothing changed, when the text is not a colour or the colour is refused.
        /// </summary>
        public bool SetText(string text, ChangeSource source)
        {
            if (!TryParse(text, Value.Value.A, out StyleColor c)) return false;
            bool ok = Push(c, source, ReasonOf(source));
            if (ok && IsPlayer(source)) Remember(c);
            return ok;
        }

        /// <summary>The colour as <c>#RRGGBBAA</c> (each channel to the nearest of 255).</summary>
        public string Hex => ToHex(Shown);

        /// <summary>The colour <paramref name="c"/> as <c>#RRGGBBAA</c>.</summary>
        public static string ToHex(StyleColor c) => "#" + Hex2(c.R) + Hex2(c.G) + Hex2(c.B) + Hex2(c.A);

        static string Hex2(float x) => ((int)Math.Round(Math.Max(0f, Math.Min(1f, x)) * 255f, MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture);

        /// <summary>The colour as Unity writes a <c>Color</c>: <c>RGBA(0.100, 0.200, 0.300, 1.000)</c>.</summary>
        public static string ToText(StyleColor c) => string.Format(CultureInfo.InvariantCulture, "RGBA({0:F3}, {1:F3}, {2:F3}, {3:F3})", c.R, c.G, c.B, c.A);

        /// <summary>
        /// A colour from text: <c>#RRGGBB</c> or <c>#RRGGBBAA</c> (the <c>#</c> may be left out), channels from 0 to 1 as
        /// <c>r,g,b</c> or <c>r,g,b,a</c> (commas or spaces; within <c>RGBA(...)</c> as <see cref="ToText"/> writes them). A text with
        /// three channels or six hex digits has <paramref name="alpha"/>.
        /// </summary>
        public static bool TryParse(string text, float alpha, out StyleColor colour)
        {
            colour = default(StyleColor);
            if (text == null) return false;
            string t = text.Trim();
            if (t.StartsWith("RGBA(", StringComparison.OrdinalIgnoreCase) && t.EndsWith(")", StringComparison.Ordinal)) t = t.Substring(5, t.Length - 6).Trim();
            else
            {
                string digits = t.StartsWith("#", StringComparison.Ordinal) ? t.Substring(1) : t;
                if ((digits.Length == 6 || digits.Length == 8) && IsHex(digits))
                {
                    int n = digits.Length / 2;
                    var b = new float[4];
                    for (int i = 0; i < n; i++) b[i] = int.Parse(digits.Substring(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
                    colour = new StyleColor(b[0], b[1], b[2], n == 4 ? b[3] : alpha);
                    return true;
                }
            }
            string[] parts = t.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 && parts.Length != 4) return false;
            var f = new float[4];
            f[3] = alpha;
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i]) || float.IsNaN(f[i]) || f[i] < 0f || f[i] > 1f) return false;
            }
            colour = new StyleColor(f[0], f[1], f[2], f[3]);
            return true;
        }

        static bool IsHex(string s)
        {
            foreach (char c in s)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F')) return false;
            return true;
        }

        /// <summary>The channel named by <paramref name="name"/> (r, red, g, green, b, blue, a, alpha, h, hue, s, sat, saturation, v, value, brightness).</summary>
        public static bool TryChannel(string name, out ColorChannel channel)
        {
            channel = ColorChannel.Red;
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "r": case "red": channel = ColorChannel.Red; return true;
                case "g": case "green": channel = ColorChannel.Green; return true;
                case "b": case "blue": channel = ColorChannel.Blue; return true;
                case "a": case "alpha": channel = ColorChannel.Alpha; return true;
                case "h": case "hue": channel = ColorChannel.Hue; return true;
                case "s": case "sat": case "saturation": channel = ColorChannel.Saturation; return true;
                case "v": case "value": case "brightness": channel = ColorChannel.Brightness; return true;
                default: return false;
            }
        }

        // ---- the drag ----

        /// <summary>
        /// A drag begins on <paramref name="part"/> (the press): the moves until <see cref="EndDrag"/> are one commit, which takes in
        /// the move the press itself made. False when one is open already or <paramref name="part"/> is none.
        /// </summary>
        public bool BeginDrag(ColorPart part)
        {
            if (Dragging || part == ColorPart.None) return false;
            DragPart = part;
            // the press's own pick (a pointer's, made before this: uGUI hears the area before the handle) is part of the drag
            dragChanged = pressPicked;
            pressPicked = false;
            beginGroup?.Invoke();
            Touch();
            return true;
        }

        bool dragChanged;

        // a pointer's pick since the last Sync, outside a drag: the press that is about to begin one
        bool pressPicked;

        /// <summary>The drag ends (the release, the picker hidden). False when none was open.</summary>
        public bool EndDrag()
        {
            if (!Dragging) return false;
            DragPart = ColorPart.None;
            endGroup?.Invoke();
            // a drag that changed the colour is a pick
            if (dragChanged) Remember(Value.Value);
            dragChanged = false;
            Touch();
            return true;
        }

        // ---- presets and recent colours ----

        IReadOnlyList<StyleColor> presets;
        string[] presetLabels = new string[0];
        InputHistory history;
        string historyKey;
        int recentMax = 8, recentCount;
        string[] recentLabels = new string[0];

        /// <summary>How many presets the host gave.</summary>
        public int PresetCount => presets != null ? presets.Count : 0;

        /// <summary>The preset at <paramref name="i"/>.</summary>
        public StyleColor PresetAt(int i) => presets[i];

        /// <summary>
        /// Hands in the swatches (null or empty: none). <paramref name="names"/> label them (null, or a null name: the colour's hex
        /// text). The list is read here, for its labels, and when a preset is picked: hand it in again after changing it.
        /// </summary>
        public void SetPresets(IReadOnlyList<StyleColor> colours, IReadOnlyList<string> names = null)
        {
            presets = colours;
            // null hands in nothing: it does not turn the swatch slots on (a recent history may have, or no one has)
            if (colours != null) swatchSlots = true;
            int n = PresetCount;
            presetLabels = new string[n];
            for (int i = 0; i < n; i++) presetLabels[i] = names != null && i < names.Count && names[i] != null ? names[i] : ToHex(colours[i]);
            clock.Bump();
        }

        /// <summary>
        /// Sets the colour to preset <paramref name="i"/>, whole (alpha included), as one commit with the reason
        /// <see cref="ChangeReason.ItemPress"/>, and remembers it. False when there is no such preset or the colour refuses it.
        /// </summary>
        public bool PickPreset(int i, ChangeSource source) => i >= 0 && i < PresetCount && PickSwatch(presets[i], source);

        /// <summary>
        /// Keeps the colours the player picked in <paramref name="history"/> under <paramref name="key"/> (null history: none) and
        /// shows at most <paramref name="max"/> of them, the newest first. The host owns the history and may share the key.
        /// </summary>
        public void SetRecent(InputHistory history, string key, int max = 8)
        {
            if (this.history != null) this.history.Changed -= RecentChanged;
            this.history = history;
            if (history != null) swatchSlots = true;
            historyKey = key;
            recentMax = Math.Max(1, max);
            if (history != null) history.Changed += RecentChanged;
            RecentChanged();
        }

        void RecentChanged()
        {
            IReadOnlyList<string> v = history != null ? history.Values(historyKey) : null;
            int n = v != null ? Math.Min(v.Count, recentMax) : 0;
            recentLabels = new string[n];
            for (int i = 0; i < n; i++) recentLabels[i] = v[i];
            recentCount = n;
            clock.Bump();
        }

        /// <summary>How many recent colours there are to show.</summary>
        public int RecentCount => recentCount;

        /// <summary>The recent colour at <paramref name="i"/> (0: the newest); false when there is none or its text is no colour.</summary>
        public bool TryRecent(int i, out StyleColor colour)
        {
            colour = default(StyleColor);
            return i >= 0 && i < recentCount && TryParse(recentLabels[i], 1f, out colour);
        }

        /// <summary>Sets the colour to recent colour <paramref name="i"/>, as <see cref="PickPreset"/> does. False when there is none.</summary>
        public bool PickRecent(int i, ChangeSource source) => TryRecent(i, out StyleColor c) && PickSwatch(c, source);

        bool PickSwatch(StyleColor c, ChangeSource source)
        {
            bool ok = Push(c, source, ChangeReason.ItemPress);
            if (ok && IsPlayer(source)) Remember(c);
            return ok;
        }

        // only the player's pick is a recent colour, as InputHistory records only a player's finished edit
        static bool IsPlayer(ChangeSource source) => source != ChangeSource.Undo && ChangeSources.Actor(source) == ChangeActor.User;

        // the colour as a pick of the player's: first in the host's history
        void Remember(StyleColor c)
        {
            if (history == null || string.IsNullOrEmpty(historyKey)) return;
            history.Record(historyKey, ToHex(c));
        }

        /// <summary>Pulls the colour once a frame. True when the drawn colour changed.</summary>
        public bool Sync()
        {
            // a frame has passed: a pick made before it is no part of a press that begins a drag now
            pressPicked = false;
            bool changed = Value.Sync();
            Touch();
            return changed;
        }

        // the tolerance of Unity's Color ==
        sealed class Same : IEqualityComparer<StyleColor>
        {
            public static readonly Same Instance = new Same();

            public bool Equals(StyleColor a, StyleColor b)
            {
                float r = a.R - b.R, g = a.G - b.G, bl = a.B - b.B, al = a.A - b.A;
                return r * r + g * g + bl * bl + al * al < 9.99999944E-11f;
            }

            public int GetHashCode(StyleColor c) => c.GetHashCode();
        }

        // ---- part props: the picker, its square, hue bar, swatch and four bars ----

        /// <summary>The slot of the square.</summary>
        public const int AreaSlot = 1;

        /// <summary>The slot of the hue bar.</summary>
        public const int HueSlot = 2;

        /// <summary>The slot of the swatch.</summary>
        public const int SwatchSlot = 3;

        /// <summary>The slot of the four bars (red, green, blue, alpha).</summary>
        public const int BarSlot = 4;

        static readonly string[] BarNames = { "red", "green", "blue", "alpha" };

        static readonly PartSlot[] Slots =
        {
            new PartSlot("picker", PartRole.Group),
            new PartSlot("area", PartRole.Slider),
            new PartSlot("hue", PartRole.Slider),
            new PartSlot("swatch", PartRole.Figure),
            new PartSlot("bar", PartRole.Slider, true, nameOf: i => BarNames[i]),
            new PartSlot("preset", PartRole.Button, true, style: StyleParts.Swatch),
            new PartSlot("recent", PartRole.Button, true, style: StyleParts.Swatch)
        };

        /// <summary>The slot of the presets' buttons (none until <see cref="SetPresets"/>).</summary>
        public const int PresetSlot = 5;

        /// <summary>The slot of the recent colours' buttons (none until <see cref="SetRecent"/> has a colour).</summary>
        public const int RecentSlot = 6;

        readonly PartsClock clock = new PartsClock();

        void Touch() => clock.Touch(PartsClock.Mix(PartsClock.Mix((int)DragPart, Value.Enabled ? 1 : 0), Value.ReadOnly ? 1 : 0));

        /// <summary>Moves when a drag opens or closes, or the colour is enabled or read-only.</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>
        /// Five: the picker, the square, the hue bar, the swatch, the bars; seven once the host has handed in presets or a history of
        /// recent colours (<see cref="PresetSlot"/>, <see cref="RecentSlot"/>, each with no part while it has no swatch).
        /// </summary>
        public int SlotCount => swatchSlots ? Slots.Length : PresetSlot;

        bool swatchSlots;

        /// <summary>The slot's description.</summary>
        public PartSlot Slot(int slot) => Slots[slot];

        /// <summary>One part for each of the first slots, four bars, and a button for each preset and each recent colour.</summary>
        public int ItemCount(int slot) => slot == BarSlot ? 4 : slot == PresetSlot ? PresetCount : slot == RecentSlot ? recentCount : 1;

        static ColorPart PartOf(int slot, int item) => slot == AreaSlot ? ColorPart.Area : slot == HueSlot ? ColorPart.Hue : slot == BarSlot ? (ColorPart)(3 + item) : ColorPart.None;

        /// <summary>The held part is Grabbed; every part is Disabled and ReadOnly as the colour is.</summary>
        public PartFlags Flags(int slot, int item)
        {
            ColorPart part = PartOf(slot, item);
            return PartProps.If(part != ColorPart.None && part == DragPart, PartFlags.Grabbed) | PartProps.If(!Value.Enabled, PartFlags.Disabled)
                | PartProps.If(Value.ReadOnly, PartFlags.ReadOnly);
        }

        /// <summary>The picker's label, and the part's name before it.</summary>
        public string LabelOf(int slot, int item)
        {
            switch (slot)
            {
                case 0: return label;
                case AreaSlot: return labels[0];
                case HueSlot: return labels[1];
                case SwatchSlot: return labels[6];
                case PresetSlot: return presetLabels[item];
                case RecentSlot: return recentLabels[item];
                default: return labels[2 + item];
            }
        }

        /// <summary>A preset's or a recent colour's button picks it; the other parts have no click of their own (a pointer on them is <see cref="Pick"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) =>
            slot == PresetSlot ? PickPreset(item, source) : slot == RecentSlot && PickRecent(item, source);

        /// <summary>No part reacts to the pointer's hover.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A key on the square (all four arrows), the hue bar or a bar: see the class's keys. True when handled.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => Key(PartOf(slot, item), key, source);

        /// <summary>
        /// A key on <paramref name="part"/>: a hundredth, ten with the page keys, an end with Home and End. True when handled; false for
        /// another key, and for every key while the colour is disabled or read-only.
        /// </summary>
        public bool Key(ColorPart part, PartKey key, ChangeSource source)
        {
            if (part == ColorPart.None || !Value.Enabled || Value.ReadOnly) return false;
            float unit = 0.01f;
            int sign;
            ChangeReason reason = ChangeReason.Step;
            float jump = 0;
            bool end = false;
            switch (key)
            {
                case PartKey.Left: case PartKey.Down: sign = -1; break;
                case PartKey.Right: case PartKey.Up: sign = 1; break;
                case PartKey.PageDown: sign = -1; unit *= 10; break;
                case PartKey.PageUp: sign = 1; unit *= 10; break;
                case PartKey.Home: sign = 0; end = true; jump = 0; reason = ChangeReason.ListNavigation; break;
                case PartKey.End: sign = 0; end = true; jump = 1; reason = ChangeReason.ListNavigation; break;
                default: return false;
            }
            float d = sign * unit;
            // the square: left and right move saturation, up and down brightness
            if (part == ColorPart.Area)
            {
                bool vertical = key == PartKey.Up || key == PartKey.Down || key == PartKey.PageUp || key == PartKey.PageDown;
                float ns = s, nv = v;
                if (end) ns = nv = jump;
                else if (vertical) nv = Clamp(v + d);
                else ns = Clamp(s + d);
                PickHsv(h, ns, nv, source, reason);
                return true;
            }
            float at = part == ColorPart.Hue ? h : Channel(part);
            float to = end ? jump : Clamp(at + d);
            if (part == ColorPart.Hue) PickHsv(to, s, v, source, reason);
            else PickRgb(ChannelOf(part), to, source, reason);
            return true;
        }

        float Channel(ColorPart part)
        {
            StyleColor c = Value.Value;
            switch (part)
            {
                case ColorPart.Red: return c.R;
                case ColorPart.Green: return c.G;
                case ColorPart.Blue: return c.B;
                default: return c.A;
            }
        }

        static ColorChannel ChannelOf(ColorPart part) => part == ColorPart.Red ? ColorChannel.Red : part == ColorPart.Green ? ColorChannel.Green : part == ColorPart.Blue ? ColorChannel.Blue : ColorChannel.Alpha;

        static float Clamp(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        /// <summary>The parts (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);
    }
}
