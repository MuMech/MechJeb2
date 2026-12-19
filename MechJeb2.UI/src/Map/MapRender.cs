using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MuMech.UI.Map
{
    /// <summary>
    /// The Map window's picture: a galaxy camera (the sky, as <c>ScaledCamera.galaxyCamera</c>) then a scaled-space camera (the bodies), both
    /// copies of the flight's, disabled and rendered by hand in <c>LateUpdate</c> into one texture, shown by a <see cref="RawImage"/> in the
    /// window's layout. It renders only while its window is shown: on the window's own object, it stops when the window is closed or the UI
    /// hidden (F2). The scaled camera works in a frame of its own, scaled space moved by <see cref="Origin"/> (the focus), so its coordinates
    /// stay small however far the focus is from scaled space's origin, where floats lose precision (a few units at Jool, from Kerbin): it
    /// is placed in that frame, and around its render each body's scaled object is put there, from the body's position in doubles, then put
    /// back. Around each render it also undoes for its own camera three things the flight sets from the flight camera, and puts them back
    /// after: the faders that hide bodies near the ground or too small to see, the stars dimmed by the air, and the atmospheres' camera.
    /// </summary>
    public class MapRender : MonoBehaviour
    {
        /// <summary>How long (seconds) a new size must hold before the texture is made again at it: a resize drag makes one texture, at its end.</summary>
        public const float ResizeSettle = 0.25f;

        Camera scaled, galaxy;
        RawImage image;
        LayoutElement size;
        int width, height, pendingWidth, pendingHeight;
        float pendingAt = -1;

        /// <summary>The texture the cameras render into, at the window's size.</summary>
        public RenderTexture Texture { get; private set; }

        /// <summary>The scaled-space camera (the bodies, and the lines drawn for it), in the frame of <see cref="Origin"/>.</summary>
        public Camera Scaled => scaled;

        /// <summary>The point of scaled space at the scaled camera's world origin: a point p of scaled space is at p - Origin for it.</summary>
        public Vector3d Origin { get; private set; }

        /// <summary>A ray of the scaled camera (in its frame) as a ray of scaled space.</summary>
        public Ray ToScaled(Ray r) => new Ray((Vector3)(Origin + (Vector3d)r.origin), r.direction);

        /// <summary>The image that shows the texture in the window.</summary>
        public RawImage Image => image;

        /// <summary>Renders each frame while true (and while the window is shown).</summary>
        public bool Live = true;

        /// <summary>At the start of each render, before the cameras are used: the camera is placed (<see cref="Place"/>) for this frame.</summary>
        public event Action BeforeRender;

        /// <summary>Just before the scaled camera renders, with it: what draws for it (lines) is placed for this frame.</summary>
        public event Action<Camera> BeforeScaledRender;

        /// <summary>Makes the picture as a child of <paramref name="parent"/>, <paramref name="w"/> by <paramref name="h"/> px.</summary>
        public static MapRender Create(Transform parent, int w, int h)
        {
            var go = new GameObject("MapRender", typeof(RectTransform)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            MapRender r = go.AddComponent<MapRender>();
            r.Init(w, h);
            return r;
        }

        void Init(int w, int h)
        {
            size = gameObject.AddComponent<LayoutElement>();
            size.preferredWidth = size.minWidth = w;
            size.preferredHeight = size.minHeight = h;
            image = gameObject.AddComponent<RawImage>();
            // the map takes the pointer, so a drag on it never moves the window
            image.raycastTarget = true;
            image.color = Color.white;
            skyBlock = new MaterialPropertyBlock();
            savedBlock = new MaterialPropertyBlock();
            MakeCameras();
            MakeTexture(w, h);
            GameEvents.onGameSceneLoadRequested.Add(SceneLeaving);
        }

        // a scene change destroys what the cameras draw (the Sun's flare among them) while this window still stands: Unity crashed in
        // Camera.Render during a revert. The next scene builds the window again.
        bool leaving;

        void SceneLeaving(GameScenes scene) => leaving = true;

        /// <summary>The layer stock's map lines are drawn on.</summary>
        public const int StockMapLinesLayer = 31;

        void MakeCameras()
        {
            if (ScaledCamera.Instance == null || ScaledSpace.Instance == null) return;
            scaled = new GameObject("MechJeb map scaled").AddComponent<Camera>();
            scaled.CopyFrom(ScaledCamera.Instance.cam);
            // not stock's map lines (PatchRendering, OrbitRendererBase, OrbitTargeter, CommNet): they face the stock map's camera
            scaled.cullingMask &= ~(1 << StockMapLinesLayer);
            scaled.enabled = false;
            // the Sun's lens flare, as on stock's scaled camera
            scaled.gameObject.AddComponent<FlareLayer>();
            scaled.clearFlags = CameraClearFlags.Depth;
            // scaled units are 6 km; the near plane is set for each view (MapCamera.NearPlane)
            scaled.nearClipPlane = MapCamera.MIN_NEAR;
            scaled.farClipPlane = MapCamera.MIN_FAR;
            scaled.fieldOfView = MechJebModuleMapWindow.FIELD_OF_VIEW;

            galaxy = new GameObject("MechJeb map galaxy").AddComponent<Camera>();
            galaxy.CopyFrom(ScaledCamera.Instance.galaxyCamera);
            galaxy.enabled = false;
            galaxy.clearFlags = CameraClearFlags.SolidColor;
            galaxy.backgroundColor = Color.black;
        }

        void MakeTexture(int w, int h)
        {
            RenderTexture old = Texture;
            Texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "MechJeb map" };
            Texture.Create();
            width = w;
            height = h;
            if (scaled != null)
            {
                scaled.targetTexture = Texture;
                scaled.ResetAspect();
                galaxy.targetTexture = Texture;
                galaxy.ResetAspect();
            }

            image.texture = Texture;
            if (old != null)
            {
                old.Release();
                Destroy(old);
            }
        }

        /// <summary>The picture's size in the window: its layout at once, its texture once the size has held <see cref="ResizeSettle"/> s.</summary>
        public void Resize(int w, int h)
        {
            if (Mathf.Abs(size.preferredWidth - w) >= 0.5f) size.preferredWidth = size.minWidth = w;
            if (Mathf.Abs(size.preferredHeight - h) >= 0.5f) size.preferredHeight = size.minHeight = h;
            if (w == width && h == height)
            {
                pendingAt = -1;
                return;
            }

            if (w != pendingWidth || h != pendingHeight || pendingAt < 0)
            {
                pendingWidth = w;
                pendingHeight = h;
                pendingAt = Time.unscaledTime + ResizeSettle;
            }
        }

        /// <summary>
        /// The camera's frame, <paramref name="origin"/> in scaled space; where the camera is from it, how it is turned, its vertical field of
        /// view (degrees) and its near plane.
        /// </summary>
        public void Place(Vector3d origin, Vector3 position, Quaternion rotation, float fov, float near)
        {
            if (scaled == null) return;
            Origin = origin;
            scaled.transform.position = position;
            scaled.transform.rotation = rotation;
            scaled.fieldOfView = fov;
            scaled.nearClipPlane = near;
            scaled.farClipPlane = MapCamera.FarPlane(near);
        }

        // the camera the window's canvas is drawn for (null for a screen-space overlay)
        Camera UiCamera
        {
            get
            {
                Canvas c = image.canvas;
                return c == null || c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
            }
        }

        /// <summary>A pixel of the texture (from its bottom-left corner) as a screen point.</summary>
        public Vector2 TextureToScreen(Vector2 texturePixel)
        {
            RectTransform rt = image.rectTransform;
            Rect r = rt.rect;
            var local = new Vector2(r.xMin + texturePixel.x / Mathf.Max(1, width) * r.width, r.yMin + texturePixel.y / Mathf.Max(1, height) * r.height);
            return RectTransformUtility.WorldToScreenPoint(UiCamera, rt.TransformPoint(local));
        }

        /// <summary>A screen point as a pixel of the texture (from its bottom-left corner); false when it is off the picture.</summary>
        public bool ScreenToTexture(Vector2 screen, out Vector2 texturePixel)
        {
            texturePixel = Vector2.zero;
            RectTransform rt = image.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, UiCamera, out Vector2 local)) return false;
            Rect r = rt.rect;
            if (r.width <= 0 || r.height <= 0) return false;
            texturePixel = new Vector2((local.x - r.xMin) / r.width * width, (local.y - r.yMin) / r.height * height);
            return texturePixel.x >= 0 && texturePixel.y >= 0 && texturePixel.x <= width && texturePixel.y <= height;
        }

        /// <summary>Drops what was looked up once a scene (the faders, the atmospheres, the sky's renderers): looked up again at the next render.</summary>
        public void RefreshCaches()
        {
            faders.Clear();
            allAtmos = null;
            cube = null;
        }

        void LateUpdate()
        {
            if (pendingAt >= 0 && Time.unscaledTime >= pendingAt)
            {
                pendingAt = -1;
                MakeTexture(pendingWidth, pendingHeight);
            }

            if (Live) Render();
        }

        void Render()
        {
            if (scaled == null || Texture == null || leaving) return;
            // placed now, at the render: scaled space can move between the window's update and here
            BeforeRender?.Invoke();
            galaxy.fieldOfView = scaled.fieldOfView;
            galaxy.transform.rotation = scaled.transform.rotation;
            galaxy.transform.position = ScaledCamera.Instance != null ? ScaledCamera.Instance.galaxyCamera.transform.position : Vector3.zero;
            try
            {
                Unfade();
                Unsky();
                galaxy.Render();
                Resky();
                Shift();
                Reatmo(scaled.transform);
                BeforeScaledRender?.Invoke(scaled);
                scaled.Render();
            }
            finally
            {
                // each one puts back only what it changed
                Resky();
                Unshift();
                Reatmo(null);
                Refade();
            }
        }

        // each body's scaled object in the camera's frame, from the body's position in doubles; its place before, to put back
        readonly List<(Transform t, Vector3 local)> shifted = new List<(Transform, Vector3)>();

        void Shift()
        {
            shifted.Clear();
            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                if (b == null || b.scaledBody == null) continue;
                Transform t = b.scaledBody.transform;
                shifted.Add((t, t.localPosition));
                t.position = (Vector3)(ScaledSpace.LocalToScaledSpace(b.position) - Origin);
            }
        }

        void Unshift()
        {
            foreach ((Transform t, Vector3 local) in shifted)
                if (t != null)
                    t.localPosition = local;
            shifted.Clear();
        }

        // AtmosphereFromGround sets its shader values (camera position and height) from the flight's scaled camera in LateUpdate: pointed at
        // our camera for our render, then back
        readonly List<(AtmosphereFromGround a, Transform cam)> atmos = new List<(AtmosphereFromGround, Transform)>();
        AtmosphereFromGround[] allAtmos;

        void Reatmo(Transform ours)
        {
            if (ours != null)
            {
                atmos.Clear();
                if (allAtmos == null) allAtmos = FindObjectsOfType<AtmosphereFromGround>(); // the bodies don't change in a scene
                foreach (AtmosphereFromGround a in allAtmos)
                {
                    if (a == null || !a.isActiveAndEnabled) continue;
                    atmos.Add((a, a.mainCamera));
                    a.mainCamera = ours;
                    a.UpdateAtmosphere(false);
                }
            }
            else
            {
                foreach ((AtmosphereFromGround a, Transform cam) in atmos)
                {
                    if (a == null) continue;
                    a.mainCamera = cam;
                    a.UpdateAtmosphere(false);
                }

                atmos.Clear();
            }
        }

        // GalaxyCubeControl dims the stars by the flight camera's air pressure, daylight and Sun glare: full stars for our render
        MaterialPropertyBlock skyBlock, savedBlock;
        Renderer[] cube;
        readonly List<Color> savedColors = new List<Color>();
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Unsky()
        {
            savedColors.Clear();
            if (GalaxyCubeControl.Instance == null) return;
            if (cube == null) cube = GalaxyCubeControl.Instance.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in cube)
            {
                if (r == null) continue;
                r.GetPropertyBlock(savedBlock);
                savedColors.Add(savedBlock.GetColor(ColorId));
                r.GetPropertyBlock(skyBlock);
                skyBlock.SetColor(ColorId, GalaxyCubeControl.Instance.maxGalaxyColor);
                r.SetPropertyBlock(skyBlock);
            }
        }

        void Resky()
        {
            if (cube == null) return;
            int k = 0;
            foreach (Renderer r in cube)
            {
                if (r == null) continue;
                if (k >= savedColors.Count) break;
                r.GetPropertyBlock(skyBlock);
                skyBlock.SetColor(ColorId, savedColors[k++]);
                r.SetPropertyBlock(skyBlock);
            }

            savedColors.Clear();
        }

        // ScaledSpaceFader hides the main body near the ground, and small bodies by their size, from the flight's scaled camera
        readonly List<(Renderer r, int id)> faders = new List<(Renderer, int)>();
        readonly List<(Renderer r, bool enabled, Material m, int id, float value)> undo = new List<(Renderer, bool, Material, int, float)>();

        void Unfade()
        {
            undo.Clear();
            if (faders.Count == 0)
                foreach (CelestialBody b in FlightGlobals.Bodies)
                {
                    if (b == null || b.scaledBody == null) continue;
                    ScaledSpaceFader sf = b.scaledBody.GetComponent<ScaledSpaceFader>();
                    Renderer sr = b.scaledBody.GetComponent<Renderer>();
                    if (sf != null && sr != null) faders.Add((sr, Shader.PropertyToID(sf.floatName)));
                }

            foreach ((Renderer r, int id) in faders)
            {
                if (r == null) continue;
                Material m = r.sharedMaterial;
                float value = m != null && m.HasProperty(id) ? m.GetFloat(id) : float.NaN;
                undo.Add((r, r.enabled, m, id, value));
                r.enabled = true;
                if (!float.IsNaN(value)) m.SetFloat(id, 1f);
            }
        }

        void Refade()
        {
            foreach ((Renderer r, bool enabled, Material m, int id, float value) in undo)
            {
                if (r == null) continue;
                r.enabled = enabled;
                if (!float.IsNaN(value)) m.SetFloat(id, value);
            }

            undo.Clear();
        }

        /// <summary>Destroys the cameras and releases the texture (also when the window is destroyed).</summary>
        public void Release()
        {
            if (scaled != null) Destroy(scaled.gameObject);
            if (galaxy != null) Destroy(galaxy.gameObject);
            scaled = galaxy = null;
            if (Texture != null)
            {
                Texture.Release();
                Destroy(Texture);
                Texture = null;
            }
        }

        void OnDestroy()
        {
            GameEvents.onGameSceneLoadRequested.Remove(SceneLeaving);
            Release();
        }
    }
}
