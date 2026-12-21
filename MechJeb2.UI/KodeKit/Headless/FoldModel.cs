#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// One folding section (an accordion item), without Unity: whether it is open, which a click on its header turns over, and the part
    /// props of its header and its panel. KodeKit's <c>Section</c> and <c>Group</c> draw it.
    /// <list type="bullet">
    /// <item>The section starts as its <see cref="Disclosure{TKey}"/> remembers it (the session's memory of folded and opened
    /// sections, by key), or as the default it was made with when its key was never opened or closed. The state is then the model's own:
    /// a second window of the same key keeps its own until it is rebuilt.</item>
    /// <item><see cref="Set"/>, <see cref="Toggle"/>, <see cref="Open"/> and <see cref="Close"/> change it, record it under the key in the
    /// disclosure (the key is then decided, so a later window starts as left) and raise <see cref="Changed"/> with their source; a change
    /// to the state it has does nothing and returns false. The disclosure itself raises its own <see cref="Disclosure{TKey}.Changed"/> and
    /// notes the source only when its open set changed: the first close of a never-touched default-open key leaves the set as it was.</item>
    /// <item>The view follows <see cref="Changed"/> (it shows or hides the panel and turns the chevron); it never reads its own
    /// objects to learn whether the section is open.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the header, a button that is Expanded while open and whose press toggles, and the
    /// panel, a region that is there only while open.</item>
    /// </list>
    /// </summary>
    public sealed class FoldModel : IPartProps, IAgentControl, IAgentNode
    {
        // ---- the agent bridge: a folding header (disclosure), its node's title as the label, open or closed as the value; expand,
        // collapse, toggle ----

        string IAgentControl.Kind(CommitTarget target) => "disclosure";

        string IAgentNode.ShownText => null;

        bool? IAgentNode.Open => open;

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "disclosure";
            into.Value = IsOpen ? "open" : "closed";
            into.Actions = AgentControl.FoldActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action == "toggle" || action == "expand" && !IsOpen || action == "collapse" && IsOpen) Toggle(source);
            else if (action != "expand" && action != "collapse") refusal = "a header takes expand, collapse or toggle";
            return true;
        }

        readonly Disclosure<string> folds;
        readonly string key;
        bool open;

        /// <param name="folds">The session's memory of the sections' state (shared by the sections of every window).</param>
        /// <param name="key">What the section is remembered under.</param>
        /// <param name="defaultOpen">Its state when the key was never opened or closed.</param>
        public FoldModel(Disclosure<string> folds, string key, bool defaultOpen)
        {
            this.folds = folds ?? throw new ArgumentNullException(nameof(folds));
            this.key = key ?? throw new ArgumentNullException(nameof(key));
            open = folds.IsOpen(key, defaultOpen);
        }

        /// <summary>The key the state is remembered under.</summary>
        public string SectionKey => key;

        /// <summary>
        /// What the section is called (its header's text as shown), for <see cref="IDescribeParts"/>: the view sets it again after a
        /// language switch. A new text moves <see cref="PartsVersion"/>.
        /// </summary>
        public string Label
        {
            get => label;
            set
            {
                if (string.Equals(label, value, StringComparison.Ordinal)) return;
                label = value;
                clock.Bump();
            }
        }

        string label;

        /// <summary>Whether the section is open now.</summary>
        public bool IsOpen => open;

        /// <summary>The source of the last change.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The section opened or closed (the new state, the source).</summary>
        public event Action<bool, ChangeSource> Changed;

        /// <summary>Opens or closes the section; false (nothing changes) when it is in that state already.</summary>
        public bool Set(bool isOpen, ChangeSource source)
        {
            if (isOpen == open) return false;
            open = isOpen;
            LastSource = source;
            folds.Set(key, isOpen, source);
            clock.Bump();
            Changed?.Invoke(isOpen, source);
            return true;
        }

        /// <summary>Opens the section; false (nothing changes) when it is open already.</summary>
        public bool Open(ChangeSource source) => Set(true, source);

        /// <summary>Closes the section; false (nothing changes) when it is closed already.</summary>
        public bool Close(ChangeSource source) => Set(false, source);

        /// <summary>Opens a closed section or closes an open one (a click on the header).</summary>
        public bool Toggle(ChangeSource source) => Set(!open, source);

        /// <summary>The header and the panel (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the header (slot 0) and the panel (slot 1) ----

        /// <summary>The slot of the panel.</summary>
        public const int PanelSlot = 1;

        /// <summary>The slot of the header.</summary>
        public const int HeaderSlot = 0;

        static readonly PartSlot[] Slots = { new PartSlot("header", PartRole.Button, style: StyleParts.FoldHeader), new PartSlot("panel", PartRole.Region) };
        readonly PartsClock clock = new PartsClock();

        /// <summary>Moves at every change of the open state.</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Two: the header and the panel.</summary>
        public int SlotCount => Slots.Length;

        /// <summary>Slot 0 is the header, <see cref="PanelSlot"/> the panel.</summary>
        public PartSlot Slot(int slot) => Slots[slot];

        /// <summary>The header is always there; the panel only while the section is open.</summary>
        public int ItemCount(int slot) => slot == 0 || slot == PanelSlot && open ? 1 : 0;

        /// <summary>The header is Expanded while the section is open.</summary>
        public PartFlags Flags(int slot, int item) => slot == 0 ? PartProps.If(open, PartFlags.Expanded) : PartFlags.None;

        /// <summary>The section's title, for the header and the panel.</summary>
        public string LabelOf(int slot, int item) => Label;

        /// <summary>A click on the header turns the section over (<see cref="Toggle"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == 0 && item == 0 && Toggle(source);

        /// <summary>A header has no hover behaviour: false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A header takes no key (it is not focusable): false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }

    /// <summary>
    /// The rule that a panel's contents are made the first time it is shown, once, and not before (a window with many alternative panels
    /// builds only the one in view when it opens).
    /// <list type="bullet">
    /// <item><see cref="Take"/> says whether the contents are to be made now: true once, the first time it is called while the panel is
    /// shown; false while it is hidden, and false after.</item>
    /// <item><see cref="Built"/> tells whether they were made.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the build-on-first-show rule of a lazy panel or section (the panel's own model describes the parts)")]
    public sealed class LazyBuild
    {
        /// <summary>Whether the contents were made.</summary>
        public bool Built { get; private set; }

        /// <summary>True when the panel is <paramref name="shown"/> and its contents were not made yet; marks them made.</summary>
        public bool Take(bool shown)
        {
            if (Built || !shown) return false;
            Built = true;
            return true;
        }
    }
}
