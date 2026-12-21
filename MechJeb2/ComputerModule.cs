extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrainsAnnotations::JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Profiling;

namespace MuMech
{
    [UsedImplicitly(ImplicitUseTargetFlags.WithInheritors)]
    public class ComputerModule : IComparable<ComputerModule>
    {
        public readonly MechJebCore Core;

        //conveniences:
        public Vessel        Vessel      => Part.vessel;
        public CelestialBody MainBody    => Part.vessel.mainBody;
        public VesselState   VesselState => Core.VesselState;

        [UsedImplicitly]
        public Part Part => Core.part;

        [UsedImplicitly]
        public Orbit Orbit => Part.vessel.orbit;

        [UsedImplicitly]
        public int Priority;

        [UsedImplicitly, Persistent(pass = (int)Pass.LOCAL)]
        public string unlockParts = "";

        [UsedImplicitly, Persistent(pass = (int)Pass.LOCAL)]
        public string unlockTechs = "";

        public bool UnlockChecked;

        // set by UnlockCheck when the R&D tech / parts / space center upgrades are missing, a locked module cannot be enabled
        public bool TechLocked { get; private set; }

        public int CompareTo(ComputerModule other) => other == null ? 1 : Priority.CompareTo(other.Priority);

        // Autopilots switch their modules on and off all flight: only windows have an enabled state to save
        protected virtual bool SavesEnabled => false;

        // the name of a module this one replaced: until it saved its own settings, they are in that module's node
        public virtual string FormerName => null;

        private bool _enabled;

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (value == _enabled) return;
                if (value && TechLocked) return;

                if (SavesEnabled) Dirty = true;
                _enabled = value;

                if (_enabled)
                    OnModuleEnabled();
                else
                {
                    OnModuleDisabled();
                    ModuleDisabledEvents.Fire(true);
                    ModuleDisabledEvents.Clear();
                }
            }
        }

        [UsedImplicitly]
        public readonly ModuleEvent ModuleDisabledEvents = new ModuleEvent();

        public readonly string ProfilerName;

        // Has this module config changed and should it be saved
        public bool Dirty;

        //The UserPool is an alternative way to handle enabling/disabling of a ComputerModule.
        //Users can add and remove themselves from the user pool and the ComputerModule will be
        //enabled if and only if there is at least one user. For consistency, it's probably
        //best that a given ComputerModule be controlled either entirely through enabled, or
        //entirely through users, and that the two not be mixed.
        public readonly UserPool Users;

        // Whether a pool still keeps the module enabled: a module with a second pool (the RCS controller's VelocityUsers) counts it too
        public virtual bool HasUsers => Users.Count > 0;

        protected ComputerModule(MechJebCore core)
        {
            Core = core;
            ProfilerName = GetType().Name;

            Users = new UserPool(this);
        }

        protected virtual void OnModuleEnabled()
        {
        }

        protected virtual void OnModuleDisabled()
        {
        }

        public virtual void OnControlLost()
        {
        }

        public virtual void Drive(FlightCtrlState s)
        {
        }

        public virtual void OnVesselWasModified(Vessel v)
        {
        }

        public virtual void OnVesselStandardModification(Vessel v)
        {
        }

        public virtual void OnStart(PartModule.StartState state)
        {
        }

        public virtual void OnActive()
        {
        }

        public virtual void OnInactive()
        {
        }

        public virtual void OnFixedUpdate()
        {
        }

        public virtual void OnUpdate()
        {
        }

        public virtual void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            if (global != null) LoadPass(global, Pass.GLOBAL);
            if (type != null) LoadPass(type, Pass.TYPE);
            if (local != null) LoadPass(local, Pass.LOCAL);
        }

        // KSP stops reading a node at the first value it cannot parse (an enum name that no longer exists, a malformed vector):
        // the node is then read again one value and one sub-node at a time, so only what fails to parse keeps its default.
        private void LoadPass(ConfigNode node, Pass pass)
        {
            try
            {
                ConfigNode.LoadObjectFromConfig(this, node, (int)pass);
                return;
            }
            catch (Exception e)
            {
                Debug.Log("MechJeb caught exception in OnLoad for " + GetType().Name + ", reading its settings one by one: " + e);
            }

            foreach (ConfigNode.Value value in node.values)
            {
                var single = new ConfigNode(node.name);
                single.AddValue(value.name, value.value);
                try
                {
                    ConfigNode.LoadObjectFromConfig(this, single, (int)pass);
                }
                catch (Exception)
                {
                    Debug.Log("MechJeb could not read the setting " + GetType().Name + "." + value.name + " = " + value.value + ", left at its default");
                }
            }

            foreach (ConfigNode child in node.nodes)
            {
                var single = new ConfigNode(node.name);
                single.AddNode(child);
                try
                {
                    ConfigNode.LoadObjectFromConfig(this, single, (int)pass);
                }
                catch (Exception)
                {
                    Debug.Log("MechJeb could not read the settings " + GetType().Name + "." + child.name + ", left partly at their defaults");
                }
            }
        }

        public virtual void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            try
            {
                if (global != null)
                {
                    Profiler.BeginSample("ComputerModule.OnSave.global");
                    ConfigNode.CreateConfigFromObject(this, (int)Pass.GLOBAL, global);
                    Profiler.EndSample();
                }

                if (type != null)
                {
                    Profiler.BeginSample("ComputerModule.OnSave.type");
                    ConfigNode.CreateConfigFromObject(this, (int)Pass.TYPE, type);
                    Profiler.EndSample();
                }

                if (local != null)
                {
                    Profiler.BeginSample("ComputerModule.OnSave.local");
                    ConfigNode.CreateConfigFromObject(this, (int)Pass.LOCAL, local);
                    Profiler.EndSample();
                }
            }
            catch (Exception e)
            {
                Debug.Log("MechJeb caught exception in OnSave for " + GetType().Name + ": " + e);
            }
        }

        public virtual void OnDestroy()
        {
        }

        protected virtual bool IsSpaceCenterUpgradeUnlocked() => true;

        public virtual void UnlockCheck()
        {
            if (UnlockChecked) return;

            // Bypass check for Sandbox mode
            if (HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX)
            {
                UnlockChecked = true;
                return;
            }

            if (ResearchAndDevelopment.Instance == null) return;

            bool unlock = true;

            string[] parts = unlockParts.Split(new[] { ' ', ',', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0)
            {
                unlock = false;
                foreach (string p in parts)
                {
                    if (PartLoader.LoadedPartsList.Count(a => a.name == p) > 0 &&
                        ResearchAndDevelopment.PartModelPurchased(PartLoader.LoadedPartsList.First(a => a.name == p)))
                    {
                        unlock = true;
                        break;
                    }
                }
            }

            string[] techs = unlockTechs.Split(new[] { ' ', ',', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (techs.Length > 0)
            {
                if (parts.Length == 0)
                {
                    unlock = false;
                }

                foreach (string t in techs)
                {
                    if (ResearchAndDevelopment.GetTechnologyState(t) == RDTech.State.Available)
                    {
                        unlock = true;
                        break;
                    }
                }
            }

            unlock = unlock && IsSpaceCenterUpgradeUnlocked();
            UnlockChecked = true;

            if (!unlock)
            {
                Enabled = false;
                TechLocked = true;
                Core.someModuleAreLocked = true;
            }
        }

        protected static void Print(object message) => MonoBehaviour.print("[MechJeb2] " + message);

        [UsedImplicitly]
        public void Disable() => Enabled = false;

        [UsedImplicitly]
        public void Enable() => Enabled = true;

        public void CascadeDisable(ComputerModule m) => ModuleDisabledEvents.Add(m.Disable);
    }

    [Flags]
    public enum Pass
    {
        LOCAL = 1,
        TYPE = 2,
        GLOBAL = 4
    }

    public class ModuleEvent
    {
        public delegate void OnEvent();

        private readonly List<OnEvent> _events = new List<OnEvent>();

        public void Add(OnEvent evt)
        {
            if (_events.Contains(evt))
                return;

            _events.Add(evt);
        }

        [UsedImplicitly]
        public void Remove(OnEvent evt)
        {
            // Search the list instead of caching indices: they go stale after any RemoveAt
            _events.Remove(evt);
        }

        public void Clear()
        {
            _events.Clear();
        }

        public void Fire(bool reverse)
        {
            if (reverse)
            {
                for (int i = _events.Count - 1; i >= 0; i--)
                    _events[i]();
            }
            else
            {
                for (int i = 0; i < _events.Count; i++)
                    _events[i]();
            }
        }
    }

    //Lets multiple users enable and disable a computer module, such that the
    //module only gets disabled when all of its users have disabled it.
    public class UserPool : List<object>
    {
        private readonly ComputerModule _controlledModule;

        public UserPool(ComputerModule controlledModule)
        {
            _controlledModule = controlledModule;
        }

        public new void Add(object user)
        {
            if (user != null && !Contains(user))
                base.Add(user);

            _controlledModule.Enabled = true;
        }

        public new void Remove(object user)
        {
            if (user != null && Contains(user))
                base.Remove(user);

            if (!_controlledModule.HasUsers) _controlledModule.Enabled = false;
        }

        // disables the module unless another of its pools still has a user
        public new void Clear()
        {
            base.Clear();
            if (!_controlledModule.HasUsers) _controlledModule.Enabled = false;
        }

        /// <summary>A user of the pool other than <paramref name="self"/> (the first one), or null when there is none.</summary>
        internal object OtherThan(object self)
        {
            for (int i = 0; i < Count; i++)
                if (!ReferenceEquals(this[i], self)) return this[i];
            return null;
        }

        // reused by every call: the menu asks every frame, for each of its entries
        [ThreadStatic]
        private static HashSet<UserPool> _visited;

        public bool RecursiveUser(object user)
        {
            if (Contains(user))
                return true;

            _visited ??= new HashSet<UserPool>();
            _visited.Clear();
            try
            {
                return RecursiveUser(user, _visited);
            }
            finally
            {
                // the pools hold their modules: don't keep them past the call
                _visited.Clear();
            }
        }

        // visited stops the recursion if two modules use each other
        private bool RecursiveUser(object user, HashSet<UserPool> visited)
        {
            if (!visited.Add(this))
                return false;

            if (Contains(user))
                return true;

            foreach (object o in this)
            {
                if (!(o is ComputerModule c) || c == _controlledModule)
                    continue;

                if (c.Users.RecursiveUser(user, visited))
                    return true;
            }

            return false;
        }
    }
}
