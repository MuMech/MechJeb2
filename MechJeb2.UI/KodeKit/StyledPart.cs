using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// The skin's rule sheets (<see cref="StyleSheet"/>, <see cref="Skins"/>) on a live theme: its palette, its compiled sheet and the
    /// sprites the sheet names, made once per theme at its first use.
    /// </summary>
    public static class Styling
    {
        /// <summary>The colours a theme gives its skin's rules.</summary>
        public static SkinPalette PaletteOf(Theme th)
        {
            ElementStyle normal = th.Role(ButtonRole.Normal), primary = th.Role(ButtonRole.Primary), danger = th.Role(ButtonRole.Danger),
                selected = th.Role(ButtonRole.Selected);
            return new SkinPalette
            {
                Name = th.Name,
                Text = C(th.Text), Dim = C(th.Dim), Header = C(th.Header), Accent = C(th.Accent), AccentText = C(th.AccentText),
                NormalFill = C(normal.Tint), NormalText = C(normal.TextColor),
                PrimaryFill = C(primary.Tint), PrimaryText = C(primary.TextColor),
                DangerFill = C(danger.Tint), DangerText = C(danger.TextColor),
                SelectedFill = C(selected.Tint), SelectedText = C(selected.TextColor),
                FieldText = C(th.Field.TextColor), Bad = C(th.Bad), Good = C(th.Good), Warn = C(th.Warn), Caution = C(th.Caution)
            };
        }

        /// <summary>
        /// The theme's sheet: its skin's rules over its palette (<see cref="Skins.Build"/>), then the theme's own (<see cref="Theme.Rules"/>),
        /// built at the first use and after a rule is added.
        /// </summary>
        public static StyleSheet SheetOf(Theme th) => th.authored.Sheet ?? th.authored.Build(Skins.Build(PaletteOf(th)));

        /// <summary>The theme's sprite for its sheet's sprite <paramref name="index"/> (-1: none).</summary>
        public static Sprite SpriteOf(Theme th, int index)
        {
            if (index < 0) return null;
            StyleSheet sheet = SheetOf(th);
            if (th.styleSprites == null || th.styleSpritesOf != sheet)
            {
                var sprites = new Sprite[sheet.Sprites.Count];
                for (int i = 0; i < sprites.Length; i++) sprites[i] = Resolve(th, sheet.Sprites[i]);
                th.styleSprites = sprites;
                th.styleSpritesOf = sheet;
            }
            return th.styleSprites[index];
        }

        static Sprite Resolve(Theme th, string id)
        {
            switch (id)
            {
                case SpriteIds.Pill: return Sprites.Pill;
                case SpriteIds.PillOutline: return Sprites.PillOutline;
                case SpriteIds.Rounded: return Sprites.Rounded;
                case SpriteIds.Frame: return Sprites.RoundedBox(3, 2, new Color(1, 1, 1, 0), Color.white);
                case SpriteIds.RoleNormal: return th.Role(ButtonRole.Normal).Normal;
                case SpriteIds.RolePrimary: return th.Role(ButtonRole.Primary).Normal;
                case SpriteIds.RoleDanger: return th.Role(ButtonRole.Danger).Normal;
                case SpriteIds.RoleSelected: return th.Role(ButtonRole.Selected).Normal;
                case SpriteIds.RoleNormalHover: return HoverOf(th.Role(ButtonRole.Normal));
                case SpriteIds.RoleNormalPress: return PressOf(th.Role(ButtonRole.Normal));
                case SpriteIds.RoleDangerHover: return HoverOf(th.Role(ButtonRole.Danger));
                case SpriteIds.RoleDangerPress: return PressOf(th.Role(ButtonRole.Danger));
                case SpriteIds.ChevronDown: return Sprites.ChevronDown;
                case SpriteIds.ChevronRight: return ChevronRight;
                default:
                    KodeLog.Warning("style sheet " + th.Name + ": no sprite " + id);
                    return null;
            }
        }

        static Sprite chevronRight;

        /// <summary>
        /// KodeUI's <see cref="Sprites.ChevronDown"/> turned a quarter turn anticlockwise, pointing right: the same shape drawn on the
        /// same 32 px grid (a quarter turn maps its pixel centres onto each other), so it shows as the down chevron turned by its object.
        /// </summary>
        static Sprite ChevronRight
        {
            get
            {
                if (chevronRight != null) return chevronRight;
                const int n = 32;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // the quarter turn takes the down chevron's point (u, v) to (1 - v, u): this pixel shows its point (y, 1 - x)
                    var p = new Vector2((y + 0.5f) / n, 1 - (x + 0.5f) / n);
                    float d = Mathf.Min(Segment(p, new Vector2(0.2f, 0.64f), new Vector2(0.5f, 0.34f)), Segment(p, new Vector2(0.5f, 0.34f), new Vector2(0.8f, 0.64f))) -
                              0.13f / 2;
                    px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(0.5f - d * n));
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return chevronRight = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100);
            }
        }

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + t * ab)).magnitude;
        }

        // a role's sprite under the pointer and pressed, as uGUI's sprite swap shows them: its own, or the one before it
        static Sprite HoverOf(ElementStyle s) => s.Highlight != null ? s.Highlight : s.Normal;
        static Sprite PressOf(ElementStyle s) => s.Active != null ? s.Active : HoverOf(s);

        public static StyleColor C(Color c) => new StyleColor(c.r, c.g, c.b, c.a);
        public static Color C(StyleColor c) => new Color(c.R, c.G, c.B, c.A);
    }

    /// <summary>
    /// A graphic painted from its skin's rule table (<see cref="StyleTable"/>) by part name and state flags: KodeKit's widget looks
    /// beyond <see cref="InstantTint"/>.
    /// <list type="bullet">
    /// <item>The widget sets On (and Invalid) from its model; the pointer sets Hover and Press, uGUI's selection Focus, and the
    /// Selectable's <c>interactable</c> (with its CanvasGroups) Disabled, caught by one shared check a frame, as InstantTint did. A part
    /// with no Selectable that follows its groups (<see cref="FollowGroups"/>) takes Disabled from them, on their change events.</item>
    /// <item>Every change paints from the table: an array index, no rule matching, no allocation. The state tint goes to the canvas
    /// renderer, so hover and press rebuild no mesh; the fill, sprite, text colour and weight are written only when they change.</item>
    /// <item>A part with a Selectable takes over its transition (None) and turns its InstantTint off: the rules have its states. A
    /// fade-only part (<see cref="Fade"/>: a plain button, whose look is the theme's) paints only the opacity and leaves both.</item>
    /// <item>Followers (a switch's knob, a tab's underline) take their owner's flags with their own part's rules.</item>
    /// <item>The window repaints its parts after its restyles (a skin switch): the new theme's table, the whole look written again.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StyledPart : UIBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
        ISelectHandler, IDeselectHandler, Headless.IPartPaint, Headless.IBoundPart
    {
        string part;

        /// <summary>The model whose part a <see cref="Headless.PartBinder"/> paints here (null: none), and that part's slot and item.</summary>
        public Headless.IPartProps BoundModel { get; private set; }

        public int BoundSlot { get; private set; } = -1;

        public int BoundItem { get; private set; } = -1;

        /// <summary>The name of the model's part painted here (<see cref="Headless.PartSlot.PartName"/>; allocates for a repeated slot), null when unbound.</summary>
        public string BoundPartName =>
            BoundModel != null && BoundSlot >= 0 && BoundSlot < BoundModel.SlotCount ? BoundModel.Slot(BoundSlot).PartName(BoundItem) : null;

        void Headless.IBoundPart.BoundTo(Headless.IPartProps model, int slot, int item)
        {
            BoundModel = model;
            BoundSlot = slot;
            BoundItem = item;
        }
        Image image;
        // a fade-only part that also paints this image's fill (PaintFill): nothing else of the image is written
        Image fillImage;
        // the part's own colours (data, not a state): the fill multiplied by OwnFill, the text OwnText instead of its rules'
        Color? ownFill, ownText, textBefore;
        Selectable selectable;
        TMP_Text[] labels;
        Image[] icons;
        CanvasGroup group;
        List<StyledPart> followers;
        Theme theme;
        StyleTable table;
        WindowBehaviour window;

        // the widget's flags (On, Invalid; Focus for a part a widget focuses itself) and the pointer's and selection's
        StyleFlags flags;
        bool inside, down, selected, paintedInteractable, tracked;

        // a part that paints only the fade (Fade): the Selectable keeps its transition; a CanvasGroup it didn't make is its owner's
        bool fadeOnly, groupOwned;
        float hostAlpha = 1;

        // a part with no Selectable that follows the CanvasGroups above it (FollowGroups), and their answer at their last change
        bool followsGroups, groupsAllow = true;
        int painted = -1;
        StyleLook look;

        static readonly List<StyledPart> live = new List<StyledPart>();
        static Watcher watcher;
        static readonly TMP_Text[] NoLabels = new TMP_Text[0];
        static readonly Image[] NoIcons = new Image[0];
        static readonly List<CanvasGroup> groups = new List<CanvasGroup>();

        /// <summary>
        /// Whether the CanvasGroups on <paramref name="t"/> and above it allow interaction, as a Selectable reads them: an enabled group
        /// that isn't interactable refuses, and one that ignores its parent groups ends the walk.
        /// </summary>
        public static bool GroupsAllow(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                t.GetComponents(groups);
                bool stop = false;
                foreach (CanvasGroup g in groups)
                {
                    if (!g.enabled) continue;
                    if (!g.interactable) return false;
                    if (g.ignoreParentGroups) stop = true;
                }
                if (stop) break;
            }
            return true;
        }

        /// <summary>The part's name in its skin's sheet (<see cref="StyleParts"/>); a new name repaints it at once.</summary>
        public string Part
        {
            get => part;
            set
            {
                if (value == part) return;
                part = value;
                if (theme != null) Use(theme);
            }
        }

        /// <summary>The flags the part is painted with now, the pointer's and Disabled included.</summary>
        public StyleFlags Flags => Current();

        /// <summary>The look painted now (for tests).</summary>
        public StyleLook Look => look;

        /// <summary>The graphic it paints.</summary>
        public Image Image => image;

        /// <summary>
        /// An empty object under <paramref name="parent"/> (a graphic it paints, or that graphic's parent) to hold a part: off the
        /// pointer's path (events go up from the graphic hit, never down), so a raycast text keeps its press for its parents (a
        /// window's drag, a tooltip's hover).
        /// </summary>
        public static GameObject Holder(Transform parent)
        {
            var go = new GameObject("Style", typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return go;
        }

        /// <summary>
        /// Paints <paramref name="img"/> (on <paramref name="go"/>, which gets the part) as <paramref name="partName"/>, with
        /// <paramref name="s"/>'s states when given, and the texts and icons whose colour the part's rules set. Registers with the
        /// window, which repaints it after a skin switch.
        /// </summary>
        public static StyledPart Add(GameObject go, string partName, Image img, Selectable s = null, TMP_Text[] texts = null, Image[] iconImages = null)
        {
            StyledPart p = go.GetComponent<StyledPart>() ?? go.AddComponent<StyledPart>();
            // a fade-only part made whole (a plain button given a role, a title icon): it repaints after the restyles added since the
            // button was made (its icon's colour), as a part added now does
            bool wasFade = p.fadeOnly;
            p.Init(partName, img, s, texts, iconImages, false);
            if (s != null)
            {
                s.targetGraphic = img;
                s.transition = Selectable.Transition.None;
                InstantTint.Off(s);
            }
            if (wasFade && p.window != null) p.window.MovePartLast(p);
            p.Register();
            return p;
        }

        // the part's name, graphics and selectable; the group is looked at again (a fade-only part made whole owns the one it finds)
        void Init(string partName, Image img, Selectable s, TMP_Text[] texts, Image[] iconImages, bool fade)
        {
            part = partName;
            image = img;
            selectable = s;
            labels = texts ?? NoLabels;
            icons = iconImages ?? NoIcons;
            fadeOnly = fade;
            fillImage = null;
            group = null;
            if (s != null && isActiveAndEnabled) Track(true);
        }

        /// <summary>
        /// A part that paints only the opacity of <paramref name="go"/> as <paramref name="partName"/>'s rules set it (a plain
        /// button fading while <paramref name="s"/> is disabled), over a look that stays the theme's: no graphic, text or icon, and
        /// <paramref name="s"/> keeps its own transition. Its CanvasGroup is made when the opacity first leaves 1; a group already on
        /// <paramref name="go"/> is its owner's (the <c>Dim</c> look option of a property grid's cell) and is left alone. <see cref="Add"/> on the
        /// same object later makes it a whole part (a role). A part already whole is returned as it is.
        /// </summary>
        public static StyledPart Fade(GameObject go, string partName, Selectable s)
        {
            StyledPart existing = go.GetComponent<StyledPart>();
            if (existing != null && !existing.fadeOnly) return existing;
            StyledPart p = existing ?? go.AddComponent<StyledPart>();
            p.Init(partName, null, s, null, null, true);
            p.Register();
            return p;
        }

        /// <summary>
        /// A fade-only part (<see cref="Fade"/>) that also paints <paramref name="img"/>'s fill from its rules: a state look on a
        /// button that keeps the theme's sprite and its Selectable's transition (a selection grid's chosen cell, the current waypoint).
        /// Only the fill is written, the sprite, the tint and the texts stay the theme's. A whole part is left as it is.
        /// </summary>
        public StyledPart PaintFill(Image img)
        {
            if (!fadeOnly || img == fillImage) return this;
            fillImage = img;
            if (theme != null) Paint(true);
            return this;
        }

        /// <summary>
        /// The part's own colour, multiplied into the fill its rules give (data, not a state: a legend's series colour); null: the rules'
        /// fill alone.
        /// </summary>
        public Color? OwnFill
        {
            get => ownFill;
            set
            {
                if (value == ownFill) return;
                ownFill = value;
                Image target = image ?? fillImage;
                if (table != null && target != null) target.color = FillOf(look);
            }
        }

        /// <summary>
        /// The part's own text colour, shown instead of the text its rules give (data, not a state: a custom window's read-out colour);
        /// null: the rules' text.
        /// </summary>
        public Color? OwnText
        {
            get => ownText;
            set
            {
                if (value == ownText) return;
                ownText = value;
                if (table == null || !(look.SetsText || value.HasValue || textBefore.HasValue)) return;
                // with no text rule, the colour the texts had before the first own one is what a clear puts back
                if (value.HasValue && !look.SetsText && !textBefore.HasValue)
                    textBefore = labels.Length > 0 ? labels[0].color : icons.Length > 0 ? icons[0].color : (Color?)null;
                Color c = ownText ?? (look.SetsText || !textBefore.HasValue ? Styling.C(look.Text) : textBefore.Value);
                if (!value.HasValue) textBefore = null;
                for (int k = 0; k < labels.Length; k++) labels[k].color = c;
                for (int k = 0; k < icons.Length; k++) icons[k].color = c;
            }
        }

        Color FillOf(StyleLook l) => ownFill.HasValue ? ownFill.Value * Styling.C(l.Fill) : Styling.C(l.Fill);

        /// <summary>
        /// The keyboard-focus frame of a field or a dialog's button: one sprite and the accent in every skin
        /// (<see cref="StyleParts.FocusFrame"/>), over <paramref name="owner"/>'s rect grown by <paramref name="outset"/> px, outside
        /// its layout. Shown while its Focus flag is set.
        /// </summary>
        public static StyledPart FocusFrame(Transform owner, float outset)
        {
            var go = new GameObject("Focus", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = owner.gameObject.layer };
            go.transform.SetParent(owner, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-outset, -outset);
            rt.offsetMax = new Vector2(outset, outset);
            var frame = go.GetComponent<Image>();
            frame.raycastTarget = false;
            return Add(go, StyleParts.FocusFrame, frame);
        }

        /// <summary>
        /// For a part with no Selectable (a range slider, a split's handle, a canvas's node): paints Disabled while a CanvasGroup
        /// above it refuses interaction (<see cref="GroupsAllow(Transform)"/>), as a Selectable shows it. The groups are read again on
        /// their change events, when the part is enabled and when it moves under another parent: no check a frame. Its view gives
        /// <see cref="GroupsAllowed"/> to its model's enabled function, so a drag or a key under a group that is off is refused. A part
        /// with a Selectable has its groups through it and is left as it is.
        /// </summary>
        public StyledPart FollowGroups()
        {
            if (selectable != null || followsGroups) return this;
            followsGroups = true;
            if (ReadGroups()) Paint(false);
            return this;
        }

        /// <summary>Whether the CanvasGroups above the part allowed interaction at their last change (true for a part that doesn't follow them).</summary>
        public bool GroupsAllowed => groupsAllow;

        // the groups' answer read again; true when it changed. The part's own fade group fires the change event on it too: an equal
        // answer paints nothing
        bool ReadGroups()
        {
            if (!followsGroups) return false;
            bool now = GroupsAllow(transform);
            if (now == groupsAllow) return false;
            groupsAllow = now;
            return true;
        }

        protected override void OnCanvasGroupChanged()
        {
            if (ReadGroups()) Paint(false);
        }

        protected override void OnTransformParentChanged()
        {
            base.OnTransformParentChanged();
            if (ReadGroups()) Paint(false);
        }

        /// <summary>A part on <paramref name="go"/> that takes this part's flags (its own rules).</summary>
        public StyledPart Follower(GameObject go, string partName, Image img)
        {
            StyledPart f = go.GetComponent<StyledPart>() ?? go.AddComponent<StyledPart>();
            f.part = partName;
            f.image = img;
            f.labels = NoLabels;
            f.icons = NoIcons;
            f.flags = Current() & ~(StyleFlags.Hover | StyleFlags.Press);
            if (followers == null) followers = new List<StyledPart>();
            followers.Add(f);
            f.Register();
            return f;
        }

        // with the window, which repaints the part on a skin switch; painted now with the window's theme
        void Register()
        {
            if (window == null)
            {
                window = GetComponentInParent<WindowBehaviour>();
                if (window != null) window.AddPart(this);
            }
            Restyle();
        }

        /// <summary>Paints the part with its window's theme (Theme.Current outside a window), every value written.</summary>
        public void Restyle()
        {
            if (this == null) return; // destroyed with its widget; its window's restyle list still holds it
            Use(window != null ? window.Theme ?? KodeWindow.ThemeNow : KodeWindow.ThemeNow);
        }

        /// <summary>Sets or clears a widget flag (On, Invalid, Focus) and repaints when the look changes.</summary>
        public void Set(StyleFlags flag, bool on)
        {
            StyleFlags f = on ? flags | flag : flags & ~flag;
            if (f == flags) return;
            flags = f;
            Paint(false);
        }

        /// <summary>
        /// Sets the widget flags of <paramref name="mask"/> to those of <paramref name="set"/> in one call (a <c>PartBinder</c>
        /// painting a model's part flags), leaving the others, and repaints when the look changes.
        /// </summary>
        public void SetWidgetFlags(StyleFlags set, StyleFlags mask)
        {
            if (this == null) return; // destroyed with its widget; a binder still holds it
            StyleFlags f = (flags & ~mask) | (set & mask);
            if (f == flags) return;
            flags = f;
            Paint(false);
        }

        /// <summary>The widget flags set now (not the pointer's, the selection's or the Selectable's).</summary>
        public StyleFlags WidgetFlags => flags;

        /// <summary>Paints the part with <paramref name="th"/>'s sheet, every value written (a skin switch, a new part name).</summary>
        public void Use(Theme th)
        {
            if (th == null) return;
            theme = th;
            table = Styling.SheetOf(th).Table(part);
            if (selectable != null && !fadeOnly)
            {
                // a restyle of the widget under the part (its skin look: sprite swap or InstantTint) gave the Selectable a transition again
                selectable.transition = Selectable.Transition.None;
                InstantTint.Off(selectable);
            }
            Paint(true);
        }

        StyleFlags Current()
        {
            StyleFlags f = flags;
            if (inside) f |= StyleFlags.Hover;
            if (down) f |= StyleFlags.Press;
            if (selected) f |= StyleFlags.Focus;
            if (selectable != null ? !paintedInteractable : !groupsAllow) f |= StyleFlags.Disabled;
            return f;
        }

        /// <summary>
        /// An alpha the part's host lays over its look, as a dimmed option's field (<see cref="KodeWindow.PropertyGrid.Dim"/>): the
        /// part's group shows the look's alpha times this, so the host's dim and the part's own disabled fade share one group.
        /// </summary>
        public float HostAlpha
        {
            get => hostAlpha;
            set
            {
                if (hostAlpha == value) return;
                hostAlpha = value;
                WriteAlpha();
            }
        }

        // the part with all it holds (its texts, icons and overlays), as uGUI fades a group; made only once it fades (no group reads
        // as 1), and a fade-only part leaves a group it found to that group's owner
        void WriteAlpha()
        {
            float a = (look.SetsAlpha ? look.Alpha : 1) * hostAlpha;
            if (group == null)
            {
                group = GetComponent<CanvasGroup>();
                bool made = group == null && a != 1;
                if (made) group = gameObject.AddComponent<CanvasGroup>();
                groupOwned = made || !fadeOnly;
            }
            if (group != null && groupOwned) group.alpha = a;
        }

        void Paint(bool force)
        {
            if (table == null) return;
            if (selectable != null) paintedInteractable = selectable.IsInteractable();
            StyleFlags f = Current();
            int i = (int)f;
            if (!force && i == painted) return;
            StyleLook l = table[f];
            bool all = force || painted < 0;
            StyleLook old = look;
            painted = i;
            look = l;
            if (image != null)
            {
                if (l.SetsSprite && (all || l.SpriteIndex != old.SpriteIndex || !old.SetsSprite))
                {
                    Sprite sp = Styling.SpriteOf(theme, l.SpriteIndex);
                    image.sprite = sp;
                    image.type = sp != null && sp.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                }
                // the fill only when it changes: a click's flash (ClickFlash) fades the fill and must not be cut by a hover
                if (all || l.Fill != old.Fill) image.color = FillOf(l);
                if (all || l.Tint != old.Tint) image.canvasRenderer.SetColor(Styling.C(l.Tint));
                if (l.SetsHidden && (all || l.Hidden != old.Hidden)) image.enabled = !l.Hidden;
            }
            else if (fillImage != null && (all || l.Fill != old.Fill)) fillImage.color = FillOf(l);
            if (l.SetsText && (all || l.Text != old.Text))
            {
                Color c = ownText ?? Styling.C(l.Text);
                for (int k = 0; k < labels.Length; k++) labels[k].color = c;
                for (int k = 0; k < icons.Length; k++) icons[k].color = c;
            }
            if (l.SetsBold && (all || l.Bold != old.Bold))
                for (int k = 0; k < labels.Length; k++)
                    labels[k].fontStyle = l.Bold ? labels[k].fontStyle | FontStyles.Bold : labels[k].fontStyle & ~FontStyles.Bold;
            if (l.SetsAlpha && (all || l.Alpha != old.Alpha || !old.SetsAlpha)) WriteAlpha();
            if (followers == null) return;
            StyleFlags owned = f & ~(StyleFlags.Hover | StyleFlags.Press);
            for (int k = 0; k < followers.Count; k++)
            {
                StyledPart fo = followers[k];
                if (fo == null || fo.flags == owned) continue;
                fo.flags = owned;
                fo.Paint(false);
            }
        }

        // in the shared check of interactable changes while enabled, for a part with a Selectable
        void Track(bool on)
        {
            if (on == tracked) return;
            tracked = on;
            if (!on)
            {
                live.Remove(this);
                return;
            }
            live.Add(this);
            if (watcher != null) return;
            var go = new GameObject("KodeKit StyledPart");
            DontDestroyOnLoad(go);
            watcher = go.AddComponent<Watcher>();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            inside = down = false;
            if (selectable != null) Track(true);
            // a disabled part gets no group change events
            ReadGroups();
            // the whole look again: a graphic shown again may have lost its canvas renderer's tint
            Paint(true);
        }

        protected override void OnDisable()
        {
            Track(false);
            base.OnDisable();
        }

        public void OnPointerEnter(PointerEventData e)
        {
            inside = true;
            Paint(false);
        }

        public void OnPointerExit(PointerEventData e)
        {
            inside = false;
            Paint(false);
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            down = true;
            Paint(false);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            down = false;
            Paint(false);
        }

        public void OnSelect(BaseEventData e)
        {
            selected = true;
            Paint(false);
        }

        public void OnDeselect(BaseEventData e)
        {
            selected = false;
            Paint(false);
        }

        /// <summary>Repaints the parts whose Selectable became (non-)interactable since their last paint: a field read each.</summary>
        sealed class Watcher : MonoBehaviour
        {
            void LateUpdate()
            {
                for (int i = 0; i < live.Count; i++)
                {
                    StyledPart p = live[i];
                    if (p.selectable != null && p.selectable.IsInteractable() != p.paintedInteractable) p.Paint(false);
                }
            }
        }
    }
}
