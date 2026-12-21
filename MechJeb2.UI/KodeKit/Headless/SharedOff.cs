#if !CSHARP_7_3
#nullable disable
#endif

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// The record, in the game, of a setting that copies of KodeKit turned off: the value it had before, and which copies want it off
    /// now. KodeKit: marker objects under the event system, which every copy finds by name (two copies share no type).
    /// </summary>
    public interface ISharedClaims
    {
        /// <summary>Whether a copy turned the setting off, and the value it found then.</summary>
        bool TryGetSaved(out bool saved);

        /// <summary>Records the value the setting has before the first copy turns it off.</summary>
        void Save(bool value);

        /// <summary>Records that <paramref name="owner"/> wants the setting off.</summary>
        void Claim(string owner);

        /// <summary>Takes <paramref name="owner"/>'s claim away.</summary>
        void Release(string owner);

        /// <summary>The copies that want the setting off.</summary>
        int Claims { get; }

        /// <summary>Deletes the record (the setting is back to its value).</summary>
        void Clear();
    }

    /// <summary>
    /// One copy's share of a setting that every copy of KodeKit in the game turns off together, uGUI's navigation. Each mod compiles its
    /// own copy of KodeKit, so each has one of these, and they meet only in the <see cref="ISharedClaims"/> record.
    /// <list type="bullet">
    /// <item>The first copy that wants it off saves the value it finds; a copy that comes after finds the record and saves nothing,
    /// so it never takes the off of another copy for the value to restore.</item>
    /// <item>Each copy that wants it off adds its claim, and the setting is off while there is one.</item>
    /// <item>The last copy to give its claim back puts the saved value back and deletes the record, whatever order they close in.</item>
    /// <item>When the record goes with its holder (the event system with its scene), <see cref="Forget"/>: the copy holds no claim.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: one copy's share of uGUI's navigation, which every copy of KodeKit in the game turns off together")]
    public sealed class SharedOff
    {
        readonly string owner;

        /// <param name="owner">The name of this copy, unique in the game (its assembly's name).</param>
        public SharedOff(string owner)
        {
            this.owner = owner;
        }

        /// <summary>Whether this copy wants the setting off and holds a claim.</summary>
        public bool Claimed { get; private set; }

        /// <summary>
        /// Takes or gives back this copy's claim. <paramref name="current"/> is the setting's value now. Returns the value to write to
        /// the setting, or null to leave it as it is.
        /// </summary>
        public bool? Want(bool off, ISharedClaims claims, bool current)
        {
            if (off && !Claimed)
            {
                if (!claims.TryGetSaved(out _)) claims.Save(current);
                claims.Claim(owner);
                Claimed = true;
                return false;
            }
            if (!off && Claimed)
            {
                claims.Release(owner);
                Claimed = false;
                if (claims.Claims > 0) return null;
                bool found = claims.TryGetSaved(out bool saved);
                claims.Clear();
                return found ? saved : (bool?)null;
            }
            return null;
        }

        /// <summary>The record went with its holder (the event system with its scene): this copy holds no claim.</summary>
        public void Forget() => Claimed = false;
    }
}
