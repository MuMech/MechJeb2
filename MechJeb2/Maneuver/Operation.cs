#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KSP.Localization;
using MechJebLib.Utils;
using UnityEngine;

namespace MuMech
{
    public class ManeuverParameters
    {
        // ReSharper disable once InconsistentNaming
        public Vector3d dV;
        public double UT;

        public ManeuverParameters(Vector3d dV, double ut)
        {
            this.dV = dV;
            UT = ut;
        }
    }

    public class OperationException : Exception
    {
        public OperationException(string message) : base(message) { }
    }

    public abstract class Operation
    {
        protected string? ErrorMessage = "";
        public string? GetErrorMessage() => ErrorMessage;

        // Methods that need to be implemented for new operations:

        // Description that will be displayed on the GUI
        public abstract string GetName();

        // Function called when create node is pressed; input parameters are orbit and time parameters after the last maneuver and current target
        // ManeuverParameters contain a single time and dV describing the node that should be executed
        // In case of error you can throw an OperationException, the message will be displayed and no node will be created.
        protected abstract List<ManeuverParameters>? MakeNodesImpl(Orbit o, double universalTime, MechJebModuleTargetController target);

        public List<ManeuverParameters>? MakeNodes(Orbit o, double universalTime, MechJebModuleTargetController target) =>
            MakeNodes(o, universalTime, target, true);

        /// <summary>
        /// The operation's burns from orbit <paramref name="o"/> at <paramref name="universalTime"/>, checked. With
        /// <paramref name="laterPatches"/>, a burn after <paramref name="o"/>'s change of sphere of influence is planned on the next patch
        /// (<see cref="PlanAfterSoiChange"/>).
        /// </summary>
        internal List<ManeuverParameters>? MakeNodes(Orbit o, double universalTime, MechJebModuleTargetController target, bool laterPatches)
        {
            ErrorMessage = "";
            try
            {
                List<ManeuverParameters>? nodes = MakeNodesImpl(o, universalTime, target);

                NodesProblem problem = Check(nodes, o, universalTime, out ManeuverParameters? culprit);
                if (problem == NodesProblem.EndedPatch && laterPatches)
                {
                    List<ManeuverParameters>? later = PlanAfterSoiChange(o, universalTime, target, out Orbit? patch);
                    if (later != null)
                    {
                        ErrorMessage = AfterSoiNotice(patch!);
                        return later;
                    }
                }

                switch (problem)
                {
                    case NodesProblem.Bad:
                        Debug.LogError($"[MechJeb] {GetName()} made a bad node: dV {culprit!.dV} at UT {culprit.UT}");
                        break;
                    case NodesProblem.Past:
                        Debug.LogWarning($"[MechJeb] {GetName()} made a node at UT {culprit!.UT}, before the start at {universalTime}");
                        break;
                    case NodesProblem.EndedPatch:
                        Debug.LogWarning($"[MechJeb] {GetName()} made a node at UT {culprit!.UT}, after the end of its orbit at {o.EndUT} ({o.patchEndTransition})");
                        break;
                    default:
                        return nodes;
                }

                ErrorMessage = ProblemMessage(problem);
                return null;
            }
            catch (OperationException e)
            {
                ErrorMessage = e.Message;
                return null;
            }
            catch (ConvergenceException e)
            {
                // the solver's own message is for the log; the request itself is what to change
                Debug.LogWarning($"[MechJeb] {GetName()}: {e.Message}");
                ErrorMessage = Localizer.Format("#MechJeb_Maneu_convergenceError"); //No maneuver meets these targets; try other values.
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ErrorMessage = Localizer.Format("#MechJeb_Maneu_errorMessage"); //An error occurred while creating the node.
                return null;
            }
        }

        private static readonly List<Type> _operations = new List<Type>();

        private static void AddTypes(Type[] types)
        {
            foreach (Type t in types)
            {
                if (t is { IsAbstract: false }
                    && typeof(Operation).IsAssignableFrom(t)
                    && t.GetConstructor(Type.EmptyTypes) != null)
                    _operations.Add(t);
            }
        }

        public static Operation[] GetAvailableOperations()
        {
            // Use reflection to discover all classes that inherit from Operation and have a defalt constructor
            if (_operations.Count == 0)
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        AddTypes(assembly.GetTypes());
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        AddTypes(e.Types);
                    }
                    catch (InvalidOperationException)
                    {
                        // Silently drop exception generated by users who manage to put assembly that
                        // can't load for reasons (missing deps most of the time)
                    }
                }

                Debug.Log("ManeuverPlanner initialization: found " + _operations.Count + " maneuvers");
            }

            List<Operation> res = _operations.ConvertAll(t => (Operation)t.GetConstructor(Type.EmptyTypes)!.Invoke(null));
            res.Sort((x, y) => string.Compare(x.GetName(), y.GetName(), StringComparison.Ordinal));
            return res.ToArray();
        }

        /// <summary>Why an operation's burns can't be placed (<see cref="Check"/>).</summary>
        private enum NodesProblem { None, Bad, Past, EndedPatch }

        /// <summary>
        /// The planner's checks on an operation's burns, made from orbit <paramref name="o"/> at <paramref name="universalTime"/>, shared by
        /// <see cref="MakeNodes"/> and <see cref="PreviewNodes"/>. It logs nothing; <paramref name="culprit"/> is the burn that fails.
        /// <list type="bullet">
        /// <item>Bad: a dV or a time that isn't finite (PlaceManeuverNode would throw on it, once the planner had started changing the
        /// existing nodes).</item>
        /// <item>Past: a burn before the start (PlaceManeuverNode would move it to now, or the orbit after the last node would be the
        /// wrong one for it, and either way the dV was computed for another point of the orbit). A second of round-off is let through.</item>
        /// <item>EndedPatch: on an orbit that ends in an encounter or an escape, a first burn at or after that end (the vessel isn't on
        /// this orbit then: PlaceManeuverNode would put the burn on the next patch, around another body). Only the first burn is on this
        /// orbit; the others follow it.</item>
        /// </list>
        /// </summary>
        private static NodesProblem Check(List<ManeuverParameters>? nodes, Orbit o, double universalTime, out ManeuverParameters? culprit)
        {
            culprit = null;
            if (nodes == null) return NodesProblem.None;
            foreach (ManeuverParameters n in nodes)
                if (!n.dV.IsFinite() || !n.UT.IsFinite())
                {
                    culprit = n;
                    return NodesProblem.Bad;
                }

            foreach (ManeuverParameters n in nodes)
                if (n.UT < universalTime - 1)
                {
                    culprit = n;
                    return NodesProblem.Past;
                }

            ManeuverParameters? first = null;
            foreach (ManeuverParameters n in nodes)
                if (first == null || n.UT < first.UT)
                    first = n;
            bool ends = o.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER || o.patchEndTransition == Orbit.PatchTransitionType.ESCAPE;
            if (first == null || !ends || first.UT < o.EndUT) return NodesProblem.None;
            culprit = first;
            return NodesProblem.EndedPatch;
        }

        /// <summary>
        /// Whether a burn after the planning orbit's change of sphere of influence may be planned on the next patch: only for a burn
        /// time the user picks (an apsis, an altitude, a time from now), not one the operation computes.
        /// </summary>
        internal virtual bool PlansOnLaterPatches => Timing != null && Timing.TimeReference != TimeReference.COMPUTED;

        /// <summary>
        /// The burns planned again on the patch after <paramref name="o"/>'s change of sphere of influence, with the same settings: from
        /// <paramref name="ut"/> first, so a time from now stays from now, then from the patch's start, for its next apsis. Null when
        /// neither fits on that patch; it then throws nothing and leaves <see cref="ErrorMessage"/> as it was. <paramref name="p"/> is
        /// that patch.
        /// </summary>
        private List<ManeuverParameters>? PlanAfterSoiChange(Orbit o, double ut, MechJebModuleTargetController target, out Orbit? p)
        {
            p = o.nextPatch;
            // the last patch drawn at the conic patch limit isn't computed (activePatch false): no end, a stale or missing next patch
            if (!PlansOnLaterPatches || p == null || !p.activePatch) return null;

            string? message = ErrorMessage;
            foreach (double from in new[] { ut, p.StartUT })
            {
                try
                {
                    List<ManeuverParameters>? nodes = MakeNodesImpl(p, from, target);
                    if (nodes != null && nodes.Count > 0 && Check(nodes, p, from, out _) == NodesProblem.None && nodes.Min(n => n.UT) >= p.StartUT)
                        return nodes;
                }
                catch (Exception)
                {
                    // the first orbit's message is the one shown
                }
            }

            ErrorMessage = message;
            return null;
        }

        private static string AfterSoiNotice(Orbit p) =>
            Localizer.Format("#MechJeb_Maneu_laterPatchNotice", p.referenceBody.displayName.LocalizeRemoveGender());
        //The burn is after the change of sphere of influence, on the orbit around <<1>>.

        private static string ProblemMessage(NodesProblem problem)
        {
            switch (problem)
            {
                case NodesProblem.Past:
                    return Localizer.Format("#MechJeb_Maneu_pastNodeError"); //The burn would be before the start of the orbit it is planned on.
                case NodesProblem.EndedPatch:
                    return Localizer.Format(
                        "#MechJeb_Maneu_endedPatchError"); //The burn would be after this orbit ends at a change of sphere of influence; pick an earlier time, or plan from a node placed after the change.
                default:
                    return Localizer.Format("#MechJeb_Maneu_errorMessage"); //An error occurred while creating the node.
            }
        }

        /// <summary>
        /// Whether the planner may preview this operation while it is hovered in its list (an opt-in, false by default). Only a
        /// MechJeb operation can opt in (the member is internal, so another mod's operation is out), and only one whose
        /// <see cref="MakeNodesImpl"/> is cheap and changes nothing but <see cref="ErrorMessage"/>: no node, no log, no setting,
        /// no module, no long solver run.
        /// </summary>
        internal virtual bool Previewable => false;

        /// <summary>
        /// The operation's burns for a preview, with its current settings: <see cref="MakeNodes"/>'s checks (the same
        /// <see cref="Check"/>: a bad burn, a burn in the past, a burn after an orbit that ends at a change of sphere of influence), but
        /// it leaves the message the planner shows (<see cref="GetErrorMessage"/>) as it was, logs nothing and catches every exception
        /// quietly. It places no node. Null when the operation can't make its burns now; <paramref name="error"/> then holds the message
        /// MakeNodes would show (null for an exception that has none), and otherwise holds the operation's warning or is empty. Like
        /// MakeNodes, it plans a burn after <paramref name="o"/>'s change of sphere of influence on the patch after it;
        /// <paramref name="planned"/> is the orbit the burns were planned on.
        /// </summary>
        internal List<ManeuverParameters>? PreviewNodes(Orbit o, double universalTime, MechJebModuleTargetController target, out string? error,
            out Orbit planned)
        {
            string? shown = ErrorMessage;
            error = null;
            planned = o;
            try
            {
                ErrorMessage = "";
                List<ManeuverParameters>? nodes = MakeNodesImpl(o, universalTime, target);
                if (nodes == null || nodes.Count == 0) return null;
                NodesProblem problem = Check(nodes, o, universalTime, out _);
                if (problem == NodesProblem.EndedPatch)
                {
                    List<ManeuverParameters>? later = PlanAfterSoiChange(o, universalTime, target, out Orbit? patch);
                    if (later != null)
                    {
                        planned = patch!;
                        error = AfterSoiNotice(patch!);
                        return later;
                    }
                }

                if (problem != NodesProblem.None)
                {
                    error = ProblemMessage(problem);
                    return null;
                }

                error = ErrorMessage ?? "";
                return nodes;
            }
            catch (OperationException e)
            {
                error = e.Message;
                return null;
            }
            catch (ConvergenceException)
            {
                error = Localizer.Format("#MechJeb_Maneu_convergenceError"); //No maneuver meets these targets; try other values.
                return null;
            }
            catch (Exception)
            {
                // a preview is a display: the failure shows when the operation is picked and its node created
                return null;
            }
            finally
            {
                ErrorMessage = shown;
            }
        }

        public virtual bool Draggable => true;

        /// <summary>
        /// Per-frame model work (keeping a target in sync, starting a computation); the UI calls this for the selected operation.
        /// </summary>
        internal virtual void ViewUpdate(Orbit o, double universalTime, MechJebModuleTargetController target) { }

        /// <summary>When the burn is scheduled, for an operation that lets the user choose; null for one that computes it itself.</summary>
        internal virtual TimeSelector? Timing => null;
    }
}
