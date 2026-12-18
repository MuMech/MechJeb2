using KodeKit;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// MechJeb's one canvas on SideView's second screen, and the choice between it and KSP's main overlay.
    /// SideView is optional: while it is missing or inactive every member answers as if there were only screen 1.
    /// </summary>
    internal static class SideViewScreen
    {
        /// <summary>The id of MechJeb's canvas on SideView's screen.</summary>
        public const string CanvasId = "MechJeb2";

        static RectTransform canvas;

        /// <summary>True while SideView's extra window is open and can hold a canvas.</summary>
        public static bool Available => SideViewClient.IsAvailable;

        /// <summary>
        /// The root of MechJeb's canvas on SideView's screen, kept once SideView has made it until <see cref="Release" />.
        /// Null while SideView is missing or inactive, or after the canvas was destroyed.
        /// </summary>
        public static RectTransform Canvas
        {
            get
            {
                if (canvas == null) canvas = SideViewClient.GetCanvas(CanvasId);
                return canvas;
            }
        }

        /// <summary>Destroys MechJeb's canvas on SideView's screen with everything under it. Does nothing when there is none.</summary>
        public static void Release()
        {
            if (canvas == null) return;
            SideViewClient.ReleaseCanvas(CanvasId);
            canvas = null;
        }

        /// <summary>The parent for a window on the given screen: SideView's canvas for screen 2 when there is one, else the main overlay.</summary>
        public static RectTransform For(int screen)
        {
            if (screen == 2)
            {
                RectTransform second = Canvas;
                if (second != null) return second;
            }

            return (RectTransform)Overlay.Root.transform;
        }

        /// <summary>The screen a parent belongs to: 2 for SideView's canvas, 1 for anything else.</summary>
        public static int ScreenOf(RectTransform parent)
        {
            RectTransform second = Canvas;
            return second != null && parent == second ? 2 : 1;
        }
    }
}
