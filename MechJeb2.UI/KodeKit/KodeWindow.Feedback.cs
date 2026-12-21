// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>The feedback widgets (LAYOUTS.md, "Feedback"): a busy bar and spinner, a pending button, pips, a list that sticks to its end, colour swatches and presence.</summary>
    public partial class KodeWindow
    {
        // ---- busy bar and spinner ----

        /// <summary>
        /// The sliding segment of an indeterminate meter, over <paramref name="bar"/>'s track: one <see cref="StyledPart"/>
        /// (<see cref="StyleParts.BusyBar"/>, shown while Busy) moved by a driver that runs only while the meter is busy.
        /// </summary>
        static BusyBarDriver BusyBarIn(UIObject bar)
        {
            Image img = Overlay(bar, "Busy", Vector2.zero, new Vector2(0, 1), Vector2.zero);
            img.sprite = Sprites.Rounded;
            img.type = Image.Type.Sliced;
            RectTransform rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var driver = img.gameObject.AddComponent<BusyBarDriver>();
            driver.Rect = rt;
            driver.Part = StyledPart.Add(img.gameObject, StyleParts.BusyBar, img);
            driver.enabled = false;
            return driver;
        }

        /// <summary>
        /// A small spinner (<see cref="StyleParts.Spinner"/>: a ring with a quarter cut away, turning, dim) in
        /// <paramref name="parent"/>. Whether it shows is its owner's: a <see cref="PartBinder"/> paints its <see cref="SpinnerView.Part"/>
        /// (<see cref="StyleFlags.Busy"/>, as <see cref="Pending"/> does from the button's model); <see cref="SpinnerView.SetBusy"/> only
        /// starts and stops its turning (nothing runs per frame while not busy) and takes its place in the layout (none while not busy).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static SpinnerView Spinner(UIObject parent)
        {
            var go = new GameObject("Spinner", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent.transform, false);
            var le = go.GetComponent<LayoutElement>();
            le.ignoreLayout = true;
            var img = go.GetComponent<Image>();
            img.sprite = SpinnerIcons.Ring;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillAmount = 0.75f;
            img.raycastTarget = false;
            var view = go.AddComponent<SpinnerView>();
            view.Rect = (RectTransform)go.transform;
            view.Layout = le;
            view.Part = StyledPart.Add(go, StyleParts.Spinner, img);
            Styled(go, th => le.preferredWidth = le.preferredHeight = Mathf.Round(th.FontSize * 0.85f));
            view.enabled = false;
            return view;
        }

        // ---- a pending button ----

        /// <summary>
        /// Makes <paramref name="b"/> (made with <c>Button(..., out ButtonModel)</c>) show that its action is under way while
        /// <paramref name="pending"/> says so: the model refuses presses (<see cref="Headless.ButtonModel.Pending"/>) and a spinner
        /// turns before the label. The spinner is painted by a <see cref="PartBinder"/> from the model's button part (Busy); Pending moves
        /// no <see cref="Headless.ButtonModel.PartsVersion"/>, so the window reads <paramref name="pending"/> once a frame while the
        /// button is shown and, when it flips, repaints the binder and starts or stops the spinner's turning. Nothing else runs while it
        /// is not pending.
        /// </summary>
        public UIButton Pending(UIButton b, Headless.ButtonModel model, Func<bool> pending)
        {
            model.Pending = pending;
            SpinnerView spinner = Spinner(b.Content);
            spinner.transform.SetAsFirstSibling();
            var binder = new Headless.PartBinder(model, StyleFlags.Busy);
            binder.Bind(0, 0, spinner.Part);
            (b.gameObject.GetComponent<PendingHandle>() ?? b.gameObject.AddComponent<PendingHandle>()).Model = model;
            GameObject go = b.gameObject;
            bool shown = false;
            syncs.Add(() =>
            {
                if (go == null || !go.activeInHierarchy) return;
                bool now = model.IsPending;
                if (now == shown) return;
                shown = now;
                spinner.SetBusy(now);
                binder.Repaint();
            });
            return b;
        }

        // ---- colour swatches ----

        /// <summary>
        /// A small button that is a colour (a colour picker's preset or recent colour): a thin frame (<see cref="StyleParts.Swatch"/>,
        /// washed by the pointer and the keyboard focus, a binder paints its Disabled) around the colour. Its tooltip is
        /// <paramref name="tip"/>, read when it shows; the agent bridge's id is <paramref name="name"/>. The swatch is made once and
        /// recoloured (<paramref name="fill"/>), never rebuilt, so what it registers with the window stays alive as long as it does.
        /// </summary>
        internal static StyledPart Swatch(UIObject parent, string name, Func<string> tip, Action onClick, out Selectable selectable, out Image fill)
        {
            var go = new GameObject("Swatch", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent.transform, false);
            var frame = go.GetComponent<Image>();
            frame.raycastTarget = true;
            var button = NoSelect(go.GetComponent<Button>());
            button.onClick.AddListener(() => onClick());
            var le = go.GetComponent<LayoutElement>();
            var colour = new GameObject("Color", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = go.layer };
            colour.transform.SetParent(go.transform, false);
            colour.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)colour.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(2, 2);
            rt.offsetMax = new Vector2(-2, -2);
            fill = colour.GetComponent<Image>();
            fill.raycastTarget = false;
            StyledPart part = StyledPart.Add(go, StyleParts.Swatch, frame, button);
            Styled(go, th => le.preferredWidth = le.preferredHeight = Mathf.Round(th.FontSize * 1.4f));
            Tooltips.Add(go, tip);
            go.AddComponent<ButtonName>().Name = ScopeOf(go.transform) + name;
            selectable = button;
            return part;
        }

        // ---- pips ----

        /// <summary>
        /// A small read-only count of icons (<see cref="Headless.PipsModel"/>): each pip a dim circle with the accent over it while
        /// full, or over its left half while it is half full. The model is read once a frame while the pips are shown, and the icons
        /// change only when it did. The tooltip is its sentence ("3.5 of 5").
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Pips(UIObject parent, Headless.PipsModel model)
        {
            Layout row = parent.Add<Layout>("Pips");
            row.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(2).ChildAlignment(TextAnchor.MiddleLeft);
            row.FlexibleLayout(false, false);
            row.Finish();
            var handle = row.gameObject.AddComponent<PipsHandle>();
            handle.Model = model;
            float size = 12;
            var bases = new List<LayoutElement>();
            var fills = new List<Image>();
            var parts = new List<StyledPart>();
            void Size()
            {
                for (int i = 0; i < bases.Count; i++) bases[i].preferredWidth = bases[i].preferredHeight = size;
            }

            // the pips are pooled: made when the count first needs them, never destroyed (each registers a restyle), the extra ones hidden
            void Grow()
            {
                int old = bases.Count;
                for (int i = old; i < model.Count; i++)
                {
                    var go = new GameObject("Pip", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = row.gameObject.layer };
                    go.transform.SetParent(row.transform, false);
                    var back = go.GetComponent<Image>();
                    back.sprite = Sprites.Circle;
                    back.raycastTarget = true;
                    StyledPart.Add(go, StyleParts.Pip, back);
                    var fg = new GameObject("Fill", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = row.gameObject.layer };
                    fg.transform.SetParent(go.transform, false);
                    fg.GetComponent<LayoutElement>().ignoreLayout = true;
                    var rt = (RectTransform)fg.transform;
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = rt.offsetMax = Vector2.zero;
                    var fill = fg.GetComponent<Image>();
                    fill.sprite = Sprites.Circle;
                    fill.type = Image.Type.Filled;
                    fill.fillMethod = Image.FillMethod.Horizontal;
                    fill.fillOrigin = 0;
                    fill.raycastTarget = false;
                    bases.Add(go.GetComponent<LayoutElement>());
                    fills.Add(fill);
                    parts.Add(StyledPart.Add(fg, StyleParts.PipFill, fill));
                }
                if (bases.Count > old) Size();
            }

            // the geometry of the pips (how many show, how much of a half pip is filled); the model's flags are painted by the binder below
            void Arrange()
            {
                Grow();
                for (int i = 0; i < bases.Count; i++)
                {
                    bool shown = i < model.Count;
                    if (bases[i].gameObject.activeSelf != shown) bases[i].gameObject.SetActive(shown);
                    if (!shown) continue;
                    float amount = model.Filled(i) == Headless.PipFill.Half ? 0.5f : 1f;
                    if (fills[i].fillAmount != amount) fills[i].fillAmount = amount;
                }
            }

            Styled(row.gameObject, th =>
            {
                size = Mathf.Round(th.FontSize * 0.95f);
                Size();
            });
            // the sentence's template in the player's language, again after a language switch
            void SetTemplates()
            {
                model.OfTemplate = RawTag(KodeKitHost.LocPrefix + "PipsOf");
                model.LabelledTemplate = RawTag(KodeKitHost.LocPrefix + "PipsLabelledOf");
            }

            SetTemplates();
            Behaviour.AddRelocalize(SetTemplates);
            // the view's handler is subscribed before the binder's, so the pool has grown when the binder paints it
            Arrange();
            model.PartsChanged += () =>
            {
                if (row != null) Arrange();
            };
            new Headless.PartBinder(model, StyleFlags.On).BindRows(Headless.PipsModel.PipSlot, i => i < parts.Count ? parts[i] : null);
            GameObject self = row.gameObject;
            syncs.Add(() =>
            {
                // hidden (its setting off, a folded section): not read
                if (self == null || !self.activeInHierarchy) return;
                model.Sync();
            });
            Tooltips.Add(row.gameObject, () => model.Text);
            Record(parent, row.gameObject, SpecKinds.Pips, model);
            return row;
        }

        // the raw text of the PipsOf and PipsLabelledOf keys, their <<1>>, <<2>> (and <<3>>, the label) kept for the model to
        // fill; the model's English when a key is missing
        static string RawTag(string tag)
        {
            return KSP.Localization.Localizer.TryGetStringByTag(tag, out string s) && !string.IsNullOrEmpty(s) ? s : null;
        }

        /// <summary>Pips of <paramref name="count"/> with <paramref name="value"/> filled, and their model.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Pips(UIObject parent, Func<double> value, int count, out Headless.PipsModel model, bool halves = false, string label = null)
        {
            model = PipsModelOf(value, count, halves, label);
            return Pips(parent, model);
        }

        // the pips' model, named by its label as shown (it follows a language switch)
        Headless.PipsModel PipsModelOf(Func<double> value, int count, bool halves, string label)
        {
            var m = new Headless.PipsModel(value, count, halves);
            if (label != null)
            {
                m.Label = ShownLabel(label);
                Behaviour.AddRelocalize(() => m.Label = ShownLabel(label));
            }
            return m;
        }
    }

    /// <summary>The model of a button made pending (<see cref="KodeWindow.Pending"/>), for the agent bridge: a pending button is listed busy.</summary>
    public sealed class PendingHandle : MonoBehaviour
    {
        public Headless.ButtonModel Model;
    }

    /// <summary>A pips row's model, for the agent bridge and tests.</summary>
    public sealed class PipsHandle : MonoBehaviour
    {
        public Headless.PipsModel Model;
    }

    /// <summary>
    /// Slides an indeterminate meter's segment along its track (<see cref="StyleParts.BusyBar"/>). It runs only while the meter is
    /// busy: <see cref="SetBusy"/> turns its <c>Update</c> on and off, and an idle bar costs nothing. No garbage per frame.
    /// </summary>
    public sealed class BusyBarDriver : MonoBehaviour
    {
        /// <summary>Seconds one pass takes.</summary>
        public const float Period = 1.4f;

        /// <summary>The segment's width as a fraction of the track.</summary>
        public const float Width = 0.3f;

        internal RectTransform Rect;
        internal StyledPart Part;

        /// <summary>Whether the bar is shown and moving.</summary>
        public bool Busy { get; private set; }

        public void SetBusy(bool busy)
        {
            if (busy == Busy) return;
            Busy = busy;
            Part.Set(StyleFlags.Busy, busy);
            enabled = busy;
            if (busy) Move();
        }

        void Update() => Move();

        void Move()
        {
            float t = Time.unscaledTime / Period;
            t -= Mathf.Floor(t);
            // from just off the left end to just off the right one, clipped to the track
            float left = -Width + t * (1 + Width);
            Rect.anchorMin = new Vector2(Mathf.Max(0, left), 0);
            Rect.anchorMax = new Vector2(Mathf.Min(1, left + Width), 1);
        }
    }

    /// <summary>The spinner's ring, drawn once like KodeUI's sprites (it has a disc but no ring).</summary>
    public static class SpinnerIcons
    {
        static Sprite ring;

        // Unity's == (not ??): a sprite destroyed with its scene's objects is made again
        /// <summary>A white anti-aliased ring (tint it).</summary>
        public static Sprite Ring => ring != null ? ring : ring = Make();

        static Sprite Make()
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2((x + 0.5f) / n - 0.5f, (y + 0.5f) / n - 0.5f);
                float d = Mathf.Abs(p.magnitude - 0.38f) - 0.07f;
                px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(0.5f - d * n));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100);
        }
    }

    /// <summary>
    /// A small turning ring (<see cref="KodeWindow.Spinner"/>); its <c>Update</c> runs only while busy. It paints nothing: its owner's
    /// <see cref="PartBinder"/> does, through <see cref="Part"/>'s Busy flag.
    /// </summary>
    public sealed class SpinnerView : MonoBehaviour
    {
        internal RectTransform Rect;
        internal LayoutElement Layout;

        /// <summary>The painted part: what the owner binds the Busy flag of.</summary>
        public StyledPart Part { get; internal set; }

        public bool Busy { get; private set; }

        /// <summary>Starts or stops the turning, and takes (or gives back) its place in its row: a spinner at rest takes no room, so a label stays centred.</summary>
        public void SetBusy(bool busy)
        {
            if (busy == Busy) return;
            Busy = busy;
            if (Layout != null) Layout.ignoreLayout = !busy;
            enabled = busy;
            if (busy) Turn();
        }

        void Update() => Turn();

        void Turn() => Rect.localRotation = Quaternion.Euler(0, 0, -(Time.unscaledTime * 420f % 360f));
    }

    /// <summary>A scroll list that sticks to its end (<see cref="ScrollListExtensions.StickToBottom"/>).</summary>
    public static class ScrollListExtensions
    {
        /// <summary>
        /// Makes <paramref name="list"/> (made by <c>KodeWindow.ScrollList</c>) keep its end in view while rows are added
        /// (<see cref="Headless.ScrollAreaModel.StickToBottom"/>): a player who scrolls away is left where they are, and a "New lines"
        /// button over the bottom edge shows while there are rows they have not seen; it scrolls to the end and follows again.
        /// </summary>
        public static ScrollView StickToBottom(this ScrollView list)
        {
            ScrollAreaView view = list.GetComponent<ScrollAreaView>();
            if (view == null) return list;
            Headless.ScrollAreaModel model = view.Model;
            model.StickToBottom = true;
            WindowBehaviour wb = list.GetComponentInParent<WindowBehaviour>();
            const string key = KodeKitHost.LocPrefix + "ScrollNewLines";
            UIButton jump = KodeWindow.Button(list, key, () => model.Press(Headless.ScrollAreaModel.JumpSlot, 0, KodeWindow.Pointer), false);
            jump.name = "NewLines";
            var rt = (RectTransform)jump.transform;
            (jump.gameObject.GetComponent<LayoutElement>() ?? jump.gameObject.AddComponent<LayoutElement>()).ignoreLayout = true;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(0, 6);
            // it has no layout parent: its own size is what its text and arrow ask for
            var fit = jump.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var chevron = new GameObject("Chevron", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = jump.gameObject.layer };
            chevron.transform.SetParent(jump.Content.transform, false);
            chevron.GetComponent<Image>().sprite = Sprites.ChevronDown;
            chevron.GetComponent<Image>().raycastTarget = false;
            var cle = chevron.GetComponent<LayoutElement>();
            cle.preferredWidth = cle.preferredHeight = 10;
            KodeWindow.Styled(jump.gameObject, th => chevron.GetComponent<Image>().color = th.Button.TextColor);
            model.JumpLabel = KodeWindow.Loc(key);
            wb?.AddRelocalize(() => model.JumpLabel = KodeWindow.Loc(key));
            // the model's parts can change inside the canvas's rebuild (the content's size read in its dimension callback, when it shrank
            // so its end is in view): the button is shown or hidden after that rebuild, as Unity can't change a rebuilt graphic then
            var later = list.gameObject.AddComponent<ActiveLater>();
            void Show()
            {
                if (jump == null) return;
                if (CanvasUpdateRegistry.IsRebuildingLayout() || CanvasUpdateRegistry.IsRebuildingGraphics())
                {
                    later.Set(jump.gameObject, model.HasNewContent);
                    return;
                }
                // a change outside a rebuild wins over one still waiting
                later.enabled = false;
                if (jump.gameObject.activeSelf != model.HasNewContent) jump.gameObject.SetActive(model.HasNewContent);
            }

            model.PartsChanged += Show;
            Show();
            return list;
        }

        // sets an object active or not in the next LateUpdate (enabled only while one is waiting)
        sealed class ActiveLater : MonoBehaviour
        {
            GameObject target;
            bool active;

            void Awake() => enabled = false;

            public void Set(GameObject go, bool on)
            {
                target = go;
                active = on;
                enabled = true;
            }

            void LateUpdate()
            {
                enabled = false;
                if (target != null && target.activeSelf != active) target.SetActive(active);
            }
        }
    }

    /// <summary>
    /// Presence (<see cref="Headless.PresenceModel"/>): an object that fades or slides in and out. The model keeps the timing and
    /// the view only draws it: it hands the object's alpha (a CanvasGroup) or its position the model's progress, keeps the object
    /// active while <see cref="Headless.PresenceModel.Present"/> and ticks the model once a frame only while a phase runs. With
    /// <see cref="Headless.PresenceModel.Animations"/> off (the default) the object simply appears and goes.
    /// </summary>
    public static class Presence
    {
        /// <summary>
        /// Fades <paramref name="go"/> with <paramref name="model"/>. It takes the model's state now: a model that is Hidden hides
        /// the object, and <see cref="Headless.PresenceModel.Show"/> brings it back.
        /// </summary>
        public static PresenceView Fade(GameObject go, Headless.PresenceModel model) => Make(go, model, false, default(Vector2));

        /// <summary>
        /// Slides <paramref name="rect"/> in from <paramref name="from"/> (an offset from where it rests, in canvas units) with its
        /// fade, and back out.
        /// </summary>
        public static PresenceView Slide(RectTransform rect, Headless.PresenceModel model, Vector2 from) => Make(rect.gameObject, model, true, from);

        static PresenceView Make(GameObject go, Headless.PresenceModel model, bool slide, Vector2 from)
        {
            var view = go.GetComponent<PresenceView>() ?? go.AddComponent<PresenceView>();
            view.Attach(model, slide, from);
            return view;
        }
    }

    /// <summary>The drawing of a <see cref="Headless.PresenceModel"/> on one object (<see cref="Presence"/>); its <c>Update</c> runs only while a phase does.</summary>
    public sealed class PresenceView : MonoBehaviour
    {
        Headless.PresenceModel model;
        CanvasGroup group;
        RectTransform rect;
        Vector2 rest, from;
        bool slide;

        public Headless.PresenceModel Model => model;

        /// <summary>Brings the object in on the view's clock (<c>Time.unscaledTime</c>, the one it ticks the model with). False when it is there or coming.</summary>
        public bool Show() => model.Show(Time.unscaledTime);

        /// <summary>Sends the object out on the view's clock (<c>Time.unscaledTime</c>). False when it is not there or going.</summary>
        public bool Hide() => model.Hide(Time.unscaledTime);

        internal void Attach(Headless.PresenceModel m, bool slideIn, Vector2 offset)
        {
            if (model != null) model.Changed -= Apply;
            model = m;
            slide = slideIn;
            from = offset;
            group = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            rect = (RectTransform)transform;
            rest = rect.anchoredPosition;
            m.Changed += Apply;
            Apply();
        }

        void OnDestroy()
        {
            if (model != null) model.Changed -= Apply;
        }

        // the object as the model has it: kept while present, faded (and moved) by the progress, ticking only while a phase runs
        void Apply()
        {
            if (this == null) return;
            bool present = model.Present;
            float p = model.Progress;
            group.alpha = p;
            group.blocksRaycasts = group.interactable = model.Shown;
            if (slide) rect.anchoredPosition = Vector2.LerpUnclamped(rest + from, rest, p);
            if (gameObject.activeSelf != present) gameObject.SetActive(present);
            enabled = model.Animating;
        }

        void Update() => model.Tick(Time.unscaledTime);
    }
}
