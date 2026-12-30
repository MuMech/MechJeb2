using System.Collections.Generic;

namespace MuMech
{
    public partial class ReentrySimulation
    {
        /// <summary>
        ///     The lift and drag curves of a kind of lifting surface, copied for one simulation: KSP evaluates its own on the main thread,
        ///     and a curve can't be read by two threads at once.
        /// </summary>
        public sealed class SurfaceCurves
        {
            private readonly FloatCurve _lift;
            private readonly FloatCurve _liftMach;
            private readonly FloatCurve _drag;
            private readonly FloatCurve _dragMach;

            // every surface of the vessel is asked at the same Mach number
            private float _mach = float.NaN;
            private float _liftAtMach;
            private float _dragAtMach;

            public SurfaceCurves(ModuleLiftingSurface surface)
            {
                _lift     = Copy(surface.liftCurve);
                _liftMach = Copy(surface.liftMachCurve);
                _drag     = Copy(surface.dragCurve);
                _dragMach = Copy(surface.dragMachCurve);
            }

            private static FloatCurve Copy(FloatCurve curve) => new FloatCurve(curve.Curve.keys);

            /// <param name="facing">How squarely the air meets the surface, 0 to 1</param>
            public double Lift(float facing) => _lift.Evaluate(facing);

            /// <inheritdoc cref="Lift" />
            public double Drag(float facing) => _drag.Evaluate(facing);

            public double LiftAtMach(float mach)
            {
                SetMach(mach);
                return _liftAtMach;
            }

            public double DragAtMach(float mach)
            {
                SetMach(mach);
                return _dragAtMach;
            }

            private void SetMach(float mach)
            {
                if (mach == _mach)
                    return;

                _mach       = mach;
                _liftAtMach = _liftMach.Evaluate(mach);
                _dragAtMach = _dragMach.Evaluate(mach);
            }
        }

        public partial class SimCurves
        {
            private readonly Dictionary<string, SurfaceCurves> _surfaceCurves = new Dictionary<string, SurfaceCurves>();

            /// <summary>This simulation's copy of the curves of a lifting surface. Main thread only.</summary>
            public SurfaceCurves CurvesOf(ModuleLiftingSurface surface)
            {
                // most surfaces name one of the sets of Physics.cfg, the others have their own in the part's config
                bool ownCurves = surface.liftingSurfaceCurve == "Custom";
                string key = ownCurves ? surface.part.partInfo.name + surface.part.Modules.IndexOf(surface) : surface.liftingSurfaceCurve;

                if (!_surfaceCurves.TryGetValue(key, out SurfaceCurves curves))
                {
                    curves = new SurfaceCurves(surface);
                    _surfaceCurves.Add(key, curves);
                }

                return curves;
            }
        }
    }
}
