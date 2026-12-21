#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// Resizable panels in a row or a column, without Unity: two or more panels with a handle between each pair, as KodeKit's
    /// <c>Split</c> draws them. A handle moves the boundary between its two neighbours only, so the others keep their size.
    /// <list type="bullet">
    /// <item>The sizes are fractions of <see cref="Available"/> (the extent the view hands in with <see cref="SetExtent"/>, less the
    /// handles) that add up to 1. <see cref="Limit"/> gives each panel a least and a most size in canvas units, and whether it
    /// <c>collapsible</c>. Until an extent is known (<see cref="Available"/> is 0) nothing is clamped, collapsed or saved.</item>
    /// <item>The clamp is <see cref="ResizeModel"/>'s: of a pair, the first panel is held to at least its minimum and at most its
    /// maximum, and the second to the same, so it never goes below the least or above the most of either (a pair whose limits can't
    /// both hold takes the middle of the two). A change of <see cref="Available"/> (the window resized) clamps the panels again.</item>
    /// <item>A drag is measured from the press: <see cref="BeginDrag"/> at the press, <see cref="DragBy"/> with the pointer's whole
    /// offset since then (not the step since the last move), <see cref="EndDrag"/> at the release. The same offset gives the same
    /// sizes, so a collapse in the middle of a drag undoes itself when the pointer goes back.</item>
    /// <item>A collapsible panel dragged below half its minimum collapses (size 0); dragged back past half its minimum it opens at
    /// its minimum or more. <see cref="ToggleCollapse"/> (a double-click on the handle, Enter) collapses the first collapsible
    /// panel next to the handle, or restores the collapsed one to the size it had (at least its minimum).</item>
    /// <item>One drag is one save, at <see cref="EndDrag"/>, and only when the sizes at the end differ from those at the press (reason Drag; a drag that comes back to where it began saves nothing); a double-click, a key and
    /// <see cref="SetSize"/> are one save each. The host gives the id, a <c>load</c> and a <c>save</c> (a split is view state:
    /// it writes no commit target, and the host's save runs inside <see cref="CommitPath.Because"/> so a setting it writes carries
    /// the reason). A loaded array of the wrong length, with a negative or non-number entry or a zero sum, is ignored.</item>
    /// <item><see cref="Key"/> (model only: the handle has no keyboard scope, so in game a split is pointer-only) moves the active
    /// handle by <see cref="KeyStep"/> units on the arrows of its axis (reason Step), to its panel's least or most on Home and End
    /// (ListNavigation), collapses or restores on Enter, and Tab hands the keys to the next handle.</item>
    /// <item>Disabled, it refuses every drag, key and set.</item>
    /// </list>
    /// </summary>
    public sealed class SplitModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a split, its panels' shares as the value ("0.3,0.7"), its panels' sizes in canvas units as the items;
        // size <panel> <units> (the panel and its neighbour share what they held, clamped), collapse <handle> (a double-click's toggle) ----

        string IAgentControl.Kind(CommitTarget target) => "split";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            var fractions = new System.Text.StringBuilder();
            var sizes = new string[PanelCount];
            for (int i = 0; i < sizes.Length; i++)
            {
                if (i > 0) fractions.Append(',');
                fractions.Append(Fraction(i).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                sizes[i] = Size(i).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + (IsCollapsed(i) ? " (collapsed)" : "");
            }
            into.Kind = "split";
            into.Label = Label;
            into.Enabled = Enabled;
            into.Items = sizes;
            into.Value = fractions.ToString();
            into.Actions = AgentControl.SplitActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            const System.Globalization.NumberStyles Integer = System.Globalization.NumberStyles.Integer;
            System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
            if (action == "size")
            {
                if (args.Length < 2 || !int.TryParse(args[0], Integer, invariant, out int panel) ||
                    !float.TryParse(args[1], System.Globalization.NumberStyles.Float, invariant, out float units))
                    refusal = "size takes a panel number and a size in canvas units";
                else if (panel < 0 || panel >= PanelCount) refusal = "no panel " + args[0] + " (" + PanelCount + " panels)";
                else refusal = SetSize(panel, units, source) ? null : "refused (disabled, no change, or its extent is not known yet)";
            }
            else if (action == "collapse")
            {
                if (args.Length < 1 || !int.TryParse(args[0], Integer, invariant, out int handle) || handle < 0 || handle >= HandleCount)
                    refusal = "collapse takes a handle number (0 to " + (HandleCount - 1) + ")";
                else refusal = ToggleCollapse(handle, source) ? null : "nothing collapses or restores next to that handle";
            }
            else refusal = "a split takes size or collapse";
            return true;
        }

        readonly int count;
        readonly float[] fraction, restore, min, max;
        readonly bool[] collapsible, collapsed;
        readonly string id;
        readonly Action<string, float[], ChangeSource, ChangeReason> save;
        readonly Func<bool> enabled;
        string label;
        string[] panelLabels, handleLabels;

        // the drag now: the pair's first size when it began, and what each panel of the pair restores to if the drag collapses it
        float dragStartFirst, dragRestoreFirst, dragRestoreSecond;
        float pressFirst, pressSecond;
        bool pressCollapsedFirst, pressCollapsedSecond, loaded;
        float keyStep = 10;
        int initialPanel = -1;
        float initialUnits;

        /// <summary>
        /// A split of <paramref name="panels"/> panels (at least two) in a row (<paramref name="horizontal"/>: handles are vertical bars
        /// between panels side by side) or in a column. Every panel starts with the same share, unless <paramref name="load"/> gives
        /// the sizes saved under <paramref name="id"/>; <paramref name="save"/> is told each change a player makes.
        /// </summary>
        public SplitModel(int panels, bool horizontal, string id = null, Func<string, float[]> load = null,
            Action<string, float[], ChangeSource, ChangeReason> save = null, Func<bool> enabled = null)
        {
            count = Math.Max(2, panels);
            Horizontal = horizontal;
            this.id = id;
            this.save = save;
            this.enabled = enabled;
            fraction = new float[count];
            restore = new float[count];
            min = new float[count];
            max = new float[count];
            collapsible = new bool[count];
            collapsed = new bool[count];
            for (int i = 0; i < count; i++)
            {
                fraction[i] = 1f / count;
                max[i] = float.PositiveInfinity;
            }
            if (load != null && id != null) Adopt(load(id));
            MakeLabels();
            Touch();
        }

        /// <summary>True: the panels lie side by side and the handles are vertical bars. False: one above the other.</summary>
        public bool Horizontal { get; }

        /// <summary>How many panels there are (at least two); there is a handle between each pair.</summary>
        public int PanelCount => count;

        /// <summary>One fewer than the panels.</summary>
        public int HandleCount => count - 1;

        /// <summary>What the split is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label
        {
            get => label;
            set
            {
                label = value;
                MakeLabels();
            }
        }

        /// <summary>Whether the split can be moved now.</summary>
        public bool Enabled => enabled == null || enabled();

        /// <summary>The source of the last change of the sizes (Program until one is made).</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>Why: Drag, Step (an arrow), ListNavigation (Home, End), Enter (collapse or restore), ItemPress (a double-click, <see cref="SetSize"/>); Programmatic before any.</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>Moves with every change of a size or a collapse (the view draws when it moves).</summary>
        public int Version { get; private set; }

        /// <summary>Raised after a size or a collapse changed.</summary>
        public event Action SizesChanged;

        /// <summary>What an arrow key moves a handle by, in canvas units (default 10).</summary>
        public float KeyStep
        {
            get => keyStep;
            set => keyStep = value > 0 && !float.IsInfinity(value) ? value : 10;
        }

        /// <summary>The handle the keys act on (0 first).</summary>
        public int ActiveHandle { get; private set; }

        /// <summary>The handle held by the open drag, -1 while none is open.</summary>
        public int DraggedHandle { get; private set; } = -1;

        /// <summary>Whether a drag is open.</summary>
        public bool Dragging => DraggedHandle >= 0;

        // ---- the extent ----

        /// <summary>The length the panels share (the extent less the handles), 0 before an extent is known.</summary>
        public float Available { get; private set; }

        /// <summary>The thickness of a handle, as the view draws it.</summary>
        public float HandleThickness { get; private set; }

        /// <summary>
        /// The split's length along its axis and a handle's thickness, in canvas units (the view reads its rectangle at each sync). A
        /// new <see cref="Available"/> keeps the fractions and clamps each pair to its limits again, which is no save. No-op when
        /// nothing changed.
        /// </summary>
        public void SetExtent(float length, float handleThickness)
        {
            if (float.IsNaN(length) || float.IsNaN(handleThickness)) return;
            float t = Math.Max(0, handleThickness);
            float avail = Math.Max(0, length - t * (count - 1));
            if (avail == Available && t == HandleThickness) return;
            bool grew = Available <= 0 && avail > 0;
            Available = avail;
            HandleThickness = t;
            // with no saved sizes, the first extent gives the panel its starting size (no save: the player chose nothing)
            bool started = grew && !loaded && initialPanel >= 0 && Resize(initialPanel, initialUnits);
            if (grew) initialPanel = -1; // applied (or yielded to the saved sizes): a later extent of 0 and back is a resize, not a start
            // the first extent is where the saved sizes meet their limits, and so is a resize of the window
            bool changed = avail > 0 && Enforce() | started;
            if (changed || grew) Changed(ChangeSource.Program, ChangeReason.Programmatic, false);
            else Touch();
        }

        // ---- the panels' limits and sizes ----

        /// <summary>
        /// A panel's least and most size (canvas units) and whether it collapses. The least is at most the most; a collapsible panel
        /// collapses when it is dragged below half its least, so it needs one above 0 to be dragged shut. Returns the model.
        /// </summary>
        public SplitModel Limit(int panel, float least, float most = float.PositiveInfinity, bool collapsible = false)
        {
            if (panel < 0 || panel >= count || float.IsNaN(least) || float.IsNaN(most)) return this;
            min[panel] = Math.Max(0, least);
            max[panel] = Math.Max(min[panel], most);
            this.collapsible[panel] = collapsible;
            if (Available > 0 && Enforce()) Changed(ChangeSource.Program, ChangeReason.Programmatic, false);
            return this;
        }

        /// <summary>
        /// The size panel <paramref name="panel"/> starts at (canvas units) when no saved sizes were loaded: applied once, when the
        /// first extent is known (then forgotten: an extent that goes to 0 and comes back keeps the sizes), clamped to the limits, and never
        /// saved. Returns the model.
        /// </summary>
        public SplitModel Initial(int panel, float units)
        {
            if (panel < 0 || panel >= count || float.IsNaN(units) || units < 0) return this;
            initialPanel = panel;
            initialUnits = units;
            return this;
        }

        // every pair that isn't collapsed clamped to its limits; true when a size changed
        bool Enforce()
        {
            bool changed = false;
            for (int a = 0; a < count - 1; a++)
            {
                if (collapsed[a] || collapsed[a + 1]) continue;
                changed |= Apply(a, fraction[a] * Available, false, 0, 0);
            }
            return changed;
        }

        /// <summary>Panel <paramref name="panel"/>'s share of <see cref="Available"/>, 0 to 1; the shares add up to 1.</summary>
        public float Fraction(int panel) => panel >= 0 && panel < count ? fraction[panel] : 0;

        /// <summary>Panel <paramref name="panel"/>'s size in canvas units (0 until an extent is known).</summary>
        public float Size(int panel) => Fraction(panel) * Available;

        /// <summary>Whether the panel is collapsed (size 0 by a collapse).</summary>
        public bool IsCollapsed(int panel) => panel >= 0 && panel < count && collapsed[panel];

        /// <summary>Whether the panel collapses (<see cref="Limit"/>).</summary>
        public bool IsCollapsible(int panel) => panel >= 0 && panel < count && collapsible[panel];

        /// <summary>A panel's least size.</summary>
        public float Least(int panel) => min[panel];

        /// <summary>A panel's most size (infinity when it has none).</summary>
        public float Most(int panel) => max[panel];

        /// <summary>
        /// Sets the size of a panel: it and its next neighbour (the one before, for the last panel) share what they held, clamped to
        /// their limits (never collapsing: <see cref="ToggleCollapse"/> does that). One save, reason ItemPress. False when refused: disabled,
        /// during a drag, no such panel, no extent, a size that is not a number, or no change.
        /// </summary>
        public bool SetSize(int panel, float units, ChangeSource source)
        {
            if (!Enabled || Dragging || Available <= 0 || panel < 0 || panel >= count || float.IsNaN(units)) return false;
            return Commit(Resize(panel, units), source, ChangeReason.ItemPress);
        }

        // ---- the drag ----

        /// <summary>
        /// A drag begins on <paramref name="handle"/>: the pointer went down on it. False when one is open, the split is disabled,
        /// the handle isn't there or no extent is known yet.
        /// </summary>
        public bool BeginDrag(int handle)
        {
            if (Dragging || !Enabled || handle < 0 || handle >= count - 1 || Available <= 0) return false;
            DraggedHandle = handle;
            ActiveHandle = handle;
            dragStartFirst = Size(handle);
            dragRestoreFirst = collapsed[handle] ? RestoreSize(handle) : dragStartFirst;
            dragRestoreSecond = collapsed[handle + 1] ? RestoreSize(handle + 1) : Size(handle + 1);
            pressFirst = fraction[handle];
            pressSecond = fraction[handle + 1];
            pressCollapsedFirst = collapsed[handle];
            pressCollapsedSecond = collapsed[handle + 1];
            Touch();
            return true;
        }

        /// <summary>
        /// The pointer is <paramref name="units"/> along the axis from where it pressed (right or down is positive): the sizes that
        /// gives. The offset is the whole since the press, so the same offset always gives the same sizes. False outside a drag.
        /// Allocates nothing.
        /// </summary>
        public bool DragBy(float units)
        {
            if (!Dragging || float.IsNaN(units)) return false;
            bool changed = Apply(DraggedHandle, dragStartFirst + units, true, dragRestoreFirst, dragRestoreSecond);
            if (!changed) return true;
            Changed(ChangeSource.Pointer, ChangeReason.Drag, false);
            return true;
        }

        /// <summary>
        /// The drag ends (the release, the split hidden): one save when the sizes at the end differ from those at the press (a drag that
        /// went out and came back saves nothing). False when none was open.
        /// </summary>
        public bool EndDrag()
        {
            if (!Dragging) return false;
            int a = DraggedHandle;
            DraggedHandle = -1;
            Touch();
            bool moved = collapsed[a] != pressCollapsedFirst || collapsed[a + 1] != pressCollapsedSecond ||
                         Math.Abs(fraction[a] - pressFirst) * Available > SameSize || Math.Abs(fraction[a + 1] - pressSecond) * Available > SameSize;
            if (moved) Save(ChangeSource.Pointer, ChangeReason.Drag);
            return true;
        }

        // sizes closer than this (canvas units) are the same: the drag's float arithmetic out and back
        const float SameSize = 0.01f;

        // ---- collapse ----

        /// <summary>
        /// A double-click on <paramref name="handle"/> (or Enter): a collapsed neighbour is restored to its size before it collapsed
        /// (at least its minimum); else the first collapsible neighbour collapses (the one before the handle if both are). One save, reason
        /// ItemPress for a pointer's. False when refused: disabled, during a drag, no extent, or nothing collapses next to it.
        /// </summary>
        public bool ToggleCollapse(int handle, ChangeSource source) => ToggleCollapse(handle, source, ChangeReason.ItemPress);

        bool ToggleCollapse(int handle, ChangeSource source, ChangeReason reason)
        {
            if (!Enabled || Dragging || Available <= 0 || handle < 0 || handle >= count - 1) return false;
            int a = handle, b = handle + 1;
            ActiveHandle = handle;
            bool changed;
            // always on the handle's own pair, whatever the number of panels
            if (collapsed[a]) changed = Resize(a, a, RestoreSize(a));
            else if (collapsed[b]) changed = Resize(a, b, RestoreSize(b));
            else if (collapsible[a]) changed = Collapse(a, a);
            else if (collapsible[b]) changed = Collapse(a, b);
            else return false;
            return Commit(changed, source, reason);
        }

        // ---- the keys ----

        /// <summary>
        /// A key on the active handle: an arrow of the split's axis moves it by <see cref="KeyStep"/> (left or up shrinks the first panel),
        /// Home and End take the first panel to its least and most, Enter is <see cref="ToggleCollapse"/>, Tab hands the keys to the
        /// next handle (wrapping; refused when there is one). Each is one save, with <paramref name="source"/>. True when handled; false
        /// for another key, while disabled or dragging, and before an extent is known.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            if (!Enabled || Dragging || Available <= 0) return false;
            int h = ActiveHandle;
            switch (key)
            {
                case PartKey.Tab:
                    if (count < 3) return false;
                    ActiveHandle = (h + 1) % (count - 1);
                    Touch();
                    return true;
                case PartKey.Left when Horizontal:
                case PartKey.Up when !Horizontal: return Move(h, -keyStep, source, ChangeReason.Step);
                case PartKey.Right when Horizontal:
                case PartKey.Down when !Horizontal: return Move(h, keyStep, source, ChangeReason.Step);
                case PartKey.Home: return Commit(Apply(h, 0, false, 0, 0), source, ChangeReason.ListNavigation) || true;
                case PartKey.End: return Commit(Apply(h, float.MaxValue, false, 0, 0), source, ChangeReason.ListNavigation) || true;
                case PartKey.Enter: return ToggleCollapse(h, source, ChangeReason.Enter) || true;
                default: return false;
            }
        }

        bool Move(int handle, float units, ChangeSource source, ChangeReason reason)
        {
            // an arrow on a collapsed panel opens it first, at its least
            Commit(Apply(handle, Size(handle) + units, false, 0, 0), source, reason);
            return true;
        }

        // ---- the arithmetic (ResizeModel's clamp, on a pair of panels) ----

        // Puts the boundary of pair (a, a+1) at rawFirst units for the first panel. With allowCollapse a collapsible panel below half
        // its least collapses (remembering restoreFirst, or restoreSecond for the neighbour); else the first panel is clamped to what both
        // limits allow. True when a size or a collapse changed.
        bool Apply(int a, float rawFirst, bool allowCollapse, float restoreFirst, float restoreSecond)
        {
            int b = a + 1;
            if (Available <= 0) return false;
            float sum = (fraction[a] + fraction[b]) * Available;
            float first = rawFirst;
            bool collapseA = false, collapseB = false;
            if (allowCollapse && collapsible[a] && min[a] > 0 && first < min[a] / 2)
            {
                first = 0;
                collapseA = true;
            }
            else if (allowCollapse && collapsible[b] && min[b] > 0 && sum - first < min[b] / 2)
            {
                first = sum;
                collapseB = true;
            }
            else
            {
                float lo = Math.Max(min[a], sum - max[b]), hi = Math.Min(max[a], sum - min[b]);
                first = lo > hi ? (lo + hi) / 2 : first < lo ? lo : first > hi ? hi : first;
                if (first < 0) first = 0;
                if (first > sum) first = sum;
            }
            float firstFraction = first / Available, total = fraction[a] + fraction[b];
            bool sizeChanged = firstFraction != fraction[a];
            if (collapseA && !collapsed[a] && restoreFirst > 0) restore[a] = restoreFirst / Available;
            if (collapseB && !collapsed[b] && restoreSecond > 0) restore[b] = restoreSecond / Available;
            bool flagsChanged = collapsed[a] != collapseA || collapsed[b] != collapseB;
            collapsed[a] = collapseA;
            collapsed[b] = collapseB;
            fraction[a] = firstFraction;
            fraction[b] = Math.Max(0, total - firstFraction);
            return sizeChanged || flagsChanged;
        }

        // a panel to a size, in the pair it shares with its next neighbour (the one before, for the last panel), clamped, never collapsing
        bool Resize(int panel, float units) => Resize(panel < count - 1 ? panel : panel - 1, panel, units);

        // a panel of the pair (a, a+1) to a size: the other panel of that pair takes the rest
        bool Resize(int a, int panel, float units)
        {
            float sum = (fraction[a] + fraction[a + 1]) * Available;
            return Apply(a, panel == a ? units : sum - units, false, 0, 0);
        }

        // a panel of the pair (a, a+1) to size 0, the other panel of the pair taking the room; its size is kept for the restore
        bool Collapse(int a, int panel)
        {
            int other = panel == a ? a + 1 : a;
            if (collapsed[panel] || collapsed[other]) return false;
            restore[panel] = fraction[panel];
            fraction[other] += fraction[panel];
            fraction[panel] = 0;
            collapsed[panel] = true;
            return true;
        }

        float RestoreSize(int panel)
        {
            float size = restore[panel] * Available;
            if (size <= 0) size = Available / count;
            return Math.Max(size, min[panel]);
        }

        // ---- what a change tells the host ----

        bool Commit(bool changed, ChangeSource source, ChangeReason reason)
        {
            if (!changed) return false;
            Changed(source, reason, true);
            return true;
        }

        void Changed(ChangeSource source, ChangeReason reason, bool saveNow)
        {
            LastSource = source;
            LastReason = reason;
            Version++;
            Touch();
            SizesChanged?.Invoke();
            if (saveNow) Save(source, reason);
        }

        void Save(ChangeSource source, ChangeReason reason)
        {
            if (save == null || id == null || Available <= 0) return;
            float[] copy = (float[])fraction.Clone();
            using (CommitPath.Because(reason)) save(id, copy, source, reason);
        }

        // sizes the host saved: the right count, each a number of at least 0, adding up to something; scaled to add up to 1
        void Adopt(float[] sizes)
        {
            if (sizes == null || sizes.Length != count) return;
            float sum = 0;
            for (int i = 0; i < count; i++)
            {
                if (float.IsNaN(sizes[i]) || float.IsInfinity(sizes[i]) || sizes[i] < 0) return;
                sum += sizes[i];
            }
            if (!(sum > 0)) return;
            for (int i = 0; i < count; i++)
            {
                fraction[i] = sizes[i] / sum;
                collapsed[i] = fraction[i] == 0;
            }
            loaded = true;
        }

        // ---- part props: the split (slot 0), its panels (1) and its handles (2) ----

        /// <summary>The slots of the split, its panels and its handles.</summary>
        public const int SplitSlot = 0, PanelSlot = 1, HandleSlot = 2;

        static readonly PartKey[] HorizontalKeys = { PartKey.Left, PartKey.Right, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Tab };
        static readonly PartKey[] VerticalKeys = { PartKey.Up, PartKey.Down, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Tab };

        static readonly PartSlot[] HorizontalSlots =
        {
            new PartSlot("split", PartRole.Group), new PartSlot("panel", PartRole.Region, true),
            new PartSlot("handle", PartRole.Separator, true, true, HorizontalKeys, style: StyleParts.SplitHandle)
        };

        static readonly PartSlot[] VerticalSlots =
        {
            new PartSlot("split", PartRole.Group), new PartSlot("panel", PartRole.Region, true),
            new PartSlot("handle", PartRole.Separator, true, true, VerticalKeys, style: StyleParts.SplitHandle)
        };

        readonly PartsClock clock = new PartsClock();

        void MakeLabels()
        {
            panelLabels = new string[count];
            handleLabels = new string[count - 1];
            if (string.IsNullOrEmpty(label)) return;
            for (int i = 0; i < count; i++) panelLabels[i] = label + " panel " + (i + 1);
            for (int i = 0; i < count - 1; i++) handleLabels[i] = count == 2 ? label + " splitter" : label + " splitter " + (i + 1);
        }

        // what the parts' flags are made of: the dragged handle, enabled, which panels are collapsed
        void Touch()
        {
            int h = PartsClock.Mix(DraggedHandle + 1, Enabled ? 1 : 0);
            for (int i = 0; i < count; i++) h = PartsClock.Mix(h, collapsed[i] ? 1 : 0);
            clock.Touch(PartsClock.Mix(h, ActiveHandle));
        }

        /// <summary>Moves when a handle is grabbed or let go, a panel collapses or opens, or the split is enabled or disabled.</summary>
        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Re-reads what the parts' flags are made of (Enabled); the view calls it once a frame. True when they changed.</summary>
        public bool Sync()
        {
            int before = clock.Version;
            Touch();
            return clock.Version != before;
        }

        public int SlotCount => HorizontalSlots.Length;

        public PartSlot Slot(int slot) => (Horizontal ? HorizontalSlots : VerticalSlots)[slot];

        public int ItemCount(int slot) => slot == SplitSlot ? 1 : slot == PanelSlot ? count : slot == HandleSlot ? count - 1 : 0;

        /// <summary>The split: Disabled. A handle: Grabbed while dragged, Expanded while neither neighbour is collapsed, Disabled with the split.</summary>
        public PartFlags Flags(int slot, int item)
        {
            bool off = !Enabled;
            if (slot == SplitSlot) return PartProps.If(off, PartFlags.Disabled);
            if (slot != HandleSlot) return PartFlags.None;
            return PartProps.If(DraggedHandle == item, PartFlags.Grabbed) | PartProps.If(!collapsed[item] && !collapsed[item + 1], PartFlags.Expanded) |
                   PartProps.If(off, PartFlags.Disabled);
        }

        public string LabelOf(int slot, int item) => slot == PanelSlot ? panelLabels[item] : slot == HandleSlot ? handleLabels[item] : label;

        /// <summary>A handle's click is no press (its double-click is <see cref="ToggleCollapse"/>): false.</summary>
        public bool Press(int slot, int item, ChangeSource source) => false;

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A key on a handle makes it the active one, then is <see cref="Key(PartKey, ChangeSource)"/>.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source)
        {
            if (slot != HandleSlot || item < 0 || item >= count - 1 || !Enabled) return false;
            if (key != PartKey.Tab && ActiveHandle != item)
            {
                ActiveHandle = item;
                Touch();
            }
            return Key(key, source);
        }

        /// <summary>The split, its panels (regions) and its handles (separators).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);
    }
}
