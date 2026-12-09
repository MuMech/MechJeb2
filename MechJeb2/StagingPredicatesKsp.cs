using MechJebLib.Staging;

namespace MuMech
{
    /// <summary>The staging controller's answers about the vessel's parts, for <see cref="StagingDecision" />.</summary>
    internal readonly struct StagingPredicatesKsp : IStagingPredicates
    {
        private readonly MechJebModuleStagingController _m;

        public StagingPredicatesKsp(MechJebModuleStagingController m) => _m = m;

        public void BeginTick() => _m.BeginStagingTick();

        public bool DecouplesActiveOrIdleEngineOrTank(int stage) =>
            _m.InverseStageDecouplesActiveOrIdleEngineOrTank(stage, _m._burnedResources, _m._activeModuleEngines);

        public bool ReleasesClamps(int stage) => _m.InverseStageReleasesClamps(stage);

        public bool HasUnstableEngines(int stage) => _m.InverseStageHasUnstableEngines(stage);

        public bool HasEnabledRcs() => _m.Vessel.hasEnabledRCSModules();

        public bool HasStayingChutes(int stage) => _m.HasStayingChutes(stage);

        public bool HasActiveEngines(int stage) => _m.InverseStageHasActiveEngines(stage);

        public bool HasPayloadFairing(int stage) => _m.HasPayloadFairing(stage);

        public bool IsPayloadFairingOnlyStage(int stage) => _m.IsPayloadFairingOnlyStage(stage);

        public bool HasEngines(int stage) => _m.InverseStageHasEngines(stage);

        public bool FiresDecoupler(int stage) => _m.InverseStageFiresDecoupler(stage);

        public double LastNonZeroDVStageBurnTime() => _m.LastNonZeroDVStageBurnTime();

        public bool DecouplesDeactivatedEngineOrTank(int stage) => _m.InverseStageDecouplesDeactivatedEngineOrTank(stage);

        public bool AnyFailedEngines() => _m.AnyFailedEngines(_m._allModuleEngines);
    }
}
