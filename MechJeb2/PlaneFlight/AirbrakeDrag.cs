#nullable enable

using System;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>What a stock airbrake does once it is open, at the angle the player set.</summary>
    internal static class AirbrakeDrag
    {
        private const double PA_PER_KPA = 1000;

        /// <summary>The drag it adds, for a dynamic pressure of 1 kPa [kN].  It lies along the air when it is shut.</summary>
        public static double Added(ModuleAeroSurface airbrake, double mach)
        {
            // ModuleAeroSurface.CtrlSurfaceUpdate
            double largestAngle = 1.5 * airbrake.ctrlSurfaceRange;
            double angle = Clamp(airbrake.aeroDeployAngle, -largestAngle, largestAngle);
            double sine = Math.Abs(Math.Sin(Deg2Rad(angle)));
            double open = Drag(airbrake, (float)mach, (float)sine);
            double shut = Drag(airbrake, (float)mach, 0);
            return airbrake.ctrlSurfaceArea * (open - shut);
        }

        // ModuleLiftingSurface.GetLiftVector and GetDragVector
        private static double Drag(ModuleAeroSurface airbrake, float mach, float sine)
        {
            double size = PA_PER_KPA * airbrake.deflectionLiftCoeff;
            double drag = 0;
            if (airbrake.useInternalDragModel)
                drag = size * PhysicsGlobals.LiftDragMultiplier * airbrake.dragCurve.Evaluate(sine) * airbrake.dragMachCurve.Evaluate(mach);
            if (airbrake.perpendicularOnly)
                return drag;

            // the lift is square to the surface: a part of it goes along the air
            double lift = size * PhysicsGlobals.LiftMultiplier * airbrake.liftCurve.Evaluate(sine) * airbrake.liftMachCurve.Evaluate(mach);
            return drag + sine * lift;
        }
    }
}
