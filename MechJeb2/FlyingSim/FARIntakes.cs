#nullable enable

using System.Collections.Generic;
using System.Reflection;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     The drag FAR adds in flight for the air a jet's intakes don't take in, by reflection.  It is greatest with the engines
    ///     off and gone from half throttle.  FAR 0.17.0.0 leaves it out of its predictions; later versions have it in them.
    /// </summary>
    internal static class FARIntakes
    {
        private const BindingFlags INSTANCE = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly ReflectionUtils.AssemblyContext _assembly = ReflectionUtils.Assembly("FerramAerospaceResearch");

        private static readonly ReflectionUtils.ClassContext _snapshot       = _assembly.Class("FerramAerospaceResearch.FARVesselSnapshot");
        private static readonly ReflectionUtils.FieldContext _dragInSnapshot = _snapshot.OptionalField("RamDrag", INSTANCE);

        private static readonly ReflectionUtils.ClassContext _vesselAero = _assembly.Class("FerramAerospaceResearch.FARAeroComponents.FARVesselAero");
        private static readonly ReflectionUtils.FieldContext _intakes    = _vesselAero.OptionalField("_vesselIntakeRamDrag", INSTANCE);

        private static readonly ReflectionUtils.ClassContext  _intakeDrag  = _assembly.Class("FerramAerospaceResearch.FARAeroComponents.VesselIntakeRamDrag");
        private static readonly ReflectionUtils.FieldContext  _modules     = _intakeDrag.OptionalField("_intakeModules", INSTANCE);
        private static readonly ReflectionUtils.FieldContext  _transforms  = _intakeDrag.OptionalField("_intakeTransforms", INSTANCE);
        private static readonly ReflectionUtils.MethodContext _dragPerArea = _intakeDrag.OptionalMethod("CalculateRamDrag", INSTANCE);

        private static readonly bool _membersFound = _intakes.IsValid && _modules.IsValid && _transforms.IsValid && _dragPerArea.IsValid;
        private static readonly bool _isLeftOut    = _snapshot.IsValid && !_dragInSnapshot.IsValid && _membersFound;

        // FAR's, from the area of an intake in its config
        private const float AREA_FACTOR = 100;

        /// <summary>
        ///     What the predictions leave out now, for a dynamic pressure of 1 kPa: the drag (kN) with the air coming straight into the
        ///     intakes, along the way they face, in the world's axes.  With the air from another side it is the part along the velocity.
        /// </summary>
        /// <param name="vessel"></param>
        /// <param name="airVelocity">Of the vessel through the air, in those axes</param>
        /// <param name="mach"></param>
        public static Vector3 DragLeftOut(Vessel vessel, Vector3 airVelocity, double mach)
        {
            if (!_isLeftOut)
                return Vector3.zero;

            VesselModule vesselAero = vessel.vesselModules.Find(_vesselAero.IsInstance);
            object? intakes = vesselAero == null ? null : _intakes.GetValue<object>(vesselAero);
            if (intakes == null)
                return Vector3.zero;

            var modules = _modules.GetValue<List<ModuleResourceIntake>>(intakes);
            var transforms = _transforms.GetValue<List<Transform>>(intakes);
            Vector3 facing = Vector3.zero;
            for (int i = 0; i < transforms.Count; i++)
            {
                ModuleResourceIntake intake = modules[i];
                Transform opening = transforms[i];
                if (opening == null || !intake.intakeEnabled)
                    continue;

                bool facesTheAir = Vector3.Dot(opening.forward, airVelocity) > 0;
                if (facesTheAir)
                    facing += (float)intake.area * opening.forward;
            }

            float dragPerArea = (float)_dragPerArea.Invoke(intakes, new object[] { (float)mach });
            return AREA_FACTOR * dragPerArea * facing;
        }
    }
}
