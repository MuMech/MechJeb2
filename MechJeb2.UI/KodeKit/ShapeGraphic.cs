using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>What a <see cref="ShapeGraphic"/> draws.</summary>
    public enum ShapeKind
    {
        /// <summary>A ring of radius <see cref="Shape.Size"/>.</summary>
        Circle,

        /// <summary>A square of half side <see cref="Shape.Size"/>, turned by <see cref="Shape.RotationDeg"/> (counter-clockwise).</summary>
        Square,

        /// <summary>A line from <see cref="Shape.Center"/> to <see cref="Shape.End"/>.</summary>
        Line
    }

    /// <summary>One shape, in the plot's units: the origin at the centre, y up.</summary>
    public struct Shape
    {
        public ShapeKind Kind;
        public Vector2 Center, End;
        public float Size, RotationDeg;

        /// <summary>The colour, from the theme (<see cref="Theme.ToneColor"/>, the text colour for Normal).</summary>
        public KodeWindow.Tone Tone;

        /// <summary>A circle or a square filled, faintly, inside its outline.</summary>
        public bool Filled;

        public bool Dashed;
    }

    /// <summary>
    /// A drawing of circles, turned squares and lines in plot units, as one uGUI mesh: the origin at the rect's centre, scaled so
    /// <see cref="Extent"/> units reach the nearer edge. Nothing in it reacts to the pointer. Its colours are tones of the window's
    /// theme, applied again on a theme change. The owner fills <see cref="Shapes"/> and calls <see cref="SetVerticesDirty"/> when they
    /// change; the mesh is rebuilt only then.
    /// </summary>
    public class ShapeGraphic : MaskableGraphic
    {
        public readonly List<Shape> Shapes = new List<Shape>();
        public float Extent = 1;
        public float Thickness = 1.5f;
        public float Dash = 4, Gap = 4;

        // how opaque a filled shape's inside is, against its outline
        const float FillAlpha = 0.2f;
        const int CircleSegments = 40;

        Theme theme;

        /// <summary>A drawing filling <paramref name="parent"/>, its colours following the window's theme.</summary>
        public static ShapeGraphic In(RectTransform parent, string name = "Shapes")
        {
            var g = Graphs.Fill<ShapeGraphic>(parent, name);
            g.raycastTarget = false;
            KodeWindow.Styled(g.gameObject, th =>
            {
                g.theme = th;
                g.SetVerticesDirty();
            });
            return g;
        }

        Color ColorOf(KodeWindow.Tone tone) => theme != null ? theme.ToneColor(tone, theme.Text) : Color.white;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (Extent <= 0 || r.width <= 0 || r.height <= 0) return;
            float scale = Mathf.Min(r.width, r.height) * 0.5f / Extent;
            Vector2 origin = r.center;

            foreach (Shape s in Shapes)
            {
                Color c = ColorOf(s.Tone);
                Vector2 centre = origin + s.Center * scale;
                switch (s.Kind)
                {
                    case ShapeKind.Line:
                        Segment(vh, centre, origin + s.End * scale, c, s.Dashed);
                        break;
                    case ShapeKind.Circle:
                    {
                        float radius = s.Size * scale;
                        if (s.Filled) Fan(vh, centre, radius, CircleSegments, 0, Faint(c));
                        Vector2 prev = centre + new Vector2(radius, 0);
                        for (int i = 1; i <= CircleSegments; i++)
                        {
                            float a = i * 2 * Mathf.PI / CircleSegments;
                            Vector2 p = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                            if (!s.Dashed || i % 2 == 0) Quad(vh, prev, p, c);
                            prev = p;
                        }

                        break;
                    }
                    case ShapeKind.Square:
                    {
                        // the corners of a square of half side h are at radius h√2, from 45°
                        float radius = s.Size * scale * Mathf.Sqrt(2);
                        float start = (s.RotationDeg + 45) * Mathf.Deg2Rad;
                        if (s.Filled) Fan(vh, centre, radius, 4, start, Faint(c));
                        for (int i = 0; i < 4; i++)
                        {
                            float a0 = start + i * Mathf.PI / 2, a1 = a0 + Mathf.PI / 2;
                            Segment(vh, centre + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius,
                                centre + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius, c, s.Dashed);
                        }

                        break;
                    }
                }
            }
        }

        static Color Faint(Color c) => new Color(c.r, c.g, c.b, c.a * FillAlpha);

        // a regular polygon of n sides, filled
        static void Fan(VertexHelper vh, Vector2 centre, float radius, int n, float start, Color c)
        {
            int i0 = vh.currentVertCount;
            vh.AddVert(centre, c, Vector2.zero);
            for (int i = 0; i < n; i++)
            {
                float a = start + i * 2 * Mathf.PI / n;
                vh.AddVert(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, c, Vector2.zero);
            }

            for (int i = 0; i < n; i++)
                vh.AddTriangle(i0, i0 + 1 + i, i0 + 1 + (i + 1) % n);
        }

        void Segment(VertexHelper vh, Vector2 a, Vector2 b, Color c, bool dashed)
        {
            if (!dashed)
            {
                Quad(vh, a, b, c);
                return;
            }

            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector2 dir = d / len;
            for (float t = 0; t < len; t += Dash + Gap)
                Quad(vh, a + dir * t, a + dir * Mathf.Min(t + Dash, len), c);
        }

        void Quad(VertexHelper vh, Vector2 a, Vector2 b, Color c)
        {
            if (vh.currentVertCount > 64000) return; // 16-bit index limit of UI meshes
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector2 n = new Vector2(-d.y, d.x) / len * (Thickness * 0.5f);
            int i = vh.currentVertCount;
            vh.AddVert(a - n, c, Vector2.zero);
            vh.AddVert(a + n, c, Vector2.zero);
            vh.AddVert(b + n, c, Vector2.zero);
            vh.AddVert(b - n, c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
