using System;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KodeKit
{
    public static partial class EditFields
    {
        /// <summary>
        /// The host's calendar, read when a time field is built (MechJeb's is KSP's date formatter, whose day and year a calendar mod
        /// can change); null or an unset calendar: Kerbin's.
        /// </summary>
        public static Func<Headless.KspCalendar> Calendar;

        /// <summary>The calendar a time field is built in now: the host's (<see cref="Calendar"/>), else Kerbin's.</summary>
        public static Headless.KspCalendar CurrentCalendar
        {
            get
            {
                Headless.KspCalendar c = Calendar != null ? Calendar() : default;
                return c.IsSet ? c : Headless.KspCalendar.Kerbin;
            }
        }

        /// <summary>
        /// A time in seconds as segments in one field (<see cref="Headless.TimeFieldModel"/>), in the host's calendar
        /// (<see cref="CurrentCalendar"/>): see the overload below.
        /// </summary>
        public static TMP_InputField TimeField(KodeWindow w, UIObject parent, string label, Func<double> get, Action<double> set, Headless.TimeFieldMode mode,
            float width = 150, bool allowNone = false) =>
            TimeField(w, parent, label, get, set, CurrentCalendar, mode, out _, width, allowNone);

        /// <summary>
        /// A time in seconds as segments in one field: a duration or a date in <paramref name="calendar"/> ("1y 23d 04:05:06"), one text
        /// whose focused segment is selected. Up and Down step it with a carry (written at once), Left and Right move between segments,
        /// digits fill the segment and move on, Backspace empties it, a whole time can be typed or pasted ("1y 23d 4:05:06", "4:05:06",
        /// "3600"), Enter or leaving the field commits it, Escape reverts (<see cref="Headless.TimeFieldModel"/>). Its keys are read
        /// through the field's keyboard scope, so none reaches KSP. <paramref name="label"/> names it (a '#key' or a text; null: the
        /// label right before it in its row, <see cref="KodeWindow.LabelBefore"/>); <paramref name="allowNone"/> lets "-" be a value
        /// (the value NaN). The field's model is its commit target's <c>Model</c>, and handed out in <paramref name="model"/>.
        /// </summary>
        public static TMP_InputField TimeField(KodeWindow w, UIObject parent, string label, Func<double> get, Action<double> set,
            Headless.KspCalendar calendar, Headless.TimeFieldMode mode, out Headless.TimeFieldModel model, float width = 150, bool allowNone = false) =>
            TimeFieldFrom(w, parent, label, get, set, calendar, mode, out model, width, allowNone, null);

        /// <summary>
        /// <see cref="TimeField(KodeWindow, UIObject, string, Func{double}, Action{double}, Headless.KspCalendar, Headless.TimeFieldMode, out Headless.TimeFieldModel, float, bool)"/>
        /// on a part, in a drawn or a headless window: a node on its <see cref="Headless.TimeFieldModel"/>, handed out in
        /// <paramref name="model"/>. Returns its part (<see cref="InputOf"/>: the input field a drawn one has).
        /// </summary>
        public static Headless.IPart TimeField(KodeWindow w, Headless.IPart parent, string label, Func<double> get, Action<double> set,
            Headless.KspCalendar calendar, Headless.TimeFieldMode mode, out Headless.TimeFieldModel model, float width = 150, bool allowNone = false)
        {
            Headless.IPart drawn = KodeWindow.Render(Headless.SpecRecorders.TimeField(parent, label, get, set, calendar, mode, allowNone, out model), new SpecArgs
            {
                Seconds = Headless.ValueBinding.Of(get, set), Calendar = calendar, TimeMode = mode, AllowNone = allowNone, Width = width
            });
            model = drawn.Node.Model as Headless.TimeFieldModel ?? model;
            NameSegments(model);
            return drawn;
        }

        // from: the node it is drawn from (its recorder made its target and named it); null: its node is recorded here
        internal static TMP_InputField TimeFieldFrom(KodeWindow w, UIObject parent, string label, Func<double> get, Action<double> set,
            Headless.KspCalendar calendar, Headless.TimeFieldMode mode, out Headless.TimeFieldModel model, float width, bool allowNone, Headless.SpecNode from)
        {
            label = from != null ? from.Target.Label : label ?? KodeWindow.LabelBefore(parent);
            Headless.CommitTarget<double> target = w.TargetOf(from, "TimeField", get, set);
            Headless.TimeFieldModel time = null;
            // the edit's end comes from the text field's own flow (Enter, Escape, a focus loss); Enter is told apart from a focus loss
            bool entered = false;
            // the text TMP reports (a paste sends one change per character) reaches the model once, in the field's sync, at Enter or
            // at a focus loss: the field is not rewritten between a paste's characters
            var pending = new PendingText();
            TMP_InputField input = Field(w, parent, target, width, FieldKind.Text, (begin, end) =>
            {
                time = new Headless.TimeFieldModel(get, target.Set, calendar, mode, null, begin, end) { AllowNone = allowNone };
                // the commit target's model is the time field: what the agent bridge and a test drive
                target.Model = time;
                // the text field written as typed draws the time model's text: each typed text goes to the time model, which keeps the
                // draft (segments typed, a whole time pasted); the value is written by the time model, at Enter, a focus loss or a step
                // Enter on a text that doesn't parse keeps the edit open (KeepInvalidOpen), as the plain fields do
                return new Headless.TextFieldModel(() => time.ShownText, (s, source) => time.Type(s, source), Headless.TextCommit.AsTyped, null,
                    () => time.Valid, null, null, () => time.Begin(), null) { KeepInvalidOpen = true };
            }, how =>
            {
                // Escape sends a submit too (KSP's TMP): only an end that wasn't one is a plain Enter
                bool enter = entered && how != Headless.TextEditEnd.Cancelled;
                entered = false;
                if (time == null || !time.Editing) return;
                Headless.ChangeSource source = KodeWindow.Source(Headless.ChangeSource.Keyboard);
                if (how == Headless.TextEditEnd.Cancelled) time.Cancel(source);
                else if (enter)
                {
                    // Enter on a text that doesn't parse is refused: the edit stays open (the text field kept it open too)
                    time.Submit(source);
                }
                else time.Leave(source);
            }, pending, from);
            model = time;
            input.onSubmit.AddListener(_ => entered = true);
            w.LabelTarget(target, label);
            // the field's node (recorded by the shared builder) takes the name
            KodeKit.Headless.SpecNode fieldNode = w.NodeOf(input.gameObject);
            if (fieldNode != null && string.IsNullOrEmpty(fieldNode.Text)) fieldNode.Text = target.Label;
            Segments(w, time);

            var shown = input.GetComponent<FieldText>();
            // frames after a key in which the selection is put back on the model's segment: TMP moves its caret for the same key (Up to
            // the start of the text, Left a character) a frame later, which is no click on a segment
            int settle = 0;
            // Up, Down, Left and Right while the field has the keyboard (and KodeKit's lock: these keys don't reach KSP's camera)
            input.GetComponent<FieldKeyboardLock>().Route(
                Headless.ScopeKeys.Up | Headless.ScopeKeys.Down | Headless.ScopeKeys.Left | Headless.ScopeKeys.Right, k =>
                {
                    if (input == null || !input.isFocused) return;
                    pending.Flush();
                    settle = 3;
                    Headless.PartKey key = k == Headless.ScopeKeys.Up ? Headless.PartKey.Up : k == Headless.ScopeKeys.Down ? Headless.PartKey.Down
                        : k == Headless.ScopeKeys.Left ? Headless.PartKey.Left : Headless.PartKey.Right;
                    time.Key(key, KodeWindow.Source(Headless.ChangeSource.Keyboard));
                });

            // the focused segment is the field's selection: the model's moves (a key, a step) select it, and a click or a caret moved
            // by the player focuses the segment under it
            int seenParts = -1;
            string seenText = null;
            w.AddSync(() =>
            {
                if (input == null) return;
                // the text TMP changed since the last sync goes to the model first, read against the selection the last sync left (what
                // the text replaced); the field then shows the model's text and selects its segment, as for a move
                bool typed = pending.Flush();
                // the model's own sync: a change from outside, an edit on a value that turned read-only (it ends, and the field lets go of
                // the keyboard)
                bool editing = time.Editing;
                time.Sync();
                if (editing && !time.Editing) EndEdit(input);
                if (!input.isFocused || !time.Editing)
                {
                    seenParts = -1;
                    time.SegmentSelected = false;
                    return;
                }
                string text = time.ShownText;
                bool moved = typed || settle > 0 || seenParts != time.PartsVersion || !ReferenceEquals(text, seenText);
                if (settle > 0) settle--;
                if (!moved)
                {
                    // the player's own selection or caret: what the next text TMP reports replaces
                    time.SegmentSelected = SegmentIsSelected(input, time);
                    int segment = time.SegmentAt(input.caretPosition);
                    if (segment < 0 || segment == (int)time.Segment) return;
                    time.Focus((Headless.TimeSegment)segment);
                }
                seenParts = time.PartsVersion;
                seenText = time.ShownText;
                if (input.text != seenText) shown.Show(seenText);
                SelectSegment(input, time);
                time.SegmentSelected = !time.Invalid;
            });
            return input;
        }

        // whether the field's selection is the focused segment's characters (an empty segment: the caret at its place)
        static bool SegmentIsSelected(TMP_InputField input, Headless.TimeFieldModel time)
        {
            if (time.Invalid) return false;
            int start = time.SegmentStart(time.Segment), end = start + time.SegmentLength(time.Segment);
            int a = Math.Min(input.selectionAnchorPosition, input.selectionFocusPosition), b = Math.Max(input.selectionAnchorPosition, input.selectionFocusPosition);
            return a == start && b == end;
        }

        // the segment's characters as the field's selection (an empty segment: the caret at its place)
        static void SelectSegment(TMP_InputField input, Headless.TimeFieldModel time)
        {
            if (time.Invalid) return;
            int start = time.SegmentStart(time.Segment), end = start + time.SegmentLength(time.Segment);
            input.selectionStringAnchorPosition = start;
            input.selectionStringFocusPosition = end;
            input.selectionAnchorPosition = start;
            input.selectionFocusPosition = end;
            input.ForceLabelUpdate();
        }

        // the segments' names the parts carry, in the player's language, again after a language switch
        static void Segments(KodeWindow w, Headless.TimeFieldModel time)
        {
            NameSegments(time);
            w.Behaviour.AddRelocalize(() => NameSegments(time));
        }

        static void NameSegments(Headless.TimeFieldModel time) =>
            time.SetSegmentLabels(KodeWindow.ShownLabel(KodeKitHost.LocPrefix + "TimeField_Year"), KodeWindow.ShownLabel(KodeKitHost.LocPrefix + "TimeField_Day"),
                KodeWindow.ShownLabel(KodeKitHost.LocPrefix + "TimeField_Hour"), KodeWindow.ShownLabel(KodeKitHost.LocPrefix + "TimeField_Minute"),
                KodeWindow.ShownLabel(KodeKitHost.LocPrefix + "TimeField_Second"));
    }
}
