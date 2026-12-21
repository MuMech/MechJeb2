using System.Collections.Generic;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit.Agent
{
    public static partial class UiAgent
    {
        // the icons the layouts named, each sprite read once, in the order first met; an index never changes
        static readonly Dictionary<int, int> iconIndex = new Dictionary<int, int>();
        static readonly List<ThemeImage> iconImages = new List<ThemeImage>();

        /// <summary>
        /// The icon an icon button shows (its content's "Icon" image), or null: its icon hidden, or a button that shows a text (the
        /// menu's "MechJeb" button, its arrows beside the text), which a client draws as text.
        /// </summary>
        static Sprite IconSprite(GameObject anchor)
        {
            UIButton b = anchor.GetComponent<UIButton>();
            if (b == null || b.Content == null) return null;
            TMP_Text text = b.Content.GetComponentInChildren<TMP_Text>(false);
            if (text != null && text.enabled && !string.IsNullOrEmpty(text.text)) return null;
            Transform t = b.Content.transform.Find("Icon");
            if (t == null || !t.gameObject.activeSelf) return null;
            Image im = t.GetComponent<Image>();
            return im != null && im.enabled ? im.sprite : null;
        }

        /// <summary>The sprite's index in /icons, read the first time it is asked for; -1 when it can't be read.</summary>
        static int IconIndex(Sprite s)
        {
            int id = s.GetInstanceID();
            if (iconIndex.TryGetValue(id, out int k)) return k;
            byte[] png = PngOf(s, Color.white, out int w, out int h);
            k = png == null ? -1 : iconImages.Count;
            if (png != null) iconImages.Add(new ThemeImage { Png = System.Convert.ToBase64String(png), Width = w, Height = h, Border = s.border });
            iconIndex[id] = k;
            return k;
        }

        // "icons" in a window's layout: each icon button's icon, by ref, an index in /icons
        static void WriteIcons(JsonWriter j, Dictionary<GameObject, Control> anchors)
        {
            j.Open("icons");
            foreach (KeyValuePair<GameObject, Control> a in anchors)
            {
                Sprite s = IconSprite(a.Key);
                if (s == null) continue;
                int k = IconIndex(s);
                if (k >= 0) j.Prop(a.Value.Ref, k);
            }

            j.Close();
        }

        /// <summary>
        /// GET /icons?from=n: the icons the layouts named ("icons" by ref, an index here), from index n (0 when left out), each a PNG
        /// (base64) of the sprite as it is, untinted, with its size: a client tints it with the colour its style part gives text, as
        /// the game tints the icon. An index never changes, so a client asks only for those past the ones it has.
        /// </summary>
        public static string IconsAnswer(int from)
        {
            var j = new JsonWriter().Open().Prop("version", Version).OpenArray("icons");
            for (int i = System.Math.Max(0, from); i < iconImages.Count; i++)
                j.Open().Prop("png", iconImages[i].Png).Prop("width", iconImages[i].Width).Prop("height", iconImages[i].Height).Close();
            return j.CloseArray().Prop("count", iconImages.Count).Close().ToString();
        }
    }
}
