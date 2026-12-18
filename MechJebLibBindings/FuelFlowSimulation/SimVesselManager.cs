/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KSP.UI.Screens;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MechJebLibBindings.FuelFlowSimulation
{
    // FIXME: the SimVesselManager needs to be broken out of MechJebLib eventually to isolate the parts that
    // need to link against KSP GameObjects (MechJebLibBindings.dll or something like that)
    public partial class SimVesselManager
    {
        public List<FuelStats> Segments => FuelFlowSimulation.Segments;

        private readonly SimVesselBuilder _builder;
        private readonly SimVesselUpdater _updater;
        private SimVessel _vessel;
        private IShipconstruct _kspVessel;
        public readonly MechJebLib.FuelFlowSimulation.FuelFlowSimulation FuelFlowSimulation = new MechJebLib.FuelFlowSimulation.FuelFlowSimulation();
        public bool DVLinearThrust = true; // include cos losses

        private readonly Dictionary<Part, SimPart> _partMapping = new Dictionary<Part, SimPart>();
        private readonly Dictionary<SimPart, Part> _inversePartMapping = new Dictionary<SimPart, Part>();
        private readonly Dictionary<SimPartModule, PartModule> _inversePartModuleMapping = new Dictionary<SimPartModule, PartModule>();

        // the resources an intake on the vessel gathers from the air (IntakeAir, or a mod's)
        private readonly HashSet<int> _intakeResources = new HashSet<int>();

        // of those, the ones at least one intake gathers without oxygen (checkForOxygen off)
        private readonly HashSet<int> _intakeResourcesWithoutOxygen = new HashSet<int>();

        // in flight each vessel keeps its own stage, and StageManager's is only the active vessel's; the editor's ship is no
        // Vessel and has StageManager's
        private int KspCurrentStage => _kspVessel is Vessel v ? v.currentStage : StageManager.CurrentStage;

        // KSP sorts the stages again after a stage fires, and moves parts to other stages with no event (a part with no staging
        // icon takes its parent's): the last Update() found a part whose stage is not the one the vessel was built with, or a
        // resource on a part built inert (SimVesselPredicates.IsInert), which a part switch can add
        private bool _stagingChanged;

        // a staging manager's parts, with their KSP parts: the ones Update() reads in full, and the ones the staging rules read
        // only the mass and the stage of (SimVesselPredicates.IsInert), whose other fields keep their values of the Build()
        private readonly List<SimPart> _updatedParts    = new List<SimPart>();
        private readonly List<Part>    _updatedKspParts = new List<Part>();
        private readonly List<SimPart> _inertParts      = new List<SimPart>();
        private readonly List<Part>    _inertKspParts   = new List<Part>();

        /// <summary>
        ///     Whether the last Update() found a part in another stage, or with its staging switched on or off, than at the
        ///     Build(), or a resource on a part built with none and no module (SimVesselPredicates.IsInert), so that the Build()
        ///     needs doing again (with FillStagingFacts only).
        /// </summary>
        public bool StagingChanged => _stagingChanged;

        /// <summary>The vessel the last Build() made, which each Build() replaces.</summary>
        public SimVessel Vessel => _vessel;

        /// <summary>
        ///     Whether Build() and Update() fill the facts only the staging rules read (SimPart.State, HasStagingIcon, the
        ///     decouplers' IsUnfired, and so on). Off, they stay at their defaults and cost nothing. On, the facts read through
        ///     reflection (RealFuels' ullage and dead engines, Procedural Fairings' decoupled field) aren't filled: the vessel's
        ///     staging fact reader reads them when a rule asks.
        /// </summary>
        public readonly bool FillStagingFacts;

        public double T => _vessel.T;
        public V3     R => _vessel.R;
        public V3     V => _vessel.V;
        public V3     U => _vessel.U;

        public SimVesselManager(bool fillStagingFacts = false)
        {
            FillStagingFacts = fillStagingFacts;
            _builder = new SimVesselBuilder(this);
            _updater = new SimVesselUpdater(this);
            _vessel = SimVessel.Borrow();
            _kspVessel = null!;
        }

        public void Build(IShipconstruct vessel)
        {
            Clear();
            _builder.BuildVessel(vessel);
            _builder.BuildParts();
            Update();
            if (FillStagingFacts)
                _builder.SplitInertParts();
            _builder.UpdateLinks();
            _builder.UpdateCrossFeedSet();
            _builder.UpdateSymmetryParts();
            DecouplingAnalyzer.Analyze(_vessel);
            _vessel.UpdateEngineSet();

            // the reflection facts are read when a staging rule asks (MechJebLib.Staging.StagingFacts)
            if (FillStagingFacts)
                _vessel.StagingFactReader = _updater;
        }

        public void PrintVessel() => Print($"{_vessel}");

        public void Update()
        {
            _updater.Update();
            // PrintVessel();
        }

        public void SetConditions(double atmDensity, double atmPressure, double machNumber, bool atmOxygen = true) =>
            _vessel.SetConditions(atmDensity, atmPressure, machNumber, atmOxygen);

        public void SetInitial(double t, V3 r, V3 v, V3 u) => _vessel.SetInitial(t, r, v, u);

        // refused for a staging manager: its updater leaves the fields only the fuel-flow simulation reads at their defaults
        public bool TryStartFuelFlowSimulationJob()
        {
            if (FillStagingFacts)
                return false;
            FuelFlowSimulation.DVLinearThrust = DVLinearThrust;
            return FuelFlowSimulation.TryStartJob(_vessel);
        }

        private void Clear()
        {
            _partMapping.Clear();
            _inversePartMapping.Clear();
            _inversePartModuleMapping.Clear();
            _intakeResources.Clear();
            _intakeResourcesWithoutOxygen.Clear();
            _updatedParts.Clear();
            _updatedKspParts.Clear();
            _inertParts.Clear();
            _inertKspParts.Clear();
        }

        public void Release()
        {
            FuelFlowSimulation.CancelAndReset();
            Clear();
            _vessel.Dispose();
            _vessel = SimVessel.Borrow();
            _kspVessel = null!;
        }

        /// <summary>Gives the vessel back to the pool, as Release() does, and borrows none: the manager is not used again.</summary>
        public void Dispose()
        {
            FuelFlowSimulation.CancelAndReset();
            Clear();
            _vessel.Dispose();
            _vessel = null!;
            _kspVessel = null!;
        }
    }
}
