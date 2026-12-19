namespace MuMech
{
    /// <summary>The map drawings' small sums. No Unity type: tested in MechJebLibTest.</summary>
    internal static class MapDrawingMath
    {
        /// <summary>
        /// A revision made of two: <paramref name="a"/>, the revision so far, and <paramref name="b"/>, the next source's. It changes when
        /// either changes, and the order counts, so two sources that swap their revisions still change it.
        /// </summary>
        internal static int Combine(int a, int b) => unchecked(a * -1521134295 + b);

        /// <summary>
        /// How far (degrees) a body with a rotation period of <paramref name="rotationPeriod"/> seconds turns from
        /// <paramref name="fromUT"/> to <paramref name="toUT"/>: how far a line on its surface has turned since it was built. 0 for a body
        /// that doesn't rotate (a period of 0). Not wrapped to 360.
        /// </summary>
        internal static double SurfaceTurn(double rotationPeriod, double fromUT, double toUT) =>
            rotationPeriod == 0 ? 0 : (toUT - fromUT) / rotationPeriod * 360;
    }
}
