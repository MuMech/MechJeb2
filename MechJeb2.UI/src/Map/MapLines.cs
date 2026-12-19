using System.Collections.Generic;
using UnityEngine;
using Vectrosity;

namespace MuMech.UI.Map
{
    /// <summary>
    /// Each path of a scene (<see cref="MapScene"/>) as a Vectrosity line drawn for a given camera and layer: the Map window's, on a layer
    /// only its camera sees, and the stock map's drawings (<see cref="StockMapDrawings"/>), on stock's orbit-line layer. Lines are drawn
    /// with <c>Draw3D</c> (or <c>Draw</c>, as stock's orbits when <see cref="MapView.Draw3DLines"/> is off) with Vectrosity's camera
    /// pointed at the given one, then put back to the stock map's. Patches are
    /// stock's discrete splines (4 points per sample, the orbit or dotted material, its fade), bodies' orbits stock's continuous loops, rings
    /// circles facing the camera, MechJeb's drawings continuous lines in their colour, dashed with stock's dotted material or as orbits (and
    /// destroyed, not kept, once their path is gone). The paths' points are from the scene's origin: <see cref="Anchor"/> puts that origin
    /// in the camera's world. The Map window draws a line again only when the scene was built again or the camera moved against the focus:
    /// its frame is centred on the focus, so the lines stay round it between draws.
    /// </summary>
    public sealed class MapLines
    {
        /// <summary>Points a patch's sample becomes on its spline, as stock's PatchRendering draws it.</summary>
        const int Interpolations = 4;

        const float PatchWidth = 5f, BodyWidth = 5f, RingWidth = 1.5f;

        enum Shape { Ring, Loop, Solid, Dotted, Drawing, DashedDrawing }

        static Shape ShapeOf(MapPath p) =>
            p.Kind == MapPathKind.Drawing ? p.Dotted ? Shape.DashedDrawing : Shape.Drawing :
            p.Kind == MapPathKind.Soi ? Shape.Ring : !p.Spline ? Shape.Loop : p.Dotted ? Shape.Dotted : Shape.Solid;

        // MechJeb's drawings come and go with their modules: their lines are destroyed once unused, not kept for another path
        static bool IsDrawing(Shape s) => s == Shape.Drawing || s == Shape.DashedDrawing;

        /// <summary>The name of a drawing's line, and of its GameObject.</summary>
        internal const string DrawingName = "MechJeb map drawing";

        sealed class Item
        {
            public VectorLine Line;
            public Shape Shape;
            public MapPath Path;
            public readonly List<Color32> Colors = new List<Color32>();

            // a spline's samples, exactly the path's count: MakeSpline reads the whole array, and a path's arrays only grow
            public Vector3[] Samples = new Vector3[0];
        }

        readonly List<Item> items = new List<Item>();
        readonly int layer;
        readonly Material ringMat;
        int used;
        bool draw3D = true;

        /// <summary>The paths' origin in the camera's world, each line's drawTransform: Vectrosity's clicks read it.</summary>
        public readonly Transform Anchor;

        /// <summary>The lines shown now.</summary>
        public int Drawn => used;

        /// <summary>The <paramref name="i"/>th line shown and the path it was drawn from (for the in-game test).</summary>
        internal VectorLine LineAt(int i) => items[i].Line;

        internal MapPath PathAt(int i) => items[i].Path;

        /// <summary>How many times the lines were drawn (for the in-game test).</summary>
        public int Draws { get; private set; }

        public MapLines(int layer)
        {
            this.layer = layer;
            Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            ringMat = new Material(sh) { mainTexture = Texture2D.whiteTexture };
            Anchor = new GameObject("MechJeb map lines").transform;
        }

        /// <summary>
        /// A layer no other camera draws, for lines only the window's camera sees: the highest of 20 to 30 (KSP names them all; 31 is stock's
        /// map lines) that no enabled camera, nor the stock map's, culls. What else KSP puts on such a layer no camera shows, so it has no
        /// renderer a player sees that could show in the window. In flight that is 30 (SurfaceFX): no camera draws it and nothing on it
        /// renders. Every one taken (a mod's camera): 30 all the same.
        /// </summary>
        public static int FreeLayer()
        {
            int used = PlanetariumCamera.Camera != null ? PlanetariumCamera.Camera.cullingMask : 0;
            foreach (Camera c in Camera.allCameras) used |= c.cullingMask;
            for (int i = 30; i >= 20; i--)
                if ((used & (1 << i)) == 0)
                    return i;
            return 30;
        }

        /// <summary>
        /// Draws <paramref name="scene"/> for <paramref name="cam"/> when <paramref name="redraw"/>, its paths' origin at
        /// <paramref name="origin"/> in the camera's world: the focus now (the paths move with it between builds), which is zero in the Map
        /// window's frame and the focus's scaled-space place for the stock map; otherwise, when <paramref name="follow"/>, draws again in place
        /// the lines from the vessel (<see cref="MapPath.FromVessel"/>), whose first point moved.
        /// </summary>
        internal void Draw(Camera cam, MapScene scene, bool redraw, Vector3 origin, bool follow = false, bool draw3D = true)
        {
            // a line drawn flat lives on Vectrosity's canvas, one drawn in 3D in the scene: made again on a change, as stock's MakeLine does
            if (draw3D != this.draw3D)
            {
                DestroyLines();
                this.draw3D = draw3D;
                redraw = true;
            }

            if (!redraw)
            {
                if (follow) DrawFromVessel(cam);
                return;
            }

            Draws++;
            // each line's drawTransform: Vectrosity makes the vertices from the paths moved with it
            Anchor.position = origin;
            used = 0;
            VectorLine.SetCamera3D(cam);
            try
            {
                foreach (MapPath p in scene.Paths)
                    switch (ShapeOf(p))
                    {
                        case Shape.Ring:
                            DrawRing(Get(p), p, cam);
                            break;
                        case Shape.Loop:
                            DrawLoop(Get(p), p);
                            break;
                        case Shape.Drawing:
                        case Shape.DashedDrawing:
                            DrawDrawing(Get(p), p);
                            break;
                        default:
                            DrawPatch(Get(p), p);
                            break;
                    }
            }
            finally
            {
                VectorLine.SetCamera3D(PlanetariumCamera.Camera);
            }

            for (int i = used; i < items.Count; i++) Retire(items[i]);
        }

        // the lines from the vessel drawn again from their paths, in place, through the anchor where the last draw put it
        void DrawFromVessel(Camera cam)
        {
            VectorLine.SetCamera3D(cam);
            try
            {
                for (int i = 0; i < used; i++)
                {
                    Item it = items[i];
                    if (!it.Path.FromVessel || !IsDrawing(it.Shape)) continue;
                    it.Line.rectTransform.position = Vector3.zero;
                    DrawDrawing(it, it.Path);
                }
            }
            finally
            {
                VectorLine.SetCamera3D(PlanetariumCamera.Camera);
            }
        }

        // an unused line: a drawing's destroyed, any other hidden for a later path
        static void Retire(Item it)
        {
            if (it.Line == null) return;
            if (IsDrawing(it.Shape)) VectorLine.Destroy(ref it.Line);
            else if (it.Line.active) it.Line.active = false;
        }

        // the next line, made for the path's shape (and point count) if the one in its slot is not
        Item Get(MapPath p)
        {
            Item it = used < items.Count ? items[used] : null;
            Shape shape = ShapeOf(p);
            int points = Points(p, shape);
            // a drawing's line keeps its points when it has enough (a predicted path's count changes with each prediction)
            bool fits = it != null && it.Line != null && (IsDrawing(shape) ? it.Line.points3.Count >= points : it.Line.points3.Count == points);
            if (it == null || it.Shape != shape || !fits)
            {
                if (it == null)
                {
                    it = new Item();
                    items.Add(it);
                }
                else if (it.Line != null) VectorLine.Destroy(ref it.Line);

                it.Shape = shape;
                it.Line = Make(shape, points);
                it.Line.rectTransform.gameObject.layer = layer;
                it.Line.drawTransform = Anchor;
            }

            it.Path = p;
            it.Line.active = true;
            it.Line.rectTransform.position = Vector3.zero;
            used++;
            return it;
        }

        static int Points(MapPath p, Shape shape) =>
            shape == Shape.Ring ? MapScene.RING_SEGMENTS + 1 : shape == Shape.Loop || IsDrawing(shape) ? p.Count : p.Count * Interpolations * 2;

        VectorLine Make(Shape shape, int points)
        {
            // Vectrosity fills the list to its capacity
            var list = new List<Vector3>(points);
            switch (shape)
            {
                case Shape.Ring:
                    return new VectorLine("MechJeb map ring", list, RingWidth, LineType.Continuous) { material = ringMat, texture = Texture2D.whiteTexture };
                case Shape.Loop:
                    return new VectorLine("MechJeb map orbit", list, BodyWidth, LineType.Continuous)
                    {
                        texture = MapView.OrbitLinesMaterial.mainTexture, material = MapView.OrbitLinesMaterial, continuousTexture = true
                    };
                case Shape.Drawing:
                    return new VectorLine(DrawingName, list, BodyWidth, LineType.Continuous)
                    {
                        texture = MapView.OrbitLinesMaterial.mainTexture, material = MapView.OrbitLinesMaterial, continuousTexture = true
                    };
                case Shape.DashedDrawing:
                    // the flight plan's dashes: stock's dotted material, its texture repeated along the line
                    return new VectorLine(DrawingName, list, BodyWidth, LineType.Continuous)
                    {
                        texture = MapView.DottedLinesMaterial.mainTexture, material = MapView.DottedLinesMaterial, textureScale = 1f
                    };
                default:
                    bool dotted = shape == Shape.Dotted;
                    Material mat = dotted ? MapView.DottedLinesMaterial : MapView.OrbitLinesMaterial;
                    return new VectorLine("MechJeb map patch", list, PatchWidth, LineType.Discrete)
                    {
                        texture = mat.mainTexture, material = mat, continuousTexture = !dotted, smoothColor = true
                    };
            }
        }

        // OrbitRendererBase.DrawSpline, for a body's or a vessel's orbit: a closed loop in one colour
        void DrawLoop(Item it, MapPath p)
        {
            VectorLine l = it.Line;
            List<Vector3> pts = l.points3;
            for (int i = 0; i < p.Count; i++) pts[i] = p.Points[i];
            l.drawEnd = p.Count - 1;
            l.ContinuousTextureOffset = p.TextureOffset;
            l.SetColor(p.Colors[0]);
            Render(l);
        }

        // a drawing's orbit or line: its points in one colour (its alpha kept), dashed or as an orbit line; the points past its count (a
        // line kept from a longer path) on its last, not drawn
        void DrawDrawing(Item it, MapPath p)
        {
            VectorLine l = it.Line;
            List<Vector3> pts = l.points3;
            for (int i = 0; i < p.Count; i++) pts[i] = p.Points[i];
            for (int i = p.Count; i < pts.Count; i++) pts[i] = p.Points[p.Count - 1];
            l.drawEnd = p.Count - 1;
            if (it.Shape == Shape.Drawing) l.ContinuousTextureOffset = p.TextureOffset;
            l.SetColor(p.Colors[0]);
            Render(l);
        }

        // in 3D, or flat on Vectrosity's canvas as stock's orbits are when the stock map's camera is far out
        void Render(VectorLine l)
        {
            if (draw3D) l.Draw3D();
            else l.Draw();
        }

        // PatchRendering's line: a spline through the samples, each sample's colour on its points
        void DrawPatch(Item it, MapPath p)
        {
            VectorLine l = it.Line;
            if (p.Dotted) l.textureScale = 1f;
            else l.ContinuousTextureOffset = p.TextureOffset;

            if (it.Samples.Length != p.Count) it.Samples = new Vector3[p.Count];
            System.Array.Copy(p.Points, it.Samples, p.Count);
            l.MakeSpline(it.Samples, p.Loop);
            it.Colors.Clear();
            for (int s = 0; s < p.Count; s++)
            {
                Color32 c = p.Colors[s];
                for (int j = 0; j < Interpolations; j++) it.Colors.Add(c);
            }

            l.SetColors(it.Colors);
            Render(l);
        }

        void DrawRing(Item it, MapPath p, Camera cam)
        {
            VectorLine l = it.Line;
            l.color = p.Colors[0];
            l.MakeCircle(p.Center, cam.transform.forward, p.Radius, MapScene.RING_SEGMENTS);
            Render(l);
        }

        /// <summary>
        /// The paths under a texture pixel (from its bottom-left corner), within <paramref name="extraPx"/>, as Vectrosity's Selected finds them
        /// with <paramref name="cam"/>: each with the index of the segment hit.
        /// </summary>
        internal List<(MapPath path, int index)> Pick(Vector2 texturePixel, Camera cam, int extraPx)
        {
            var hits = new List<(MapPath, int)>();
            for (int i = 0; i < used; i++)
                if (items[i].Line.Selected(texturePixel, extraPx, out int index, cam))
                    hits.Add((items[i].Path, index));
            return hits;
        }

        /// <summary>Hides the lines (drawn again by the next <see cref="Draw"/> with a redraw).</summary>
        public void Hide()
        {
            foreach (Item it in items) Retire(it);
            used = 0;
        }

        // every line destroyed, its slot kept for a new one
        void DestroyLines()
        {
            foreach (Item it in items)
                if (it.Line != null)
                    VectorLine.Destroy(ref it.Line);
            used = 0;
        }

        public void Destroy()
        {
            DestroyLines();
            items.Clear();
            Object.Destroy(ringMat);
            if (Anchor != null) Object.Destroy(Anchor.gameObject);
        }
    }
}
