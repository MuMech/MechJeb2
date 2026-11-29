extern alias JetBrainsAnnotations;
using System.Collections.Generic;
using JetBrainsAnnotations::JetBrains.Annotations;

namespace MuMech
{
    public class OperationEccentricity : Operation
    {
        private static readonly string _name = "change eccentricity";
        public override string GetName() => _name;

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDoubleMult NewEcc = EditableRanges.Min(new EditableDouble(0), 0);

        private static readonly TimeReference[] _timeReferences = { TimeReference.APOAPSIS, TimeReference.PERIAPSIS, TimeReference.X_FROM_NOW, TimeReference.ALTITUDE };

        internal readonly TimeSelector _timeSelector = new TimeSelector(_timeReferences);

        internal override TimeSelector Timing => _timeSelector;

        // cheap and side-effect free: the planner may preview it on the map
        internal override bool Previewable => true;

        protected override List<ManeuverParameters> MakeNodesImpl(Orbit o, double universalTime, MechJebModuleTargetController target)
        {
            if (NewEcc < 0)
                throw new OperationException("the eccentricity cannot be negative.");

            double ut = _timeSelector.ComputeManeuverTime(o, universalTime, target);
            Vector3d deltaV = OrbitalManeuverCalculator.DeltaVToChangeEccentricity(o, ut, NewEcc);

            return new List<ManeuverParameters> { new ManeuverParameters(deltaV, ut) };
        }
    }
}
