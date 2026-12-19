extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using UnityEngine;
using UnityEngine.Profiling;
using UnityToolbag;
using Debug = UnityEngine.Debug;
using Logger = MechJebLib.Utils.Logger;

namespace MuMech
{
    public class MechJebCore : PartModule
    {
        private readonly List<ComputerModule> _unorderedComputerModules = new List<ComputerModule>();
        private readonly List<ComputerModule> _modulesToLoad = new List<ComputerModule>();

        private readonly Dictionary<Type, List<ComputerModule>> _sortedModules = new Dictionary<Type, List<ComputerModule>>();
        private readonly Dictionary<object, List<DisplayModule>> _sortedDisplayModules = new Dictionary<object, List<DisplayModule>>();

        // Reference to the parts base config. See Onload for explanation
        private static readonly Dictionary<string, ConfigNode> _savedConfig = new Dictionary<string, ConfigNode>();

        private readonly List<Callback> _postDrawQueue = new List<Callback>();

        private static List<Type> _moduleRegistry;

        // every module has passed UnlockCheck: Update stops asking until a module is added or reloaded
        private bool _allUnlockChecked;

        private bool _ready;

        public MechJebModulePSGAutopilot PSGAutopilot;
        public MechJebModulePSGSimulation PSGSimulation;
        public MechJebModuleAttitudeController Attitude;
        public MechJebModuleStagingController Staging;
        public MechJebModuleThrustController Thrust;
        public MechJebModuleTargetController Target;
        public MechJebModuleWarpController Warp;
        public MechJebModuleRCSController RCS;
        public MechJebModuleRCSBalancer Rcsbal;
        public MechJebModuleRoverController Rover;
        public MechJebModuleNodeExecutor Node;
        public MechJebModuleSolarPanelController Solarpanel;
        public MechJebModuleDeployableAntennaController AntennaControl;
        public MechJebModuleLandingAutopilot Landing;
        public MechJebModuleSettings Settings;
        public MechJebModuleStageStats StageStats;
        public MechJebModuleAscentSettings AscentSettings;
        public MechJebModuleLaunchCountdown LaunchCountdown;
        public MechJebModuleSpinupController Spinup;
        public MechJebModuleHoverslamSimulation Hoverslam;
        public MechJebModuleSmartASS SmartASS;
        public IAscentAutopilot Ascent => AscentSettings.AscentAutopilot;

        public VesselState VesselState;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "MechJeb")]
        [UI_Toggle(disabledText = "#MechJeb_Disabled", enabledText = "#MechJeb_Enabled")]
        //DisabledEnabled
        public bool running = true;

        private Vessel _controlledVessel; //keep track of which vessel we've added our onFlyByWire callback to
        public string version = "";
        private static string _cachedVersion;
        private bool _deactivateControl;
        private float _currentThrottle; // To maintain throttle when controls deactivated

        [UsedImplicitly]
        public MechJebCore MasterMechJeb => vessel.GetMasterMechJeb();

        // Lets other mods (RemoteTech, RP-1...) take the flight controls from MechJeb: while it is set, no module's Drive runs, so
        // MechJeb neither steers, throttles nor translates, and the throttle stays where it was. It cuts only that: the modules'
        // OnFixedUpdate and OnUpdate still run, so autostaging, time warp, deployables and the SAS and RCS action groups
        // that an engaged autopilot toggles go on.
        [UsedImplicitly]
        public bool DeactivateControl
        {
            get
            {
                MechJebCore mj = vessel.GetMasterMechJeb();
                return !(mj is null) && vessel.GetMasterMechJeb()._deactivateControl;
            }
            set
            {
                MechJebCore mj = vessel.GetMasterMechJeb();
                if (mj == null) return;

                if (value && !mj._deactivateControl && mj._controlledVessel != null)
                    mj._controlledVessel.ctrlState.mainThrottle = mj._currentThrottle;

                mj._deactivateControl = value;
            }
        }

        [KSPField]
        private ConfigNode _partSettings;

        [KSPField(isPersistant = false)]
        public bool eduMode;

        public bool RssMode => Settings.RssMode;

        public bool ShowGui { get; private set; } = true;

        [KSPAction("#MechJeb_OrbitPrograde")] //Orbit Prograde
        public void OnOrbitProgradeAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.PROGRADE);

        [KSPAction("#MechJeb_OrbitRetrograde")] //Orbit Retrograde
        public void OnOrbitRetrogradeAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.RETROGRADE);

        [KSPAction("#MechJeb_OrbitNormal")] //Orbit Normal
        public void OnOrbitNormalAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.NORMAL_PLUS);

        [KSPAction("#MechJeb_OrbitAntinormal")] //Orbit Antinormal
        public void OnOrbitAntinormalAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.NORMAL_MINUS);

        [KSPAction("#MechJeb_OrbitRadialIn")] //Orbit Radial In
        public void OnOrbitRadialInAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.RADIAL_MINUS);

        [KSPAction("#MechJeb_OrbitRadialOut")] //Orbit Radial Out
        public void OnOrbitRadialOutAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.RADIAL_PLUS);

        [KSPAction("#MechJeb_OrbitKillRotation")] //Orbit Kill Rotation
        public void OnKillRotationAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.KILLROT);

        [KSPAction("#MechJeb_DeactivateSmartACS")] //Deactivate SmartACS
        public void OnDeactivateSmartASSAction(KSPActionParam param) => EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target.OFF);

        [KSPAction("#MechJeb_LandSomewhere")] //Land somewhere
        public void OnLandsomewhereAction(KSPActionParam param) => LandSomewhere();

        [KSPAction("#MechJeb_LandatKSC")] //Land at KSC
        public void OnLandTargetAction(KSPActionParam param) => LandTarget();

        private void LandTarget()
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb == null) return;

            masterMechJeb.Landing?.LandAtKsc(masterMechJeb);
        }

        private void LandSomewhere()
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb == null) return;

            masterMechJeb.Landing?.LandSomewhere(masterMechJeb);
        }

        private void EngageSmartASSOrbitalControl(MechJebModuleSmartASS.Target smartassTarget)
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb == null)
            {
                Debug.LogError(
                    Localizer.Format("#MechJeb_LogError_msg0")); //"MechJeb couldn't find the master MechJeb module for the current vessel."
                return;
            }

            MechJebModuleSmartASS masterSmartASS = masterMechJeb.GetComputerModule<MechJebModuleSmartASS>();

            if (masterSmartASS is { TechLocked: false })
            {
                masterSmartASS.mode = MechJebModuleSmartASS.Mode.ORBITAL;
                masterSmartASS.target = smartassTarget;

                masterSmartASS.Engage();
            }
            else
            {
                Debug.LogError(
                    Localizer.Format(
                        "#MechJeb_LogError_msg1")); //"MechJeb couldn't find MechJebModuleSmartASS for orbital control via action group."
            }
        }

        [KSPAction("#MechJeb_PANIC")] //PANIC!
        public void OnPanicAction(KSPActionParam param)
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb == null) return;

            MechJebModuleTranslatron moduleTranslatron = masterMechJeb.GetComputerModule<MechJebModuleTranslatron>();

            if (moduleTranslatron is { TechLocked: false })
                moduleTranslatron.PanicSwitch();
        }

        [KSPAction("#MechJeb_TranslatronOFF")] //Translatron OFF
        public void OnTranslatronOffAction(KSPActionParam param) => EngageTranslatronControl(MechJebModuleThrustController.TMode.OFF);

        [KSPAction("#MechJeb_TranslatronKeepVert")] //Translatron Keep Vert
        public void OnTranslatronKeepVertAction(KSPActionParam param) => EngageTranslatronControl(MechJebModuleThrustController.TMode.KEEP_VERTICAL);

        [KSPAction("#MechJeb_TranslatronZerospeed")] //Translatron Zero speed
        public void OnTranslatronZeroSpeedAction(KSPActionParam param) => SetTranslatronSpeed(0);

        [KSPAction("#MechJeb_TranslatronPlusspeed")] //Translatron +1 speed
        public void OnTranslatronPlusOneSpeedAction(KSPActionParam param) => SetTranslatronSpeed(1, true);

        [KSPAction("#MechJeb_TranslatronMinusspeed")] //Translatron -1 speed
        public void OnTranslatronMinusOneSpeedAction(KSPActionParam param) => SetTranslatronSpeed(-1, true);

        [KSPAction("#MechJeb_TranslatronToggleHS")] //Translatron Toggle H/S
        public void OnTranslatronToggleHSAction(KSPActionParam param)
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb != null)
            {
                MechJebModuleTranslatron moduleTranslatron = masterMechJeb.GetComputerModule<MechJebModuleTranslatron>();

                if (moduleTranslatron is { TechLocked: false })
                {
                    masterMechJeb.Thrust.TransKillH = !masterMechJeb.Thrust.TransKillH;
                }
                else
                {
                    Debug.LogError(
                        Localizer.Format(
                            "#MechJeb_LogError_msg2")); //"MechJeb couldn't find MechJebModuleTranslatron for translatron control via action group."
                }
            }
            else
            {
                Debug.LogError("MechJeb couldn't find the master MechJeb module for the current vessel.");
            }
        }

        [KSPAction("#MechJeb_AscentAPtoggle")] //Ascent AP toggle
        public void OnAscentAPToggleAction(KSPActionParam param)
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb == null)
                return;

            IAscentAutopilot autopilot = masterMechJeb.AscentSettings.AscentAutopilot;
            MechJebModuleAscentMenu ascentMenu = masterMechJeb.GetComputerModule<MechJebModuleAscentMenu>();

            if (autopilot == null || ascentMenu == null)
                return;

            if (autopilot.Enabled)
                autopilot.Users.Clear(); // whoever engaged it, as the window's Disengage
            else
                autopilot.Users.Add(ascentMenu);
        }

        private void EngageTranslatronControl(MechJebModuleThrustController.TMode mode)
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb == null)
            {
                Debug.LogError("MechJeb couldn't find the master MechJeb module for the current vessel.");
                return;
            }

            MechJebModuleTranslatron moduleTranslatron = masterMechJeb.GetComputerModule<MechJebModuleTranslatron>();

            if (moduleTranslatron is { TechLocked: false })
            {
                if (masterMechJeb.Thrust.Users.Count > 1 && !masterMechJeb.Thrust.Users.Contains(moduleTranslatron))
                    return;

                moduleTranslatron.SetMode(mode);
            }
            else
            {
                Debug.LogError("MechJeb couldn't find MechJebModuleTranslatron for translatron control via action group.");
            }
        }

        private void SetTranslatronSpeed(float speed, bool relative = false)
        {
            MechJebCore masterMechJeb = vessel.GetMasterMechJeb();

            if (masterMechJeb == null)
            {
                Debug.LogError("MechJeb couldn't find the master MechJeb module for the current vessel.");
                return;
            }

            MechJebModuleTranslatron moduleTranslatron = masterMechJeb.GetComputerModule<MechJebModuleTranslatron>();

            if (moduleTranslatron is { TechLocked: false })
                masterMechJeb.Thrust.TransSpdAct = (relative ? masterMechJeb.Thrust.TransSpdAct : 0) + speed;
            else
                Debug.LogError("MechJeb couldn't find MechJebModuleTranslatron for translatron control via action group.");
        }

        private bool _weLockedInputs;
        private float _lastSettingsSaveTime;
        private bool _wasMasterAndFocus;
        private bool _wasMaster;
        private static Vessel _lastFocus;

        // the core that last loaded the settings files for _lastFocus
        private static MechJebCore _lastFocusMaster;

        private bool _wasNotMasterInEditor;

        public bool someModuleAreLocked; // True if any module was locked by the R&D system

        //Returns whether the vessel we've registered OnFlyByWire with is the correct one.
        //If it isn't the correct one, fixes it before returning false
        private bool CheckControlledVessel()
        {
            if (_controlledVessel == vessel) return true;

            //else we have an onFlyByWire callback registered with the wrong vessel:
            //handle vessel changes due to docking/undocking
            if (_controlledVessel != null) _controlledVessel.OnFlyByWire -= OnFlyByWire;
            if (vessel != null)
            {
                vessel.OnFlyByWire -= OnFlyByWire; //just a safety precaution to avoid duplicates
                vessel.OnFlyByWire += OnFlyByWire;
            }

            _controlledVessel = vessel;

            return false;
        }

        public T GetComputerModule<T>() where T : ComputerModule
        {
            for (int i = 0; i < _unorderedComputerModules.Count; i++)
            {
                ComputerModule pm = _unorderedComputerModules[i];
                if (pm is T module)
                    return module;
            }

            return null;
        }

        // The pure generic version was creating too much garbage
        public List<ComputerModule> GetComputerModules<T>() where T : ComputerModule
        {
            Type key = typeof(T);
            if (_sortedModules.TryGetValue(key, out List<ComputerModule> value))
                return value;
            _sortedModules[key] = value = _unorderedComputerModules.OfType<T>().Cast<ComputerModule>().OrderBy(m => m).ToList();
            return value;
        }

        // Added because the generic version eats memory like candy when casting from ComputerModule to DisplayModule (.Cast<T>())
        public List<DisplayModule> GetDisplayModules(IComparer<DisplayModule> comparer)
        {
            if (_sortedDisplayModules.TryGetValue(comparer, out List<DisplayModule> value))
                return value;
            _sortedDisplayModules[comparer] = value = _unorderedComputerModules.OfType<DisplayModule>().OrderBy(m => m, comparer).ToList();
            return value;
        }

        [UsedImplicitly]
        public ComputerModule GetComputerModule(string type) =>
            _unorderedComputerModules.FirstOrDefault(a => string.Equals(a.GetType().Name, type, StringComparison.OrdinalIgnoreCase)); //null if none

        public void AddComputerModule(ComputerModule module)
        {
            _unorderedComputerModules.Add(module);
            ClearModulesCache();
        }

        private void ClearModulesCache()
        {
            // a module added or loaded again has not been checked against the tech tree
            _allUnlockChecked = false;
            _sortedModules.Clear();
            _sortedDisplayModules.Clear();
        }

        public void AddComputerModuleLater(ComputerModule module) =>
            //The actual loading is delayed to FixedUpdate because AddComputerModule can get called inside a foreach loop
            //over the modules, and modifying the list during the loop will cause an exception. Maybe there is a better
            //way to deal with this?
            _modulesToLoad.Add(module);

        private void LoadDelayedModules()
        {
            if (_modulesToLoad.Count > 0)
            {
                _unorderedComputerModules.AddRange(_modulesToLoad);
                _modulesToLoad.Clear();
                ClearModulesCache();
            }
        }

        public void RemoveComputerModule(ComputerModule module)
        {
            _unorderedComputerModules.Remove(module);
            ClearModulesCache();
        }

        public void ReloadAllComputerModules()
        {
            // Disengage everything first, through each module's own disable path, which releases the throttle, the attitude, the
            // warp and what it set on parts: the new modules start idle and would not
            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                try
                {
                    // the RCS controller's second pool keeps it enabled until it is empty too
                    if (module is MechJebModuleRCSController rcs)
                        rcs.VelocityUsers.Clear();
                    module.Users.Clear();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception while disabled for a reload: " + e);
                }
            }

            //Dispose of all the existing computer modules
            foreach (ComputerModule module in _unorderedComputerModules) module.OnDestroy();
            _unorderedComputerModules.Clear();
            ClearModulesCache();

            if (_controlledVessel != null) _controlledVessel.OnFlyByWire -= OnFlyByWire;
            if (vessel != null) vessel.OnFlyByWire -= OnFlyByWire;
            _controlledVessel = null;

            // OnStart re-adds these, and the new modules re-add their draw callbacks
            RemoveGameEvents();
            _postDrawQueue.Clear();
            _mapDrawings.Clear();
            _mapDrawingsChanges++;

            //Start fresh
            OnLoad(null);
            OnStart(part.GetModuleStartState());
        }

        public override void OnStart(StartState state)
        {
            if (HighLogic.LoadedSceneIsEditor)
                _ready = true;
            if (state == StartState.None) return; //don't do anything when we start up in the loading screen

            //OnLoad doesn't get called for parts created in editor, so do that manually so
            //that we can load global settings.
            //However, if you press ctrl-Z, a new PartModule object gets created, on which the
            //game DOES call OnLoad, and then OnStart. So before calling OnLoad from OnStart,
            //check whether we have loaded any computer modules.

            //if (state == StartState.Editor && computerModules.Count == 0)
            // Seems to happend when launching without coming from the VAB too.
            if (_unorderedComputerModules.Count == 0)
            {
                OnLoad(null);
            }

            GameEvents.onShowUI.Add(OnShowGUI);
            GameEvents.onHideUI.Add(OnHideGUI);
            GameEvents.onVesselChange.Add(UnlockControl);
            GameEvents.onVesselWasModified.Add(OnVesselWasModified);
            GameEvents.onVesselStandardModification.Add(OnVesselStandardModification);
            GameEvents.onGameSceneLoadRequested.Add(OnGameSceneLoadRequested);
            Camera.onPostRender += OnCameraPostRender;

            _lastSettingsSaveTime = Time.time;

            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                //especially important to wrap OnStart in a try-catch so that a failure in one module
                //doesn't prevent others from initializing.
                try
                {
                    module.OnStart(state);
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnStart: " + e);
                }
            }

            Logger.GlobalRegister(SafePrint);
        }

        public override void OnActive()
        {
            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                try
                {
                    module.OnActive();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnActive: " + e);
                }
            }
        }

        public override void OnInactive()
        {
            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                try
                {
                    module.OnInactive();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnInactive: " + e);
                }
            }
        }

        public override void OnAwake()
        {
            CachedLocalizer.Bootstrap();

            Dispatcher.CreateDispatcher();
        }

        public void FixedUpdate()
        {
            if (!FlightGlobals.ready)
                return;

            LoadDelayedModules();

            CheckControlledVessel(); //make sure our onFlyByWire callback is registered with the right vessel

            bool isMaster = this == vessel.GetMasterMechJeb();
            if (_wasMaster && !isMaster && HighLogic.LoadedSceneIsFlight)
                ReleaseControl();
            _wasMaster = isMaster;

            if (!isMaster || (HighLogic.LoadedSceneIsFlight && !vessel.isActiveVessel))
            {
                _wasMasterAndFocus = false;
            }

            if (!isMaster)
            {
                return;
            }

            Profiler.BeginSample("MechJebCore.FixedUpdate");

            // FlightGlobals.ready is false in the editor, so this runs in flight only; the editor reloads in Update
            if (!_wasMasterAndFocus && vessel.isActiveVessel)
            {
                // The previous focus's master saves its settings before this core loads them. When this core is that master but
                // another core loaded them (the master changed on the focused vessel), this core still holds what it loaded at
                // scene start: it reloads the files without writing over them.
                MechJebCore lastFocusMaster = _lastFocus != null && _lastFocus.loaded ? _lastFocus.GetMasterMechJeb() : null;
                if (lastFocusMaster != null && (lastFocusMaster != this || _lastFocusMaster == this))
                {
                    Print("Focus changed! Forcing " + _lastFocus.vesselName + " to save");
                    lastFocusMaster.OnSave(null);
                }

                // Clear the modules cache
                ClearModulesCache();

                OnLoad(null); // Force Global reload

                // after the reload, which would put the saved values back over them, and saved at once so it happens once
                // the RO defaults first: a new RO install's ascent starts from them
                bool roDefaults = AscentSettings.ApplyRODefaultsIfNeeded();
                bool ownValues = AscentSettings.InitOwnValuesIfNeeded() | (Landing != null && Landing.InitOwnValuesIfNeeded()) |
                                 AscentSettings.ShareInclinationIfNeeded();
                if (ownValues | roDefaults)
                    OnSave(null);

                _wasMasterAndFocus = true;
                _lastFocus = vessel;
                _lastFocusMaster = this;
            }

            if (vessel == null)
            {
                Profiler.EndSample();
                return; //don't run ComputerModules' OnFixedUpdate in editor
            }

            Profiler.BeginSample("vesselState");
            _ready = UpdateVesselState();
            Profiler.EndSample();

            // no module runs on a half-updated vessel state (as when the exception used to leave FixedUpdate)
            if (_vesselStateFailed)
            {
                Profiler.EndSample();
                return;
            }

            // the rover controller enables itself from its switches, which nothing else watches while it is disabled
            Rover?.UpdateUsers();

            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                // Staging runs explicitly after the loop so it sees every other module's writes this tick.
                if (module == Staging) continue;

                Profiler.BeginSample(module.ProfilerName);
                try
                {
                    if (module.Enabled)
                    {
                        module.OnFixedUpdate();
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnFixedUpdate: " + e);
                }

                Profiler.EndSample();
            }

            if (Staging != null && Staging.Enabled)
            {
                Profiler.BeginSample(Staging.ProfilerName);
                try
                {
                    Staging.OnFixedUpdate();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + Staging.GetType().Name + " threw an exception in OnFixedUpdate: " + e);
                }

                Profiler.EndSample();
            }

            Profiler.EndSample();
        }

        // A core that is no longer master (its part docked behind another core's, or its MechJeb toggle turned off) gets no
        // FixedUpdate or Drive any more: what was engaged on it is disengaged through the modules' own disable paths, which
        // release the throttle, the attitude, the warp and what they set on parts. A user that is a saved setting stays: a module
        // that is its own user (the flight recorder, smart RCS translation, the staging controller's Autostage switch).
        private void ReleaseControl()
        {
            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                try
                {
                    foreach (object user in module.Users.ToArray())
                    {
                        if (user != module)
                            module.Users.Remove(user);
                    }

                    // the RCS translation users too (smart RCS stays its own user, its translation stops)
                    if (module is MechJebModuleRCSController rcs)
                        rcs.VelocityUsers.Clear();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception while releasing control: " + e);
                }
            }

            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                try
                {
                    module.OnControlLost();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnControlLost: " + e);
                }
            }
        }

        private bool NeedToSave()
        {
            bool needToSave = false;
            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                //if (module.dirty)
                //    print(module.profilerName + " is dirty");
                needToSave |= module.Dirty;
            }

            return needToSave;
        }

        public void Update()
        {
            bool isMaster = this == vessel.GetMasterMechJeb();
            if (HighLogic.LoadedSceneIsEditor && !isMaster)
                _wasNotMasterInEditor = true;

            // the windows' click-through lock, while this core's windows are shown; released as soon as they aren't
            bool windowsShown = ShowGui && isMaster && _ready &&
                (HighLogic.LoadedSceneIsEditor || (FlightGlobals.ready && vessel == FlightGlobals.ActiveVessel && part.State != PartStates.DEAD));
            if (windowsShown)
                PreventClickthrough();
            else if (_weLockedInputs)
                UnlockControl();

            if (!isMaster || (!FlightGlobals.ready && HighLogic.LoadedSceneIsFlight) || !_ready)
            {
                return;
            }

            Profiler.BeginSample("MechJebCore.Update");

            // A core that becomes master in the editor (the master's part was removed) loads the settings files, which the
            // previous master kept up to date, rather than saving over them what it loaded when its part was placed
            if (_wasNotMasterInEditor && HighLogic.LoadedSceneIsEditor)
            {
                _wasNotMasterInEditor = false;
                ClearModulesCache();
                OnLoad(null);
            }

            //periodically save settings in case we quit unexpectedly
            Profiler.BeginSample("MechJebCore.Update.OnSave");
            if (HighLogic.LoadedSceneIsEditor || (vessel != null && vessel.isActiveVessel))
            {
                if (Time.time > _lastSettingsSaveTime + 5)
                {
                    if (NeedToSave())
                    {
                        //print("Periodic settings save");
                        OnSave(null);
                    }

                    _lastSettingsSaveTime = Time.time;
                }
            }

            Profiler.EndSample();

            if (ResearchAndDevelopment.Instance != null && !_allUnlockChecked)
            {
                bool allChecked = true;
                foreach (ComputerModule module in GetComputerModules<ComputerModule>())
                {
                    try
                    {
                        module.UnlockCheck();
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in UnlockCheck: " + e);
                    }

                    allChecked &= module.UnlockChecked;
                }

                _allUnlockChecked = allChecked;
            }

            Profiler.BeginSample("OnMenuUpdate");
            GetComputerModule<MechJebModuleMenu>().OnMenuUpdate(); // Allow the menu movement, even while in Editor
            Profiler.EndSample();

            if (vessel == null)
            {
                Profiler.EndSample();
                return; //don't run ComputerModules' OnUpdate in editor
            }

            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                Profiler.BeginSample(module.ProfilerName);
                try
                {
                    if (module.Enabled) module.OnUpdate();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnUpdate: " + e);
                }

                Profiler.EndSample();
            }

            Profiler.EndSample();
        }

        private void LoadComputerModules()
        {
            if (_moduleRegistry == null)
            {
                _moduleRegistry = new List<Type>();
                foreach (Assembly ass in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        foreach (Type module in (from t in ass.GetTypes() where t.IsSubclassOf(typeof(ComputerModule)) && !t.IsAbstract select t)
                                .ToList())
                        {
                            _moduleRegistry.Add(module);
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJeb moduleRegistry creation threw an exception in LoadComputerModules loading " + ass.FullName + ": " +
                            e);
                    }
                }
            }

            if (_cachedVersion == null)
            {
                var assembly = Assembly.GetExecutingAssembly();
                var fileVersionInfo = FileVersionInfo.GetVersionInfo(assembly.Location);

                // Mono compiler is stupid and use AssemblyVersion for the AssemblyFileVersion
                // So we use an other field to store the dev build number ...
                Attribute[] attributes = Attribute.GetCustomAttributes(assembly, typeof(AssemblyInformationalVersionAttribute));
                string devVersion = "";
                if (attributes.Length > 0)
                    devVersion = ((AssemblyInformationalVersionAttribute)attributes[0]).InformationalVersion;

                _cachedVersion = devVersion == ""
                    ? $"{fileVersionInfo.FileMajorPart}.{fileVersionInfo.FileMinorPart}.{fileVersionInfo.FileBuildPart}"
                    : devVersion;
            }

            version = _cachedVersion;

            if (HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight)
                Print("Loading Mechjeb " + version);

            // the names of the modules this core has, compared as GetComputerModule(string) does
            var loadedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ComputerModule module in _unorderedComputerModules)
                loadedNames.Add(module.GetType().Name);

            foreach (Type t in _moduleRegistry)
            {
                // one module whose constructor throws (another mod's included) must not keep the ones after it from existing
                try
                {
                    if (t != typeof(ComputerModule) && t != typeof(DisplayModule) && t != typeof(MechJebModuleCustomInfoWindow)
                        && t != typeof(AutopilotModule) && !loadedNames.Contains(t.Name))
                    {
                        ConstructorInfo constructorInfo = t.GetConstructor(new[] { typeof(MechJebCore) });
                        if (constructorInfo != null)
                        {
                            AddComputerModule((ComputerModule)constructorInfo.Invoke(new object[] { this }));
                            loadedNames.Add(t.Name);
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb moduleRegistry loading threw an exception in LoadComputerModules for " + t.FullName + ": " + e);
                }
            }

            VesselState = GetComputerModule<VesselState>();
            Attitude = GetComputerModule<MechJebModuleAttitudeController>();
            Staging = GetComputerModule<MechJebModuleStagingController>();
            Thrust = GetComputerModule<MechJebModuleThrustController>();
            Target = GetComputerModule<MechJebModuleTargetController>();
            Warp = GetComputerModule<MechJebModuleWarpController>();
            RCS = GetComputerModule<MechJebModuleRCSController>();
            Rcsbal = GetComputerModule<MechJebModuleRCSBalancer>();
            Rover = GetComputerModule<MechJebModuleRoverController>();
            Node = GetComputerModule<MechJebModuleNodeExecutor>();
            Solarpanel = GetComputerModule<MechJebModuleSolarPanelController>();
            AntennaControl = GetComputerModule<MechJebModuleDeployableAntennaController>();
            Landing = GetComputerModule<MechJebModuleLandingAutopilot>();
            Settings = GetComputerModule<MechJebModuleSettings>();
            PSGAutopilot = GetComputerModule<MechJebModulePSGAutopilot>();
            PSGSimulation = GetComputerModule<MechJebModulePSGSimulation>();
            StageStats = GetComputerModule<MechJebModuleStageStats>();
            AscentSettings = GetComputerModule<MechJebModuleAscentSettings>();
            LaunchCountdown = GetComputerModule<MechJebModuleLaunchCountdown>();
            Spinup = GetComputerModule<MechJebModuleSpinupController>();
            Hoverslam = GetComputerModule<MechJebModuleHoverslamSimulation>();
            SmartASS = GetComputerModule<MechJebModuleSmartASS>();
        }

        public override void OnLoad(ConfigNode sfsNode)
        {
            try
            {
                bool generateDefaultWindows = false;

                base.OnLoad(sfsNode); //is this necessary?


                // With the Unity 4.6 upgrade of KSP 1.0 we inherited a serialization problem
                // with object with high depth like config nodes
                // so the partmodule config node passed was not ok.
                // So we use a static dir to save the part config node.
                if (!_savedConfig.ContainsKey(part.name))
                {
                    if (HighLogic.LoadedScene == GameScenes.LOADING)
                        _savedConfig.Add(part.name, sfsNode);
                }
                else
                {
                    _partSettings = _savedConfig[part.name];
                }

                // Part prefabs only need the stash above.  Instances are cloned without the prefab's computer
                // modules and rebuild them in their own OnLoad/OnStart, so booting a whole MechJeb on every
                // prefab during part compilation is wasted work that would be retained for the whole session.
                if (HighLogic.LoadedScene == GameScenes.LOADING)
                    return;

                LoadComputerModules();

                var global = new ConfigNode("MechJebGlobalSettings");
                if (MuUtils.FileExistsCreateDirectory(MuUtils.GetCfgPath("mechjeb_settings_global.cfg")))
                {
                    try
                    {
                        ConfigNode loaded = ConfigNode.Load(MuUtils.GetCfgPath("mechjeb_settings_global.cfg"));
                        if (loaded != null && (loaded.CountNodes > 0 || loaded.CountValues > 0))
                        {
                            global = loaded;
                        }
                        else
                        {
                            // Empty or unreadable file (for example a crash mid-write). A 0-byte file loads as an empty node, not null.
                            generateDefaultWindows = true;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJebCore.OnLoad caught an exception trying to load mechjeb_settings_global.cfg: " + e);
                        generateDefaultWindows = true;
                    }
                }
                else
                {
                    generateDefaultWindows = true;
                }

                var type = new ConfigNode("MechJebTypeSettings");
                string typePath = vessel != null ? MuUtils.GetTypeCfgPath(vessel.vesselName) : null;
                if (typePath != null && MuUtils.FileExistsCreateDirectory(typePath))
                {
                    try
                    {
                        type = ConfigNode.Load(typePath) ?? type;
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJebCore.OnLoad caught an exception trying to load " + typePath + ": " + e);
                    }
                }

                var local = new ConfigNode("MechJebLocalSettings");
                if (sfsNode != null && sfsNode.HasNode("MechJebLocalSettings"))
                {
                    local = sfsNode.GetNode("MechJebLocalSettings");
                }
                else if (_partSettings != null && _partSettings.HasNode("MechJebLocalSettings"))
                {
                    local = _partSettings.GetNode("MechJebLocalSettings");
                }
                else if (sfsNode == null) // capture current Local settings
                {
                    foreach (ComputerModule module in GetComputerModules<ComputerModule>())
                    {
                        try
                        {
                            module.OnSave(local.AddNode(module.GetType().Name), null, null);
                        }
                        catch (Exception e)
                        {
                            Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnLoad: " + e);
                        }
                    }
                }

                /*Debug.Log("OnLoad: loading from");
                Debug.Log("Local:");
                Debug.Log(local.ToString());
                Debug.Log("Type:");
                Debug.Log(type.ToString());
                Debug.Log("Global:");
                Debug.Log(global.ToString());*/

                // Remove any currently loaded custom windows
                while (GetComputerModule<MechJebModuleCustomInfoWindow>() is { } win)
                {
                    win.OnDestroy(); // frees the window's background texture
                    RemoveComputerModule(win);
                }

                ConfigNode partLocal = _partSettings != null && _partSettings.HasNode("MechJebLocalSettings")
                    ? _partSettings.GetNode("MechJebLocalSettings")
                    : null;

                foreach (ComputerModule module in GetComputerModules<ComputerModule>())
                {
                    try
                    {
                        string moduleTypeName = module.GetType().Name;
                        ConfigNode moduleLocal = local.HasNode(moduleTypeName) ? local.GetNode(moduleTypeName) : null;
                        ConfigNode moduleType = type.HasNode(moduleTypeName) ? type.GetNode(moduleTypeName) : null;
                        ConfigNode moduleGlobal = global.HasNode(moduleTypeName) ? global.GetNode(moduleTypeName) : null;

                        // a window split from its logic module: until it saved its own settings, they are in that module's node
                        string logicName = (module as DisplayModule)?.LogicModuleName;
                        if (logicName != null && moduleGlobal == null && global.HasNode(logicName))
                            moduleGlobal = global.GetNode(logicName);

                        // a module that replaced another (renamed or merged): until it saved its own settings, they are in that
                        // module's nodes
                        string formerName = module.FormerName;
                        if (formerName != null)
                        {
                            if (moduleType == null && type.HasNode(formerName))
                                moduleType = type.GetNode(formerName);
                            if (moduleGlobal == null && global.HasNode(formerName))
                                moduleGlobal = global.GetNode(formerName);
                        }

                        module.OnLoad(moduleLocal, moduleType, moduleGlobal);

                        // R&D gating always comes from the part cfg (and its MM patches), not the saved vessel/craft, so
                        // gating changes (new gates, MechJebUnlocked) also apply to existing saves
                        if (_partSettings != null)
                        {
                            ConfigNode partModuleLocal = partLocal != null && partLocal.HasNode(moduleTypeName) ? partLocal.GetNode(moduleTypeName) : null;
                            // the part cfg and its MM patches gate a split window under its logic module's name
                            if (partModuleLocal == null && logicName != null && partLocal != null && partLocal.HasNode(logicName))
                                partModuleLocal = partLocal.GetNode(logicName);
                            module.unlockParts = partModuleLocal?.GetValue("unlockParts") ?? "";
                            module.unlockTechs = partModuleLocal?.GetValue("unlockTechs") ?? "";
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnLoad: " + e);
                    }
                }

                LoadDelayedModules();

                MechJebModuleCustomWindowEditor windowEditor = GetComputerModule<MechJebModuleCustomWindowEditor>();
                if (generateDefaultWindows || windowEditor.RegenerateDefaultWindows)
                {
                    windowEditor.AddDefaultWindows();
                }
            }
            catch (Exception e)
            {
                Debug.LogError("MechJeb caught exception in core OnLoad: " + e);
            }
        }

        public override void OnSave(ConfigNode sfsNode)
        {
            //we have nothing worth saving if we're outside the editor or flight scenes:
            if (!(HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight)) return;

            // Only the master writes the global and type files; every core keeps its own local settings in the save
            if (sfsNode == null && this != vessel.GetMasterMechJeb()) return;

            //KSP calls OnSave *before* OnLoad when the first command pod is created in the editor.
            //Defend against saving empty settings.
            if (_unorderedComputerModules.Count == 0) return;

            // .23 added a call to OnSave for undocking/decoupling vessel before they are properly init ...
            if (HighLogic.LoadedSceneIsFlight && vessel != null && vessel.vesselName == null)
                return;

            Profiler.BeginSample("MechJebCore.OnSave");
            try
            {
                //Add any to-be-loaded modules so they get saved properly
                Profiler.BeginSample("MechJebCore.OnSave.LoadDelayedModules");
                LoadDelayedModules();

                // base.OnSave(sfsNode); //is this necessary?
                Profiler.EndSample();
                Profiler.BeginSample("MechJebCore.OnSave.ConfigNode");
                // We have 2 type of saves:
                // - stock module save where sfsNode is provided and where we save the module inside the ship
                // - MechJeb global/type save where we do not save the module but save MJ global/type configs
                ConfigNode local = sfsNode == null ? null : new ConfigNode("MechJebLocalSettings");
                ConfigNode type = sfsNode != null ? null : new ConfigNode("MechJebTypeSettings");
                ConfigNode global = sfsNode != null ? null : new ConfigNode("MechJebGlobalSettings");
                Profiler.EndSample();
                Profiler.BeginSample("MechJebCore.OnSave.loop");
                foreach (ComputerModule module in GetComputerModules<ComputerModule>())
                {
                    Profiler.BeginSample(module.ProfilerName);
                    try
                    {
                        string moduleTypeName = module.GetType().Name;
                        module.OnSave(local?.AddNode(moduleTypeName), type?.AddNode(moduleTypeName), global?.AddNode(moduleTypeName));
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnSave: " + e);
                    }

                    Profiler.EndSample();
                }

                /*Debug.Log("OnSave:");
                Debug.Log("Local:");
                Debug.Log(local.ToString());
                Debug.Log("Type:");
                Debug.Log(type.ToString());
                Debug.Log("Global:");
                Debug.Log(global.ToString());*/
                Profiler.EndSample();
                Profiler.BeginSample("MechJebCore.OnSave.sfsNode");
                if (sfsNode != null) sfsNode.nodes.Add(local);
                Profiler.EndSample();

                // Vessel-specific settings don't get saved in the Editor.
                // The reason for this is, that OnLoad has no way to determine the vessel name in the Editor; this means
                // that the vessel settings get loaded at their default values, and then shortly afterward saved -
                // overwriting the previously saved settings!
                Profiler.BeginSample("MechJebCore.OnSave.type");
                if (type != null && vessel != null)
                {
                    // Its own try: a bad type file name must not prevent the global save
                    try
                    {
                        ConfigNodeWriter.Save(type, MuUtils.GetTypeCfgPath(vessel.vesselName));
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJeb caught exception saving the vessel type settings: " + e);
                    }
                }

                Profiler.EndSample();
                Profiler.BeginSample("MechJebCore.OnSave.global");
                if (global != null && _lastFocus == vessel)
                {
                    ConfigNodeWriter.Save(global, MuUtils.GetCfgPath("mechjeb_settings_global.cfg"));
                }

                // The modules are clean once the global file is written (a vessel that lost the focus leaves it to the new
                // focus's master, which reloads it). A write that throws leaves them dirty, so the periodic save tries again; a
                // module whose own OnSave threw is clean too, or it would rewrite both files every five seconds.
                if (global != null)
                {
                    foreach (ComputerModule module in GetComputerModules<ComputerModule>())
                        module.Dirty = false;
                }

                Profiler.EndSample();
            }
            catch (Exception e)
            {
                Debug.LogError("MechJeb caught exception in core OnSave: " + e);
            }

            Profiler.EndSample();
        }

        public void OnDestroy()
        {
            // FlightGlobals is already gone when the game quits from flight, and with it the active vessel: Update's periodic save has to do
            // each step on its own: one that throws must not keep the modules from their OnDestroy, where they leave the static
            // GameEvents
            try
            {
                if (this == vessel.GetMasterMechJeb() && (vessel == null || (FlightGlobals.fetch != null && vessel.isActiveVessel)))
                {
                    OnSave(null);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("MechJeb caught exception saving in core OnDestroy: " + e);
            }

            RemoveGameEvents();

            if (_weLockedInputs)
            {
                UnlockControl();
                ManeuverGizmoBase.HasMouseFocus = false;
            }

            foreach (ComputerModule module in GetComputerModules<ComputerModule>())
            {
                try
                {
                    module.OnDestroy();
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in OnDestroy: " + e);
                }
            }

            if (_controlledVessel != null)
            {
                _controlledVessel.OnFlyByWire -= OnFlyByWire;
            }

            if (vessel != null)
            {
                vessel.OnFlyByWire -= OnFlyByWire;
            }

            _controlledVessel = null;
        }

        private void RemoveGameEvents()
        {
            GameEvents.onShowUI.Remove(OnShowGUI);
            GameEvents.onHideUI.Remove(OnHideGUI);
            GameEvents.onVesselChange.Remove(UnlockControl);
            GameEvents.onVesselWasModified.Remove(OnVesselWasModified);
            GameEvents.onVesselStandardModification.Remove(OnVesselStandardModification);
            GameEvents.onGameSceneLoadRequested.Remove(OnGameSceneLoadRequested);
            Camera.onPostRender -= OnCameraPostRender;
        }

        // The last save of a scene. KSP sets the next scene's flags before it destroys this one, so the save in OnDestroy does
        // not run when leaving flight or the editor; this event comes before both. It saves whether or not a module is dirty:
        // settings set from code (kOS) do not mark it.
        private void OnGameSceneLoadRequested(GameScenes scene)
        {
            if (this == vessel.GetMasterMechJeb() && (HighLogic.LoadedSceneIsEditor || (vessel != null && vessel.isActiveVessel)))
                OnSave(null);
        }

        private void OnFlyByWire(FlightCtrlState s)
        {
            if (_deactivateControl || !CheckControlledVessel() || this != vessel.GetMasterMechJeb())
            {
                return;
            }

            Drive(s);

            CheckFlightCtrlState(s);

            // Update current throttle for control deactivation
            _currentThrottle = s.mainThrottle;
        }

        private bool _vesselStateFailed;

        // the UT of the last VesselState.Update that threw
        private double _vesselStateFailedUT = double.NaN;

        // VesselState.Update runs in FixedUpdate and in Drive, which is called from the vessel's OnFlyByWire chain: an exception
        // must not leave here (it would reach stock's and other mods' FlyByWire callbacks). The modules skip the tick
        // (_vesselStateFailed), _ready keeps its value as it did when the exception left (so the windows stay up), and the
        // first failure of a run is logged. VesselState.Update returns at once when it already ran this tick, even when that
        // run threw half-way, so the second call of a tick that failed fails too, without running it again.
        private bool UpdateVesselState()
        {
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (_vesselStateFailed && _vesselStateFailedUT == Planetarium.GetUniversalTime())
                return _ready;

            try
            {
                bool ready = VesselState.Update();
                _vesselStateFailed = false;
                return ready;
            }
            catch (Exception e)
            {
                _vesselStateFailedUT = Planetarium.GetUniversalTime();
                if (!_vesselStateFailed)
                {
                    _vesselStateFailed = true;
                    Debug.LogError("[MechJeb] VesselState.Update threw (logged once until it works again):");
                    Debug.LogException(e);
                }

                return _ready;
            }
        }

        private void Drive(FlightCtrlState s)
        {
            Profiler.BeginSample("vesselState");
            _ready = UpdateVesselState();
            Profiler.EndSample();

            if (_vesselStateFailed)
                return;

            Profiler.BeginSample("MechJebCore.Drive");
            if (this == vessel.GetMasterMechJeb())
            {
                foreach (ComputerModule module in GetComputerModules<ComputerModule>())
                {
                    Profiler.BeginSample(module.ProfilerName);
                    try
                    {
                        if (module.Enabled) module.Drive(s);
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("MechJeb module " + module.GetType().Name + " threw an exception in Drive: " + e);
                    }

                    Profiler.EndSample();
                }
            }

            Profiler.EndSample();
        }

        //Setting FlightCtrlState fields to bad values can really mess up the game.
        //Here we do some error checking.
        private static void CheckFlightCtrlState(FlightCtrlState s)
        {
            if (float.IsNaN(s.mainThrottle)) s.mainThrottle = 0;
            if (float.IsNaN(s.yaw)) s.yaw = 0;
            if (float.IsNaN(s.pitch)) s.pitch = 0;
            if (float.IsNaN(s.roll)) s.roll = 0;
            if (float.IsNaN(s.X)) s.X = 0;
            if (float.IsNaN(s.Y)) s.Y = 0;
            if (float.IsNaN(s.Z)) s.Z = 0;

            s.mainThrottle = Mathf.Clamp01(s.mainThrottle);
            s.yaw = Mathf.Clamp(s.yaw, -1, 1);
            s.pitch = Mathf.Clamp(s.pitch, -1, 1);
            s.roll = Mathf.Clamp(s.roll, -1, 1);
            s.X = Mathf.Clamp(s.X, -1, 1);
            s.Y = Mathf.Clamp(s.Y, -1, 1);
            s.Z = Mathf.Clamp(s.Z, -1, 1);
        }

        private void OnShowGUI() => ShowGui = true;

        private void OnHideGUI()
        {
            ShowGui = false;
            if (_weLockedInputs) UnlockControl();
        }

        /// <summary>
        /// A GL drawing in the flight view (the docking boxes, Landing Guidance's trajectory seen from the flight camera) run once per
        /// frame after the near flight camera renders, while the stock map is closed. It draws over the scene and under the UI. The
        /// maps draw MechJeb's map drawings from their data (<see cref="AddMapDrawing"/>).
        /// </summary>
        internal void AddToPostDrawQueue(Callback c) => _postDrawQueue.Add(c);

        private readonly List<IMapDrawingSource> _mapDrawings = new List<IMapDrawingSource>();
        private          int                     _mapDrawingsChanges;

        /// <summary>Draws <paramref name="s"/>'s data on the maps until it is removed (adding it twice adds it once).</summary>
        internal void AddMapDrawing(IMapDrawingSource s)
        {
            if (s == null || _mapDrawings.Contains(s)) return;
            _mapDrawings.Add(s);
            _mapDrawingsChanges++;
        }

        internal void RemoveMapDrawing(IMapDrawingSource s)
        {
            if (_mapDrawings.Remove(s)) _mapDrawingsChanges++;
        }

        // the windows' conditions for drawing (the post-draw queues' too): this core is the active vessel's master MechJeb
        private bool DrawsMap => _ready && FlightGlobals.ready && vessel != null && vessel == FlightGlobals.ActiveVessel && part.State != PartStates.DEAD &&
                                 this == vessel.GetMasterMechJeb();

        /// <summary>
        /// Changes when any drawing source's <see cref="IMapDrawingSource.Revision"/> changes, or a source is added or removed. Read each frame
        /// by a map that is shown; the sources do their upkeep in it (see <see cref="IMapDrawingSource.Revision"/>). Only the active vessel's
        /// master MechJeb's sources are drawn: another core gives 0. A source that throws is logged and counted as a revision of 0.
        /// </summary>
        internal int MapDrawingsRevision
        {
            get
            {
                if (!DrawsMap) return 0;
                int r = _mapDrawingsChanges;
                for (int i = 0; i < _mapDrawings.Count; i++)
                {
                    int s = 0;
                    try
                    {
                        s = _mapDrawings[i].Revision;
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                    }

                    r = MapDrawingMath.Combine(r, s);
                }

                return r;
            }
        }

        /// <summary>Clears <paramref name="into"/> and fills it with what every drawing source shows now (nothing from a core that isn't drawn).</summary>
        internal void CollectMapDrawings(MapDrawings into)
        {
            into.Clear();
            if (!DrawsMap) return;
            for (int i = 0; i < _mapDrawings.Count; i++)
            {
                try
                {
                    _mapDrawings[i].Collect(into);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        private void OnCameraPostRender(Camera cam)
        {
            if (!HighLogic.LoadedSceneIsFlight || MapView.MapIsEnabled) return;
            List<Callback> queue = _postDrawQueue;
            if (queue.Count == 0) return;
            if (FlightCamera.fetch == null || cam != FlightCamera.fetch.mainCamera) return;
            // the windows' conditions (see Update): F2 hides the drawings with the windows
            if (!ShowGui || !DrawsMap) return;

            Profiler.BeginSample("MechJebCore.OnCameraPostRender");
            for (int i = 0; i < queue.Count; i++)
            {
                try
                {
                    queue[i]();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            Profiler.EndSample();
        }

        // VAB/SPH description
        public override string GetInfo() => Localizer.Format("#MechJeb_MechJebInfo_VABSPH"); //"Attitude control by MechJeb™"

        //Lifted this more or less directly from the Kerbal Engineer source. Thanks cybutek!
        private void PreventClickthrough()
        {
            bool mouseOverWindow = GuiUtils.MouseIsOverWindow(this);
            switch (_weLockedInputs)
            {
                case false when mouseOverWindow && !Input.GetMouseButton(1):
                    LockControl();
                    break;
                case true when !mouseOverWindow:
                    UnlockControl();
                    break;
            }
        }

        private const string LOCK_ID = "MechJeb_noclick";

        // What a pointer over a window locks in flight: the clicks that would go through to the scene, not the keyboard's flight
        // controls (staging, throttle, warp, quicksave...). A text field locks the keyboard itself while it has the focus.
        private const ControlTypes HOVER_LOCK = ControlTypes.ALLBUTCAMERAS & ~ControlTypes.KEYBOARDINPUT;

        private void LockControl()
        {
            if (HighLogic.LoadedSceneIsEditor)
            {
                EditorLogic.fetch.Lock(true, true, true, LOCK_ID);
            }
            else if (HighLogic.LoadedSceneIsFlight || HighLogic.LoadedSceneHasPlanetarium)
            {
                InputLockManager.SetControlLock(HOVER_LOCK, LOCK_ID);
            }

            _weLockedInputs = true;
        }

        private void UnlockControl(Vessel v) => UnlockControl();

        // EditorLogic.Unlock is RemoveControlLock: called directly, it needs neither the editor nor the scene flags, which already
        // name the next scene when the core is destroyed
        private void UnlockControl()
        {
            InputLockManager.RemoveControlLock(LOCK_ID);
            _weLockedInputs = false;
        }

        private void OnVesselWasModified(Vessel v)
        {
            if (v != vessel || this != vessel.GetMasterMechJeb())
                return;

            const string SAMPLE_NAME = "MechJebCore.OnVesselWasModified";
            Profiler.BeginSample(SAMPLE_NAME);
            foreach (ComputerModule module in GetComputerModules<ComputerModule>().Where(x => x.Enabled))
            {
                Profiler.BeginSample(module.ProfilerName);
                try
                {
                    module.OnVesselWasModified(v);
                }
                catch (Exception e)
                {
                    Debug.LogError($"MechJeb module {module.GetType().Name} threw an exception in {SAMPLE_NAME}: {e}");
                }

                Profiler.EndSample();
            }

            Profiler.EndSample();
        }

        // Copy-pasta, but preferred over a Reflection-based approach (pass MethodInfos around)
        private void OnVesselStandardModification(Vessel v)
        {
            if (v != vessel || this != vessel.GetMasterMechJeb())
                return;

            const string SAMPLE_NAME = "MechJebCore.OnVesselStandardModification";
            Profiler.BeginSample(SAMPLE_NAME);
            foreach (ComputerModule module in GetComputerModules<ComputerModule>().Where(x => x.Enabled))
            {
                Profiler.BeginSample(module.ProfilerName);
                try
                {
                    module.OnVesselStandardModification(v);
                }
                catch (Exception e)
                {
                    Debug.LogError($"MechJeb module {module.GetType().Name} threw an exception in {SAMPLE_NAME}: {e}");
                }

                Profiler.EndSample();
            }

            Profiler.EndSample();
        }

        public static void Print(object message) => print("[MechJeb2] " + message);

        [UsedImplicitly]
        public static void SafePrint(object message) => Dispatcher.InvokeAsync(() => print("[MechJeb2] " + message));
    }
}
