extern alias JetBrainsAnnotations;
using System;
using JetBrainsAnnotations::JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Profiling;

namespace MuMech
{
    public class DisplayModule : ComputerModule
    {
        // false for sub-windows which are opened from another window instead of from the menu / toolbar
        public virtual bool ShowInMenu => true;

        protected override bool SavesEnabled => true;

        // A window split from the module that does its work (SmartASS, Translatron, Warp Helper): that module's type name.
        // MechJebCore loads the window's settings from that module's node until the window has its own (they were saved there
        // before the split) and gates it with that module's part cfg entry.
        public virtual string LogicModuleName => null;

        // the module whose controller users make the window's menu entry show as active
        protected virtual ComputerModule ActiveUser => this;

        public Rect WindowPos
        {
            get => !HighLogic.LoadedSceneIsEditor
                ? new Rect(WindowVector.x, WindowVector.y, WindowVector.z, WindowVector.w)
                : new Rect(WindowVectorEditor.x, WindowVectorEditor.y, WindowVectorEditor.z, WindowVectorEditor.w);

            protected set
            {
                var newPos = new Vector4(
                    Math.Min(Math.Max(value.x, 0), GuiUtils.ScaledScreenWidth - value.width),
                    Math.Min(Math.Max(value.y, 0), GuiUtils.ScaledScreenHeight - value.height),
                    value.width, value.height
                );
                newPos.x = Mathf.Clamp(newPos.x, 10 - value.width, GuiUtils.ScaledScreenWidth - 10);
                newPos.y = Mathf.Clamp(newPos.y, 10 - value.height, GuiUtils.ScaledScreenHeight - 10);

                if (!HighLogic.LoadedSceneIsEditor)
                {
                    if (WindowVector != newPos)
                    {
                        Dirty = true;
                        WindowVector = newPos;
                    }
                }
                else
                {
                    if (WindowVectorEditor != newPos)
                    {
                        Dirty = true;
                        WindowVectorEditor = newPos;
                    }
                }
            }
        }

        // Persistence is via a Vector4 since ConfigNode doesn't know how to serialize Rects
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public Vector4 WindowVector = new Vector4(10, 40, 0, 0);

        // Persistence is via a Vector4 since ConfigNode doesn't know how to serialize Rects
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public Vector4 WindowVectorEditor = new Vector4(10, 40, 0, 0);

        /// <summary>The screen the window is on in flight: 1 is the main screen, 2 is SideView's second screen.</summary>
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public int WindowScreen = 1;

        /// <summary>The screen the window is on in the editor: 1 is the main screen, 2 is SideView's second screen.</summary>
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public int WindowScreenEditor = 1;

        /// <summary>The window's position and size on SideView's screen in flight (a Vector4 like <see cref="WindowVector"/>).</summary>
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public Vector4 WindowVector2 = new Vector4(10, 40, 0, 0);

        /// <summary>The window's position and size on SideView's screen in the editor (a Vector4 like <see cref="WindowVector"/>).</summary>
        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public Vector4 WindowVector2Editor = new Vector4(10, 40, 0, 0);

        /// <summary>The screen the window is on in this scene: <see cref="WindowScreen"/> in flight, <see cref="WindowScreenEditor"/> in the editor.</summary>
        internal int WindowScreenHere
        {
            get => HighLogic.LoadedSceneIsEditor ? WindowScreenEditor : WindowScreen;
            set
            {
                if (HighLogic.LoadedSceneIsEditor) WindowScreenEditor = value;
                else WindowScreen = value;
            }
        }

        /// <summary>
        /// The window's stored position and size on <paramref name="screen"/> in this scene: <see cref="WindowVector2"/> or
        /// <see cref="WindowVector2Editor"/> for screen 2, <see cref="WindowVector"/> or <see cref="WindowVectorEditor"/> otherwise.
        /// </summary>
        internal Vector4 WindowVectorOn(int screen)
        {
            if (screen == 2) return HighLogic.LoadedSceneIsEditor ? WindowVector2Editor : WindowVector2;
            return HighLogic.LoadedSceneIsEditor ? WindowVectorEditor : WindowVector;
        }

        /// <summary>Stores the window's position and size on <paramref name="screen"/> in this scene (see <see cref="WindowVectorOn"/>).</summary>
        internal void SetWindowVectorOn(int screen, Vector4 value)
        {
            if (screen == 2)
            {
                if (HighLogic.LoadedSceneIsEditor) WindowVector2Editor = value;
                else WindowVector2 = value;
            }
            else if (HighLogic.LoadedSceneIsEditor) WindowVectorEditor = value;
            else WindowVector = value;
        }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        // ReSharper disable once InconsistentNaming
        public bool showInFlight = true;

        public bool ShowInFlight
        {
            get => showInFlight;
            set
            {
                if (showInFlight != value)
                {
                    showInFlight = value;
                    Dirty = true;
                }
            }
        }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        // ReSharper disable once InconsistentNaming
        public bool showInEditor;

        public bool ShowInEditor
        {
            get => showInEditor;
            set
            {
                if (showInEditor == value) return;
                showInEditor = value;
                Dirty = true;
            }
        }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        // ReSharper disable once InconsistentNaming
        public bool webOnly;

        /// <summary>
        /// The window is shown only in a web page on the agent bridge, not on the game's screen. It lasts while the window is open and
        /// the bridge serves a page: a closed window opens in the game again, and one whose page stopped stays in the game.
        /// </summary>
        public bool WebOnly
        {
            get => webOnly;
            set
            {
                if (webOnly == value) return;
                webOnly = value;
                Dirty = true;
            }
        }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        // ReSharper disable once InconsistentNaming
        public bool isOverlay;

        public bool IsOverlay
        {
            get => isOverlay;
            set
            {
                if (isOverlay == value) return;
                isOverlay = value;
                Dirty = true;
            }
        }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        // ReSharper disable once InconsistentNaming
        public bool windowLocked;

        public bool WindowLocked
        {
            get => windowLocked;
            set
            {
                if (windowLocked == value) return;
                windowLocked = value;
                Dirty = true;
            }
        }

        internal bool EnabledEditor;
        internal bool EnabledFlight;

        public bool ShowInCurrentScene => HighLogic.LoadedSceneIsEditor ? showInEditor : showInFlight;

        protected DisplayModule(MechJebCore core)
            : base(core)
        {
        }

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnSave(local, type, global);

            if (global != null)
            {
                // the global settings are shared across saves, so a TechLocked window must not record itself as closed
                if (HighLogic.LoadedSceneIsEditor && !TechLocked)
                    EnabledEditor = Enabled;
                if (HighLogic.LoadedSceneIsFlight && !TechLocked)
                    EnabledFlight = Enabled;

                global.AddValue("enabledEditor", EnabledEditor);
                global.AddValue("enabledFlight", EnabledFlight);
            }
            //            if (global != null) global.AddValue("locked", locked);
        }

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);

            bool useOldConfig = true;
            if (global != null && global.HasValue("enabledEditor"))
            {
                if (bool.TryParse(global.GetValue("enabledEditor"), out bool loadedEnabled))
                {
                    EnabledEditor = loadedEnabled;
                    useOldConfig = false;
                    if (HighLogic.LoadedSceneIsEditor)
                        Enabled = loadedEnabled;
                }
            }

            if (global != null && global.HasValue("enabledFlight"))
            {
                if (bool.TryParse(global.GetValue("enabledFlight"), out bool loadedEnabled))
                {
                    EnabledFlight = loadedEnabled;
                    useOldConfig = false;
                    if (HighLogic.LoadedSceneIsFlight)
                        Enabled = loadedEnabled;
                }
            }

            if (useOldConfig)
            {
                if (global != null && global.HasValue("enabled"))
                {
                    if (bool.TryParse(global.GetValue("enabled"), out bool loadedEnabled))
                    {
                        Enabled = loadedEnabled;
                    }
                }

                EnabledEditor = Enabled;
                EnabledFlight = Enabled;
            }

            //            if (global != null && global.HasValue("locked"))
            //            {
            //                bool loadedLocked;
            //                if (bool.TryParse(global.GetValue("locked"), out loadedLocked)) locked = loadedLocked;
            //            }
        }

        private ComputerModule[] _makesActive;

        /// <summary>
        ///     Whether the autopilot this window drives is engaged, whoever engaged it (this window, another module, kOS): the menu
        ///     shows the window active then.
        /// </summary>
        protected virtual bool AutopilotEngaged => false;

        public virtual bool IsActive()
        {
            if (AutopilotEngaged) return true;

            _makesActive ??= new ComputerModule[] { Core.Attitude, Core.Thrust, Core.Rover, Core.Node, Core.RCS, Core.Rcsbal };

            bool active = false;
            for (int i = 0; i < _makesActive.Length; i++)
            {
                ComputerModule m = _makesActive[i];
                if (m == null) continue;

                if (active |= m.Users.RecursiveUser(ActiveUser))
                    break;

                // the RCS controller's translation users (docking, SmartRcs) are in its second pool
                if (m is MechJebModuleRCSController rcs && (active |= rcs.VelocityUsers.RecursiveUser(ActiveUser)))
                    break;
            }

            return active;
        }

        public virtual string GetName() => "Display Module";

        public virtual string IconName() => "Display Module Icon";
    }
}
