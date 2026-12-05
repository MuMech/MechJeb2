#nullable enable

using System;
using System.Collections.Generic;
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
        /// The operation's burns from orbit <paramref name="o"/> at <paramref name="universalTime"/>, checked. When the first burn falls
        /// after <paramref name="o"/> ends at a change of sphere of influence and <paramref name="laterPatches"/> is set, the burns are
        /// planned again on the patches after it (see <see cref="PlanOnLaterPatch"/>), and the message names the body they are around.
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
                    List<ManeuverParameters>? later = PlanOnLaterPatch(o, universalTime, target, out Orbit? patch);
                    if (later != null)
                    {
                        ErrorMessage = Localizer.Format("#MechJeb_Maneu_laterPatchNotice", patch!.referenceBody.displayName.LocalizeRemoveGender());
                        //The burn is after the change of sphere of influence, on the orbit around <<1>>.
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
        /// Whether a burn that falls after the planning orbit's change of sphere of influence may be planned again on the patches after
        /// it: only for a burn time the user picks from the orbit (an apsis, an altitude, a time from now), not one the operation computes.
        /// </summary>
        internal virtual bool PlansOnLaterPatches => Timing != null && Timing.TimeReference != TimeReference.COMPUTED;

        /// <summary>
        /// The patch after <paramref name="o"/>'s change of sphere of influence, when the patched conics solver has computed it: the
        /// last patch it shows at its patch limit has elements but no end, and a stale or missing next patch.
        /// </summary>
        private static Orbit? NextPatch(Orbit o)
        {
            if (o.patchEndTransition != Orbit.PatchTransitionType.ENCOUNTER && o.patchEndTransition != Orbit.PatchTransitionType.ESCAPE)
                return null;
            Orbit? next = o.nextPatch;
            if (next == null || !next.activePatch) return null;
            Orbit.PatchTransitionType end = next.patchEndTransition;
            return end == Orbit.PatchTransitionType.FINAL || end == Orbit.PatchTransitionType.ENCOUNTER || end == Orbit.PatchTransitionType.ESCAPE
                ? next
                : null;
        }

        /// <summary>
        /// The operation's burns planned on the first patch after <paramref name="o"/> whose time span holds the first burn, with the same
        /// settings: from <paramref name="universalTime"/> (so a time from now stays from now), then, if the burn falls before that patch
        /// starts, from its start (the next apsis or altitude on it). Null when no patch takes the burn; this logs nothing, throws nothing
        /// and leaves <see cref="ErrorMessage"/> as it was then. <paramref name="patch"/> is the patch the burns were planned on.
        /// </summary>
        private List<ManeuverParameters>? PlanOnLaterPatch(Orbit o, double universalTime, MechJebModuleTargetController target, out Orbit? patch)
        {
            patch = null;
            if (!PlansOnLaterPatches) return null;
            string? message = ErrorMessage;
            for (Orbit? p = NextPatch(o); p != null; p = NextPatch(p))
            {
                List<ManeuverParameters>? nodes = TryOnPatch(p, universalTime, target, out bool after);
                if (nodes == null && !after && universalTime < p.StartUT)
                    nodes = TryOnPatch(p, p.StartUT, target, out after);
                if (nodes != null)
                {
                    patch = p;
                    return nodes;
                }

                // only a burn after this patch's end goes on to the next one
                if (!after) break;
            }

            ErrorMessage = message;
            return null;
        }

        /// <summary>
        /// The burns planned on <paramref name="p"/> from <paramref name="ut"/>, when they pass <see cref="Check"/> and the first is within
        /// <paramref name="p"/>'s time span (its start included, its end not, as GetPatchAtUT places a node); otherwise null, with
        /// <paramref name="after"/> set when the first burn is at or after <paramref name="p"/>'s end.
        /// </summary>
        private List<ManeuverParameters>? TryOnPatch(Orbit p, double ut, MechJebModuleTargetController target, out bool after)
        {
            after = false;
            try
            {
                List<ManeuverParameters>? nodes = MakeNodesImpl(p, ut, target);
                if (nodes == null || nodes.Count == 0) return null;
                NodesProblem problem = Check(nodes, p, ut, out _);
                if (problem == NodesProblem.EndedPatch) after = true;
                if (problem != NodesProblem.None) return null;
                double first = double.MaxValue;
                foreach (ManeuverParameters n in nodes)
                    first = Math.Min(first, n.UT);
                if (first >= p.EndUT) after = true;
                return first >= p.StartUT && first < p.EndUT ? nodes : null;
            }
            catch (Exception)
            {
                // the first orbit's message is the one shown
                return null;
            }
        }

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
                    List<ManeuverParameters>? later = PlanOnLaterPatch(o, universalTime, target, out Orbit? patch);
                    if (later != null)
                    {
                        planned = patch!;
                        error = Localizer.Format("#MechJeb_Maneu_laterPatchNotice", patch!.referenceBody.displayName.LocalizeRemoveGender());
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
