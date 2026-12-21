#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// A mod's own widget on the agent bridge: a node kind the mod records (<see cref="SpecNode"/>, through
    /// <c>KodeWindow.Record</c>) and registers here with how the bridge describes a node of that kind and acts on it. The bridge then
    /// lists each shown node of the kind as a control (ref <c>w3.k&lt;n&gt;</c>), with what <see cref="Describe"/> wrote, and runs
    /// the steps it is given through <see cref="Act"/>, inside the agent's commit scope. KodeKit's own kinds
    /// (<see cref="SpecKinds.IsBuiltIn"/>) and nodes that carry a commit target (listed as that target's control) are not taken.
    /// Main thread, as the bridge.
    /// </summary>
    public static class AgentKinds
    {
        /// <summary>
        /// Writes what the bridge lists for <paramref name="node"/> into <paramref name="into"/>, which comes reset: its kind the
        /// node's, its label the node's text, its id that text when it is a '#key', its value the node's <see cref="SpecNode.Value"/>,
        /// no actions, enabled. Set only what differs.
        /// </summary>
        public delegate void Describer(SpecNode node, ControlInfo into);

        /// <summary>Runs <paramref name="action"/> on <paramref name="node"/>: null when done, else why not (what a person is told).</summary>
        public delegate string Actor(SpecNode node, string action, string[] args);

        sealed class Hooks
        {
            public Describer Describe;
            public Actor Act;
        }

        static readonly Dictionary<string, Hooks> kinds = new Dictionary<string, Hooks>();
        static readonly string[] NoActions = new string[0];

        /// <summary>
        /// Registers <paramref name="kind"/>: what its nodes must carry (<see cref="SpecKinds.Register"/>), how the bridge describes
        /// one, and how it acts on one (null: read-only). A second registration of the kind replaces its hooks.
        /// </summary>
        public static void Register(string kind, SpecNeeds needs, Describer describe, Actor act = null)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("a kind needs a name", nameof(kind));
            if (SpecKinds.IsBuiltIn(kind)) throw new ArgumentException("\"" + kind + "\" is one of KodeKit's own kinds", nameof(kind));
            if (describe == null) throw new ArgumentNullException(nameof(describe));
            SpecKinds.Register(kind, needs);
            kinds[kind] = new Hooks { Describe = describe, Act = act };
        }

        /// <summary>
        /// Registers <paramref name="kind"/> for nodes whose model declares its agent surface (<see cref="IAgentControl"/>): the bridge
        /// describes a node through the model's <see cref="IAgentControl.Read"/> and acts through its <see cref="IAgentControl.Run"/>
        /// (with no commit target). A node whose model doesn't implement it is listed with the defaults and refuses every action.
        /// </summary>
        public static void Register(string kind, SpecNeeds needs) => Register(kind, needs | SpecNeeds.Model, DescribeModel, ActOnModel);

        static void DescribeModel(SpecNode node, ControlInfo into)
        {
            if (!(node.Model is IAgentControl model)) return;
            // what the node gives (its kind, its text as the label, its value) stays where the model gives none
            string kind = into.Kind, label = into.Label, value = into.Value;
            model.Read(null, into);
            if (into.Kind == null) into.Kind = kind;
            if (string.IsNullOrEmpty(into.Label)) into.Label = label;
            if (into.Value == null) into.Value = value;
        }

        static string ActOnModel(SpecNode node, string action, string[] args)
        {
            if (node.Model is IAgentControl model && ControlActions.RunModel(model, action, args, out string refusal)) return refusal;
            return "a " + node.Kind + " has no action \"" + action + "\"";
        }

        /// <summary>Takes <paramref name="kind"/> off the bridge (its nodes stay in their windows' descriptions).</summary>
        public static void Unregister(string kind)
        {
            if (kind != null) kinds.Remove(kind);
        }

        /// <summary>Whether a mod registered <paramref name="kind"/> here.</summary>
        public static bool Has(string kind) => kind != null && kinds.ContainsKey(kind);

        /// <summary>
        /// Whether the bridge lists <paramref name="node"/> as a control of its own: a registered kind, not removed, and carrying no
        /// commit target (a node with one is listed as its target's control).
        /// </summary>
        public static bool Lists(SpecNode node) => node != null && !node.Removed && node.Target == null && Has(node.Kind);

        /// <summary>
        /// Describes <paramref name="node"/> into <paramref name="into"/> through its kind's hook (see <see cref="Describer"/>). False:
        /// no hook for its kind. A hook that throws leaves its message as the control's error, so one mod's fault never breaks a snapshot.
        /// </summary>
        public static bool Describe(SpecNode node, ControlInfo into)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (!kinds.TryGetValue(node.Kind, out Hooks h)) return false;
            into.Kind = node.Kind;
            into.Label = node.Text;
            into.Description = into.Error = into.Widget = into.Key = null;
            // named in every language by its text's '#key', as a commit target by its label's
            into.Id = node.Text != null && node.Text.Length > 1 && node.Text[0] == '#' ? node.Text : null;
            into.Items = into.Sources = null;
            into.Range = null;
            into.Invalid = false;
            into.Actions = NoActions;
            into.Enabled = true;
            try
            {
                into.Value = node.Value?.Invoke();
                h.Describe(node, into);
            }
            catch (Exception e)
            {
                into.Error = node.Kind + ": " + e.Message;
            }
            if (into.Kind == null) into.Kind = node.Kind;
            if (into.Actions == null) into.Actions = NoActions;
            return true;
        }

        /// <summary>Runs <paramref name="action"/> on <paramref name="node"/> through its kind's hook: null when done, else why not.</summary>
        public static string Act(SpecNode node, string action, string[] args)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (!kinds.TryGetValue(node.Kind, out Hooks h)) return "no hook for the kind \"" + node.Kind + "\"";
            if (node.Removed) return "the " + node.Kind + " is gone";
            if (h.Act == null) return "a " + node.Kind + " has no action";
            return h.Act(node, action ?? "", args ?? NoActions);
        }
    }
}
