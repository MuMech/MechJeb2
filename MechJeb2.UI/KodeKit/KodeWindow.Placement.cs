using System;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

namespace KodeKit
{
    /// <summary>
    /// A drawn window its host places itself, each frame, in screen pixels (a menu that slides out of an edge of the screen) instead
    /// of the user dragging it, and a part placed on the screen away from its window (that menu's button).
    /// </summary>
    public partial class KodeWindow
    {
        Camera placingCamera;
        bool havePlacingCamera;

        /// <summary>
        /// The window is placed by its host: <paramref name="title"/> as its title (shown as given), no close button, and no drag, by
        /// its title or its body. For a drawn window.
        /// </summary>
        public void PlacedByHost(string title)
        {
            TitleText.Text(title);
            CloseButton.gameObject.SetActive(false);
            TitleRow.GetComponent<DragHandle>().Enabled = () => false;
            BodyDrag.Enabled = () => false;
        }

        /// <summary>The window's size as laid out, in its canvas's units (<see cref="PixelsPerUnit"/>).</summary>
        public Vector2 LaidOutSize => Root.rectTransform.rect.size;

        /// <summary>Screen pixels per unit of the window's canvas, where its sizes are given.</summary>
        public float PixelsPerUnit => Root.rectTransform.lossyScale.x;

        /// <summary>The height in pixels of the display the window is on: the flip of a place counted from the top.</summary>
        public float ScreenHeight => Displays.HeightOf(Root.rectTransform);

        /// <summary>Puts the window's top left corner at a screen point (pixels, from the bottom left).</summary>
        public void PlaceAt(Vector2 screen)
        {
            RectTransform root = Root.rectTransform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.parent, screen, PlacingCamera(), out Vector2 local);
            root.localPosition = new Vector3(local.x, local.y, root.localPosition.z);
        }

        /// <summary>
        /// Puts a part that floats (<see cref="FloatAt"/>, by its centre) at a screen point (pixels, from the bottom left), turned by
        /// <paramref name="angle"/> degrees; nothing for a part with no object.
        /// </summary>
        public void PlaceAt(IPart part, Vector2 screen, float angle)
        {
            if (part == null) throw NoPart(nameof(part));
            GameObject go = ObjectOf(part);
            if (go == null) return;
            RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)Root.rectTransform.parent, screen, PlacingCamera(), out Vector3 world);
            go.transform.position = world;
            go.transform.localRotation = Quaternion.Euler(0, 0, angle);
        }

        // the camera of the window's canvas (null: an overlay)
        Camera PlacingCamera()
        {
            if (havePlacingCamera) return placingCamera;
            Canvas c = Root.GetComponentInParent<Canvas>().rootCanvas;
            placingCamera = c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
            havePlacingCamera = true;
            return placingCamera;
        }
    }
}
