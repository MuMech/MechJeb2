#nullable disable
using System;

namespace KodeKit.Headless
{
    /// <summary>
    /// One action's key in a <see cref="ShortcutMap"/> as a window with no key capture edits it: its chord as key names
    /// (<c>RightControl+Y</c>), a set that takes such a text and binds it under the map's rules, and a clear. A drawn window captures the
    /// next key instead (a gesture); both end in <see cref="ShortcutMap.Bind"/>.
    /// </summary>
    [NotAWidget("a field's value as key names for a host (the agent bridge); its node is a field, whose look a window with no key capture lacks")]
    public sealed class ShortcutKeyModel : IAgentControl
    {
        readonly ShortcutMap map;
        readonly Func<int, string> keyName;
        readonly Func<string, int> keyCode;
        readonly Func<ChordCheck, Chord, string> describe;

        /// <param name="keyName">A key's name, as <paramref name="keyCode"/> reads it back.</param>
        /// <param name="keyCode">A key's code from its name; negative when the name is unknown.</param>
        /// <param name="describe">Why a chord is refused, for a person (null: the problem's name).</param>
        public ShortcutKeyModel(ShortcutMap map, string actionId, Func<int, string> keyName, Func<string, int> keyCode,
            Func<ChordCheck, Chord, string> describe = null)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            ActionId = actionId ?? throw new ArgumentNullException(nameof(actionId));
            this.keyName = keyName ?? throw new ArgumentNullException(nameof(keyName));
            this.keyCode = keyCode ?? throw new ArgumentNullException(nameof(keyCode));
            this.describe = describe;
        }

        public string ActionId { get; }

        /// <summary>Whether the action has a key.</summary>
        public bool Bound => map.Find(ActionId) != null;

        // the text made for the map's version: the same string while nothing changes
        int textAt = -1;
        string text = "";

        /// <summary>The action's chord as key names ("" when it has none), made again only when the map changes.</summary>
        public string Text
        {
            get
            {
                if (textAt == map.Version) return text;
                textAt = map.Version;
                text = map.ChordOf(ActionId).Format(keyName);
                return text;
            }
        }

        /// <summary>
        /// Binds the chord <paramref name="keys"/> names (key names joined by '+', modifiers first): null when it is bound, else why
        /// not (an unknown name, or the map's rule it breaks), and nothing changes. An empty text clears the key. A capture under way
        /// for any action ends first, as a captured key would end it.
        /// </summary>
        public string Set(string keys)
        {
            map.CancelCapture();
            if (string.IsNullOrEmpty(keys?.Trim()))
            {
                map.Clear(ActionId);
                return null;
            }
            Chord c = Chord.Parse(keys, keyCode);
            if (c.IsEmpty) return NotAKey(keys);
            ChordCheck k = map.Bind(ActionId, c);
            if (k.Ok) return null;
            return describe != null ? describe(k, c) : k.Problem.ToString();
        }

        static string NotAKey(string keys) => "\"" + keys + "\" is not a key, or a modifier and a key joined by '+'";

        /// <summary>Why <see cref="Set"/> would refuse <paramref name="keys"/> (null: it would bind or clear), changing nothing.</summary>
        public string Refusal(string keys)
        {
            if (string.IsNullOrEmpty(keys?.Trim())) return null;
            Chord c = Chord.Parse(keys, keyCode);
            if (c.IsEmpty) return NotAKey(keys);
            ChordCheck k = map.Check(c, ActionId);
            if (k.Ok) return null;
            return describe != null ? describe(k, c) : k.Problem.ToString();
        }

        /// <summary>Removes the action's key; false when it had none.</summary>
        public bool Clear()
        {
            LastRefusal = null;
            map.CancelCapture();
            return map.Clear(ActionId);
        }

        static readonly string[] Actions = { "set", "clear" };

        string IAgentControl.Kind(CommitTarget target) => "key";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "key";
            into.Value = Text;
            into.Actions = Actions;
        }

        /// <summary>What the last <see cref="Set"/> said: null when it bound or cleared, else why not.</summary>
        public string LastRefusal { get; private set; }

        /// <summary>
        /// <see cref="Set"/> for a commit target's setter (<see cref="CommitTarget{T}"/> of the chord's text): its refusal is kept in
        /// <see cref="LastRefusal"/>, so a set made through the target is one commit on its path and still says why it did nothing.
        /// </summary>
        public void Commit(string keys) => LastRefusal = Set(keys);

        // set keys (a chord's key names, "" clears), clear: through the target when there is one (a commit on its path)
        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            string keys;
            switch (action)
            {
                case "set":
                    if (args.Length < 1)
                    {
                        refusal = "set takes the keys, as RightControl+Y";
                        return true;
                    }
                    keys = args[0];
                    break;
                case "clear":
                    if (!Bound)
                    {
                        refusal = "the action has no key";
                        return true;
                    }
                    keys = "";
                    break;
                default:
                    return false;
            }
            if (target is CommitTarget<string> t)
            {
                // a refused set is no commit (nothing saved, nothing to undo)
                refusal = Refusal(keys);
                if (refusal != null)
                {
                    map.CancelCapture();
                    return true;
                }
                LastRefusal = null;
                t.Set(keys, source);
                refusal = LastRefusal;
            }
            else refusal = Set(keys);
            return true;
        }
    }
}
