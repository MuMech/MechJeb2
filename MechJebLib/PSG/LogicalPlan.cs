using System.Collections.Generic;
using System.Text;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.PSG
{
    public class LogicalPlanStage
    {
        public bool AllowShutdown;

        public bool Unguided;

        // only on a guided coast, not one during a stage: spin the vessel up during it, at the spin-up rate, before the next stage
        public bool Spinup;

        // the least distance from the planet's center the stage is flown at, in meters, 0 for no limit: a radius, so nothing here
        // knows about the surface or the atmosphere
        public double MinRadius;

        // This leaks KSPStage information into the logical plan and is only valid for COAST_DEDICATED
        public int KSPStage;

        // internal state
        public bool SkipToNextBurn = true;

        public StageType StageType = StageType.BURN;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(StageType);
            if (StageType == StageType.COAST_DEDICATED)
                sb.Append($" kspStage: {KSPStage}");
            if (Unguided)
                sb.Append(" (unguided)");
            if (Spinup)
                sb.Append(" (spin-up)");
            if (MinRadius > 0)
                sb.Append($" (min radius: {MinRadius:F0})");
            sb.Append(!AllowShutdown ? " (no shutdown)" : " (allow shutdown)");
            if (!SkipToNextBurn)
                sb.Append(" (no advance)");
            return sb.ToString();
        }
    }

    public class LogicalPlan
    {
        public List<LogicalPlanStage> Stages = new List<LogicalPlanStage>();

        // FIXME: add more sanity-checking on loading from config: may be loaded from a different rocket or hand-edited
        public void Sanitize()
        {
            // configuration is invalid if there is more than one coast, so reset it
            if (NumCoasts() > 1)
            {
                Print($"[MechJebLib.LogicalPlan.Sanitize] invalid number of coasts in loaded LogicalPlan: {NumCoasts()}");
                Stages.Clear();
                return;
            }

            RemoveInvalidCoasts();
            ComputeSkipToNextBurn();
            GuideFirstBurn();
            CarryMinRadius();

            // the spin-up rides on a guided coast only, and not on one during a stage, whose stage burns on guided after it
            foreach (LogicalPlanStage stage in Stages)
                if (stage.StageType == StageType.BURN || stage.StageType == StageType.COAST_DURING || stage.Unguided)
                    stage.Spinup = false;
        }

        private void RemoveInvalidCoasts()
        {
            if (Stages.Count > 0 && Stages[0].StageType != StageType.BURN)
                Stages.RemoveAt(0);

            if (Stages.Count > 0 && Stages[Stages.Count - 1].StageType != StageType.BURN)
                Stages.RemoveAt(Stages.Count - 1);
        }

        // PSG always steers the first burn, the ascent from the pad: the PSG Stages window has no Guided switch for it, and a
        // plan saved or hand-edited with it unguided is made guided here.  The first burn is the bottom of the list (a coast at
        // either end is already gone); a coast during it splits it in two, and both parts are guided.
        private void GuideFirstBurn()
        {
            int last = Stages.Count - 1;
            if (last < 0)
                return;

            Stages[last].Unguided = false;
            if (last >= 2 && Stages[last - 1].StageType == StageType.COAST_DURING)
                Stages[last - 2].Unguided = false;
        }

        // A minimum radius holds from a stage to the end of the flight: every stage flown after one that has it gets it too.  The
        // first burn, at the bottom of the list, never has it, since it starts on the pad.  A coast during that burn splits it,
        // and the part after the coast can have it.
        private void CarryMinRadius()
        {
            double minRadius = 0;

            for (int i = Stages.Count - 1; i >= 0; i--)
            {
                if (i < Stages.Count - 1 && Stages[i].MinRadius > 0)
                    minRadius = Stages[i].MinRadius;
                Stages[i].MinRadius = minRadius;
            }
        }

        /// <summary>Gives the stages that have a minimum radius this one, as the setting or the planet it is made from changes.</summary>
        public void UpdateMinRadius(double minRadius)
        {
            foreach (LogicalPlanStage stage in Stages)
                if (stage.MinRadius > 0)
                    stage.MinRadius = minRadius;
        }

        /// <summary>Whether any stage has a minimum radius.</summary>
        public bool HoldsMinRadius()
        {
            foreach (LogicalPlanStage stage in Stages)
                if (stage.MinRadius > 0)
                    return true;
            return false;
        }

        private void ComputeSkipToNextBurn()
        {
            bool nextSkipToNextBurn = true;

            foreach (LogicalPlanStage stage in Stages)
            {
                if (stage.StageType != StageType.BURN)
                {
                    stage.SkipToNextBurn = stage.StageType == StageType.COAST_AFTER;
                    if (stage.StageType == StageType.COAST_AFTER || stage.StageType == StageType.COAST_DURING)
                        nextSkipToNextBurn = false;
                    continue;
                }

                stage.SkipToNextBurn = nextSkipToNextBurn;
                nextSkipToNextBurn = true;
            }
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"LogicalPlan ({Stages.Count} stages):");
            for (int i = 0; i < Stages.Count; i++)
                sb.AppendLine($"  {i}: {Stages[i]}");
            return sb.ToString();
        }

        public bool AllFixedBurnTimes()
        {
            foreach (LogicalPlanStage stage in Stages)
                if (stage.StageType == StageType.BURN && stage.AllowShutdown)
                    return false;
            return true;
        }

        private int NumCoasts()
        {
            int num = 0;
            foreach (LogicalPlanStage stage in Stages)
                if (stage.StageType != StageType.BURN)
                    num++;
            return num;
        }

        // NOTE: careful about COAST_DURING and one burn row getting split into two logical burns
        internal int NumBurnRows()
        {
            int num = 0;
            foreach (LogicalPlanStage stage in Stages)
                if (stage.SkipToNextBurn)
                    num++;
            return num;
        }
    }
}
