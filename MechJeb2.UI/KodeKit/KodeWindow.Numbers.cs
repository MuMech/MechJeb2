using System;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// A range slider as the window drew it: one track, an indicator between two thumbs. Its behaviour is <see cref="Model"/>
    /// (<see cref="Headless.RangeSliderModel"/>); this only places the thumbs where the model says and turns a press and a drag on the
    /// track or a thumb into the model's calls.
    /// </summary>
    public sealed class RangeSliderView : MonoBehaviour
    {
        internal RectTransform Area;
        internal Image Fill;
        internal Image[] Thumbs;

        /// <summary>The behaviour this draws.</summary>
        public Headless.RangeSliderModel Model { get; internal set; }

        /// <summary>The thumbs' places on the track, from the model's values as last read.</summary>
        internal void Refresh()
        {
            if (Model == null || Area == null) return;
            Headless.FloatRange r = Model.Shown;
            float a = Model.Scale.ToUnit(r.Low), b = Model.Scale.ToUnit(r.High);
            Place(Thumbs[0].rectTransform, a);
            Place(Thumbs[1].rectTransform, b);
            RectTransform f = Fill.rectTransform;
            f.anchorMin = new Vector2(a, 0.5f);
            f.anchorMax = new Vector2(b, 0.5f);
        }

        static void Place(RectTransform rt, float u)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(u, 0.5f);
        }

        /// <summary>The position along the track, 0 to 1, that the pointer is at.</summary>
        internal float UnitAt(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, Displays.Pointer(e.position), e.pressEventCamera, out Vector2 p);
            Rect r = Area.rect;
            return r.width > 0 ? Mathf.Clamp01((p.x - r.xMin) / r.width) : 0;
        }
    }

    /// <summary>
    /// A press on a range slider (its track, or one of its thumbs) and the drag after it: the model begins a drag on the thumb the
    /// press picked, each move sets that thumb, the release ends it. The drag is one commit of the slider's target.
    /// </summary>
    sealed class RangeSliderHandle : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public RangeSliderView View;

        /// <summary>The thumb this handle is (0 or 1), or -1 for the track.</summary>
        public int Thumb = -1;

        float grab; // where the pointer took hold of the thumb, from its centre, as a part of the track

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || View == null) return;
            Headless.RangeSliderModel m = View.Model;
            m.EndDrag();
            float u = View.UnitAt(e);
            float at = m.Scale.FromUnit(u);
            // a press on a thumb takes that thumb, unless the two overlap on screen (they are less than a thumb's width apart): then the
            // first move of the drag picks, to the left the low one and to the right the high one, and until it comes nothing is held
            pending = false;
            if (Thumb >= 0 && Overlap(m))
            {
                pending = true;
                pressU = u;
                return;
            }
            int t = Thumb >= 0 ? Thumb : m.PickThumb(at);
            bool onThumb = Thumb >= 0 && t == Thumb;
            if (!m.BeginDrag(t)) return;
            // a press on the thumb keeps it where it is (the pointer's offset from its centre is kept); on the track it moves there
            grab = onThumb ? m.Scale.ToUnit(t == 0 ? m.Shown.Low : m.Shown.High) - u : 0;
            if (!onThumb) m.SetThumb(t, at, KodeWindow.Pointer);
        }

        float pressU;
        bool pending; // pressed on two overlapping thumbs: the drag's first move says which one is held

        // whether the thumbs' centres are closer than a thumb is wide, so a press can't tell them apart
        bool Overlap(Headless.RangeSliderModel m)
        {
            float track = View.Area != null ? View.Area.rect.width : 0;
            float d = View.Thumbs != null && View.Thumbs[0] != null ? View.Thumbs[0].rectTransform.rect.width : 0;
            float a = m.Scale.ToUnit(m.Shown.Low), b = m.Scale.ToUnit(m.Shown.High);
            return Mathf.Abs(a - b) * track < d;
        }

        public void OnDrag(PointerEventData e)
        {
            if (View == null || !Displays.SameDisplay(e)) return;
            if (pending)
            {
                float moved = View.UnitAt(e) - pressU;
                if (moved == 0) return;
                pending = false;
                int t = moved < 0 ? 0 : 1;
                if (!View.Model.BeginDrag(t)) return;
                grab = View.Model.Scale.ToUnit(t == 0 ? View.Model.Shown.Low : View.Model.Shown.High) - pressU;
            }
            if (!View.Model.Dragging) return;
            Headless.RangeSliderModel m = View.Model;
            m.SetThumb(m.DraggedThumb, m.Scale.FromUnit(Mathf.Clamp01(View.UnitAt(e) + grab)), KodeWindow.Pointer);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            pending = false;
            View?.Model?.EndDrag();
        }

        void OnDisable()
        {
            pending = false;
            View?.Model?.EndDrag();
        }
    }

    public partial class KodeWindow
    {
        /// <summary>
        /// A slider with two thumbs, a low and a high value: the track between them shows the range. Dragging a thumb moves it up to the
        /// other one, which stays <paramref name="minGap"/> away (never pushed); a press on the track moves the nearer thumb there.
        /// <paramref name="min"/> to <paramref name="max"/> is the range (a <see cref="Headless.ScaleKind.Log"/> scale spaces it by ratio,
        /// and then <paramref name="step"/> and <paramref name="minGap"/> are fractions of the track, at most 1: more throws), snapped to <paramref name="step"/>
        /// when it is above 0. <paramref name="label"/> names it (a '#key' or a text; null: the label right before it in its row,
        /// <see cref="LabelBefore"/>). The keys are the model's (<see cref="Headless.RangeSliderModel.Key(Headless.PartKey, Headless.ChangeSource)"/>),
        /// for a host that routes them through a keyboard scope: the slider is pointer-only in game, as <see cref="Slider"/> is.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public RangeSliderView RangeSlider(UIObject parent, Func<Headless.FloatRange> get, Action<Headless.FloatRange> set, float min, float max,
            float step = 0, float minGap = 0, string label = null, Headless.ScaleKind scale = Headless.ScaleKind.Linear, Func<bool> enabled = null) =>
            RangeSlider(parent, get, set, min, max, step, minGap, label, scale, out _, enabled);

        /// <summary><see cref="RangeSlider(UIObject, Func{Headless.FloatRange}, Action{Headless.FloatRange}, float, float, float, float, string, Headless.ScaleKind, Func{bool})"/> that also gives the model it draws.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public RangeSliderView RangeSlider(UIObject parent, Func<Headless.FloatRange> get, Action<Headless.FloatRange> set, float min, float max,
            float step, float minGap, string label, Headless.ScaleKind scale, out Headless.RangeSliderModel model, Func<bool> enabled = null)
        {
            label = label ?? LabelBefore(parent);
            int layer = parent.gameObject.layer;
            var go = new GameObject("RangeSlider", typeof(RectTransform)) { layer = layer };
            go.transform.SetParent(parent.transform, false);
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1;
            le.minWidth = 40;
            // an invisible graphic that takes a press on the track
            go.AddComponent<Image>().color = new Color(0, 0, 0, 0);

            Image Make(string name, Transform under, bool takesPress)
            {
                var g = new GameObject(name, typeof(RectTransform), typeof(Image)) { layer = layer };
                g.transform.SetParent(under, false);
                Image img = g.GetComponent<Image>();
                img.raycastTarget = takesPress;
                return img;
            }

            // thin track with round thumbs, as the slider's: the thumbs' centres run along an area inset by a thumb's radius
            Image track = Make("Track", go.transform, false);
            RectTransform tr = track.rectTransform;
            tr.anchorMin = new Vector2(0, 0.5f);
            tr.anchorMax = new Vector2(1, 0.5f);
            tr.sizeDelta = new Vector2(0, 3);
            var areaGo = new GameObject("Area", typeof(RectTransform)) { layer = layer };
            areaGo.transform.SetParent(go.transform, false);
            var area = (RectTransform)areaGo.transform;
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            Image fill = Make("Fill", area, false);
            fill.rectTransform.sizeDelta = new Vector2(0, 3);
            var thumbs = new[] { Make("Thumb 0", area, true), Make("Thumb 1", area, true) };
            foreach (Image t in thumbs) t.sprite = Sprites.Circle;

            var view = go.AddComponent<RangeSliderView>();
            view.Area = area;
            view.Fill = fill;
            view.Thumbs = thumbs;

            Headless.CommitTarget<Headless.FloatRange> target = Target("RangeSlider", get, set);
            target.Control = view;
            // the whole slider's dimming while it is disabled or a group above it is off, through the root's part. The part paints no
            // image: the root's is the invisible graphic that takes a press, and a rule with no fill would paint it white
            StyledPart root = StyledPart.Add(go, Headless.StyleParts.RangeSlider, null).FollowGroups();
            // the behaviour: a drag (one commit, with the press that starts it), a key and an agent's set all go through the model,
            // enabled while the caller's function and the groups above allow it
            var made = new Headless.RangeSliderModel(get, target.Set, min, max, step, minGap, () => target.BeginGroup(true), target.EndGroup,
                () => (enabled == null || enabled()) && root.GroupsAllowed, scale);
            model = made;
            view.Model = made;
            target.Model = made;
            LabelTarget(target, label);

            // the thumbs' look from the model's part flags (Highlighted while active), the pointer's from the part itself
            var binder = new Headless.PartBinder(made);
            binder.Bind(Headless.RangeSliderModel.SliderSlot, 0, root);
            for (int i = 0; i < 2; i++)
            {
                StyledPart part = StyledPart.Add(thumbs[i].gameObject, Headless.StyleParts.RangeThumb, thumbs[i]);
                binder.Bind(Headless.RangeSliderModel.ThumbSlot, i, part);
                var h = thumbs[i].gameObject.AddComponent<RangeSliderHandle>();
                h.View = view;
                h.Thumb = i;
            }
            go.AddComponent<RangeSliderHandle>().View = view;

            made.ValueChanged += _ => view.Refresh();
            Styled(go, th =>
            {
                le.preferredHeight = th.FontSize;
                float d = th.FontSize - 2;
                area.offsetMin = new Vector2(d / 2, 0);
                area.offsetMax = new Vector2(-d / 2, 0);
                foreach (Image t in thumbs) t.rectTransform.sizeDelta = new Vector2(d, d);
                track.color = new Color(1, 1, 1, 0.25f);
                fill.color = th.Good * 0.8f;
                view.Refresh();
            });
            view.Refresh();
            syncs.Add(() => made.Sync());
            Record(parent, go, target.Kind, made, Headless.StyleParts.RangeSlider, target: target);
            return view;
        }
    }

    /// <summary>
    /// What a stepper's view holds for the opt-in extras (<see cref="StepperViews"/>): its model, its field and the label scrubbing may use.
    /// </summary>
    public sealed class StepperHandle : MonoBehaviour
    {
        /// <summary>The behaviour the stepper draws.</summary>
        public Headless.StepperModel Model { get; private set; }

        internal TMP_InputField Field { get; private set; }

        internal void Init(Headless.StepperModel m, TMP_InputField f)
        {
            Model = m;
            Field = f;
        }
    }

    /// <summary>A drag on a label that adds steps to a stepper (<see cref="Headless.StepperModel.ScrubBy"/>), underlined while the pointer is on it.</summary>
    sealed class StepperScrub : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public Headless.StepperModel Model;
        public TMP_Text Label;
        Canvas canvas;
        float lastX; // the pointer's x at the press, then at the last move

        public void OnPointerEnter(PointerEventData e)
        {
            if (Label != null && Model.Scrub) Label.fontStyle |= FontStyles.Underline;
        }

        public void OnPointerExit(PointerEventData e) => Underline(Model.Scrubbing);

        void Underline(bool on)
        {
            if (Label == null) return;
            Label.fontStyle = on ? Label.fontStyle | FontStyles.Underline : Label.fontStyle & ~FontStyles.Underline;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            lastX = e.pressPosition.x;
            Model.BeginScrub();
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Model.Scrubbing) return;
            if (canvas == null) canvas = GetComponentInParent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0 ? canvas.scaleFactor : 1;
            // measured from where the press was, not from the event's own delta: the first drag event comes after the drag threshold,
            // and its delta leaves out the pixels the pointer moved to get there
            float dx = e.position.x - lastX;
            lastX = e.position.x;
            Model.ScrubBy(dx / scale, KodeWindow.Modifiers(), KodeWindow.Pointer);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            Model.EndScrub();
            Underline(false);
        }

        void OnDisable() => Model?.EndScrub();
    }

    /// <summary>The wheel over a stepper's focused field steps its value (<see cref="Headless.StepperModel.WheelBy(double, Headless.StepperModifiers, Headless.ChangeSource)"/>).</summary>
    sealed class StepperWheel : MonoBehaviour, IScrollHandler
    {
        public Headless.StepperModel Model;
        public TMP_InputField Field;

        public void OnScroll(PointerEventData e)
        {
            if (!Model.WheelBy(e.scrollDelta.y, KodeWindow.Modifiers(), KodeWindow.Pointer)) return;
            e.Use();
            // the wheel set the model: the field shows its text at once (a focused field isn't refreshed by its sync)
            FieldText shown = Field.GetComponent<FieldText>();
            string s = Model.Text;
            shown?.Show(s);
            // the caret goes to the end of the number (before a "%"), with nothing selected: the next typed digit follows the number
            // instead of replacing a part of it left selected by the text that changed under the caret
            int at = s.Length > 0 && s[s.Length - 1] == '%' ? s.Length - 1 : s.Length;
            Field.caretPosition = at;
            Field.selectionAnchorPosition = at;
            Field.selectionFocusPosition = at;
            Field.stringPosition = at;
            Field.selectionStringAnchorPosition = at;
            Field.selectionStringFocusPosition = at;
        }
    }

    /// <summary>
    /// Keeps the caret of a percentage field before its "%": a typed digit lands in the number, not after the sign. Its listener is
    /// added after the field's own (which can leave the caret at the end of a text it re-showed), so it runs after it.
    /// </summary>
    sealed class StepperPercentCaret : MonoBehaviour
    {
        public void Init(TMP_InputField field)
        {
            field.onValueChanged.AddListener(s =>
            {
                if (field == null || !field.isFocused || string.IsNullOrEmpty(s) || s[s.Length - 1] != '%') return;
                int at = s.Length - 1;
                // only a lone caret after the "%": a selection (the whole value, on focus) stays
                if (field.caretPosition != s.Length || field.selectionAnchorPosition != s.Length || field.selectionFocusPosition != s.Length) return;
                field.caretPosition = at;
                field.selectionAnchorPosition = at;
                field.selectionFocusPosition = at;
                field.stringPosition = at;
                field.selectionStringAnchorPosition = at;
                field.selectionStringFocusPosition = at;
            });
        }
    }

    /// <summary>
    /// The opt-in extras of a stepper, called on what <see cref="KodeWindow.Stepper(UIObject, Func{string}, Action{string}, Action{double}, Func{double}, float, Func{bool}, bool, string)"/>
    /// returns. None is on unless asked for; each one is the model's (<see cref="Headless.StepperModel"/>) with its view.
    /// </summary>
    public static class StepperViews
    {
        /// <summary>
        /// The numbers the stepper's value takes (<see cref="Headless.StepperModel.Range"/>, in its model's unit; null: none): a typed
        /// number out of it shows red and is not written, and a nudge stops at its end. The same on a drawn and on a headless stepper; a
        /// stepper drawn by a renderer with another model keeps that model's own rule.
        /// </summary>
        public static Headless.IPart Range(this Headless.IPart stepper, Headless.NumberRange range)
        {
            if (stepper.Node.Model is Headless.StepperModel m) m.Range = range;
            return stepper;
        }

        /// <summary>
        /// Makes the label before the stepper (or <paramref name="label"/>) a drag area: a drag right or left adds or takes away steps,
        /// ×10 with Right Shift or Left Alt held, a tenth with Right Ctrl; one drag is one commit. The label underlines while the pointer is on it
        /// (a horizontal resize cursor is not available in KSP). Without a label there is nothing to drag: the model's
        /// <see cref="Headless.StepperModel.Scrub"/> is on and the stepper is scrubbed by its model only.
        /// </summary>
        public static Layout Scrub(this Layout stepper, UIText label = null)
        {
            StepperHandle h = stepper.GetComponent<StepperHandle>();
            if (h == null) return stepper;
            h.Model.Scrub = true;
            h.Model.SmallStep = true;
            if (label == null)
            {
                Transform parent = stepper.transform.parent;
                int at = stepper.transform.GetSiblingIndex();
                if (parent != null && at > 0) label = parent.GetChild(at - 1).GetComponent<UIText>();
            }
            if (label == null || label.tmpText == null) return stepper;
            label.tmpText.raycastTarget = true;
            var drag = label.gameObject.GetComponent<StepperScrub>() ?? label.gameObject.AddComponent<StepperScrub>();
            drag.Model = h.Model;
            drag.Label = label.tmpText;
            return stepper;
        }

        /// <summary>
        /// Makes the wheel over the stepper's focused field step its value; over a field that has no keyboard the wheel does what it did
        /// before (the field's own handling, as an input field is a scroll handler itself). Right Ctrl held makes the step a tenth. A
        /// touchpad's fractions of a tick add up to a step.
        /// </summary>
        public static Layout Wheel(this Layout stepper)
        {
            StepperHandle h = stepper.GetComponent<StepperHandle>();
            if (h == null) return stepper;
            TMP_InputField field = h.Field;
            h.Model.WheelSteps = true;
            h.Model.SmallStep = true;
            h.Model.FocusedWhen = () => field != null && field.isFocused;
            var wheel = field.gameObject.GetComponent<StepperWheel>() ?? field.gameObject.AddComponent<StepperWheel>();
            wheel.Model = h.Model;
            wheel.Field = field;
            return stepper;
        }

        /// <summary>The field shows the value × 100 with a "%" and reads typed text the same way (the stepper's value and step stay fractions).</summary>
        public static Layout Percent(this Layout stepper)
        {
            StepperHandle h = stepper.GetComponent<StepperHandle>();
            if (h == null) return stepper;
            h.Model.Percent = true;
            if (h.Field.GetComponent<StepperPercentCaret>() == null) h.Field.gameObject.AddComponent<StepperPercentCaret>().Init(h.Field);
            return stepper;
        }
    }
}
