using System;
using System.Collections.Generic;
using KodeKit.Headless;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit.Agent
{
    public static partial class UiAgent
    {
        // ---- the theme, for a client that draws the windows in the skin's look (/theme) ----

        // the answer for the theme it was written for, kept until the theme's stamp changes or another theme is set
        static string themeJson;
        static Theme themeWritten;
        static int themeVersionWritten = -1;

        // the times the current theme's window tint was set in place and then left for TintSettle seconds: a host's opacity slider
        // sets it with no new theme (a new theme brings its own tint and its own Version). While the slider is dragged the count stays,
        // so a client fetches /theme once, after the drag, not at each poll
        const double TintSettle = 0.5;
        static readonly SteadyChanges<Color> tintChanges = new SteadyChanges<Color>(TintSettle);

        /// <summary>
        /// The theme's stamp, "theme" in every snapshot and in /theme: <see cref="Theme.Version"/> (a skin switch, a rule added or removed)
        /// plus the times the current theme's window tint was set in place (a host's opacity slider) and then left for half a second.
        /// A client fetches /theme again when it changes.
        /// </summary>
        static int ThemeStamp()
        {
            Theme th = Theme.Current;
            if (th != null && th.Window != null) tintChanges.Observe(th, th.Window.Tint, Time.realtimeSinceStartup);
            return Theme.Version + tintChanges.Count;
        }

        // the images written so far in this answer, by sprite and colour
        static readonly Dictionary<string, int> themeImageIndex = new Dictionary<string, int>();
        static readonly List<ThemeImage> themeImages = new List<ThemeImage>();

        struct ThemeImage
        {
            public string Png; // base64
            public int Width, Height;
            public Vector4 Border; // Unity's order: left, bottom, right, top
        }

        /// <summary>
        /// GET /theme: the current theme, for a client that draws the windows in its look. Its sizes and colours; "elements", each element
        /// style (window, button, toggle, check, field, box, tooltip, and the primary, danger and selected buttons) as images by state
        /// with its text colour; "rules", the skin's style sheet in order, each rule's part, its flags (<see cref="StyleFlags"/>: need and
        /// not) and the look it resolves to in that state; "images", each image a PNG (base64) of a sprite times its colour (the element's
        /// tint, the rule's fill times its tint), with its size and 9-slice border ("slice": top right bottom left, as CSS's border-image-slice).
        /// "theme" is <see cref="ThemeStamp"/>, also in every snapshot: a client fetches this again when it changes.
        /// </summary>
        public static string ThemeAnswer()
        {
            Theme th = Theme.Current;
            if (th == null) return Error("no theme is set yet");
            int stamp = ThemeStamp();
            if (themeJson != null && themeWritten == th && themeVersionWritten == stamp) return themeJson;
            themeImageIndex.Clear();
            themeImages.Clear();
            var j = new JsonWriter(64 * 1024);
            j.Open().Prop("version", Version).Prop("theme", stamp).Prop("name", th.Name ?? "")
                .Prop("font", th.Font != null ? th.Font.name : "LiberationSans SDF").Prop("fontSize", th.FontSize)
                .Prop("lineHeight", th.LineHeight).Prop("rowHeight", th.RowHeight).Prop("padding", th.Padding).Prop("spacing", th.Spacing)
                .Prop("headerUpper", th.HeaderUpper).Prop("headerScale", th.HeaderScale);
            j.Open("colors");
            Col(j, "text", th.Text);
            Col(j, "dim", th.Dim);
            Col(j, "good", th.Good);
            Col(j, "warn", th.Warn);
            Col(j, "bad", th.Bad);
            Col(j, "caution", th.Caution);
            Col(j, "accent", th.Accent);
            Col(j, "accentText", th.AccentText);
            Col(j, "header", th.Header);
            Col(j, "rule", th.Rule);
            j.Close();
            j.Open("elements");
            Element(j, "window", th.Window);
            Element(j, "button", th.Button);
            Element(j, "toggle", th.Toggle);
            Element(j, "check", th.Check);
            Element(j, "field", th.Field);
            Element(j, "box", th.Box);
            Element(j, "tooltip", th.Tooltip);
            Element(j, "primary", th.Role(ButtonRole.Primary));
            Element(j, "danger", th.Role(ButtonRole.Danger));
            Element(j, "selected", th.Role(ButtonRole.Selected));
            j.Close();
            StyleSheet sheet = Styling.SheetOf(th);
            j.OpenArray("rules");
            for (int i = 0; i < sheet.Rules.Count; i++)
            {
                StyleRule r = sheet.Rules[i];
                StyleLook l = sheet.Resolve(r.Part, r.Need);
                j.Open().Prop("part", r.Part).Prop("need", (int)r.Need).Prop("not", (int)r.Not);
                if (l.SetsSprite)
                    j.Prop("image", l.SpriteIndex < 0 ? -1 : ImageOf(Styling.SpriteOf(th, l.SpriteIndex), Styling.C(l.Fill) * Styling.C(l.Tint)));
                Col(j, "fill", Styling.C(l.Fill));
                Col(j, "tint", Styling.C(l.Tint));
                if (l.SetsText) Col(j, "text", Styling.C(l.Text));
                if (l.SetsBold) j.Prop("bold", l.Bold);
                if (l.SetsHidden) j.Prop("hidden", l.Hidden);
                if (l.SetsAlpha) j.Prop("alpha", l.Alpha);
                j.Close();
            }
            j.CloseArray();
            j.OpenArray("images");
            for (int i = 0; i < themeImages.Count; i++)
            {
                ThemeImage im = themeImages[i];
                j.Open().Prop("w", im.Width).Prop("h", im.Height)
                    .Prop("slice", Num(im.Border.w) + " " + Num(im.Border.z) + " " + Num(im.Border.y) + " " + Num(im.Border.x))
                    .Prop("png", im.Png).Close();
            }
            j.CloseArray().Close();
            themeImages.Clear();
            themeImageIndex.Clear();
            themeJson = j.ToString();
            themeWritten = th;
            themeVersionWritten = stamp;
            return themeJson;
        }

        static string Num(float v) => Mathf.RoundToInt(v).ToString(System.Globalization.CultureInfo.InvariantCulture);

        static void Col(JsonWriter j, string name, Color c)
        {
            Color32 b = c;
            j.Prop(name, "#" + b.r.ToString("x2") + b.g.ToString("x2") + b.b.ToString("x2") + b.a.ToString("x2"));
        }

        static void Element(JsonWriter j, string name, ElementStyle s)
        {
            j.Open(name);
            Col(j, "tint", s.Tint);
            Col(j, "text", s.TextColor);
            j.Prop("sliced", s.Type == Image.Type.Sliced);
            if (s.Normal != null) j.Prop("normal", ImageOf(s.Normal, s.Tint));
            if (s.Highlight != null) j.Prop("highlight", ImageOf(s.Highlight, s.Tint));
            if (s.Active != null) j.Prop("active", ImageOf(s.Active, s.Tint));
            if (s.Disabled != null) j.Prop("disabled", ImageOf(s.Disabled, s.Tint));
            j.Close();
        }

        // the sprite's pixels times the colour, as uGUI draws an image of it with that colour, once per sprite and colour
        static int ImageOf(Sprite s, Color c)
        {
            if (s == null) return -1;
            Color32 b = c;
            string key = s.GetInstanceID() + ":" + b.r + "," + b.g + "," + b.b + "," + b.a;
            if (themeImageIndex.TryGetValue(key, out int k)) return k;
            byte[] png = PngOf(s, c, out int w, out int h);
            k = png == null ? -1 : themeImages.Count;
            if (png != null) themeImages.Add(new ThemeImage { Png = Convert.ToBase64String(png), Width = w, Height = h, Border = s.border });
            themeImageIndex[key] = k;
            return k;
        }

        // read through a render texture: KSP's own textures aren't readable from the CPU
        static byte[] PngOf(Sprite s, Color c, out int w, out int h)
        {
            Rect r = s.textureRect;
            w = Mathf.RoundToInt(r.width);
            h = Mathf.RoundToInt(r.height);
            Texture2D src = s.texture;
            if (src == null || w <= 0 || h <= 0) return null;
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture before = RenderTexture.active;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), w, h), 0, 0, false);
                Color32[] px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    Color32 p = px[i];
                    px[i] = new Color32(Byte(p.r * c.r), Byte(p.g * c.g), Byte(p.b * c.b), Byte(p.a * c.a));
                }
                tex.SetPixels32(px);
                return tex.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        static byte Byte(float v) => (byte)Mathf.Clamp(v + 0.5f, 0, 255);

        // the style part a control is painted as, for a client that draws it in the skin's look: its anchor's own (what is on screen);
        // else, for a control that holds no others, the part its model declares for its root (PartSlot.Style of slot 0) or, with none,
        // the first part under the anchor. A holder (a form's body) is drawn as what it holds: only its own part counts
        static string StyleOf(Control c, bool holder, SpecNode node = null)
        {
            // a mod's widget: the style part its node records, the part the control's own node records
            if (c.Node?.Part != null) return c.Node.Part;
            if (node?.Part != null) return node.Part;
            if (c.Anchor == null)
            {
                if (holder) return null;
                return c.Target?.Model is IPartProps pm && pm.SlotCount > 0 ? pm.Slot(0).Style : null;
            }
            StyledPart p = c.Anchor.GetComponent<StyledPart>();
            if (p != null) return p.Part;
            if (holder) return null;
            if (c.Target?.Model is IPartProps m && m.SlotCount > 0 && m.Slot(0).Style != null) return m.Slot(0).Style;
            p = c.Anchor.GetComponentInChildren<StyledPart>();
            return p != null ? p.Part : null;
        }
    }
}
