#if !CSHARP_7_3
#nullable disable
#endif

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// Which display a raw pointer position is on, and where on it: the rule of uGUI's own <c>MultipleDisplayUtilities</c>, from what
    /// Unity's <c>Display.RelativeMouseAt</c> answered for that position (the view side asks it).
    /// <list type="bullet">
    /// <item>An answer of (0, 0, 0) means Unity knows no display for it (one display only, or a platform without the call): the raw
    /// position on display 0.</item>
    /// <item>An answer on display 0 keeps the raw position, as uGUI does: the main display's points are the raw ones.</item>
    /// <item>An answer on another display gives that display's own point (its pixels, from its bottom-left corner).</item>
    /// </list>
    /// </summary>
    [NotAWidget("a pure rule on screen points, used by the view side's Displays")]
    public static class DisplayPoint
    {
        /// <summary>
        /// The display of the raw point (<paramref name="rawX"/>, <paramref name="rawY"/>) from Unity's answer
        /// (<paramref name="relX"/>, <paramref name="relY"/>, <paramref name="relDisplay"/>), and the point on it.
        /// </summary>
        public static int Resolve(float rawX, float rawY, float relX, float relY, float relDisplay, out float x, out float y)
        {
            int display = (int)relDisplay;
            if (display <= 0 || relX == 0 && relY == 0 && relDisplay == 0)
            {
                x = rawX;
                y = rawY;
                return 0;
            }
            x = relX;
            y = relY;
            return display;
        }
    }
}
