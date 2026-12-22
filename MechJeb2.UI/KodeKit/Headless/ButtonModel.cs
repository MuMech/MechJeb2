#nullable disable
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// The timing of a press flash (KodeKit's <c>ClickFlash</c>), without Unity: a highlight that fades back over <see cref="Duration"/>.
    /// <list type="bullet">
    /// <item><see cref="Begin"/> starts it (or starts it again: a re-trigger restarts the time) and says whether it was idle, so the
    /// view keeps the colour it captured when the first flash began.</item>
    /// <item><see cref="Step"/> gives the weight of the base colour (the eased time, 0 up to 1 excluded), or -1 once the time is
    /// over, which also ends the flash. Time is in seconds as <c>float</c>, as the view reads it.</item>
    /// <item>Nothing here allocates.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the flash timing of a button's press")]
    public sealed class PressFlash
    {
        /// <summary>How long a flash lasts, in seconds.</summary>
        public const float Duration = 0.35f;

        float start = -1;

        /// <summary>Whether a flash is running.</summary>
        public bool Active => start >= 0;

        /// <summary>Starts a flash at <paramref name="now"/>; true when none was running.</summary>
        public bool Begin(float now)
        {
            bool idle = start < 0;
            start = now;
            return idle;
        }

        /// <summary>The weight of the base colour at <paramref name="now"/> (0 to below 1), or -1 when the flash is over (it then ends).</summary>
        public float Step(float now)
        {
            float t = (now - start) / Duration;
            if (t >= 1)
            {
                start = -1;
                return -1;
            }
            return t * t;
        }

        /// <summary>Ends the flash at once (the object was disabled).</summary>
        public void End() => start = -1;
    }

    /// <summary>
    /// The hold-to-repeat rule of a button (KodeKit's <c>RepeatTrigger</c>, GUILayout.RepeatButton's parity), without Unity.
    /// <list type="bullet">
    /// <item><see cref="Begin"/> (the left press) ends a hold already running, opens the hold's commit group, schedules the first repeat
    /// <see cref="Interval"/> after <c>now</c> and runs the action at once, in the caller's own scope: a press and a release in the
    /// same frame still count.</item>
    /// <item><see cref="Due"/> is true when a repeat is due; the view then reads whether the button can still be used and calls
    /// <see cref="Repeat"/>, which runs the action under the press's source and schedules the next one <see cref="Interval"/> after
    /// <c>now</c> (not after the last due time: a repeat comes at most once a frame), or <see cref="Release"/>s a button that turned off.</item>
    /// <item><see cref="Release"/> (button up, pointer exit, disable) ends the hold and its commit group.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the hold-repeat timer of a button")]
    public sealed class HoldRepeat
    {
        /// <summary>Seconds between the repeats (and before the first).</summary>
        public const float Interval = 0.2f;

        readonly Action action;
        float next;

        /// <param name="action">What a press and every repeat do.</param>
        public HoldRepeat(Action action) => this.action = action;

        /// <summary>When set, a hold is one commit on this target (its first action and every repeat).</summary>
        public CommitTarget Group { get; set; }

        /// <summary>Whether a hold is running.</summary>
        public bool Held { get; private set; }

        /// <summary>The source of the press: the repeats keep it, so a hold stays one commit.</summary>
        public ChangeSource Source { get; private set; }

        /// <summary>How many times the action ran in the current or last hold (the press counts).</summary>
        public int Runs { get; private set; }

        /// <summary>The hold began or ended.</summary>
        public event Action Changed;

        /// <summary>Starts a hold at <paramref name="now"/> from a press of <paramref name="source"/> and runs the action once.</summary>
        public void Begin(float now, ChangeSource source)
        {
            Release();
            Held = true;
            Source = source;
            Runs = 0;
            Group?.BeginGroup();
            next = now + Interval;
            Changed?.Invoke();
            Runs++;
            action?.Invoke();
        }

        /// <summary>Whether a repeat is due at <paramref name="now"/> (false at once when nothing is held).</summary>
        public bool Due(float now) => Held && now >= next;

        /// <summary>Runs a due repeat under the press's source, or ends the hold when the button can't be used (<paramref name="usable"/> false).</summary>
        public void Repeat(float now, bool usable)
        {
            if (!usable)
            {
                Release();
                return;
            }
            next = now + Interval;
            Runs++;
            using (CommitPath.As(Source))
                action?.Invoke();
        }

        /// <summary>Ends the hold (nothing when none runs).</summary>
        public void Release()
        {
            if (!Held) return;
            Held = false;
            Group?.EndGroup();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// A button (KodeKit's <c>Button</c>, <c>IconButton</c>, <c>HeaderButton</c>, <c>RepeatButton</c> and <c>ListRow</c>), without Unity:
    /// what a click does, whether a hold repeats it, and a list row's selected state.
    /// <list type="bullet">
    /// <item><see cref="Activate"/> is the click the control already accepted (uGUI's onClick): it raises <see cref="Pressed"/> (the view
    /// reports the press, with its source), then runs the action. <see cref="Press"/> is the same as a part's intent, run under the
    /// press's source (<see cref="CommitPath.As"/>, so what the action commits reports it), and does nothing while the button is
    /// disabled.</item>
    /// <item>A repeat button has a <see cref="Hold"/> (<see cref="HoldRepeat"/>): its part is <see cref="PartFlags.Pressed"/> while held.
    /// Its <see cref="Press"/> is one press and release of the hold: the hold's action runs once, in the hold's commit group.</item>
    /// <item>A list row is <see cref="Selected"/> through <see cref="SetSelected"/>, which changes nothing and says false when the row
    /// is in that state; <see cref="SelectedChanged"/> is what the view draws (the bar, the row's On).</item>
    /// <item>Its one part (<see cref="IPartProps"/>) is a <see cref="PartRole.Button"/>: On while selected, Pressed while held, Disabled
    /// as the owner's enabled function says (asked when the parts are read, never every frame: a change of it moves no
    /// <see cref="PartsVersion"/>, so a binder that paints Disabled reads it itself). It has <see cref="LastSource"/> and
    /// <see cref="Enabled"/>, no value.</item>
    /// <item>Its <see cref="Label"/> (the control's and the part's) is the text shown now when the label function gives one, else the
    /// label set (a row or an icon button with no text), else null.</item>
    /// <item>Hold to confirm (opt-in: <see cref="HoldToConfirm"/>, off by default; every rule above is unchanged without it). A press
    /// starts a hold (<see cref="BeginHold"/>), <see cref="Progress"/> (0 to 1) follows <see cref="HoldSeconds"/> as the host hands
    /// the time in through <see cref="Tick"/>, and the action runs once when it reaches 1 (<see cref="Pressed"/> is raised then, with
    /// the press's source, and the commit's reason is <see cref="ChangeReason.ItemPress"/>). A release before then
    /// (<see cref="CancelHold"/>), the button turning disabled, or <see cref="HoldToConfirm"/> turned off ends the hold with no
    /// action. Pointer only: a click (<see cref="Activate"/>), the part's <see cref="Press"/> and every key do nothing, so no key
    /// (Enter in a scope included) can skip the hold, and no shortcut is bound to it; the one exception is the agent bridge
    /// (<see cref="ChangeSource.Agent"/>), which has no confirmation gates: its press runs the action at once. While not held, <see cref="Tick"/> does nothing
    /// and allocates nothing. Its parts gain <c>hold</c> (a meter, there only with the option on).</item>
    /// <item>Pending (opt-in: <see cref="Pending"/>, a delegate the host sets; null by default, and every rule above is unchanged
    /// without it): while it says true the button is <see cref="IsPending"/>: <see cref="Activate"/>, <see cref="Press"/> and
    /// <see cref="BeginHold"/> are refused from every source (the agent's press too: the action is already running), a hold that runs ends with no action (also at its end), and the part reads
    /// <see cref="PartFlags.Busy"/> beside its other flags. It composes with <see cref="HoldToConfirm"/> and a repeat <see cref="Hold"/>: the model's own
    /// press of a repeat button is refused, and the pointer's hold (the view's <c>RepeatTrigger</c>, which does not go through the
    /// model) is refused by the view the same way: its <c>Refuse</c> is <see cref="IsPending"/>, so no hold starts and one that runs
    /// ends at its next repeat. Like Disabled it is read live, never kept: a change of it moves no <see cref="PartsVersion"/>.</item>
    /// </list>
    /// </summary>
    public sealed class ButtonModel : IPartProps, IAgentControl, IAgentNode
    {
        // ---- the agent bridge: a button, its text as the label (none: the caller finds one); busy while pending; press (its action,
        // as a click runs it) ----

        string IAgentControl.Kind(CommitTarget target) => "button";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "button";
            into.Label = AgentControl.Clean(Text);
            into.Enabled = Enabled;
            into.Busy = IsPending;
            into.Actions = AgentControl.PressActions;
        }

        string IAgentNode.ShownText => Text;

        bool? IAgentNode.Open => null;

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action != "press") refusal = "a button takes press";
            // a repeat button's action is its hold's: a press is one short hold
            else if (hold != null) refusal = AgentControl.Refused(Press(0, 0, source));
            else Activate(source);
            return true;
        }

        readonly Action action;
        readonly Func<bool> enabled;
        readonly Func<string> text;
        HoldRepeat hold;
        bool selected;

        /// <param name="action">What a click does (may be null: a repeat button's click does nothing).</param>
        /// <param name="enabled">Whether the control can be used now (null: always).</param>
        /// <param name="text">The label as shown now (null, or a null or empty text: the label set on <see cref="Label"/>).</param>
        public ButtonModel(Action action, Func<bool> enabled = null, Func<string> text = null)
        {
            this.action = action;
            this.enabled = enabled;
            this.text = text;
        }

        /// <summary>
        /// What the button is called, for <see cref="IDescribeParts"/>: the label function's text when it gives one, else the label set
        /// here (the name of a button with no text), else null. Setting it sets that second label.
        /// </summary>
        public string Label
        {
            get
            {
                string shown = text?.Invoke();
                return string.IsNullOrEmpty(shown) ? label : shown;
            }
            set => label = value;
        }

        string label;

        /// <summary>The text the button shows now (the label function's; null: none), without <see cref="Label"/>'s fallback.</summary>
        public string Text => text?.Invoke();

        /// <summary>Whether the button can be used now.</summary>
        public bool Enabled => enabled == null || enabled();

        /// <summary>The source of the last press.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The hold-repeat of a repeat button; null for the others.</summary>
        public HoldRepeat Hold => hold;

        /// <summary>
        /// Whether the button's action is under way (the host's): while it says true presses are refused and the part is Busy. Null
        /// (the default): never pending.
        /// </summary>
        public Func<bool> Pending { get; set; }

        /// <summary>Whether <see cref="Pending"/> says the action is under way now.</summary>
        public bool IsPending => Pending != null && Pending();

        /// <summary>Whether the row is selected (a list row).</summary>
        public bool Selected => selected;

        /// <summary>A click was accepted, before its action runs (the source).</summary>
        public event Action<ChangeSource> Pressed;

        /// <summary>The selected state changed (the new state).</summary>
        public event Action<bool> SelectedChanged;

        /// <summary>Makes the button repeat while held: <paramref name="hold"/> is its timer (its Held shows as Pressed).</summary>
        public void AttachHold(HoldRepeat hold)
        {
            this.hold = hold ?? throw new ArgumentNullException(nameof(hold));
            hold.Changed += clock.Bump;
        }

        /// <summary>
        /// A click the control accepted: raises <see cref="Pressed"/>, then runs the action. Nothing with <see cref="HoldToConfirm"/> on:
        /// a click is no hold.
        /// </summary>
        public void Activate(ChangeSource source)
        {
            if (IsPending || holdToConfirm && source != ChangeSource.Agent) return;
            LastSource = source;
            Pressed?.Invoke(source);
            action?.Invoke();
        }

        // ---- hold to confirm ----

        bool holdToConfirm, holding;
        float holdSeconds = 1f, progress;
        double holdStart, held, lastTick;
        double maxTickStep = double.PositiveInfinity;

        /// <summary>
        /// The most held time one <see cref="Tick"/> counts, in seconds (infinite by default: the time since the press). With a cap, a
        /// long frame (a scene hitch) in which the release also lands can't complete the hold, unless the hold was within the cap of its
        /// end: KodeKit's hold button sets a quarter of the hold, 0.25 s at most. A host that draws a hold of its own sets it too.
        /// </summary>
        public double MaxTickStep
        {
            get => maxTickStep;
            set => maxTickStep = value > 0 ? value : double.PositiveInfinity;
        }
        ChangeSource holdSource;

        /// <summary>Whether the button needs a hold (<see cref="BeginHold"/>, <see cref="Tick"/>) instead of a click. Turning it off ends a hold.</summary>
        public bool HoldToConfirm
        {
            get => holdToConfirm;
            set
            {
                if (value == holdToConfirm) return;
                if (!value) CancelHold();
                holdToConfirm = value;
                clock.Bump();
            }
        }

        /// <summary>Seconds the press must be held (at least 0.05; 1 by default).</summary>
        public float HoldSeconds
        {
            get => holdSeconds;
            set => holdSeconds = value < 0.05f ? 0.05f : value;
        }

        /// <summary>Whether a hold is running.</summary>
        public bool Holding => holding;

        /// <summary>How far the hold has come, 0 to 1 (as of the last <see cref="Tick"/>; 0 when not held).</summary>
        public float Progress => progress;

        /// <summary>
        /// A press at <paramref name="now"/> (seconds, any steady clock): starts the hold. False when the button needs no hold, is
        /// disabled, or is held already.
        /// </summary>
        public bool BeginHold(double now, ChangeSource source)
        {
            if (!holdToConfirm || holding || !Enabled || IsPending) return false;
            holding = true;
            holdStart = lastTick = now;
            held = 0;
            holdSource = source;
            progress = 0;
            clock.Bump();
            return true;
        }

        /// <summary>
        /// The time is <paramref name="now"/>: moves <see cref="Progress"/> and, once it reaches 1, ends the hold and runs the action
        /// once (under the press's source). True when the action ran. Nothing, and no allocation, while not held.
        /// </summary>
        public bool Tick(double now)
        {
            if (!holding) return false;
            if (!Enabled || IsPending)
            {
                CancelHold();
                return false;
            }
            if (double.IsPositiveInfinity(maxTickStep)) held = now - holdStart;
            else
            {
                // one tick counts at most maxTickStep of held time, and no time going back
                double step = now - lastTick;
                held += step < 0 ? 0 : step > maxTickStep ? maxTickStep : step;
            }
            lastTick = now;
            double done = held / holdSeconds;
            if (done < 1)
            {
                progress = done > 0 ? (float)done : 0;
                return false;
            }
            holding = false;
            progress = 0;
            clock.Bump();
            LastSource = holdSource;
            using (CommitPath.As(holdSource))
            using (CommitPath.Because(ChangeReason.ItemPress))
            {
                Pressed?.Invoke(holdSource);
                action?.Invoke();
            }
            return true;
        }

        /// <summary>The release (or the pointer leaving, the button hidden): ends a hold with no action. True when one was running.</summary>
        public bool CancelHold()
        {
            if (!holding) return false;
            holding = false;
            progress = 0;
            clock.Bump();
            return true;
        }

        /// <summary>Marks the row selected or not; false (nothing changes) when it is in that state.</summary>
        public bool SetSelected(bool value)
        {
            if (value == selected) return false;
            selected = value;
            clock.Bump();
            SelectedChanged?.Invoke(value);
            return true;
        }

        /// <summary>The button's one part (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props ----

        /// <summary>The slot of the hold's progress (one part while <see cref="HoldToConfirm"/> is on).</summary>
        public const int HoldSlot = 1;

        static readonly PartSlot[] Slots = { new PartSlot("button", PartRole.Button, style: StyleParts.Button), new PartSlot("hold", PartRole.Meter, style: StyleParts.HoldFill) };
        readonly PartsClock clock = new PartsClock();

        /// <summary>Moves when the selected state or a hold changes.</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Two: the button, and the hold's progress.</summary>
        public int SlotCount => 2;

        /// <summary>The button, or the hold's progress.</summary>
        public PartSlot Slot(int slot) => slot == 0 ? PartSlot.Restyled(ref styledButton, Slots[0], Style) : Slots[slot];

        PartSlot styledButton;

        /// <summary>
        /// The style part the button is painted with (its slot's <see cref="PartSlot.Style"/>): <see cref="StyleParts.Button"/> (the
        /// default, a role refining it), or the view's own (a list row: <see cref="StyleParts.ListRow"/>). Set by the view that draws it.
        /// </summary>
        public string Style { get; set; } = StyleParts.Button;

        /// <summary>One for the button; the hold's progress is there only while <see cref="HoldToConfirm"/> is on.</summary>
        public int ItemCount(int slot) => slot == HoldSlot ? (holdToConfirm ? 1 : 0) : 1;

        /// <summary>On while selected, Pressed while a repeat or a confirming hold runs, Disabled while the owner says so; the hold part is On while a hold runs (the view paints its fill from that).</summary>
        public PartFlags Flags(int slot, int item) =>
            slot == HoldSlot ? PartProps.If(holding, PartFlags.On) :
            PartProps.If(selected, PartFlags.On) | PartProps.If(hold != null && hold.Held || holding, PartFlags.Pressed) | PartProps.If(!Enabled, PartFlags.Disabled) | PartProps.If(IsPending, PartFlags.Busy);

        /// <summary>The button's <see cref="Label"/>.</summary>
        public string LabelOf(int slot, int item) => Label;

        /// <summary>
        /// A click (<see cref="Activate"/>) under <paramref name="source"/> (on a button that needs a hold only the agent's runs); for a repeat button, a press and release of its hold (its
        /// action once; the hold ends even when the action throws). False, and nothing runs, while the button is disabled, needs a hold (and the source is not the agent) or its
        /// hold is running (a player holds it: the press would end that hold).
        /// </summary>
        public bool Press(int slot, int item, ChangeSource source)
        {
            if (slot != 0 || item != 0 || !Enabled || hold != null && hold.Held || holdToConfirm && source != ChangeSource.Agent || IsPending) return false;
            using (CommitPath.As(source))
            {
                if (hold == null)
                {
                    Activate(source);
                    return true;
                }
                LastSource = source;
                Pressed?.Invoke(source);
                try
                {
                    hold.Begin(0, source);
                }
                finally
                {
                    hold.Release();
                }
            }
            return true;
        }

        /// <summary>A button has no hover behaviour here (the skin's tint is the pointer's): false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A button takes no key (it is not focusable): false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
