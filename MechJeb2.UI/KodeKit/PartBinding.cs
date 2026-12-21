using System;
using KodeKit.Headless;
using TMPro;
using UnityEngine;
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

        /// <summary>
        /// Paints <paramref name="go"/> as the slot's own style part (<see cref="PartSlot.Style"/>), so the view names no part: one
        /// added with the slot's style over its Image, its shown texts and <paramref name="s"/>'s states; and <paramref name="s"/>'s
        /// interactable from Disabled. Give it an object that holds only that part's graphic and label, not other controls (their
        /// labels would take its colours). A <see cref="StyledPart"/> already on it is bound as it is, and a warning is logged when its
        /// part is neither the slot's nor a refinement of it. A slot that declares no style throws: such a view builds its own part
        /// and binds it with the overload above.
        /// </summary>
        public static PartBinder Bind(this PartBinder b, int slot, int item, GameObject go, Selectable s = null)
        {
            if (go == null) throw new ArgumentNullException(nameof(go));
            PartSlot declared = b.Model.Slot(slot);
            string style = declared.Style;
            if (style == null) throw new ArgumentException("slot " + declared.Name + " declares no style part", nameof(slot));
            StyledPart part = go.GetComponent<StyledPart>();
            if (part == null) part = StyledPart.Add(go, style, go.GetComponent<Image>(), s, go.GetComponentsInChildren<TMP_Text>(false));
            else if (part.Part != style && !part.Part.StartsWith(style + ".", StringComparison.Ordinal))
                KodeLog.Warning($"{go.name}: bound to slot {declared.Name} ({style}) but painted as {part.Part}");
            return b.Bind(slot, item, part, s);
        }
    }
}
