using KodeKit.Headless;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>A uGUI Selectable as a <see cref="PartBinder"/>'s control: Disabled turns its <c>interactable</c> off.</summary>
    public sealed class SelectableEnable : IPartEnable
    {
        readonly Selectable selectable;

        public SelectableEnable(Selectable s) => selectable = s;

        public bool Interactable
        {
            get => selectable != null && selectable.interactable;
            set
            {
                if (selectable != null && selectable.interactable != value) selectable.interactable = value;
            }
        }
    }

    /// <summary>A <see cref="PartBinder"/>'s binds with uGUI's types.</summary>
    public static class PartBinding
    {
        /// <summary>Paints <paramref name="part"/> from the flags of (<paramref name="slot"/>, <paramref name="item"/>), and <paramref name="s"/>'s interactable from Disabled.</summary>
        public static PartBinder Bind(this PartBinder b, int slot, int item, StyledPart part, Selectable s) =>
            b.Bind(slot, item, part, s != null ? new SelectableEnable(s) : null);
    }
}
