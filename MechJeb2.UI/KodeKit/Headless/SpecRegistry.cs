#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// One function per node kind, for a renderer (the uGUI one's <c>SpecRenderers</c>, the headless one's <see cref="SpecRecorders"/>).
    /// KodeKit's own kinds come with it (<see cref="Own"/>); a mod adds a kind of its own (<see cref="Register"/>), or replaces the function
    /// of one of KodeKit's (<see cref="Replace"/>, undone with <see cref="Restore"/>). What a kind's nodes must carry is
    /// <see cref="SpecKinds.Needs"/>. Main thread.
    /// </summary>
    [NotAWidget("data: the functions a renderer draws each node kind with")]
    public sealed class SpecRegistry<T> where T : class
    {
        readonly Dictionary<string, T> current = new Dictionary<string, T>();
        readonly Dictionary<string, T> own = new Dictionary<string, T>();
        int replaced;

        /// <summary>Adds one of KodeKit's own kinds and its function.</summary>
        public void Own(string kind, T function)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("a kind needs a name", nameof(kind));
            own[kind] = function ?? throw new ArgumentNullException(nameof(function));
            current[kind] = function;
        }

        /// <summary>
        /// Registers a mod's own <paramref name="kind"/>, and what its nodes must carry (<see cref="SpecKinds.Register"/>). KodeKit's own
        /// kinds can't be taken (<see cref="Replace"/> replaces one's function); registering a kind again replaces its function.
        /// </summary>
        public void Register(string kind, SpecNeeds needs, T function)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("a kind needs a name", nameof(kind));
            if (IsOwn(kind)) throw new ArgumentException("\"" + kind + "\" is one of KodeKit's own kinds: replace its function with Replace", nameof(kind));
            if (function == null) throw new ArgumentNullException(nameof(function));
            SpecKinds.Register(kind, needs);
            current[kind] = function;
        }

        /// <summary>Takes a mod's <paramref name="kind"/> off (KodeKit's own kinds stay: <see cref="Restore"/> puts one's function back).</summary>
        public void Unregister(string kind)
        {
            if (kind != null && !own.ContainsKey(kind)) current.Remove(kind);
        }

        /// <summary>
        /// Replaces the function of one of KodeKit's own kinds that has one: <see cref="Of"/> returns <paramref name="function"/> from
        /// now on, until <see cref="Restore"/>. Its nodes keep what they must carry. Replacing it with KodeKit's own (<see cref="Default"/>)
        /// restores it.
        /// </summary>
        public void Replace(string kind, T function)
        {
            if (kind == null || !own.TryGetValue(kind, out T mine))
                throw new ArgumentException("\"" + kind + "\" is no kind of KodeKit's with a function to replace (Register adds a mod's own)", nameof(kind));
            if (function == null) throw new ArgumentNullException(nameof(function));
            if (Equals(function, mine))
            {
                Restore(kind);
                return;
            }
            if (current[kind] == mine) replaced++;
            current[kind] = function;
        }

        /// <summary>Puts back KodeKit's own function of <paramref name="kind"/> (nothing happens when it was not replaced).</summary>
        public void Restore(string kind)
        {
            if (kind == null || !own.TryGetValue(kind, out T mine) || current[kind] == mine) return;
            current[kind] = mine;
            replaced--;
        }

        /// <summary>Whether a mod replaced the function of KodeKit's <paramref name="kind"/>.</summary>
        public bool IsReplaced(string kind) => replaced > 0 && kind != null && own.TryGetValue(kind, out T mine) && current[kind] != mine;

        /// <summary>Whether any of KodeKit's kinds has a replaced function (read first by a factory, so none is looked up when none is).</summary>
        public bool AnyReplaced => replaced > 0;

        /// <summary>Whether a node of <paramref name="kind"/> has a function.</summary>
        public bool Has(string kind) => kind != null && current.ContainsKey(kind);

        /// <summary>Whether <paramref name="kind"/> is one of KodeKit's own (a named kind, or one with KodeKit's function), which no mod can register.</summary>
        public bool IsOwn(string kind) => SpecKinds.IsBuiltIn(kind) || kind != null && own.ContainsKey(kind);

        /// <summary>The kinds that have a function.</summary>
        public IEnumerable<string> Kinds => current.Keys;

        /// <summary>The kinds KodeKit gives a function.</summary>
        public IEnumerable<string> OwnKinds => own.Keys;

        /// <summary>The function of <paramref name="kind"/> now (a replacement, if any; null: none).</summary>
        public T Of(string kind) => kind != null && current.TryGetValue(kind, out T f) ? f : null;

        /// <summary>KodeKit's own function of <paramref name="kind"/>, replaced or not (null: none), for a replacement that draws over it.</summary>
        public T Default(string kind) => kind != null && own.TryGetValue(kind, out T f) ? f : null;
    }
}
