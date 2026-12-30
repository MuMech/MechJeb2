using System;
using System.Collections;
using System.Reflection;
using MechJebLib.Parachutes;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    /// <summary>A parachute part of the RealChute mod, with one canopy or more.</summary>
    public sealed class RealChuteParachute : ModParachute
    {
        private const BindingFlags INTERNAL = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        private static readonly ReflectionUtils.AssemblyContext _assembly = ReflectionUtils.Assembly("RealChute");

        // the part module
        private static readonly ReflectionUtils.ClassContext  _moduleClass      = KspPartFacts.RealChuteModule;
        private static readonly ReflectionUtils.FieldContext  _moduleParachutes = _moduleClass.Field("parachutes");
        private static readonly ReflectionUtils.FieldContext  _moduleStaged     = _moduleClass.Field("staged");
        private static readonly ReflectionUtils.FieldContext  _moduleWait       = _moduleClass.Field("wait");
        private static readonly ReflectionUtils.FieldContext  _moduleTimer      = _moduleClass.Field("timer");
        private static readonly ReflectionUtils.FieldContext  _moduleMustGoDown = _moduleClass.Field("mustGoDown");
        private static readonly ReflectionUtils.MethodContext _moduleArm        = _moduleClass.Method("GUIArm");

        // one canopy: a part has one or more
        private static readonly ReflectionUtils.ClassContext _canopyClass          = _assembly.Class("RealChute.Parachute");
        private static readonly ReflectionUtils.FieldContext _canopyState          = _canopyClass.Field("depState");
        private static readonly ReflectionUtils.FieldContext _canopyPreDiameter    = _canopyClass.Field("preDeployedDiameter");
        private static readonly ReflectionUtils.FieldContext _canopyDiameter       = _canopyClass.Field("deployedDiameter");
        private static readonly ReflectionUtils.FieldContext _canopyMinIsPressure  = _canopyClass.Field("minIsPressure");
        private static readonly ReflectionUtils.FieldContext _canopyMinPressure    = _canopyClass.Field("minPressure");
        private static readonly ReflectionUtils.FieldContext _canopyMinDeployment  = _canopyClass.Field("minDeployment");
        private static readonly ReflectionUtils.FieldContext _canopyDeploymentAlt  = _canopyClass.Field("deploymentAlt");
        private static readonly ReflectionUtils.FieldContext _canopyCutAlt         = _canopyClass.Field("cutAlt");
        private static readonly ReflectionUtils.FieldContext _canopyPreDeployTime  = _canopyClass.Field("preDeploymentSpeed");
        private static readonly ReflectionUtils.FieldContext _canopyDeployTime     = _canopyClass.Field("deploymentSpeed");
        private static readonly ReflectionUtils.FieldContext _canopyIgnoresShield  = _canopyClass.Field("ignoreShielded");
        private static readonly ReflectionUtils.FieldContext _canopyTime           = _canopyClass.Field("time");
        private static readonly ReflectionUtils.FieldContext _canopyRandomTime     = _canopyClass.Field("randomTime", INTERNAL);
        private static readonly ReflectionUtils.FieldContext _canopyTimerRestarted = _canopyClass.Field("played", INTERNAL);
        private static readonly ReflectionUtils.FieldContext _canopyMaterial       = _canopyClass.Field("mat", INTERNAL);

        private static readonly ReflectionUtils.ClassContext  _materialClass           = _assembly.Class("RealChute.Libraries.MaterialsLibrary.MaterialDefinition");
        private static readonly ReflectionUtils.MethodContext _materialDragCoefficient = _materialClass.Method("get_DragCoefficient");
        private static readonly ReflectionUtils.MethodContext _materialMaxTemp         = _materialClass.Method("get_MaxTemp");

        // RealChute is installed and every member above was found, with a type this class can read. Otherwise MechJeb does not see its
        // parachutes, as without this class.
        private static readonly bool _isUsable = FindAll();

        private static readonly object[] _noArguments = Array.Empty<object>();

        private readonly CanopyPack _pack = new CanopyPack();

        /// <param name="module">A module <see cref="CanRead" /> accepts</param>
        public RealChuteParachute(PartModule module) : base(module)
        {
        }

        private static bool FindAll()
        {
            if (!_assembly.IsLoaded)
                return false;

            bool moduleFound = _moduleParachutes.CanRead<IList>() && _moduleStaged.CanRead<bool>() && _moduleWait.CanRead<bool>() &&
                _moduleTimer.CanRead<float>() && _moduleMustGoDown.CanRead<bool>() && _moduleArm.CanCall(typeof(void));
            bool canopyFound = _canopyState.CanRead<string>() && _canopyPreDiameter.CanRead<float>() && _canopyDiameter.CanRead<float>() &&
                _canopyMinIsPressure.CanRead<bool>() && _canopyMinPressure.CanRead<float>() && _canopyMinDeployment.CanRead<float>() &&
                _canopyDeploymentAlt.CanRead<float>() && _canopyCutAlt.CanRead<float>() && _canopyPreDeployTime.CanRead<float>() &&
                _canopyDeployTime.CanRead<float>() && _canopyIgnoresShield.CanRead<bool>() && _canopyTime.CanRead<double>() &&
                _canopyRandomTime.CanRead<float>() && _canopyTimerRestarted.CanRead<bool>() && _canopyMaterial.CanRead<object>();
            bool materialFound = _materialDragCoefficient.CanCall(typeof(float)) && _materialMaxTemp.CanCall(typeof(double));

            bool found = _moduleClass.IsValid && moduleFound && canopyFound && materialFound;
            Debug.Log(found
                ? "[MechJeb] RealChute found: the landing simulation and autopilot use its parachutes"
                : "[MechJeb] this version of RealChute is not supported: MechJeb ignores its parachutes");
            return found;
        }

        public static bool CanRead(PartModule module) => _isUsable && _moduleClass.IsInstance(module);

        // armed or deployed, and not finished with
        private bool IsActive => _moduleStaged.GetValue<bool>(Module);

        // IsOpen goes through them on every physics tick of every flight, and IsStowed during a landing, by index: a foreach over an IList
        // allocates its enumerator
        private IList Canopies => _moduleParachutes.GetValue<IList>(Module);

        public override bool IsStowed => !IsActive && !IsOpen && HasStowedCanopy();

        private bool HasStowedCanopy()
        {
            IList canopies = Canopies;
            for (int i = 0; i < canopies.Count; i++)
                if (StateOf(canopies[i]) == CanopyState.Stowed)
                    return true;

            return false;
        }

        public override bool IsOpen
        {
            get
            {
                IList canopies = Canopies;
                for (int i = 0; i < canopies.Count; i++)
                    if (IsOpenState(StateOf(canopies[i])))
                        return true;

                return false;
            }
        }

        private static bool IsOpenState(CanopyState state) =>
            state == CanopyState.PreDeployed || state == CanopyState.LowDeployed || state == CanopyState.Deployed;

        /// <summary>The part's own delay between arming and opening.</summary>
        public override double OpeningDelay => _moduleTimer.GetValue<float>(Module);

        /// <summary>Arms it: it opens on its own conditions, at once when they are met.</summary>
        public override void Open() => _moduleArm.Invoke(Module, _noArguments);

        public override ICanopies CanopiesAt(double time)
        {
            ClearPack();
            foreach (object canopy in Canopies)
            {
                // RealChute neither opens nor keeps open a canopy that something shields from the air
                bool shielded = Part.ShieldedFromAirstream && !_canopyIgnoresShield.GetValue<bool>(canopy);
                if (!shielded)
                    AddToPack(canopy, time);
            }

            return _pack;
        }

        protected override ICanopies CanopiesWithShielded()
        {
            ClearPack();
            foreach (object canopy in Canopies)
                AddToPack(canopy, 0);

            return _pack;
        }

        private void ClearPack()
        {
            _pack.Clear();
            _pack.Active     = IsActive;
            _pack.Waiting    = _moduleWait.GetValue<bool>(Module);
            _pack.Timer      = OpeningDelay;
            _pack.MustGoDown = _moduleMustGoDown.GetValue<bool>(Module);
        }

        private void AddToPack(object canopy, double time)
        {
            CanopySettings settings = SettingsOf(canopy);
            double timer = _canopyTime.GetValue<double>(canopy);
            bool timerRestarted = _canopyTimerRestarted.GetValue<bool>(canopy);
            double randomDelay = _canopyRandomTime.GetValue<float>(canopy);

            _pack.Add(settings, StateOf(canopy), timer, timerRestarted, randomDelay, time);
        }

        private static CanopySettings SettingsOf(object canopy)
        {
            object material = _canopyMaterial.GetValue<object>(canopy);
            return new CanopySettings
            {
                PreDeployedArea    = DiskArea(_canopyPreDiameter.GetValue<float>(canopy)),
                DeployedArea       = DiskArea(_canopyDiameter.GetValue<float>(canopy)),
                DragCoefficient    = (float)_materialDragCoefficient.Invoke(material, _noArguments),
                OpensOnPressure    = _canopyMinIsPressure.GetValue<bool>(canopy),
                MinPressureAtm     = _canopyMinPressure.GetValue<float>(canopy),
                MinDeployAltitude  = _canopyMinDeployment.GetValue<float>(canopy),
                FullDeployAltitude = _canopyDeploymentAlt.GetValue<float>(canopy),
                CutAltitude        = _canopyCutAlt.GetValue<float>(canopy),
                PreDeployTime      = _canopyPreDeployTime.GetValue<float>(canopy),
                DeployTime         = _canopyDeployTime.GetValue<float>(canopy),
                MaxTemperature     = (double)_materialMaxTemp.Invoke(material, _noArguments)
            };
        }

        private static double DiskArea(double diameter) => Math.PI * diameter * diameter / 4;

        // RealChute keeps the state's name next to its enum, for the save
        private static CanopyState StateOf(object canopy)
        {
            string state = _canopyState.GetValue<string>(canopy);
            switch (state)
            {
                case "PREDEPLOYED": return CanopyState.PreDeployed;
                case "LOWDEPLOYED": return CanopyState.LowDeployed;
                case "DEPLOYED":    return CanopyState.Deployed;
                case "CUT":         return CanopyState.Cut;
                default:            return CanopyState.Stowed;
            }
        }
    }
}
