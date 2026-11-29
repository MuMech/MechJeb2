extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using UnityEngine;
using UnityEngine.Profiling;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public class MechJebModuleCustomInfoWindow : DisplayModule
    {
        /// <summary>The value rows' texts as the new UI's open window draws them (its last refresh); null while no view has drawn it.</summary>
        internal Func<ValueInfoItem, string> DrawnValue;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public string title = Localizer.Format("#MechJeb_WindowEd_CustomInfoWindow_title"); //Custom Info Window

        // names the window whatever its title: the id of its toolbar button
        [Persistent(pass = (int)Pass.GLOBAL)]
        public string id = NewId();

        internal static string NewId() => "Window_" + Guid.NewGuid().ToString("N");

        [Persistent(collectionIndex = "InfoItem", pass = (int)Pass.GLOBAL)]
        public List<InfoItem> items = new List<InfoItem>();

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public bool isCompact;

        public bool IsCompact
        {
            get => isCompact;
            set
            {
                if (isCompact == value) return;
                isCompact = value;
                Dirty = true;
                if (value) isNotCompact = false;
            }
        }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public bool clickThrough;

        public bool ClickThrough
        {
            get => clickThrough;
            set
            {
                if (clickThrough == value) return;
                clickThrough = value;
                Dirty = true;
            }
        }

        // the new UI's three positions: a window with neither flag follows the global setting, which every window saved before
        // this does. IMGUI only reads isCompact.
        public enum CompactMode { Off, Follow, On }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public bool isNotCompact;

        public CompactMode Compact
        {
            get => isCompact ? CompactMode.On : isNotCompact ? CompactMode.Off : CompactMode.Follow;
            set
            {
                if (value == Compact) return;
                isCompact = value == CompactMode.On;
                isNotCompact = value == CompactMode.Off;
                Dirty = true;
            }
        }

        // the new UI's width: Auto fits the values, Fixed keeps fixedWidth whatever they show. IMGUI ignores both.
        public const int MIN_FIXED_WIDTH = 120, MAX_FIXED_WIDTH = 9999;

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public bool widthFixed;

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public int fixedWidth;

        public bool WidthFixed
        {
            get => widthFixed;
            set
            {
                if (widthFixed == value) return;
                widthFixed = value;
                Dirty = true;
            }
        }

        /// <summary>The fixed width in pixels, 0 until the new UI first measures the window.</summary>
        public int FixedWidth
        {
            get => fixedWidth;
            set
            {
                value = Math.Max(MIN_FIXED_WIDTH, Math.Min(MAX_FIXED_WIDTH, value));
                if (fixedWidth == value) return;
                fixedWidth = value;
                Dirty = true;
            }
        }

        [Persistent(pass = (int)Pass.GLOBAL)]
        public Color backgroundColor = new Color(0, 0, 0, 1);

        [Persistent(pass = (int)Pass.GLOBAL)]
        public Color text = new Color(1, 1, 1, 1);

        // values refresh this many times a second (the view's own timer)
        [Persistent(pass = (int)Pass.GLOBAL)]
        public EditableInt refreshRate = EditableRanges.Min(new EditableInt(10), 1);

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            //Do nothing: custom info windows will be saved in MechJebModuleCustomWindowEditor.OnSave
        }

        public string ToSharingString()
        {
            string windowSharingString = "--- MechJeb Custom Window ---\n";
            windowSharingString += "Name: " + GetName() + "\n";
            windowSharingString += "Show in:" + (ShowInEditor ? " editor" : "") + (ShowInFlight ? " flight" : "") + "\n";
            for (int i = 0; i < items.Count; i++)
            {
                InfoItem item = items[i];
                windowSharingString += item.id + "\n";
            }

            windowSharingString += "-----------------------------\n";
            windowSharingString = windowSharingString.Replace("\n", Environment.NewLine);
            return windowSharingString;
        }

        public const int MAX_SHARED_ITEMS = 200;
        private const string NAME_PREFIX = "Name:";
        private const string SHOW_IN_PREFIX = "Show in:";

        /// <summary>Fills the window from a sharing string. Returns how many of its ids were not added: unknown, or over the item cap.</summary>
        public int FromSharingString(string[] lines, List<InfoItem> registry)
        {
            int first = 1; // line 0 is the "--- MechJeb Custom Window ---" header
            if (first < lines.Length && lines[first].StartsWith(NAME_PREFIX, StringComparison.Ordinal))
            {
                // an empty title exports as "Name: " and its trailing space is trimmed away with the rest
                title = lines[first].Substring(NAME_PREFIX.Length).Trim();
                first++;
            }

            if (first < lines.Length && lines[first].StartsWith(SHOW_IN_PREFIX, StringComparison.Ordinal))
            {
                ShowInEditor = lines[first].Contains("editor");
                ShowInFlight = lines[first].Contains("flight");
                first++;
            }

            int skipped = 0;
            for (int i = first; i < lines.Length; i++)
            {
                string id = lines[i].Trim();
                if (id.StartsWith("-----", StringComparison.Ordinal)) break; // the footer
                InfoItem match = items.Count < MAX_SHARED_ITEMS ? InfoItem.Find(registry, id) : null;
                if (match != null)
                    items.Add(match);
                else
                    skipped++;
            }

            return skipped;
        }

        public override string GetName() => title;

        public override string IconName() => title;

        public MechJebModuleCustomInfoWindow(MechJebCore core) : base(core) { }
    }

    public class MechJebModuleCustomWindowEditor : DisplayModule
    {
        public readonly List<InfoItem> registry = new List<InfoItem>();
        public MechJebModuleCustomInfoWindow editedWindow;
        private int _selectedItemIndex = -1;
        private MechJebModuleCustomInfoWindow _selectedItemWindow;

        // the selected item of the edited window: a selection made in another window is none in this one
        internal int selectedItemIndex
        {
            get => _selectedItemWindow == editedWindow ? _selectedItemIndex : -1;
            set
            {
                _selectedItemIndex = value;
                _selectedItemWindow = editedWindow;
            }
        }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public InfoItem.Category itemCategory = InfoItem.Category.Orbit;

        /// <summary>The editor's "All" category: every registry item, as a tree by category (<see cref="itemCategory"/> is kept for the others).</summary>
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public bool itemCategoryAll;

        /// <summary>The "All" tree's open branches, kept by the editor's view (it is built again when the window or the category changes).</summary>
        internal object itemTreeState;

        /// <summary>The edited window's checked rows (the editor view's toggle column), kept by the view across its rebuilds.</summary>
        internal object itemChecks;

        // Bump this in order to invalidate all custom windows and force re-creating them for all users.
        private const int CUSTOM_WINDOWS_VERSION = 2;

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public int CustomWindowsVersion = -1;

        // Set during OnLoad when customWindowsVersion is stale; read by MechJebCore.OnLoad to
        // regenerate the default windows after every module has finished loading.
        public bool RegenerateDefaultWindows { get; private set; }

        // The windows of a stale version are kept in the global file under this node, so that regenerating the defaults
        // does not delete the player's own windows. One generation is kept: the next stale load replaces it.
        private const string BACKUP_NODE = "CustomWindowsBackup";
        private ConfigNode _backup;

        internal static readonly string[] categories = Enum.GetNames(typeof(InfoItem.Category));
        internal int presetIndex;

        /// <summary>What the user typed in the editor's item filter: kept here because the editor's view is built again when the window or the category changes.</summary>
        internal string itemFilter = "";

        internal bool editingBackground;
        internal bool editingText;

        private readonly Stopwatch _valueInfoItemStopwatch = new Stopwatch();
        private readonly Stopwatch _actionInfoItemStopwatch = new Stopwatch();
        private readonly Stopwatch _toggleInfoItemStopwatch = new Stopwatch();
        private readonly Stopwatch _generalInfoItemStopwatch = new Stopwatch();
        private readonly Stopwatch _editableInfoItemStopwatch = new Stopwatch();

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            Profiler.BeginSample("MechJebModuleCustomInfoEditor.OnLoad");

            base.OnLoad(local, type, global);

            registry.Clear();
            _categoryItems = null;
            editedWindow = null;
            RegenerateDefaultWindows = false;

            _valueInfoItemStopwatch.Reset();
            _actionInfoItemStopwatch.Reset();
            _toggleInfoItemStopwatch.Reset();
            _generalInfoItemStopwatch.Reset();
            _editableInfoItemStopwatch.Reset();

            var sw = new Stopwatch();
            sw.Start();

            foreach (ComputerModule m in Core.GetComputerModules<ComputerModule>())
                RegisterInfoItems(m);
            registry.Add(new HeaderInfoItem()); // the template the editor copies into a window

            sw.Stop();
            Print($"Registered {registry.Count} info items:  value:{_valueInfoItemStopwatch.ElapsedMilliseconds} ms action:{_actionInfoItemStopwatch.ElapsedMilliseconds} ms  toggle:{_toggleInfoItemStopwatch.ElapsedMilliseconds} ms  general:{_generalInfoItemStopwatch.ElapsedMilliseconds} ms  editable:{_editableInfoItemStopwatch.ElapsedMilliseconds} ms  total:{sw.ElapsedMilliseconds} ms");

            if (global == null)
            {
                Profiler.EndSample();
                return;
            }

            if (global.HasNode(BACKUP_NODE))
                _backup = global.GetNode(BACKUP_NODE).CreateCopy();

            // Saved windows reference info-item ids from an older MechJeb; drop them and let
            // MechJebCore regenerate the default windows instead of loading orphaned ones.
            //
            // OnLoad runs several times per session (prefab pass, then editor/flight) and only the
            // editor/flight pass writes the global file. base.OnLoad leaves customWindowsVersion at
            // its previous in-memory value when the key is absent from the config, so a bump made in
            // an earlier non-saving pass would otherwise suppress the regen in the pass that saves.
            // Decide staleness from the key's presence on disk so we keep regenerating until the
            // bumped version is actually persisted.
            if (!global.HasValue("CustomWindowsVersion") || CustomWindowsVersion < CUSTOM_WINDOWS_VERSION)
            {
                ConfigNode[] oldWindows = global.GetNodes(typeof(MechJebModuleCustomInfoWindow).Name);
                if (oldWindows.Length > 0)
                {
                    _backup = new ConfigNode(BACKUP_NODE);
                    _backup.AddValue("FromVersion", global.GetValue("CustomWindowsVersion") ?? "-1");
                    foreach (ConfigNode oldWindow in oldWindows)
                        _backup.AddNode(oldWindow.CreateCopy());
                }

                CustomWindowsVersion = CUSTOM_WINDOWS_VERSION;
                RegenerateDefaultWindows = true;
                Profiler.EndSample();
                return;
            }

            //Load custom info windows, which are stored in our ConfigNode:
            ConfigNode[] windowNodes = global.GetNodes(typeof(MechJebModuleCustomInfoWindow).Name);
            HashSet<string> usedIds = UsedButtonKeys(false);
            foreach (ConfigNode windowNode in windowNodes)
            {
                var window = new MechJebModuleCustomInfoWindow(Core);

                ConfigNode.LoadObjectFromConfig(window, windowNode);

                // a window saved without an id takes it from its title; the copy of a window's node gets its own
                if (string.IsNullOrEmpty(windowNode.GetValue("id")))
                    window.id = IdFromTitle(window.title, usedIds);
                else if (!usedIds.Add(window.id))
                    usedIds.Add(window.id = MechJebModuleCustomInfoWindow.NewId());

                // migrate the pre-rename keys, the old keys are dropped on the next save
                // [ this should get deleted sometime after the 2.16 dev branch is released ]
                if (windowNode.HasValue("IsOverlayConfig") && bool.TryParse(windowNode.GetValue("IsOverlayConfig"), out bool loadedOverlay))
                    window.isOverlay = loadedOverlay;
                if (windowNode.HasValue("LockedConfig") && bool.TryParse(windowNode.GetValue("LockedConfig"), out bool loadedLocked))
                    window.windowLocked = loadedLocked;

                bool useOldConfig = true;
                if (windowNode.HasValue("enabledEditor"))
                {
                    if (bool.TryParse(windowNode.GetValue("enabledEditor"), out bool loadedEnabled))
                    {
                        window.EnabledEditor = loadedEnabled;
                        useOldConfig = false;
                        if (HighLogic.LoadedSceneIsEditor)
                            window.Enabled = loadedEnabled;
                    }
                }

                if (windowNode.HasValue("enabledFlight"))
                {
                    if (bool.TryParse(windowNode.GetValue("enabledFlight"), out bool loadedEnabled))
                    {
                        window.EnabledFlight = loadedEnabled;
                        useOldConfig = false;
                        if (HighLogic.LoadedSceneIsFlight)
                            window.Enabled = loadedEnabled;
                    }
                }

                if (useOldConfig)
                {
                    if (windowNode.HasValue("enabled"))
                    {
                        if (bool.TryParse(windowNode.GetValue("enabled"), out bool loadedEnabled))
                        {
                            window.Enabled = loadedEnabled;
                            window.EnabledEditor = window.Enabled;
                            window.EnabledFlight = window.Enabled;
                        }
                    }

                    window.EnabledEditor = window.Enabled;
                    window.EnabledFlight = window.Enabled;
                }

                window.items = new List<InfoItem>();

                if (windowNode.HasNode("items"))
                {
                    ConfigNode itemCollection = windowNode.GetNode("items");
                    ConfigNode[] itemNodes = itemCollection.GetNodes("InfoItem");
                    foreach (ConfigNode itemNode in itemNodes)
                    {
                        string id = itemNode.GetValue("id");
                        InfoItem match = InfoItem.Find(registry, id);
                        if (match != null) window.items.Add(match);
                        // an item of a module this game no longer has (a removed mod, a blacklisted module): the next save
                        // writes the window without it
                        else if (_reported.Add(window.id + "/" + id))
                            Print($"custom window \"{window.title}\": no info item \"{id}\" in this game, it is dropped from the window");
                    }
                }

                Core.AddComputerModuleLater(window);
            }

            Profiler.EndSample();
        }

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            Profiler.BeginSample("MechJebModuleCustomInfoEditor.OnSave");

            base.OnSave(local, type, global);

            //Save custom info windows within our ConfigNode:
            if (global == null)
            {
                Profiler.EndSample();
                return;
            }

            foreach (MechJebModuleCustomInfoWindow window in Core.GetComputerModules<MechJebModuleCustomInfoWindow>())
            {
                string name = typeof(MechJebModuleCustomInfoWindow).Name;
                ConfigNode windowNode = ConfigNode.CreateConfigFromObject(window, (int)Pass.GLOBAL, global.AddNode(name));
                // a title from a pasted sharing string or the text field must not break the file
                windowNode.SetValue("title", MuUtils.SanitizeConfigText(window.title));

                if (HighLogic.LoadedSceneIsEditor)
                    window.EnabledEditor = window.Enabled;
                if (HighLogic.LoadedSceneIsFlight)
                    window.EnabledFlight = window.Enabled;

                windowNode.AddValue("enabledFlight", window.EnabledFlight);
                windowNode.AddValue("enabledEditor", window.EnabledEditor);
            }

            if (_backup != null)
                global.AddNode(_backup.CreateCopy());

            Profiler.EndSample();
        }

        public override void OnStart(PartModule.StartState state) => editedWindow = Core.GetComputerModule<MechJebModuleCustomInfoWindow>();

        private static readonly Dictionary<Type, List<Tuple<MemberInfo, Attribute>>> _cache = new Dictionary<Type, List<Tuple<MemberInfo, Attribute>>>();

        // the skipped and dropped items already logged: every MechJeb part loads, several times a session
        private static readonly HashSet<string> _reported = new HashSet<string>();

        private void RegisterInfoItems(object obj)
        {
            Profiler.BeginSample("MechJebModuleCustomInfoEditor.RegisterInfoItems");

            Type objType = obj.GetType();

            if (!_cache.ContainsKey(objType))
            {
                _cache.Add(objType, new List<Tuple<MemberInfo, Attribute>>());

                foreach (MemberInfo member in objType.GetMembers(BindingFlags.GetField | BindingFlags.GetProperty | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy))
                {
                    foreach (Attribute attribute in member.GetCustomAttributes(true))
                    {
                        switch (attribute)
                        {
                            case ValueInfoItemAttribute _:
                                _cache[objType].Add(new Tuple<MemberInfo, Attribute>(member, attribute));
                                break;
                            case ActionInfoItemAttribute _:
                                _cache[objType].Add(new Tuple<MemberInfo, Attribute>(member, attribute));
                                break;
                            case ToggleInfoItemAttribute _:
                                _cache[objType].Add(new Tuple<MemberInfo, Attribute>(member, attribute));
                                break;
                            case GeneralInfoItemAttribute _:
                                _cache[objType].Add(new Tuple<MemberInfo, Attribute>(member, attribute));
                                break;
                            case EditableInfoItemAttribute _:
                                _cache[objType].Add(new Tuple<MemberInfo, Attribute>(member, attribute));
                                break;
                        }
                    }
                }
            }

            foreach ((MemberInfo member, Attribute attribute) in _cache[objType])
            {
                // a member that cannot be bound (a mod's action with parameters, say) loses its item, not the windows read after
                try
                {
                    switch (attribute)
                    {
                        case ValueInfoItemAttribute item:
                            _valueInfoItemStopwatch.Start();
                            registry.Add(new ValueInfoItem(obj, member, item));
                            _valueInfoItemStopwatch.Stop();
                            break;
                        case ActionInfoItemAttribute item:
                            _actionInfoItemStopwatch.Start();
                            registry.Add(new ActionInfoItem(obj, (MethodInfo)member, item));
                            _actionInfoItemStopwatch.Stop();
                            break;
                        case ToggleInfoItemAttribute item:
                            _toggleInfoItemStopwatch.Start();
                            registry.Add(new ToggleInfoItem(obj, member, item));
                            _toggleInfoItemStopwatch.Stop();
                            break;
                        case GeneralInfoItemAttribute item:
                            _generalInfoItemStopwatch.Start();
                            registry.Add(new GeneralInfoItem(obj, (MethodInfo)member, item));
                            _generalInfoItemStopwatch.Stop();
                            break;
                        case EditableInfoItemAttribute item:
                            _editableInfoItemStopwatch.Start();
                            registry.Add(new EditableInfoItem(obj, member, item));
                            _editableInfoItemStopwatch.Stop();
                            break;
                    }
                }
                catch (Exception e)
                {
                    // the item's stopwatch was left running
                    _valueInfoItemStopwatch.Stop();
                    _actionInfoItemStopwatch.Stop();
                    _toggleInfoItemStopwatch.Stop();
                    _generalInfoItemStopwatch.Stop();
                    _editableInfoItemStopwatch.Stop();

                    if (_reported.Add(objType.FullName + "." + member.Name))
                        Print($"cannot make the info item of {objType.Name}.{member.Name}, skipped: {e.Message}");
                }
            }

            Profiler.EndSample();
        }

        // the toolbar button ids in use: the other modules', and with customWindows the ids of this MechJeb's custom windows
        private HashSet<string> UsedButtonKeys(bool customWindows)
        {
            var used = new HashSet<string>();
            foreach (DisplayModule module in Core.GetComputerModules<DisplayModule>())
                if (customWindows || !(module is MechJebModuleCustomInfoWindow))
                    used.Add(MechJebModuleMenu.ButtonKey(module));
            return used;
        }

        // An id made from the title, numbered when it is taken: each MechJeb of the game gives the same windows the same
        // ids, with nothing saved yet. A title that leaves nothing a config file can hold gets a random id.
        private static string IdFromTitle(string title, HashSet<string> used)
        {
            string name = MechJebModuleMenu.GetCleanName(title ?? "");
            if (name.Length == 0 || MuUtils.SanitizeConfigText(name) != name)
                name = MechJebModuleCustomInfoWindow.NewId();

            string id = name;
            for (int n = 1; !used.Add(id); n++)
                id = name + "_" + n;
            return id;
        }

        internal void AddNewWindow()
        {
            editedWindow = new MechJebModuleCustomInfoWindow(Core);
            if (HighLogic.LoadedSceneIsEditor) editedWindow.ShowInEditor = true;
            if (HighLogic.LoadedSceneIsFlight) editedWindow.ShowInFlight = true;
            Core.AddComputerModule(editedWindow);
            editedWindow.Enabled = true;
            editedWindow.Dirty = true;
        }

        internal void RemoveCurrentWindow()
        {
            if (editedWindow == null) return;

            editedWindow.OnDestroy();
            Core.RemoveComputerModule(editedWindow);
            editedWindow = Core.GetComputerModule<MechJebModuleCustomInfoWindow>();
            selectedItemIndex = -1; // lets go of the removed window
            Dirty = true;           // the windows are saved by this module: the next save drops the removed one
        }

        // ---- editing actions, for MechJeb2.UI's editor ----

        // AddItem, MoveItem, RemoveItem and RemoveSelectedItem are the only changes to a window's item list: each is one edit (a click,
        // a drop, a read-out's "Add to a custom window"), which the new UI makes a commit of that list (the editor's
        // CustomWindowEditorView.ItemsTarget for the edited window, InfoItemMenu's per-window ItemList target for the others); the
        // editor's Remove and Move of the checked items make one commit of several.

        /// <summary>Adds a copy of registry item <paramref name="item"/> to the edited window at <paramref name="at"/> (-1 or past the end: last).</summary>
        internal void AddItem(InfoItem item, int at = -1) => AddItem(editedWindow, item, at);

        /// <summary>Adds a copy of registry item <paramref name="item"/> to <paramref name="window"/> at <paramref name="at"/> (-1 or past the end: last).</summary>
        internal void AddItem(MechJebModuleCustomInfoWindow window, InfoItem item, int at = -1)
        {
            if (window == null) return;
            List<InfoItem> items = window.items;
            if (at < 0 || at > items.Count) at = items.Count;
            items.Insert(at, item.ForWindow());
            // the selection stays on its item
            if (_selectedItemWindow == window && _selectedItemIndex >= at) _selectedItemIndex++;
            window.Dirty = true;
        }

        /// <summary>Moves the edited window's item <paramref name="from"/> to index <paramref name="to"/>; the selection follows its item.</summary>
        internal void MoveItem(int from, int to)
        {
            if (editedWindow == null) return;
            List<InfoItem> items = editedWindow.items;
            if (from < 0 || from >= items.Count || to < 0 || to >= items.Count || from == to) return;
            InfoItem item = items[from];
            items.RemoveAt(from);
            items.Insert(to, item);
            int selected = selectedItemIndex;
            if (selected == from) selectedItemIndex = to;
            else if (from < selected && selected <= to) selectedItemIndex = selected - 1;
            else if (to <= selected && selected < from) selectedItemIndex = selected + 1;
            editedWindow.Dirty = true;
        }

        /// <summary>The selected item when it is a header, so the editor can show its text field.</summary>
        internal HeaderInfoItem SelectedHeader() =>
            editedWindow != null && selectedItemIndex >= 0 && selectedItemIndex < editedWindow.items.Count
                ? editedWindow.items[selectedItemIndex] as HeaderInfoItem
                : null;

        internal void SetHeaderText(HeaderInfoItem header, string text)
        {
            if (header == null || header.Text == text) return;
            header.SetText(text);
            if (editedWindow != null) editedWindow.Dirty = true;
        }

        internal void RemoveSelectedItem()
        {
            if (editedWindow == null || selectedItemIndex < 0 || selectedItemIndex >= editedWindow.items.Count) return;
            editedWindow.items.RemoveAt(selectedItemIndex);
            selectedItemIndex = -1;
            editedWindow.Dirty = true;
        }

        /// <summary>Removes the edited window's item <paramref name="index"/>; the selection stays on its item (none if it was that one).</summary>
        internal void RemoveItem(int index)
        {
            if (editedWindow == null || index < 0 || index >= editedWindow.items.Count) return;
            editedWindow.items.RemoveAt(index);
            int selected = selectedItemIndex;
            if (selected == index) selectedItemIndex = -1;
            else if (selected > index) selectedItemIndex = selected - 1;
            editedWindow.Dirty = true;
        }

        /// <summary>Move the selected item up (-1) or down (+1) in the edited window.</summary>
        internal void MoveSelectedItem(int direction)
        {
            if (editedWindow == null || selectedItemIndex < 0 || selectedItemIndex >= editedWindow.items.Count) return;
            MoveItem(selectedItemIndex, selectedItemIndex + direction);
        }

        internal void SetBackgroundColor(Color c)
        {
            if (editedWindow == null || editedWindow.backgroundColor == c) return;
            editedWindow.backgroundColor = c;
            editedWindow.Dirty = true;
        }

        internal void SetTextColor(Color c)
        {
            if (editedWindow == null || editedWindow.text == c) return;
            editedWindow.text = c;
            editedWindow.Dirty = true;
        }

        /// <summary>The registry items of the selected category, sorted as the editor lists them.</summary>
        internal IEnumerable<InfoItem> ItemsOfCategory() => ItemsOfCategory(itemCategory);

        /// <summary>The registry items of <paramref name="category"/>, sorted as the editor lists them.</summary>
        internal IEnumerable<InfoItem> ItemsOfCategory(InfoItem.Category category)
        {
            // the registry only changes in OnLoad (which clears this), so the sorted list is kept per category
            int c = (int)category;
            if (_categoryItems == null) _categoryItems = new List<InfoItem>[categories.Length];
            return _categoryItems[c] ??
                   (_categoryItems[c] = registry.Where(it => it.category == category).OrderBy(it => it.localizedDescription).ToList());
        }

        private List<InfoItem>[] _categoryItems;

        public override string GetName() => CachedLocalizer.Instance.MechJebWindowEdTitle; //Custom Window Editor

        public override string IconName() => "Custom Window Editor";

        public MechJebModuleCustomWindowEditor(MechJebCore core)
            : base(core)
        {
            ShowInFlight = true;
            ShowInEditor = true;
        }

        private static readonly int[] _defaultPresets = { 0, 1, 2, 3, 4, 5, 6, 7, 10, 12 };

        public void AddDefaultWindows()
        {
            Profiler.BeginSample("MechJebModuleCustomWindowEditor.AddDefaultWindows");

            // every MechJeb of the game makes these windows before the first save: their ids come from their titles
            HashSet<string> usedIds = UsedButtonKeys(true);
            foreach (int preset in _defaultPresets)
            {
                MechJebModuleCustomInfoWindow window = CreateWindowFromSharingString(CustomWindowPresets.presets[preset].sharingString);
                window.Enabled = false;
                window.id = IdFromTitle(window.title, usedIds);
            }

            Profiler.EndSample();
        }

        public MechJebModuleCustomInfoWindow CreateWindowFromSharingString(string sharingString)
        {
            string[] lines = (sharingString ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || lines[0].Trim() != "--- MechJeb Custom Window ---")
            {
                ScreenMessages.PostScreenMessage(Localizer.Format("#MechJeb_WindowEd_CustomInfoWindow_Scrmsg2"), 3.0f,
                    ScreenMessageStyle.UPPER_RIGHT); //The clipboard doesn't hold a MechJeb custom window configuration.
                return null;
            }

            // parse first: nothing is registered until the string has been read
            var window = new MechJebModuleCustomInfoWindow(Core);
            int skipped = window.FromSharingString(lines, registry);
            Core.AddComputerModule(window);
            window.Enabled = true;

            if (skipped > 0)
            {
                ScreenMessages.PostScreenMessage(Localizer.Format("#MechJeb_WindowEd_CustomInfoWindow_Scrmsg3", skipped), 5.0f,
                    ScreenMessageStyle.UPPER_RIGHT); //<<1>> items of the pasted window are unknown and were left out.
            }

            return window;
        }
    }

    public class InfoItem
    {
        public readonly string name;
        public readonly string localizedName;
        public readonly string localizedTooltip;
        public readonly string description;
        public readonly string localizedDescription;
        public readonly bool showInEditor;
        public readonly bool showInFlight;

        public enum Category
        {
            Orbit,
            Surface,
            Vessel,
            Target,
            Recorder,
            Thrust,
            Rover,
            Misc,
            Hoverslam
        }

        public readonly Category category;

        [Persistent]
        public string id;

        public InfoItem() { }

        public InfoItem(InfoItemAttribute attribute)
        {
            name = attribute.name;
            localizedName = Localizer.Format(name);
            localizedTooltip = string.IsNullOrEmpty(attribute.tooltip) ? "" : Localizer.Format(attribute.tooltip);
            category = attribute.category;
            description = attribute.description;
            localizedDescription = Localizer.Format(description);
            showInEditor = attribute.showInEditor;
            showInFlight = attribute.showInFlight;
        }

        public virtual void UpdateItem() { }

        /// <summary>What a window gets when the editor adds this item: the shared item itself, or a copy for items with their own state.</summary>
        public virtual InfoItem ForWindow() => this;

        /// <summary>The name in the editor's list of a window's contents.</summary>
        public virtual string ListName => localizedDescription;

        /// <summary>The item a saved id names: the registry's, or a new header with the text the id holds.</summary>
        public static InfoItem Find(List<InfoItem> registry, string id)
        {
            if (id != null && id.StartsWith(HeaderInfoItem.ID_PREFIX, StringComparison.Ordinal))
                return new HeaderInfoItem(id.Substring(HeaderInfoItem.ID_PREFIX.Length));
            return registry.FirstOrDefault(item => item.id == id);
        }
    }

    // A header, or with no text a separator line, that the player puts between the items of a custom window. Each use is
    // its own instance (the other items are shared from the registry), and its text is saved in its id: "Header:Orbit".
    public class HeaderInfoItem : InfoItem
    {
        public const string ID_PREFIX = "Header:";

        public string Text { get; private set; }

        public HeaderInfoItem(string text = "")
            : base(new GeneralInfoItemAttribute("#MechJeb_WindowEd_HeaderItem", Category.Misc) { showInEditor = true }) //Header / separator
        {
            SetText(text);
        }

        public void SetText(string text)
        {
            // one line in the sharing string, and a value ConfigNode reads back whole
            text = MuUtils.SanitizeConfigText(text);
            Text = text;
            id   = ID_PREFIX + text;
        }

        public override InfoItem ForWindow() => new HeaderInfoItem(Text);

        public override string ListName => Text.Length == 0
            ? Localizer.Format("#MechJeb_WindowEd_Separator")              //Separator
            : Localizer.Format("#MechJeb_WindowEd_HeaderListName", Text); //Header: <<1>>
    }

    //A ValueInfoItem is an info item that shows the value of some field, or the return value of some method.
    public class ValueInfoItem : InfoItem
    {
        private readonly string units;
        private readonly string format;
        private readonly float width;
        public const string SI = "SI";
        public const string TIME = "TIME";
        public const string ANGLE = "ANGLE";
        public const string ANGLE_NS = "ANGLE_NS";
        public const string ANGLE_EW = "ANGLE_EW";
        private readonly int siSigFigs; //only used with the "SI" format
        private readonly int siMaxPrecision; //only used with the "SI" format
        private readonly int timeDecimalPlaces; //only used with the "TIME" format
        private readonly double scale; //numbers are multiplied by it before they are formatted

        private readonly Func<object, object> getValue;
        private static readonly Dictionary<MemberInfo, Func<object, object>> _getterCache = new Dictionary<MemberInfo, Func<object, object>>();
        private readonly object _obj;

        private string stringValue;
        private int cacheValidity = -1;
        public bool externalRefresh;


        // read access for another UI (MechJeb2.UI formats the value itself, without strings)
        public object Target => _obj;
        public MemberInfo Member { get; }
        public string Units => units;
        public string Format => format;
        public int SiSigFigs => siSigFigs;
        public int SiMaxPrecision => siMaxPrecision;
        public int TimeDecimalPlaces => timeDecimalPlaces;
        public double Scale => scale;
        public float Width => width;

        /// <summary>The value as the item shows it.</summary>
        public string StringValue
        {
            get
            {
                if (!externalRefresh) UpdateItemCache();
                return stringValue;
            }
        }

        public ValueInfoItem(object obj, MemberInfo member, ValueInfoItemAttribute attribute)
            : base(attribute)
        {
            Profiler.BeginSample("ValueInfoItem.ValueInfoItem");

            id = GetType().Name.Replace("InfoItem", "") + ":" + obj.GetType().Name.Replace("MechJebModule", "") + "." + member.Name;

            units = attribute.units;
            format = attribute.format;
            siSigFigs = attribute.siSigFigs;
            siMaxPrecision = attribute.siMaxPrecision;
            timeDecimalPlaces = attribute.timeDecimalPlaces;
            scale = attribute.scale;
            width = attribute.width;


            _obj = obj;
            Member = member;

            if (!_getterCache.ContainsKey(member))
                _getterCache.Add(member, CompileAccessor(obj, member));

            getValue = _getterCache[member];


            Profiler.EndSample();
        }

        private Func<object, object> CompileAccessor(object obj, MemberInfo member)
        {
            Profiler.BeginSample("ValueInfoItem.CompileAccessor");

            Type objType = obj.GetType();
            var dynamicMethod = new DynamicMethod("GetMemberValue", typeof(object), new[] { typeof(object) }, objType, true);

            ILGenerator il = dynamicMethod.GetILGenerator();

            // Load the argument (object)
            il.Emit(OpCodes.Ldarg_0);
            // Cast it to the correct type
            il.Emit(OpCodes.Castclass, objType);

            switch (member)
            {
                case MethodInfo methodInfo:
                    il.Emit(OpCodes.Callvirt, methodInfo);
                    break;
                case PropertyInfo propertyInfo:
                    il.Emit(OpCodes.Callvirt, propertyInfo.GetGetMethod());
                    break;
                case FieldInfo fieldInfo:
                    il.Emit(OpCodes.Ldfld, fieldInfo);
                    break;
                default:
                    throw new ArgumentException("MemberInfo must be of type MethodInfo, PropertyInfo, or FieldInfo", nameof(member));
            }

            // Box the value if necessary
            if (member is PropertyInfo { PropertyType: { IsValueType: true } } ||
                member is FieldInfo { FieldType      : { IsValueType: true } } ||
                member is MethodInfo { ReturnType    : { IsValueType: true } })
            {
                il.Emit(OpCodes.Box, member switch
                {
                    PropertyInfo p => p.PropertyType,
                    FieldInfo f    => f.FieldType,
                    _              => ((MethodInfo)member).ReturnType
                });
            }

            // Return the value
            il.Emit(OpCodes.Ret);

            var @delegate = (Func<object, object>)dynamicMethod.CreateDelegate(typeof(Func<object, object>));

            Profiler.EndSample();

            return @delegate;
        }

        private string GetStringValue(object value)
        {
            if (value == null) return "null";

            if (value is string) return $"{(string)value} {units}";

            if (value is int || value is long || value is bool) return $"{value} {units}";

            double doubleValue = -999;
            if (value is double) doubleValue = (double)value;
            else if (value is float) doubleValue = (float)value;
            else if (value is MovingAverage) doubleValue = (MovingAverage)value;
            else if (value is Vector3d) doubleValue = ((Vector3d)value).magnitude;
            else if (value is Vector3) doubleValue = ((Vector3)value).magnitude;
            else if (value is EditableDouble) doubleValue = (EditableDouble)value;
            else if (value is IConvertible) doubleValue = Convert.ToDouble(value); // the other numeric types
            doubleValue *= scale;

            if (format == TIME) return GuiUtils.TimeToDHMS(doubleValue, timeDecimalPlaces);
            if (format == ANGLE) return Coordinates.AngleToDMS(doubleValue);
            if (format == ANGLE_NS) return Coordinates.AngleToDMS(doubleValue) + (doubleValue > 0 ? " N" : " S");
            if (format == ANGLE_EW) return Coordinates.AngleToDMS(doubleValue) + (doubleValue > 0 ? " E" : " W");
            if (format == SI) return doubleValue.ToSI(siSigFigs, siMaxPrecision) + units;
            return doubleValue.ToString(format) + " " + units;
        }

        private void UpdateItemCache()
        {
            int frameCount = Time.frameCount;
            if (frameCount != cacheValidity)
            {
                object value = getValue(_obj);
                // only a string can be a localization tag; a number would just cost a failed lookup
                string s = GetStringValue(value);
                stringValue = value is string ? Localizer.Format(s) : s;
                cacheValidity = frameCount;
            }
        }

        public override void UpdateItem()
        {
            externalRefresh = true;
            cacheValidity = 0;
            UpdateItemCache();
        }
    }

    public class ActionInfoItem : InfoItem
    {
        private readonly Action action;

        /// <summary>The module the action engages and disengages, when its attribute names a label for the engaged state; else null.</summary>
        public readonly ComputerModule EngagedModule;

        /// <summary>The label while <see cref="EngagedModule"/> is enabled.</summary>
        public readonly string LocalizedEngagedName;

        public ActionInfoItem(object obj, MethodInfo method, ActionInfoItemAttribute attribute)
            : base(attribute)
        {
            Profiler.BeginSample("ActionInfoItem.ActionInfoItem");

            id = GetType().Name.Replace("InfoItem", "") + ":" + obj.GetType().Name.Replace("MechJebModule", "") + "." + method.Name;

            action = (Action)Delegate.CreateDelegate(typeof(Action), obj, method);

            if (!string.IsNullOrEmpty(attribute.engagedName) && obj is ComputerModule module)
            {
                EngagedModule        = module;
                LocalizedEngagedName = Localizer.Format(attribute.engagedName);
            }


            Profiler.EndSample();
        }

        public void Invoke() => action();
    }

    public class ToggleInfoItem : InfoItem
    {
        private readonly object obj;
        private readonly MemberInfo member;

        public ToggleInfoItem(object obj, MemberInfo member, ToggleInfoItemAttribute attribute)
            : base(attribute)
        {
            Profiler.BeginSample("ToggleInfoItem.ToggleInfoItem");

            id = GetType().Name.Replace("InfoItem", "") + ":" + obj.GetType().Name.Replace("MechJebModule", "") + "." + member.Name;

            this.obj = obj;
            this.member = member;


            Profiler.EndSample();
        }

        // compiled once per member: reflection's GetValue boxes the bool on every read, and toggles are read every frame
        private static readonly Dictionary<MemberInfo, Func<object, bool>> _getters = new Dictionary<MemberInfo, Func<object, bool>>();
        private static readonly Dictionary<MemberInfo, Action<object, bool>> _setters = new Dictionary<MemberInfo, Action<object, bool>>();
        private Func<object, bool> _get;
        private Action<object, bool> _set;

        public bool Value
        {
            get
            {
                if (!(member is FieldInfo || member is PropertyInfo)) return false;
                if (_get == null && !_getters.TryGetValue(member, out _get))
                    _getters[member] = _get = (Func<object, bool>)CompileAccessor(member, true, typeof(Func<object, bool>));
                return _get(obj);
            }
            set
            {
                if (!(member is FieldInfo || member is PropertyInfo)) return;
                if (_set == null && !_setters.TryGetValue(member, out _set))
                    _setters[member] = _set = (Action<object, bool>)CompileAccessor(member, false, typeof(Action<object, bool>));
                _set(obj, value);
            }
        }

        private static Delegate CompileAccessor(MemberInfo m, bool get, Type delegateType)
        {
            Type owner = m.DeclaringType;
            Type[] args = get ? new[] { typeof(object) } : new[] { typeof(object), typeof(bool) };
            var dm = new DynamicMethod((get ? "get_" : "set_") + m.Name, get ? typeof(bool) : null, args, owner, true);
            ILGenerator il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, owner);
            if (!get) il.Emit(OpCodes.Ldarg_1);
            switch (m)
            {
                case FieldInfo f:
                    il.Emit(get ? OpCodes.Ldfld : OpCodes.Stfld, f);
                    break;
                case PropertyInfo p:
                    il.Emit(OpCodes.Callvirt, get ? p.GetGetMethod(true) : p.GetSetMethod(true));
                    break;
            }
            il.Emit(OpCodes.Ret);
            return dm.CreateDelegate(delegateType);
        }
    }

    // Its id is the method's name, which saved custom windows hold. The methods are empty: MechJeb2.UI builds MechJeb's items
    // by id, and shows another mod's item as its name only.
    public class GeneralInfoItem : InfoItem
    {
        private readonly object obj;

        public GeneralInfoItem(object obj, MethodInfo method, GeneralInfoItemAttribute attribute)
            : base(attribute)
        {
            Profiler.BeginSample("GeneralInfoItem.GeneralInfoItem");

            id = GetType().Name.Replace("InfoItem", "") + ":" + obj.GetType().Name.Replace("MechJebModule", "") + "." + method.Name;

            this.obj = obj;

            Profiler.EndSample();
        }

        /// <summary>The module the item's method belongs to (for another UI's native version of the item).</summary>
        public object Target => obj;

        public override void UpdateItem()
        {
            if (obj is MechJebModuleInfoItems items)
                items.UpdateItems();
        }
    }

    public class EditableInfoItem : InfoItem
    {
        public readonly string rightLabel;
        public readonly float width;
        public readonly bool expandWidth;
        private readonly IEditable val;
        public IEditable Editable => val;

        public EditableInfoItem(object obj, MemberInfo member, EditableInfoItemAttribute attribute)
            : base(attribute)
        {
            Profiler.BeginSample("EditableInfoItem.EditableInfoItem");

            id = GetType().Name.Replace("InfoItem", "") + ":" + obj.GetType().Name.Replace("MechJebModule", "") + "." + member.Name;

            rightLabel = attribute.rightLabel;
            width = attribute.width;
            expandWidth = attribute.expandWidth;


            if (member is FieldInfo) val = (IEditable)((FieldInfo)member).GetValue(obj);
            else if (member is PropertyInfo) val = (IEditable)((PropertyInfo)member).GetValue(obj, new object[] { });

            Profiler.EndSample();
        }
    }

    [MeansImplicitUse]
    public abstract class InfoItemAttribute : Attribute
    {
        public readonly string name; //the name displayed in the info window
        public InfoItem.Category category;
        public string description = ""; //the description shown in the window editor list
        public string tooltip = ""; //localization key for the hover tooltip on the live item (empty = no tooltip)
        public bool showInEditor = false;
        public bool showInFlight = true;

        public InfoItemAttribute(string name, InfoItem.Category category)
        {
            this.name = name;
            this.category = category;
            description = name; //description defaults to name, but can be set to be something different
        }
    }

    //Apply this attribute to a field or method to make the field or method eligible to be made into a ValueInfoItem
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public class ValueInfoItemAttribute : InfoItemAttribute
    {
        public string units = "";
        public string format = "";
        public int siSigFigs = 4;
        public readonly int siMaxPrecision = -33;
        public int timeDecimalPlaces = 0;
        public float width = -1;

        // multiplies the value before it is formatted: 1000 shows a member in kN as N, so that SI can pick the prefix
        public double scale = 1;

        public ValueInfoItemAttribute(string name, InfoItem.Category category) : base(name, category) { }
    }

    //Apply this attribute to a method to make the method callable via an ActionInfoItem
    [AttributeUsage(AttributeTargets.Method)]
    public class ActionInfoItemAttribute : InfoItemAttribute
    {
        /// <summary>
        /// For an action that turns its module on and off: the label while the module is enabled ("Disengage …"). The button
        /// is then the window's main action while the module is off, and a destructive one while it is on.
        /// </summary>
        public string engagedName;

        public ActionInfoItemAttribute(string name, InfoItem.Category category) : base(name, category) { }
    }

    //Apply this attribute to a boolean to make the boolean toggleable via a ToggleInfoItem
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class ToggleInfoItemAttribute : InfoItemAttribute
    {
        public ToggleInfoItemAttribute(string name, InfoItem.Category category) : base(name, category) { }
    }

    //Apply this attribute to a method to indicate that it is a method that will draw
    //an InfoItem
    [AttributeUsage(AttributeTargets.Method)]
    public class GeneralInfoItemAttribute : InfoItemAttribute
    {
        public GeneralInfoItemAttribute(string name, InfoItem.Category category) : base(name, category) { }
    }

    //Apply this attribute to a IEditable to make the contents editable via an EditableInfoItem
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class EditableInfoItemAttribute : InfoItemAttribute
    {
        public string rightLabel = "";
        public float width = 100;
        public bool expandWidth = false;

        public EditableInfoItemAttribute(string name, InfoItem.Category category) : base(name, category) { }
    }

    public static class CustomWindowPresets
    {
        public struct Preset
        {
            public string name;
            public string sharingString;
        }

        public static readonly Preset[] presets =
        {
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname1"), //Orbit Info
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname1") + @"
Show in: flight
Value:VesselState.SpeedOrbital
Value:VesselState.OrbitApA
Value:VesselState.OrbitPeA
Value:VesselState.OrbitPeriod
Value:VesselState.OrbitTimeToAp
Value:VesselState.OrbitTimeToPe
Value:VesselState.OrbitSemiMajorAxis
Value:VesselState.OrbitInclination
Value:VesselState.OrbitEccentricity
Value:VesselState.OrbitLAN
Value:VesselState.OrbitArgumentOfPeriapsis
Value:VesselState.AngleToPrograde
Value:InfoItems.RelativeInclinationToTarget
-----------------------------" //Orbit Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname2"), //Surface Info
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname2") + @"
Show in: flight
Value:VesselState.AltitudeASL
Value:VesselState.AltitudeTrue
Value:VesselState.Pitch
Value:VesselState.Heading
Value:VesselState.Roll
Value:VesselState.SpeedSurface
Value:VesselState.SpeedVertical
Value:VesselState.SpeedSurfaceHorizontal
Value:InfoItems.GetCoordinateString
Value:InfoItems.CurrentBiome
-----------------------------" //Surface Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname3"), //Vessel Info
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname3") + @"
Show in: flight editor
Value:InfoItems.MaxAcceleration
Value:InfoItems.CurrentAcceleration
Value:InfoItems.MaxThrust
Value:InfoItems.VesselMass
Value:InfoItems.SurfaceTWR
Value:InfoItems.CrewCapacity
-----------------------------" //Vessel Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname4"), //Delta-V Stats
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname4") + @"
Show in: flight editor
Toggle:StageStats.DVLinearThrust
Value:InfoItems.StageDeltaVAtmosphereAndVac
Value:InfoItems.TotalDeltaVAtmosphereAndVac
General:InfoItems.AllStageStats
-----------------------------" //Delta-V Stats
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname5"), //Ascent Stats
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname5") + @"
Show in: flight
Value:FlightRecorder.DeltaVExpended
Value:FlightRecorder.GravityLosses
Value:FlightRecorder.DragLosses
Value:FlightRecorder.SteeringLosses
Value:FlightRecorder.TimeSinceMark
Value:FlightRecorder.PhaseAngleFromMark
Value:FlightRecorder.GroundDistanceFromMark
-----------------------------" //Ascent Stats
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname6"), //Rendezvous Info
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname6") + @"
Show in: flight
Value:InfoItems.TargetTimeToClosestApproach
Value:InfoItems.TargetClosestApproachDistance
Value:InfoItems.TargetClosestApproachRelativeVelocity
Value:InfoItems.TargetDistance
Value:InfoItems.TargetRelativeVelocity
Value:InfoItems.RelativeInclinationToTarget
Value:InfoItems.PhaseAngle
Value:InfoItems.SynodicPeriod
-----------------------------" //Rendezvous Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname7"), //Landing Info
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname7") + @"
Show in: flight
Value:VesselState.AltitudeTrue
Value:VesselState.SpeedVertical
Value:VesselState.SpeedSurfaceHorizontal
Value:InfoItems.SurfaceTWR
Action:TargetController.PickPositionTargetOnMap
Value:InfoItems.TargetDistance
Value:InfoItems.CurrentBiome
-----------------------------" //Landing Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname8"), //"Target Orbit Info"
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname8") + @"
Show in: flight
Value:InfoItems.TargetPeriapsis
Value:InfoItems.TargetApoapsis
Value:InfoItems.TargetInclination
Value:InfoItems.TargetEccentricity
Value:InfoItems.TargetSMA
Value:InfoItems.TargetLAN
Value:InfoItems.TargetAoP
Value:InfoItems.TargetOrbitPeriod
Value:InfoItems.TargetOrbitTimeToAp
Value:InfoItems.TargetOrbitTimeToPe
Value:InfoItems.TargetOrbitSpeed
Value:InfoItems.RelativeInclinationToTarget
-----------------------------" //Target Orbit Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname9"), //Stopwatch
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname9") + @"
Show in: flight
Action:FlightRecorder.Mark
Value:FlightRecorder.TimeSinceMark
Value:VesselState.Time
-----------------------------" //Stopwatch
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname10"), //"Surface Navigation"
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname10") + @"
Show in: flight
Action:TargetController.PickPositionTargetOnMap
Value:InfoItems.TargetDistance
Value:InfoItems.HeadingToTarget
Value:TargetController.GetPositionTargetString
-----------------------------" //Surface Navigation
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname11"), //"Atmosphere Info"
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname11") + @"
Show in: flight
Value:VesselState.AoA
Value:VesselState.AoS
Value:VesselState.AoD
Value:VesselState.Mach
Value:VesselState.DynamicPressure
Value:VesselState.MaxDynamicPressure
Value:VesselState.DragForce
Value:VesselState.LiftForce
Value:VesselState.DragCoefficient
Value:VesselState.AreaDrag
Value:VesselState.IntakeAir
Value:VesselState.IntakeAirAllIntakes
Value:VesselState.IntakeAirNeeded
Value:VesselState.AtmosphericDensityInGrams
Value:InfoItems.AtmosphericPressure
Value:VesselState.TerminalVelocity
-----------------------------" //Atmosphere Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname12"), //"Maneuver Node Info"
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname12") + @"
Show in: flight
Value:InfoItems.TimeToManeuverNode
Value:InfoItems.NextManeuverNodeDeltaV
Value:InfoItems.NextManeuverNodeBurnTime
-----------------------------" //Maneuver Node Info
            },
            new Preset
            {
                name = Localizer.Format("#MechJeb_WindowEd_Presetname13"), //"Hoverslam Info"
                sharingString =
                    @"--- MechJeb Custom Window ---
Name: " + Localizer.Format("#MechJeb_WindowEd_Presetname13") + @"
Show in: flight
" + HeaderInfoItem.ID_PREFIX + Localizer.Format("#MechJeb_WindowEd_HoverslamPrediction") + @"
Value:HoverslamSimulation.Impact
Value:HoverslamSimulation.Ignition
Value:HoverslamSimulation.Touchdown
Value:HoverslamSimulation.HoverslamDeltaV
" + HeaderInfoItem.ID_PREFIX + @"
Value:HoverslamSimulation.HoverslamCoordinates
Value:HoverslamSimulation.Biome
Value:HoverslamSimulation.Slope
Value:HoverslamSimulation.TerrainAltitude
Toggle:HoverslamSimulation.MapLandingPrediction
" + HeaderInfoItem.ID_PREFIX + Localizer.Format("#MechJeb_WindowEd_HoverslamSettings") + @"
Editable:HoverslamSimulation.VerticalAltitude
Editable:HoverslamSimulation.VerticalAuthority
Editable:HoverslamAutopilot.TouchdownSpeed
Editable:HoverslamAutopilot.PWMPulseWidth
Editable:HoverslamAutopilot.IgnitionLead
Editable:HoverslamSimulation.SimRecalcInterval
Toggle:HoverslamAutopilot.AutoWarp
Toggle:HoverslamAutopilot.HoldUpright
Toggle:HoverslamAutopilot.Autostage
" + HeaderInfoItem.ID_PREFIX + Localizer.Format("#MechJeb_WindowEd_HoverslamAutopilot") + @"
Action:HoverslamAutopilot.ToggleEnabled
Value:HoverslamAutopilot.HoverslamState
-----------------------------" //Hoverslam Info
            }
        };
    }
}
