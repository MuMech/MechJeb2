using System;
using System.Collections.Generic;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    /// A vessel's patched conics in scaled space (from the scene's origin), as the stock map draws them: the patches of its trajectory (solid)
    /// and its flight plan after the nodes (dotted), each in the frame stock's <c>PatchRendering.UpdatePR</c> picks, through stock's public
    /// <see cref="Trajectory"/>, and in stock's colours. The one change from stock: the Map window's focus stands for the map camera's target.
    /// Its points match stock's within 1e-4 of a patch's size.
    /// </summary>
    internal sealed class MapPatches
    {
        /// <summary>Points on a patch, as stock's PatchRendering samples it.</summary>
        internal const int SAMPLES = 48;

        /// <summary>PatchRendering.dynamicLinearity's default.</summary>
        private const double LINEARITY = 2.0;

        private readonly Trajectory _trajectory = new Trajectory();
        private          Vector3d[] _tPoints    = new Vector3d[SAMPLES];

        /// <summary>
        /// The vessel's active patches then its flight plan's, as paths of <paramref name="scene"/>, framed for <paramref name="focus"/>; for
        /// the <paramref name="target"/>, <see cref="MapPathKind.Target"/> paths in stock's target colours (PatchedConicRenderer.GetPatchColor).
        /// </summary>
        public void Build(MapScene scene, Vessel v, CelestialBody focus, bool target = false)
        {
            Color[] colors = target ? MapView.TargetPatchColors : MapView.PatchColors;
            MapPathKind patchKind = target ? MapPathKind.Target : MapPathKind.Patch, planKind = target ? MapPathKind.Target : MapPathKind.Plan;
            PatchedConicSolver solver = v.patchedConicSolver;
            if (solver == null || v.orbit == null) return;
            PatchRendering.RelativityMode setting = v.patchedConicRenderer != null ? v.patchedConicRenderer.relativityMode : PatchRendering.RelativityMode.RELATIVE;
            CelestialBody currentMain = v.orbit.referenceBody;
            int num = 0;
            List<Orbit> patches = solver.patches, plan = solver.flightPlan;
            for (int k = 0; k < patches.Count; k++)
            {
                Orbit p = patches[k];
                if (k < plan.Count && plan[k] == p) num = k;
                if (p.activePatch) Add(scene, scene.Next(patchKind, p), p, false, colors[k % colors.Length], setting, currentMain, focus);
            }

            for (int l = 0; l < plan.Count; l++)
                if (l > num && plan[l].activePatch)
                    Add(scene, scene.Next(planKind, plan[l]), plan[l], true, colors[Math.Max(l - num, 0) % colors.Length], setting, currentMain, focus);
        }

        private void Add(MapScene scene, MapPath path, Orbit patch, bool dotted, Color nodeColor, PatchRendering.RelativityMode setting, CelestialBody currentMain,
            CelestialBody focus)
        {
            // PatchRendering.UpdatePR's rule
            PatchRendering.RelativityMode mode = setting;
            CelestialBody relativeTo = patch.referenceBody.referenceBody;
            if (mode == PatchRendering.RelativityMode.RELATIVE && patch.patchEndTransition == Orbit.PatchTransitionType.FINAL)
                mode = PatchRendering.RelativityMode.LOCAL_AT_SOI_ENTRY_UT;
            if (currentMain.HasParent(patch.referenceBody)) mode = PatchRendering.RelativityMode.LOCAL_TO_BODIES;
            if (patch.referenceBody == currentMain) mode = PatchRendering.RelativityMode.LOCAL_TO_BODIES;
            if (focus != null && (patch.referenceBody == focus || patch.referenceBody.HasChild(focus)))
                mode = PatchRendering.RelativityMode.LOCAL_TO_BODIES;

            _trajectory.TPoints = _tPoints;
            _trajectory.UpdateFromOrbit(patch, SAMPLES);
            _tPoints = _trajectory.TPoints;
            double minUT = Math.Max(Planetarium.GetUniversalTime(), patch.StartUT);
            Vector3d st, end, pe, ap, cb;
            switch (mode)
            {
                case PatchRendering.RelativityMode.LOCAL_AT_SOI_ENTRY_UT:
                case PatchRendering.RelativityMode.LOCAL_AT_SOI_EXIT_UT:
                    double at = mode == PatchRendering.RelativityMode.LOCAL_AT_SOI_ENTRY_UT ? patch.StartUT : patch.EndUT;
                    _trajectory.GetPointsLocalAtUT(_tPoints, relativeTo, at);
                    pe  = _trajectory.GetPeriapsisLocalAtUT(relativeTo, at);
                    ap  = _trajectory.GetApoapsisLocalAtUT(relativeTo, at);
                    st  = _trajectory.GetPatchStartLocalAtUT(relativeTo, at);
                    end = _trajectory.GetPatchEndLocalAtUT(relativeTo, at);
                    cb  = _trajectory.GetRefBodyPosLocalAtUT(relativeTo, at);
                    break;
                case PatchRendering.RelativityMode.RELATIVE:
                    _trajectory.GetPointsRelative(_tPoints, relativeTo);
                    pe  = _trajectory.GetPeriapsisRelative(relativeTo);
                    ap  = _trajectory.GetApoapsisRelative(relativeTo);
                    st  = _trajectory.GetPatchStartRelative(relativeTo);
                    end = _trajectory.GetPatchEndRelative(relativeTo);
                    cb  = _trajectory.GetRefBodyPosRelative(relativeTo);
                    break;
                case PatchRendering.RelativityMode.DYNAMIC:
                    _trajectory.GetPointsLerped(_tPoints, patch.referenceBody, relativeTo, minUT, patch.EndUT, LINEARITY);
                    pe  = _trajectory.GetPeriapsisLerped(patch.referenceBody, relativeTo, minUT, patch.EndUT, LINEARITY);
                    ap  = _trajectory.GetApoapsisLerped(patch.referenceBody, relativeTo, minUT, patch.EndUT, LINEARITY);
                    st  = _trajectory.GetPatchStartLerped(patch.referenceBody, relativeTo, minUT, patch.EndUT, LINEARITY);
                    end = _trajectory.GetPatchEndLerped(patch.referenceBody, relativeTo, minUT, patch.EndUT, LINEARITY);
                    cb  = _trajectory.GetRefBodyPosLerped(patch.referenceBody, relativeTo, minUT, patch.EndUT, LINEARITY);
                    break;
                default:
                    _trajectory.GetPointsLocal(_tPoints);
                    pe  = _trajectory.GetPeriapsisLocal();
                    ap  = _trajectory.GetApoapsisLocal();
                    st  = _trajectory.GetPatchStartLocal();
                    end = _trajectory.GetPatchEndLocal();
                    cb  = _trajectory.GetRefBodyPosLocal();
                    break;
            }

            path.Ensure(SAMPLES, SAMPLES);
            for (int i = 0; i < SAMPLES; i++) path.Points[i] = scene.Rel(_tPoints[i]);
            path.Start   = scene.Rel(st);
            path.End     = scene.Rel(end);
            path.Pe      = scene.Rel(pe);
            path.Ap      = scene.Rel(ap);
            path.BodyPos = scene.Rel(cb);
            path.Dotted  = dotted;
            path.Spline  = true;
            // a closed orbit drawn whole: its texture starts where stock's does
            path.Loop          = patch.eccentricity < 1.0 && patch.patchEndTransition == Orbit.PatchTransitionType.FINAL;
            path.TextureOffset = !dotted && path.Loop ? MapScene.EccTextureOffset(patch) : 0f;
            // PatchRendering.SetColor, then Trajectory's fade along the patch
            _trajectory.GetColors(new Color(nodeColor.r * 0.5f, nodeColor.g * 0.5f, nodeColor.b * 0.5f, nodeColor.a), path.Colors);
        }
    }
}
