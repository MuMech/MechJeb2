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

        // a canvas was taken from SideView since the last Release, even one destroyed since: its id is still registered there
        static bool taken;

        // the frame the canvas now cached was taken in, and its Canvas component
        static int takenFrame = -1;
        static UnityEngine.Canvas canvasComponent;

        // the most frames a new canvas is waited for: a canvas whose size never matches its display's is used after that
        const int MaxSettleFrames = 10;

        /// <summary>True while SideView's extra window is open and can hold a canvas.</summary>
        public static bool Available => SideViewClient.IsAvailable;

        /// <summary>
        /// True while the canvas, newly made, still has the main display's size: Unity sizes an overlay canvas for its display
        /// only after the frame it was made in, so a window placed on it now would land in the wrong place, and the screen clamp
        /// would store that place. Ends when the canvas has its display's size, at the latest <see cref="MaxSettleFrames" />
        /// frames after it was made; never true in a later frame than that.
        /// </summary>
        public static bool Settling
        {
            get
            {
                if (!taken || canvas == null) return false;
                int age = Time.frameCount - takenFrame;
                if (age == 0) return true;
                return age < MaxSettleFrames && !SizedForDisplay();
            }
        }

        // the canvas's pixel size is its display's
        static bool SizedForDisplay()
        {
            if (canvasComponent == null) return true;
            int d = canvasComponent.targetDisplay;
            Display[] displays = Display.displays;
            if (d < 0 || d >= displays.Length) return true;
            Rect r = canvasComponent.pixelRect;
            return Mathf.Abs(r.width - displays[d].renderingWidth) < 1 && Mathf.Abs(r.height - displays[d].renderingHeight) < 1;
        }

        /// <summary>
        /// The root of MechJeb's canvas on SideView's screen, kept once SideView has made it until <see cref="Release" />.
        /// Null while SideView is missing or inactive, or after the canvas was destroyed.
        /// </summary>
        public static RectTransform Canvas
        {
            get
            {
                if (canvas == null)
                {
                    canvas = SideViewClient.GetCanvas(CanvasId);
                    if (canvas != null)
                    {
                        taken = true;
                        takenFrame = Time.frameCount;
                        canvasComponent = canvas.GetComponent<UnityEngine.Canvas>();
                    }
                }
                return canvas;
            }
        }

        /// <summary>
        /// Destroys MechJeb's canvas on SideView's screen with everything under it, and lets go of its id there, also when the
        /// canvas was already destroyed. Does nothing when no canvas was taken since the last call.
        /// </summary>
        public static void Release()
        {
            if (!taken) return;
            SideViewClient.ReleaseCanvas(CanvasId);
            canvas = null;
            taken = false;
            takenFrame = -1;
            canvasComponent = null;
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
