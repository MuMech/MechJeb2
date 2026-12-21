#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>Why a <see cref="MenuModel"/> closed.</summary>
    public enum MenuClose
    {
        /// <summary>An enabled entry was picked (its action runs after the menu closed).</summary>
        Picked,

        /// <summary>A press of any button outside the menu.</summary>
        OutsidePress,

        /// <summary>The pointer stayed outside the menu for <see cref="MenuModel.LeaveDelay"/>.</summary>
        PointerLeft,

        /// <summary>A key went down. The key is not taken: it does what it does with no menu open (Escape still pauses KSP).</summary>
        KeyPress,

        /// <summary>What it was opened on (a read-out, a window) closed, was hidden or was destroyed.</summary>
        OwnerClosed,

        /// <summary>The game is changing scene.</summary>
        SceneChange,

        /// <summary>Another menu opened in its place.</summary>
        Replaced,

        /// <summary>Its host closed it.</summary>
        Program
    }

    /// <summary>What an entry of a <see cref="MenuModel"/> is.</summary>
    public enum MenuEntryKind
    {
        /// <summary>An action: picked by a click.</summary>
        Action,

        /// <summary>A line of text that names the entries under it (or the menu); never picked.</summary>
        Caption,

        /// <summary>A rule between groups of entries; never picked.</summary>
        Separator,

        /// <summary>An entry that holds a menu of its own (<see cref="MenuEntry.Sub"/>): a pick or a hover opens it, the menu stays open.</summary>
        Submenu
    }

    /// <summary>One entry of a menu: its label (a text or a '#key', localized by the host), whether it can be picked now, a check mark, its action.</summary>
    [NotAWidget("data: one entry of a menu; the menu describes its parts")]
    public sealed class MenuEntry
    {
        private readonly Func<bool> enabled, check;
        private readonly Action<ChangeSource> run;
        private readonly List<MenuEntry> children;
        private Func<string> hint;

        private MenuEntry(MenuEntryKind kind, string label, Action<ChangeSource> run, Func<bool> enabled, Func<bool> check,
            List<MenuEntry> children = null, string radioGroup = null)
        {
            Kind          = kind;
            Label         = label;
            this.run      = run;
            this.enabled  = enabled;
            this.check    = check;
            this.children = children;
            RadioGroup    = radioGroup;
        }

        /// <summary>An action entry. <paramref name="enabled"/> (null: always) is asked when the menu is drawn and again on a pick.</summary>
        public static MenuEntry Item(string label, Action<ChangeSource> run, Func<bool> enabled = null, Func<bool> check = null) =>
            new MenuEntry(MenuEntryKind.Action, label, run, enabled, check);

        /// <summary>A caption: a line of text over the entries it names.</summary>
        public static MenuEntry Caption(string label) => new MenuEntry(MenuEntryKind.Caption, label, null, null, null);

        /// <summary>A separator.</summary>
        public static MenuEntry Separator() => new MenuEntry(MenuEntryKind.Separator, null, null, null, null);

        /// <summary>
        /// An entry that opens a submenu of <paramref name="items"/> (captions, separators, actions and further submenus). It is enabled
        /// while <paramref name="enabled"/> (null: always) holds and the submenu holds an action or a submenu that can be picked.
        /// </summary>
        public static MenuEntry Sub(string label, IEnumerable<MenuEntry> items, Func<bool> enabled = null)
        {
            var list = new List<MenuEntry>();
            if (items != null)
                foreach (MenuEntry e in items)
                    if (e != null) list.Add(e);
            return new MenuEntry(MenuEntryKind.Submenu, label, null, enabled, null, list);
        }

        /// <summary>
        /// A radio entry: an action that is checked while <paramref name="isOn"/> says so. The entries of one <paramref name="group"/> in
        /// a menu are the choices of one value (the host's <paramref name="isOn"/> answers keep one on); picking one runs its action and
        /// closes the menu, as any action.
        /// </summary>
        public static MenuEntry Radio(string label, string group, Action<ChangeSource> run, Func<bool> isOn, Func<bool> enabled = null) =>
            new MenuEntry(MenuEntryKind.Action, label, run, enabled, isOn ?? throw new ArgumentNullException(nameof(isOn)), null, group ?? "");

        private static readonly MenuEntry[] NoEntries = new MenuEntry[0];

        /// <summary>The submenu's entries (empty for any other entry).</summary>
        public IReadOnlyList<MenuEntry> Children => children ?? (IReadOnlyList<MenuEntry>)NoEntries;

        /// <summary>The radio group of a radio entry (null for any other entry).</summary>
        public string RadioGroup { get; }

        /// <summary>Whether it is a radio entry.</summary>
        public bool IsRadio => RadioGroup != null;

        /// <summary>
        /// Gives the entry a hint (the keys bound to its action: <see cref="ShortcutMap.HintOf(string, Func{int, string})"/>), asked when
        /// the menu is drawn; null or an empty text shows none. Returns the entry.
        /// </summary>
        public MenuEntry Hinted(Func<string> text)
        {
            hint = text;
            return this;
        }

        /// <summary>Gives the entry the keys <paramref name="map"/> has bound to <paramref name="actionId"/> as its hint (none while unbound).</summary>
        public MenuEntry Hinted(ShortcutMap map, string actionId, Func<int, string> keyName = null)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            hint = () => map.HintOf(actionId, keyName);
            return this;
        }

        /// <summary>The hint now (empty when it has none).</summary>
        public string Hint => hint?.Invoke() ?? "";

        public MenuEntryKind Kind { get; }

        /// <summary>The label: a text or a '#key' (null for a separator).</summary>
        public string Label { get; }

        /// <summary>An optional name for the agent bridge and tests (null: the entry's index names it).</summary>
        public string Name { get; set; }

        /// <summary>Whether it can be picked now: an action whose <c>enabled</c> says so (captions and separators never).</summary>
        public bool IsEnabled()
        {
            if (Kind == MenuEntryKind.Submenu) return (enabled == null || enabled()) && HasPickable();
            return Kind == MenuEntryKind.Action && run != null && (enabled == null || enabled());
        }

        // a submenu with nothing in it to pick is not worth opening (the entries are looked at in place: no allocation)
        private bool HasPickable()
        {
            for (int i = 0; i < children.Count; i++)
            {
                MenuEntry c = children[i];
                if (c.Kind == MenuEntryKind.Action && c.run != null || c.Kind == MenuEntryKind.Submenu && c.HasPickable()) return true;
            }
            return false;
        }

        /// <summary>Whether it shows a check mark (an on/off option).</summary>
        public bool IsChecked() => check != null && check();

        /// <summary>Whether it has a check mark at all (on or off).</summary>
        public bool Checkable => check != null;

        internal void Run(ChangeSource source) => run(source);
    }

    /// <summary>
    /// A context menu, without Unity: the entries a right-click on a read-out or a window's title opens, and the rules that close it.
    /// The menu is pointer-only: it takes no keyboard lock and reads no key. Its host tells it what the pointer does (where it is, a
    /// press outside it, a key going down) and the time (seconds, any steady clock), and draws it.
    /// <list type="bullet">
    /// <item>Opening a menu while one is open closes the first (<see cref="MenuClose.Replaced"/>). An open with no entry, or with no
    /// action entry, opens nothing.</item>
    /// <item>Picking an enabled action closes the menu (<see cref="MenuClose.Picked"/>), then runs the action with the pick's source,
    /// so an action that opens a window or a dialog finds the menu gone. Picking a disabled action, a caption or a separator does
    /// nothing, and the menu stays.</item>
    /// <item>A press of any button outside the menu closes it (<see cref="MenuClose.OutsidePress"/>). The press is not taken: it
    /// still reaches what is under it (a button, the scene, the camera).</item>
    /// <item>The pointer outside the menu's box (widened by <see cref="Margin"/>) for <see cref="LeaveDelay"/> seconds closes it
    /// (<see cref="MenuClose.PointerLeft"/>); coming back before then keeps it. The menu opens at the pointer, so it starts inside.</item>
    /// <item>Any key going down closes it (<see cref="MenuClose.KeyPress"/>). The model never learns which key: the key is not taken,
    /// and does what it does with no menu (a flight key flies, Escape pauses). The host tells Escape apart: it dismisses the popup layer
    /// with Escape, and the menu closes with <see cref="CloseReason.Escape"/> (<see cref="LastClose"/> is still KeyPress).</item>
    /// <item>What it was opened on closing, and a scene change, close it. Each menu closes once, with its reason
    /// (<see cref="LastClose"/>, <see cref="Closed"/>).</item>
    /// <item>No entry takes focus: the menu has no highlight and no key, so its parts handle none.</item>
    /// <item>An entry's Disabled and On flags are its functions' answers, read live when the parts are read: <see cref="PartsVersion"/>
    /// moves only at the open and the close, not when such an answer changes while the menu is open (it also moves when a submenu
    /// opens or closes).</item>
    /// <item>Submenus (opt-in: a menu with no <see cref="MenuEntryKind.Submenu"/> entry behaves as above). A submenu entry opens a child
    /// <see cref="MenuModel"/> (<see cref="Submenu"/>) on its own open state, from a pick or from the pointer resting on it
    /// (<see cref="HoverEntry"/>); the parent stays open. At most one child is open at a time: opening another closes the first
    /// (<see cref="MenuClose.Replaced"/>). Closing a menu closes its child first, with <see cref="MenuClose.OwnerClosed"/>, and a
    /// pick in a child closes the whole chain with <see cref="MenuClose.Picked"/>, then runs the action.</item>
    /// <item>The grace path: while a child is open, a pointer that leaves its entry for another one of the parent keeps the child for
    /// <see cref="GraceDelay"/> seconds as long as it stays inside the triangle from where it left to the child's near edge (a
    /// diagonal move toward the child crosses the entries between). Leaving the triangle, or the delay running out, switches to the
    /// entry under the pointer (closing the child, opening that entry's submenu if it has one). A pointer inside an open child's box
    /// (or a deeper one's) is the child's, even where the child lies over an entry of the parent (flipped left over it, or clamped
    /// over it at the screen's edge).</item>
    /// <item>The pointer outside the whole chain (the parent's box and its open children's) for <see cref="LeaveDelay"/> closes the
    /// root; a press or a key anywhere in the chain's boxes or outside them acts on the root as for a menu with no child.</item>
    /// <item>Radio entries (<see cref="MenuEntry.Radio"/>) are actions checked by the host's answer; the menu keeps no state of
    /// their group. Still pointer-only: no key moves between entries or into a submenu.</item>
    /// </list>
    /// </summary>
    public sealed class MenuModel : IPartProps
    {
        public MenuModel()
        {
            // an entry's enabled and checked states are read when the menu opens, as it draws them
            state.OpenChanged += c => clock.Bump();
        }

        private readonly List<MenuEntry> entries = new List<MenuEntry>();
        private double outsideSince;
        private bool outside;

        // the submenu: one child model, made when first needed and reused, the entry it shows and the grace path's state
        private MenuModel child, parentMenu;
        private int subIndex = -1, pending = -1;
        private double lastNow, graceSince;
        private float fromX, fromY;
        private bool haveFrom;

        /// <summary>What the menu is about (the read-out's name, the window's title), as shown.</summary>
        public string Label { get; set; }

        /// <summary>Seconds the pointer may stay outside the menu before it closes.</summary>
        public double LeaveDelay { get; set; } = 1;

        /// <summary>Units around the menu's box that still count as inside (a pointer resting on its edge).</summary>
        public float Margin { get; set; } = 8;

        /// <summary>
        /// Seconds a pointer that left the open submenu's entry may stay in the triangle toward the submenu before the entry under it
        /// takes over (<see cref="HoverEntry"/>).
        /// </summary>
        public double GraceDelay { get; set; } = 0.4;

        /// <summary>The menu this one is the submenu of (null for a root).</summary>
        public MenuModel Parent => parentMenu;

        /// <summary>The root of the chain this menu belongs to (itself for a root).</summary>
        public MenuModel Root
        {
            get
            {
                MenuModel m = this;
                while (m.parentMenu != null) m = m.parentMenu;
                return m;
            }
        }

        /// <summary>The open submenu (null: none).</summary>
        public MenuModel Submenu => child != null && child.IsOpen ? child : null;

        /// <summary>The entry whose submenu is open (-1: none).</summary>
        public int OpenSubIndex => Submenu != null ? subIndex : -1;

        /// <summary>Called after an entry was picked, with its index, before its action runs (a split button remembers it here).</summary>
        public event Action<int> EntryPicked;

        /// <summary>The entries of the open menu (empty when closed).</summary>
        public IReadOnlyList<MenuEntry> Entries => entries;

        private readonly OpenState state = new OpenState();

        public bool IsOpen => state.IsOpen;

        /// <summary>What it was opened on (null when closed).</summary>
        public object Owner => state.Owner;

        /// <summary>Its box on the canvas (canvas units, y up), set by the host after placing it.</summary>
        public FrameBox Box { get; private set; }

        public bool HasBox { get; private set; }

        /// <summary>Why the last menu closed (valid once one closed).</summary>
        public MenuClose LastClose => CloseReasons.ToMenuClose(state.LastClose);

        /// <summary>The entry the last pick ran (-1: none since the last open).</summary>
        public int LastPicked { get; private set; } = -1;

        /// <summary>Called when a menu opens.</summary>
        public event Action Opened;

        /// <summary>Called once when the open menu closes, with the reason; the host tears its popup down here.</summary>
        public event Action<MenuClose> Closed;

        /// <summary>
        /// The menu opened or closed, with the shared reason (a menu's Escape is a <see cref="CloseReason.KeyPress"/>) and the source:
        /// raised before <see cref="Opened"/> and before <see cref="Closed"/>.
        /// </summary>
        public event Action<OpenChange> OpenChanged
        {
            add => state.OpenChanged += value;
            remove => state.OpenChanged -= value;
        }

        /// <summary>
        /// Opens a menu of <paramref name="items"/> on <paramref name="owner"/> at time <paramref name="now"/>. False (and nothing opens)
        /// when it holds no action entry.
        /// </summary>
        public bool Open(object owner, IEnumerable<MenuEntry> items, double now) => Open(owner, items, now, ChangeSource.Program);

        /// <summary>Opens a menu (see <see cref="Open(object, IEnumerable{MenuEntry}, double)"/>), with the source of the gesture that opened it.</summary>
        public bool Open(object owner, IEnumerable<MenuEntry> items, double now, ChangeSource source)
        {
            // a menu opened from inside the replaced one's Closed is replaced too (a handler that always reopens gives up after 8)
            for (int k = 0; IsOpen && k < 8; k++) Close(MenuClose.Replaced);
            if (IsOpen) return false;
            entries.Clear();
            bool any = false;
            if (items != null)
                foreach (MenuEntry e in items)
                {
                    if (e == null) continue;
                    entries.Add(e);
                    if (e.Kind == MenuEntryKind.Action || e.Kind == MenuEntryKind.Submenu) any = true;
                }

            if (!any)
            {
                entries.Clear();
                return false;
            }

            state.Open(owner, source);
            OpenChange opened = state.LastChange;
            HasBox       = false;
            LastPicked   = -1;
            outside      = false;
            outsideSince = now;
            lastNow      = now;
            subIndex     = -1;
            pending      = -1;
            haveFrom     = false;
            state.Announce(opened);
            Opened?.Invoke();
            return true;
        }

        /// <summary>The host placed the menu at <paramref name="box"/>.</summary>
        public void Place(FrameBox box)
        {
            Box    = box;
            HasBox = true;
        }

        /// <summary>Whether a point (canvas units) is on the menu, its margin included. A menu not placed yet holds every point.</summary>
        public bool Contains(float x, float y) =>
            !HasBox || x >= Box.Left - Margin && x <= Box.Right + Margin && y >= Box.Bottom - Margin && y <= Box.Top + Margin;

        /// <summary>
        /// Picks entry <paramref name="index"/>: an enabled action closes the menu, then runs. True when it ran; a disabled entry, a
        /// caption, a separator or a closed menu does nothing. A pick in a submenu also sets <see cref="LastPicked"/> and raises
        /// <see cref="EntryPicked"/> of each menu above it, with the index of its own entry that holds the chain (the submenu's).
        /// </summary>
        public bool Pick(int index, ChangeSource source)
        {
            if (!IsOpen || index < 0 || index >= entries.Count) return false;
            MenuEntry e = entries[index];
            if (!e.IsEnabled()) return false;
            // a submenu entry opens its menu, and this one stays
            if (e.Kind == MenuEntryKind.Submenu) return OpenSub(index, lastNow, source) || OpenSubIndex == index;
            // the chain closes from the innermost menu out, each with Picked; the action runs once it is all gone
            MenuModel up = parentMenu;
            // a pick in a submenu is a pick of each menu above it too: the entry of theirs that holds the chain, read before it closes
            MenuModel[] above = null;
            int[] via = null;
            if (up != null)
            {
                int depth = 0;
                for (MenuModel m = up; m != null; m = m.parentMenu) depth++;
                above = new MenuModel[depth];
                via = new int[depth];
                int k = 0;
                for (MenuModel m = up; m != null; m = m.parentMenu)
                {
                    above[k] = m;
                    via[k++] = m.subIndex;
                }
            }
            Close(CloseReason.Picked, source);
            while (up != null)
            {
                MenuModel next = up.parentMenu;
                up.Close(CloseReason.Picked, source);
                up = next;
            }
            LastPicked = index;
            EntryPicked?.Invoke(index);
            if (above != null)
                for (int k = 0; k < above.Length; k++)
                {
                    above[k].LastPicked = via[k];
                    above[k].EntryPicked?.Invoke(via[k]);
                }
            e.Run(source);
            return true;
        }

        /// <summary>The pointer is at (<paramref name="x"/>, <paramref name="y"/>) at <paramref name="now"/>; true when that closed the menu.</summary>
        public bool PointerAt(float x, float y, double now)
        {
            if (!IsOpen) return false;
            lastNow = now;
            if (ContainsChain(x, y))
            {
                outside = false;
                return false;
            }

            if (!outside)
            {
                outside      = true;
                outsideSince = now;
            }

            return Tick(now);
        }

        /// <summary>
        /// The time is <paramref name="now"/>: closes the menu once the pointer has been outside for the leave delay, and lets a pointer
        /// that rested in the grace path's triangle past <see cref="GraceDelay"/> switch to the entry under it.
        /// </summary>
        public bool Tick(double now)
        {
            if (!IsOpen) return false;
            lastNow = now;
            if (pending >= 0 && now - graceSince >= GraceDelay) SwitchTo(pending, ChangeSource.Pointer);
            if (!outside || now - outsideSince < LeaveDelay) return false;
            Close(MenuClose.PointerLeft);
            return true;
        }

        /// <summary>Whether the pointer is outside the menu now (its leave delay running).</summary>
        public bool PointerOutside => IsOpen && outside;

        /// <summary>A press at (<paramref name="x"/>, <paramref name="y"/>): outside the menu (and its open submenus), it closes it. True when it closed it.</summary>
        public bool Press(float x, float y)
        {
            if (!IsOpen || InBoxChain(x, y)) return false;
            Close(MenuClose.OutsidePress);
            return true;
        }

        // the point is on this menu's box or an open submenu's (no margin)
        private bool InBoxChain(float x, float y)
        {
            if (HasBox && x >= Box.Left && x <= Box.Right && y >= Box.Bottom && y <= Box.Top) return true;
            return Submenu != null && Submenu.InBoxChain(x, y);
        }

        /// <summary>Whether a point is on this menu or on an open submenu of it (margins included).</summary>
        public bool ContainsChain(float x, float y) => Contains(x, y) || Submenu != null && Submenu.ContainsChain(x, y);

        /// <summary>A key went down (which one is not asked): the menu closes, and the key goes on to whatever reads it.</summary>
        public bool KeyDown()
        {
            if (parentMenu != null) return parentMenu.KeyDown();
            if (!IsOpen) return false;
            Close(MenuClose.KeyPress);
            return true;
        }

        // ---- submenus ----

        /// <summary>
        /// Opens the submenu of entry <paramref name="index"/> beside it (<see cref="Submenu"/>), closing the one open. False when the
        /// entry is no submenu, can't be picked, or its submenu is open already.
        /// </summary>
        public bool OpenSub(int index, ChangeSource source) => OpenSub(index, lastNow, source);

        /// <summary>Opens the submenu of entry <paramref name="index"/> at time <paramref name="now"/> (see <see cref="OpenSub(int, ChangeSource)"/>).</summary>
        public bool OpenSub(int index, double now, ChangeSource source)
        {
            if (!IsOpen || index < 0 || index >= entries.Count) return false;
            MenuEntry e = entries[index];
            if (e.Kind != MenuEntryKind.Submenu || !e.IsEnabled()) return false;
            if (Submenu != null && subIndex == index) return false;
            if (child == null)
            {
                child = new MenuModel { parentMenu = this };
                child.Closed += _ => ChildClosed();
                child.Opened += clock.Bump;
            }
            child.Label       = e.Label;
            child.LeaveDelay  = LeaveDelay;
            child.Margin      = Margin;
            child.GraceDelay  = GraceDelay;
            pending           = -1;
            if (!child.Open(e, e.Children, now, source)) return false;
            subIndex = index;
            haveFrom = false;
            clock.Bump();
            return true;
        }

        /// <summary>Closes the open submenu (and its own) with <paramref name="reason"/>; false when none is open.</summary>
        public bool CloseSub(CloseReason reason, ChangeSource source)
        {
            MenuModel sub = Submenu;
            if (sub == null) return false;
            sub.Close(reason, source);
            return true;
        }

        private void ChildClosed()
        {
            subIndex = -1;
            pending  = -1;
            haveFrom = false;
            clock.Bump();
        }

        /// <summary>
        /// The pointer is at (<paramref name="x"/>, <paramref name="y"/>) over entry <paramref name="index"/> of this menu (-1: over none
        /// of its entries: its padding, or a submenu). With no submenu open, resting on a submenu entry opens it. With one open, the
        /// pointer on its entry keeps it and remembers the point; on another entry it keeps the submenu while it stays in the grace
        /// path's triangle and for <see cref="GraceDelay"/> (<see cref="Tick"/> ends that), then switches to that entry. A point inside
        /// the open submenu's box (or a deeper one's) is the submenu's, even over an entry of this menu that the submenu lies on (a
        /// submenu flipped left over its parent, or clamped over it at the screen's edge). True when the submenus changed.
        /// </summary>
        public bool HoverEntry(int index, float x, float y, double now, ChangeSource source)
        {
            if (!IsOpen) return false;
            lastNow = now;
            MenuModel sub = Submenu;
            if (sub != null && sub.InBoxChain(x, y)) index = -1;
            if (index < 0 || index >= entries.Count)
            {
                // on the child (or nothing of this menu): the pending switch is dropped once the pointer is in the child
                if (sub != null && sub.ContainsChain(x, y)) pending = -1;
                return false;
            }
            if (sub == null)
            {
                pending = -1;
                return entries[index].Kind == MenuEntryKind.Submenu && OpenSub(index, now, source);
            }
            if (index == subIndex)
            {
                pending  = -1;
                fromX    = x;
                fromY    = y;
                haveFrom = true;
                return false;
            }
            if (pending < 0)
            {
                pending    = index;
                graceSince = now;
            }
            else pending = index;
            if (haveFrom && sub.HasBox && now - graceSince < GraceDelay && InGraceTriangle(sub, x, y)) return false;
            return SwitchTo(index, source);
        }

        /// <summary>Whether the grace path is holding the open submenu while the pointer is over another entry (<see cref="Tick"/> ends it).</summary>
        public bool GraceActive => Submenu != null && pending >= 0;

        // the open submenu closes for the entry the pointer is on, which opens its own submenu when it has one
        private bool SwitchTo(int index, ChangeSource source)
        {
            pending = -1;
            if (Submenu == null) return false;
            bool opens = index >= 0 && index < entries.Count && entries[index].Kind == MenuEntryKind.Submenu && entries[index].IsEnabled();
            CloseSub(opens ? CloseReason.Replaced : CloseReason.PointerLeft, source);
            if (opens) OpenSub(index, lastNow, source);
            return true;
        }

        // the triangle from where the pointer left the open entry to the submenu's near edge
        private bool InGraceTriangle(MenuModel sub, float x, float y)
        {
            FrameBox b = sub.Box;
            bool toTheRight = HasBox ? (b.Left + b.Right) * 0.5f >= (Box.Left + Box.Right) * 0.5f : b.Left >= fromX;
            float nearX = toTheRight ? b.Left : b.Right;
            return InTriangle(x, y, fromX, fromY, nearX, b.Top, nearX, b.Bottom);
        }

        private static bool InTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = Side(px, py, ax, ay, bx, by), d2 = Side(px, py, bx, by, cx, cy), d3 = Side(px, py, cx, cy, ax, ay);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        private static float Side(float px, float py, float ax, float ay, float bx, float by) => (px - bx) * (ay - by) - (ax - bx) * (py - by);

        /// <summary>Closes the open menu with <paramref name="reason"/>; nothing happens when it is closed.</summary>
        public void Close(MenuClose reason)
        {
            CloseReason r = CloseReasons.From(reason);
            Close(r, OpenState.SourceOf(r));
        }

        /// <summary>
        /// Closes the open menu with <paramref name="reason"/>, reported as <paramref name="source"/>'s (a view passes its gesture's, or
        /// the source a host imposes); nothing happens when it is closed. The entries are cleared, then <see cref="OpenChanged"/>, then
        /// <see cref="Closed"/> with the menu's reason (the two map one to one).
        /// </summary>
        public void Close(CloseReason reason, ChangeSource source)
        {
            if (!IsOpen) return;
            // a submenu closes before the menu it hangs from, with the owner's reason
            CloseSub(CloseReason.OwnerClosed, OpenState.SourceOf(CloseReason.OwnerClosed));
            if (!state.Close(reason, source)) return;
            OpenChange closed = state.LastChange;
            outside = false;
            pending = -1;
            haveFrom = false;
            entries.Clear();
            state.Announce(closed);
            Closed?.Invoke(CloseReasons.ToMenuClose(reason));
        }

        /// <summary>The menu reason for a popup layer's dismissal (the popup stack closes a menu as it closes any popup).</summary>
        public static MenuClose FromDismiss(PopupDismiss d)
        {
            switch (d)
            {
                case PopupDismiss.OutsidePress: return MenuClose.OutsidePress;
                case PopupDismiss.OwnerClosed:
                case PopupDismiss.ParentClosed:
                    return MenuClose.OwnerClosed;
                case PopupDismiss.SceneChange: return MenuClose.SceneChange;
                case PopupDismiss.Escape: return MenuClose.KeyPress;
                default: return MenuClose.Program;
            }
        }

        /// <summary>
        /// The menu (role Menu, labelled with <see cref="Label"/>), then each entry: an action as a MenuItem (Disabled when it can't be
        /// picked, On when checked), a caption as a Group, a separator as a Separator. No part takes focus or handles a key.
        /// </summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the menu (slot 0) and its entries (slot 1) ----

        /// <summary>The slot of the entries.</summary>
        public const int EntrySlot = 1;

        private static readonly PartSlot MenuPart = new PartSlot("menu", PartRole.Menu);
        private PartSlot entrySlot;

        private PartSlot EntryPart =>
            entrySlot ?? (entrySlot = new PartSlot("entry", PartRole.MenuItem, true, false, null, i => entries[i].Name ?? "entry" + i, i => RoleOf(entries[i].Kind),
                style: StyleParts.MenuEntry));
        private readonly PartsClock clock = new PartsClock();

        /// <summary>Moves when the menu opens or closes; an entry's flags are read live (they move no version).</summary>
        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>The slot of the open submenu (one part while a submenu is open, none otherwise).</summary>
        public const int SubmenuSlot = 2;

        private static readonly PartSlot SubmenuPart = new PartSlot("submenu", PartRole.Menu);

        public int SlotCount => 3;

        public PartSlot Slot(int slot) => slot == 0 ? MenuPart : slot == EntrySlot ? EntryPart : SubmenuPart;

        public int ItemCount(int slot) => slot == 0 ? 1 : slot == EntrySlot ? entries.Count : slot == SubmenuSlot && Submenu != null ? 1 : 0;

        private static PartRole RoleOf(MenuEntryKind kind) =>
            kind == MenuEntryKind.Separator ? PartRole.Separator : kind == MenuEntryKind.Caption ? PartRole.Group : PartRole.MenuItem;

        /// <summary>
        /// The menu: Expanded while open; an action: Disabled when it can't be picked now, On when checked; a submenu entry: Disabled
        /// when it can't be opened, Expanded while its submenu is open; the submenu part: Expanded.
        /// </summary>
        public PartFlags Flags(int slot, int item)
        {
            if (slot == 0) return PartProps.If(IsOpen, PartFlags.Expanded);
            if (slot == SubmenuSlot) return PartProps.If(Submenu != null, PartFlags.Expanded);
            if (item < 0 || item >= entries.Count) return PartFlags.None;
            MenuEntry e = entries[item];
            if (e.Kind == MenuEntryKind.Submenu) return PartProps.If(!e.IsEnabled(), PartFlags.Disabled) | PartProps.If(OpenSubIndex == item, PartFlags.Expanded);
            if (e.Kind != MenuEntryKind.Action) return PartFlags.None;
            return PartProps.If(!e.IsEnabled(), PartFlags.Disabled) | PartProps.If(e.IsChecked(), PartFlags.On);
        }

        public string LabelOf(int slot, int item) =>
            slot == 0 ? Label : slot == SubmenuSlot ? Submenu?.Label : item >= 0 && item < entries.Count ? entries[item].Label : null;

        /// <summary>A click on an entry picks it (<see cref="Pick"/>; a submenu entry opens its menu).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == EntrySlot && Pick(item, source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>The menu takes no key (any key closes it, <see cref="KeyDown"/>).</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
