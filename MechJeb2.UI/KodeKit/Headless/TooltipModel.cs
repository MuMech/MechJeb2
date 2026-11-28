#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// What a tooltip trigger stands for, without Unity: the text it shows (or that it shows a hover card), the key it shares a card
    /// under with other triggers, and the anchor its card opens beside. KodeKit's <c>TooltipTrigger</c> holds one.
    /// <list type="bullet">
    /// <item><see cref="HoverKey"/> is what <see cref="HoverModel"/> knows the trigger by: its <see cref="Key"/> (triggers that share a
    /// key, a table's row over its cells, share one card and moving between them keeps it), else its <see cref="Owner"/>, else the
    /// target itself.</item>
    /// <item><see cref="Anchor"/> is the host's own (the model never reads it).</item>
    /// </list>
    /// </summary>
    [NotAWidget("data: what a tooltip trigger stands for; the tooltip's own model describes the parts")]
    public sealed class TooltipTarget
    {
        /// <summary>A plain tooltip's text (a '#key' is localized by the host when shown); null or empty shows nothing.</summary>
        public Func<string> Text;

        /// <summary>
        /// The keys bound to what the target does (<see cref="ShortcutMap.HintOf(string, Func{int, string})"/>), shown as a line under a
        /// plain tooltip's text; null, or empty while the action has no key: the text alone, as before.
        /// </summary>
        public Func<string> Hint;

        /// <summary>The tooltip text with its hint line: <paramref name="text"/> alone when there is no hint, else a second line.</summary>
        public static string WithHint(string text, string hint) => string.IsNullOrEmpty(hint) || string.IsNullOrEmpty(text) ? text : text + "\n" + hint;

        /// <summary>Whether the target shows a hover card, not <see cref="Text"/> (the host sets it when it gives the card's builder).</summary>
        public bool HasCard;

        /// <summary>What the hover is on when several targets share one card; null: the target itself.</summary>
        public object Key;

        /// <summary>Where the card opens beside, in the host's own type (the model never reads it); null: the target's own box.</summary>
        public object Anchor;

        /// <summary>The host's object this target belongs to (the trigger), used as the hover key when <see cref="Key"/> is null.</summary>
        public object Owner;

        /// <summary>What <see cref="HoverModel"/> knows the target by.</summary>
        public object HoverKey => Key ?? Owner ?? this;
    }

    /// <summary>
    /// The one tooltip of a window system (the plain tooltip and the hover card, one shown at a time), without Unity: when it opens
    /// and closes, what it shows, the text that follows the pointer, the timer of a card's live values, and its parts. KodeKit's
    /// <c>Tooltips</c> draws it; where it is placed (at the pointer, beside an anchor) stays the view's.
    /// <list type="bullet">
    /// <item>The hover timing is <see cref="Timing"/> (<see cref="HoverModel"/>): <see cref="Enter"/>, <see cref="Leave"/>,
    /// <see cref="Press"/>, <see cref="Cancel"/>, <see cref="Reset"/> and <see cref="Tick"/> pass to it, record the target the pointer
    /// entered last, and raise <see cref="Changed"/> with the change the host draws (open, switch or close). A tooltip closes as the
    /// pointer leaves, a card after its close delay.</item>
    /// <item>A <see cref="Cancel"/> counts only for the target entered last or the target whose card is shown: another target of the
    /// same key may still be under the pointer.</item>
    /// <item>The host says what it drew: <see cref="TipOpened"/>/<see cref="TipHidden"/> for a plain tooltip,
    /// <see cref="CardOpened"/>/<see cref="CardClosed"/> for a card, <see cref="FollowCardOpened"/>/<see cref="CardClosed"/> for the
    /// card that follows the pointer (a graph's read-out: shown at once, not by a hover; <see cref="CardFollows"/>). A host with nothing to show calls <see cref="Decline"/> (tried
    /// again at the next tick) or <see cref="Withdraw"/> (not until the pointer enters again); neither raises <see cref="Changed"/>,
    /// the host has hidden what it showed.</item>
    /// <item><see cref="Follow"/> sets a text that shows next to the pointer at once and stays until it is cleared; hover tooltips
    /// don't open meanwhile.</item>
    /// <item>A shown card's live values are written when <see cref="LiveDue"/> says so: once an interval has passed since the last
    /// write (or <see cref="StartLive"/>).</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the trigger (always there; Expanded while a tooltip or card is open; a press on it
    /// closes the tooltip) and the tip, a <see cref="PartRole.Tooltip"/> labelled with its text, there only while open.</item>
    /// </list>
    /// </summary>
    public sealed class TooltipModel : IPartProps
    {
        /// <summary>When tooltips and cards open and close.</summary>
        public HoverModel Timing { get; } = new HoverModel();

        /// <summary>The time now in seconds (a press that comes as a part's intent reads it); the host sets it. Default: 0.</summary>
        public Func<double> Clock { get; set; } = () => 0;

        /// <summary>The target the pointer entered last (the one whose card or tooltip opens); null before the first enter.</summary>
        public TooltipTarget Entered { get; private set; }

        /// <summary>The target whose card is shown; null when none.</summary>
        public TooltipTarget CardOwner { get; private set; }

        /// <summary>A plain tooltip or a card opened, switched or closed (what the host draws).</summary>
        public event Action<HoverChange> Changed;

        // ---- hover ----

        /// <summary>
        /// The pointer enters <paramref name="target"/>: its tooltip opens after <paramref name="delay"/> seconds; for a card, it
        /// closes <paramref name="cardCloseDelay"/> after the pointer leaves.
        /// </summary>
        public HoverChange Enter(TooltipTarget target, double now, double delay, double cardCloseDelay)
        {
            if (target == null) return HoverChange.None;
            Entered = target;
            return Raise(Timing.Enter(target.HoverKey, now, delay, target.HasCard ? cardCloseDelay : 0));
        }

        /// <summary>The pointer leaves <paramref name="target"/> (another target's leave changes nothing).</summary>
        public HoverChange Leave(TooltipTarget target, double now) => target == null ? HoverChange.None : Raise(Timing.Leave(target.HoverKey, now));

        /// <summary>
        /// <paramref name="target"/> went away (disabled, destroyed) or its content went stale: its tooltip or card closes, shown or
        /// waiting. Only the target entered last, or the one whose card is shown, counts.
        /// </summary>
        public HoverChange Cancel(TooltipTarget target)
        {
            if (target == null || Entered != target && CardOwner != target) return HoverChange.None;
            return Raise(Timing.Cancel(target.HoverKey));
        }

        /// <summary>A press of a pointer button: the tooltip or card under the pointer closes, shown or waiting.</summary>
        public HoverChange Press(double now) => Raise(Timing.Press(now));

        /// <summary>The time passes: a tooltip or card whose wait is over opens, a leave whose close delay is over counts.</summary>
        public HoverChange Tick(double now) => Raise(Timing.Tick(now));

        /// <summary>Closes everything the hover holds, shown or waiting.</summary>
        public HoverChange Reset() => Raise(Timing.Reset());

        /// <summary>
        /// The host can't show what opened (the target went away between the tick and the draw, its builder threw, its card is
        /// empty): the hover forgets it, and nothing opens again until the pointer enters again. Raises nothing.
        /// </summary>
        public void Withdraw() => Timing.Cancel(Timing.Shown);

        /// <summary>The host has nothing to show now (an empty text): tried again at the next tick while the pointer stays. Raises nothing.</summary>
        public void Decline() => Timing.Decline();

        HoverChange Raise(HoverChange change)
        {
            if (change != HoverChange.None) Changed?.Invoke(change);
            return change;
        }

        // ---- what is shown ----

        /// <summary>The text of the plain tooltip shown (null: none shown).</summary>
        public string ShownText { get; private set; }

        /// <summary>Whether a plain tooltip is shown.</summary>
        public bool IsTipOpen => ShownText != null;

        /// <summary>The title of the card shown, for its part's label (null: it has none).</summary>
        public string CardLabel { get; private set; }

        /// <summary>Whether a hover card is shown.</summary>
        public bool IsCardOpen => CardOwner != null;

        /// <summary>Whether a tooltip or a card is shown.</summary>
        public bool IsOpen => ShownText != null || CardOwner != null;

        /// <summary>The host showed the plain tooltip with <paramref name="text"/> (already localized).</summary>
        public void TipOpened(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (ShownText == text) return;
            ShownText = text;
            clock.Bump();
        }

        /// <summary>The host hid the plain tooltip.</summary>
        public void TipHidden()
        {
            if (ShownText == null) return;
            ShownText = null;
            clock.Bump();
        }

        /// <summary>The host showed <paramref name="owner"/>'s hover card, titled <paramref name="title"/> (null: untitled).</summary>
        public void CardOpened(TooltipTarget owner, string title)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            CardOwner = owner;
            CardLabel = title;
            CardFollows = false;
            clock.Bump();
        }

        /// <summary>Whether the card shown is the one that follows the pointer (<see cref="FollowCardOpened"/>).</summary>
        public bool CardFollows { get; private set; }

        TooltipTarget followTarget;

        /// <summary>
        /// The host showed the card that follows the pointer for <paramref name="owner"/> (a graph's read-out), titled
        /// <paramref name="title"/> (null: untitled). <see cref="CardOwner"/> is then a target with that owner and a card, and
        /// <see cref="CardFollows"/> is true, until <see cref="CardClosed"/>.
        /// </summary>
        public void FollowCardOpened(object owner, string title)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (followTarget == null || !ReferenceEquals(followTarget.Owner, owner)) followTarget = new TooltipTarget { Owner = owner, HasCard = true };
            CardOwner = followTarget;
            CardLabel = title;
            CardFollows = true;
            clock.Bump();
        }

        /// <summary>The host closed the hover card (or the card that follows the pointer).</summary>
        public void CardClosed()
        {
            if (CardOwner == null && CardLabel == null) return;
            CardOwner = null;
            CardLabel = null;
            CardFollows = false;
            followTarget = null; // keeps no closed card's owner (a destroyed graph's read-out) alive
            clock.Bump();
        }

        // ---- the text that follows the pointer ----

        /// <summary>The text that follows the pointer (null: none).</summary>
        public string FollowText { get; private set; }

        /// <summary>
        /// Sets the text that follows the pointer, or clears it with null. True when it was cleared and the host hides the tooltip
        /// that showed it; false for a set, or for a clear of what was not set.
        /// </summary>
        public bool Follow(string text)
        {
            if (text == null && FollowText == null) return false;
            FollowText = text;
            return text == null;
        }

        // ---- a shown card's live values ----

        /// <summary>When the card's live values are next written (seconds).</summary>
        public double NextLive { get; private set; }

        /// <summary>The card's values were just written (at its open): the next write is an interval later.</summary>
        public void StartLive(double now, double interval) => NextLive = now + interval;

        /// <summary>True when the card's values are to be written at <paramref name="now"/>; it then waits an interval for the next.</summary>
        public bool LiveDue(double now, double interval)
        {
            if (now < NextLive) return false;
            NextLive = now + interval;
            return true;
        }

        // ---- parts: the trigger (slot 0) and the tip (slot 1) ----

        /// <summary>The slot of the tip.</summary>
        public const int TipSlot = 1;

        static readonly PartSlot[] Slots = { new PartSlot("trigger", PartRole.Group), new PartSlot("tip", PartRole.Tooltip) };
        readonly PartsClock clock = new PartsClock();

        /// <summary>What the tooltip is called, for its parts (<see cref="IDescribeParts"/>).</summary>
        public string Label { get; set; } = "Tooltip";

        /// <summary>Moves when the tooltip or the card opens, changes its text or closes (not when the pointer enters a target: that changes no part).</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Two: the trigger and the tip.</summary>
        public int SlotCount => Slots.Length;

        /// <summary>Slot 0 is the trigger, <see cref="TipSlot"/> the tip.</summary>
        public PartSlot Slot(int slot) => Slots[slot];

        /// <summary>The trigger is always there; the tip only while a tooltip or card is shown.</summary>
        public int ItemCount(int slot) => slot == 0 || slot == TipSlot && IsOpen ? 1 : 0;

        /// <summary>The trigger is Expanded while its tip is shown.</summary>
        public PartFlags Flags(int slot, int item) => slot == 0 ? PartProps.If(IsOpen, PartFlags.Expanded) : PartFlags.None;

        /// <summary>The tooltip's label for the trigger; the tip's text (a card: its title, else the label) for the tip.</summary>
        public string LabelOf(int slot, int item) => slot == TipSlot ? FirstText(ShownText, FirstText(CardLabel, Label)) : Label;

        static string FirstText(string a, string b) => string.IsNullOrEmpty(a) ? b : a;

        /// <summary>A press on the trigger closes the tooltip or card (<see cref="Press(double)"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == 0 && item == 0 && Press(Clock()) != HoverChange.None;

        /// <summary>A tooltip has no pointer behaviour of its own on its parts (targets enter and leave through <see cref="Enter"/> and <see cref="Leave"/>): false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A tooltip takes no key: false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;

        /// <summary>The trigger and the tip (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);
    }
}
