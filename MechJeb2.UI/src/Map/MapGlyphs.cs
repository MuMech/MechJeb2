using System;
using UnityEngine;

namespace MuMech.UI.Map
{
    /// <summary>
    /// The Map window's button glyphs, drawn once in code (white, the button's text colour tints them): the main body, a look down on an
    /// orbit, keeping it, the target, the home view, a fit and the other vessels; and the map's point icon.
    /// </summary>
    internal static class MapGlyphs
    {
        const int Size = 48;
        const float Stroke = 0.065f;

        static Sprite body, lookDown, keepDown, target, home, fit, vessels, point;

        /// <summary>A point on the ground (a predicted landing): a ring round a dot, tinted in the point's colour.</summary>
        public static Sprite Point => point ?? (point = Make(p =>
            Math.Max(Fill(Ring(p, 0.32f, 0.08f)), Fill(Circle(p, Centre, 0.12f)))));

        static readonly Vector2 Centre = new Vector2(0.5f, 0.5f);

        /// <summary>A planet with its right third in the dark.</summary>
        public static Sprite Body => body ?? (body = Make(p =>
        {
            float disc = Fill(Circle(p, Centre, 0.4f));
            return p.x > 0.5f + 0.4f / 3 ? disc * 0.3f : disc;
        }));

        /// <summary>An orbit seen from above, round its body.</summary>
        public static Sprite LookDown => lookDown ?? (lookDown = Make(p =>
            Math.Max(Fill(Ring(p, 0.36f)), Fill(Circle(p, Centre, 0.12f)))));

        /// <summary>The same, with an arrow along the orbit: the view follows it.</summary>
        public static Sprite KeepLookingDown => keepDown ?? (keepDown = Make(p =>
        {
            float arrow = Fill(Triangle(p, new Vector2(0.36f, 0.86f), new Vector2(0.6f, 0.98f), new Vector2(0.6f, 0.74f)));
            return Math.Max(Math.Max(Fill(Ring(p, 0.36f)), Fill(Circle(p, Centre, 0.12f))), arrow);
        }));

        /// <summary>A reticle.</summary>
        public static Sprite Target => target ?? (target = Make(p =>
        {
            float d = Ring(p, 0.27f);
            d = Math.Min(d, Segment(p, new Vector2(0.5f, 0.06f), new Vector2(0.5f, 0.26f)) - Stroke);
            d = Math.Min(d, Segment(p, new Vector2(0.5f, 0.74f), new Vector2(0.5f, 0.94f)) - Stroke);
            d = Math.Min(d, Segment(p, new Vector2(0.06f, 0.5f), new Vector2(0.26f, 0.5f)) - Stroke);
            d = Math.Min(d, Segment(p, new Vector2(0.74f, 0.5f), new Vector2(0.94f, 0.5f)) - Stroke);
            return Fill(d);
        }));

        /// <summary>A house.</summary>
        public static Sprite Home => home ?? (home = Make(p =>
        {
            float roof = Triangle(p, new Vector2(0.08f, 0.5f), new Vector2(0.92f, 0.5f), new Vector2(0.5f, 0.9f));
            float walls = Box(p, new Vector2(0.5f, 0.32f), new Vector2(0.27f, 0.2f));
            float door = Box(p, new Vector2(0.5f, 0.22f), new Vector2(0.08f, 0.11f));
            return Fill(Math.Max(Math.Min(roof, walls), -door));
        }));

        /// <summary>Four corners: everything in the frame.</summary>
        public static Sprite Fit => fit ?? (fit = Make(p =>
        {
            float d = float.MaxValue;
            foreach (float x in new[] { 0.1f, 0.9f })
            foreach (float y in new[] { 0.1f, 0.9f })
            {
                float dx = x < 0.5f ? 0.25f : -0.25f, dy = y < 0.5f ? 0.25f : -0.25f;
                d = Math.Min(d, Segment(p, new Vector2(x, y), new Vector2(x + dx, y)));
                d = Math.Min(d, Segment(p, new Vector2(x, y), new Vector2(x, y + dy)));
            }

            return Fill(d - Stroke);
        }));

        /// <summary>An orbit with vessels on it.</summary>
        public static Sprite OtherVessels => vessels ?? (vessels = Make(p =>
        {
            float d = Ring(p, 0.34f, 0.04f);
            for (int i = 0; i < 3; i++)
            {
                double a = (90 + 120 * i) * Math.PI / 180;
                d = Math.Min(d, Circle(p, Centre + 0.34f * new Vector2((float)Math.Cos(a), (float)Math.Sin(a)), 0.1f));
            }

            return Fill(d);
        }));

        // ---- shapes, as signed distances in the unit square (negative inside) ----

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

        static float Ring(Vector2 p, float r, float half = Stroke) => Math.Abs((p - Centre).magnitude - r) - half;

        static float Box(Vector2 p, Vector2 c, Vector2 half)
        {
            Vector2 d = new Vector2(Math.Abs(p.x - c.x) - half.x, Math.Abs(p.y - c.y) - half.y);
            return Math.Min(Math.Max(d.x, d.y), 0) + new Vector2(Math.Max(d.x, 0), Math.Max(d.y, 0)).magnitude;
        }

        // inside when on the inner side of all three edges (counter-clockwise or not)
        static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float s = Cross(b - a, c - a) < 0 ? -1 : 1;
            return Math.Max(Edge(p, a, b, s), Math.Max(Edge(p, b, c, s), Edge(p, c, a, s)));
        }

        static float Edge(Vector2 p, Vector2 from, Vector2 to, float s)
        {
            Vector2 e = (to - from).normalized;
            return -s * Cross(e, p - from);
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + t * ab)).magnitude;
        }

        // a distance as coverage, anti-aliased over one pixel
        static float Fill(float d) => Mathf.Clamp01(0.5f - d * Size);

        static Sprite Make(Func<Vector2, float> alpha)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                px[y * Size + x] = new Color(1, 1, 1, alpha(new Vector2((x + 0.5f) / Size, (y + 0.5f) / Size)));
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100);
        }
    }
}
