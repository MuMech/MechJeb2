using System;

namespace MuMech
{
    /// <summary>Tells which part modules are parachutes, and wraps them for MechJeb.</summary>
    public static class ParachuteModules
    {
        /// <summary>
        ///     A parachute MechJeb can use. One of a version of its mod that MechJeb can't read is none here, but still is for the
        ///     staging (<see cref="PartExtensions.IsParachute" />).
        /// </summary>
        public static bool IsParachute(PartModule module) => module is ModuleParachute || IsModParachute(module);

        public static bool IsModParachute(PartModule module) => RealChuteParachute.CanRead(module) || RealChuteLiteParachute.CanRead(module);

        /// <param name="module">A module <see cref="IsParachute" /> accepts</param>
        public static IParachute Wrap(PartModule module)
        {
            if (module is ModuleParachute stock)
                return new StockParachute(stock);

            return WrapModParachute(module);
        }

        /// <param name="module">A module <see cref="IsModParachute" /> accepts</param>
        public static ModParachute WrapModParachute(PartModule module)
        {
            if (RealChuteParachute.CanRead(module))
                return new RealChuteParachute(module);
            if (RealChuteLiteParachute.CanRead(module))
                return new RealChuteLiteParachute(module);

            throw new ArgumentException($"{module.moduleName} is not a parachute");
        }
    }
}
