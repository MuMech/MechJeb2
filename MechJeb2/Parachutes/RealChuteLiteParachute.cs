using System;
using System.Reflection;
using MechJebLib.Parachutes;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    /// <summary>A parachute part of FAR (RealChuteLite), which replaces the stock ones when RealChute isn't installed.</summary>
    public sealed class RealChuteLiteParachute : ModParachute
    {
        private const BindingFlags INTERNAL = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        private const BindingFlags CONSTANT = BindingFlags.Public | BindingFlags.Static;

        private static readonly ReflectionUtils.ClassContext  _moduleClass        = KspPartFacts.FARChuteModule;
        private static readonly ReflectionUtils.MethodContext _getState           = _moduleClass.Method("get_DeploymentState");
        private static readonly ReflectionUtils.MethodContext _getIsDeployed      = _moduleClass.Method("get_IsDeployed");
        private static readonly ReflectionUtils.FieldContext  _staged             = _moduleClass.Field("staged");
        private static readonly ReflectionUtils.FieldContext  _preDiameter        = _moduleClass.Field("preDeployedDiameter");
        private static readonly ReflectionUtils.FieldContext  _diameter           = _moduleClass.Field("deployedDiameter");
        private static readonly ReflectionUtils.FieldContext  _minPressure        = _moduleClass.Field("minAirPressureToOpen");
        private static readonly ReflectionUtils.FieldContext  _fullDeployAltitude = _moduleClass.Field("deployAltitude");
        private static readonly ReflectionUtils.FieldContext  _preDeploySpeed     = _moduleClass.Field("semiDeploymentSpeed");
        private static readonly ReflectionUtils.FieldContext  _deploySpeed        = _moduleClass.Field("deploymentSpeed");
        private static readonly ReflectionUtils.FieldContext  _time               = _moduleClass.Field("time");
        private static readonly ReflectionUtils.FieldContext  _randomTime         = _moduleClass.Field("randomTime", INTERNAL);
        private static readonly ReflectionUtils.FieldContext  _ignoresShield      = _moduleClass.Field("shieldedCanDeploy", INTERNAL);
        private static readonly ReflectionUtils.FieldContext  _dragCoefficient    = _moduleClass.Field("staticCd", CONSTANT);
        private static readonly ReflectionUtils.FieldContext  _maxTemperature     = _moduleClass.Field("maxTemp", CONSTANT);
        private static readonly ReflectionUtils.MethodContext _activate           = _moduleClass.Method("ActivateRC");

        // FAR is installed and every member above was found. Otherwise MechJeb does not see its parachutes, as without this class.
        private static readonly bool _isUsable = FindAll();

        private static readonly object[] _noArguments = Array.Empty<object>();

        private readonly RealChuteLiteCanopy _canopy = new RealChuteLiteCanopy();

        // the module's own IsDeployed. VesselState asks it on every physics tick of every flight, and Invoke would box each answer
        private readonly Func<bool> _isDeployed;

        /// <param name="module">A module <see cref="CanRead" /> accepts</param>
        public RealChuteLiteParachute(PartModule module) : base(module)
        {
            _isDeployed = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), module, _getIsDeployed.MethodInfo());
        }

        private static bool FindAll()
        {
            if (!ReflectionUtils.IsLoadedFAR)
                return false;

            bool settingsFound = _preDiameter.CanRead<float>() && _diameter.CanRead<float>() && _minPressure.CanRead<float>() &&
                _fullDeployAltitude.CanRead<float>() && _preDeploySpeed.CanRead<float>() && _deploySpeed.CanRead<float>() &&
                _dragCoefficient.CanRead<float>() && _maxTemperature.CanRead<double>() && _ignoresShield.CanRead<bool>();
            bool stateFound = _staged.CanRead<bool>() && _time.CanRead<float>() && _randomTime.CanRead<float>() && _getState.IsValid &&
                _getIsDeployed.CanCall(typeof(bool));

            bool found = _moduleClass.IsValid && settingsFound && stateFound && _activate.CanCall(typeof(void));
            Debug.Log(found
                ? "[MechJeb] FAR's parachutes found: the landing simulation and autopilot use them"
                : "[MechJeb] the parachutes of this version of FAR are not supported: MechJeb ignores them");
            return found;
        }

        public static bool CanRead(PartModule module) => _isUsable && _moduleClass.IsInstance(module);

        // armed or deployed, and not finished with
        private bool IsActive => _staged.GetValue<bool>(Module);

        public override bool IsStowed => !IsActive && State == CanopyState.Stowed;

        public override bool IsOpen => _isDeployed();

        public override double OpeningDelay => 0;

        /// <summary>Arms it: it opens once the air is thick enough, at once when it is.</summary>
        public override void Open() => _activate.Invoke(Module, _noArguments);

        public override ICanopies CanopiesAt(double time)
        {
            var settings = new RealChuteLiteSettings
            {
                PreDeployedDiameter = _preDiameter.GetValue<float>(Module),
                DeployedDiameter    = _diameter.GetValue<float>(Module),
                DragCoefficient     = _dragCoefficient.GetValue<float>(Module),
                MinPressureAtm      = _minPressure.GetValue<float>(Module),
                FullDeployAltitude  = _fullDeployAltitude.GetValue<float>(Module),
                PreDeployTime       = 1 / _preDeploySpeed.GetValue<float>(Module),
                DeployTime          = 1 / _deploySpeed.GetValue<float>(Module),
                MaxTemperature      = _maxTemperature.GetValue<double>(Module)
            };

            _canopy.Set(settings, State, IsActive, _time.GetValue<float>(Module), _randomTime.GetValue<float>(Module), time);
            _canopy.Shielded = Part.ShieldedFromAirstream && !_ignoresShield.GetValue<bool>(Module);
            return _canopy;
        }

        // a shielded canopy keeps its altitudes
        protected override ICanopies CanopiesWithShielded() => CanopiesAt(0);

        private CanopyState State
        {
            get
            {
                string name = _getState.Invoke(Module, _noArguments).ToString();
                switch (name)
                {
                    case "PREDEPLOYED": return CanopyState.PreDeployed;
                    case "DEPLOYED":    return CanopyState.Deployed;
                    case "CUT":         return CanopyState.Cut;
                    default:            return CanopyState.Stowed;
                }
            }
        }
    }
}
