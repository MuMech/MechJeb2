// No Unity here: MechJebLibTest compiles this file too (WindowPlaceTests).
namespace MuMech.UI
{
    /// <summary>
    /// The places a window can be shown in, one at a time: KSP's screen (1), SideView's (2) and the web page. The title bar's place
    /// button shows the window's own and moves it to the next one there is.
    /// </summary>
    public static class WindowPlace
    {
        /// <summary>The web page's place, beside the screens' numbers.</summary>
        public const int Web = 0;

        /// <summary>
        /// The place after <paramref name="place"/>, in the order 1, 2, web, 1, without the ones that aren't there now:
        /// <paramref name="second"/>, SideView can hold a canvas; <paramref name="web"/>, a page is served and takes the window. With
        /// neither it is 1.
        /// </summary>
        public static int Next(int place, bool second, bool web)
        {
            if (place == 1 && second) return 2;
            return place != Web && web ? Web : 1;
        }

        /// <summary>What the place button shows: the screen's number, or W for the web page.</summary>
        public static string Text(int place) => place == Web ? "W" : place == 2 ? "2" : "1";
    }
}
