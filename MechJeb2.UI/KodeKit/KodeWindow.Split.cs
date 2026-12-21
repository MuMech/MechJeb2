using System;
using KodeUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// Resizable panels as the window drew them (<see cref="KodeWindow.Split"/>): a row or a column of panels with a handle between
    /// each pair. The behaviour is <see cref="Model"/> (<see cref="Headless.SplitModel"/>); this gives each panel the layout weight
    /// of its fraction (so a window resize scales them with no work here, and a drag changes a number on a LayoutElement: nothing is
    /// built again), reads the split's length for the model, and turns a press, a drag and a double-click on a handle into the
    /// model's calls.
    /// </summary>
    public sealed class SplitView : MonoBehaviour
    {
        internal RectTransform Area;
        internal Layout[] PanelRoots;
        internal LayoutElement[] PanelSizes;
        internal Image[] Handles;
        internal int ShownVersion = -1;
        internal bool ShownCollapsedKnown;

        /// <summary>The behaviour this draws.</summary>
        public Headless.SplitModel Model { get; internal set; }

        /// <summary>The panel's content root: what the host puts its widgets in.</summary>
        public Layout PanelOf(int panel) => PanelRoots[panel];

        /// <summary>The bar between panel <paramref name="handle"/> and the next one (a test or the agent drags it).</summary>
        public RectTransform HandleOf(int handle) => Handles[handle].rectTransform;

        /// <summary>The thickness of a handle, in canvas units.</summary>
        public const float HandleThickness = 6;

        /// <summary>Hands the model the split's length along its axis, and the panels' weights when the model's sizes moved.</summary>
        internal void Refresh()
        {
            if (Model == null || Area == null) return;
            Rect r = Area.rect;
            Model.SetExtent(Model.Horizontal ? r.width : r.height, HandleThickness);
            if (Model.Version == ShownVersion) return;
            ShownVersion = Model.Version;
            for (int i = 0; i < PanelSizes.Length; i++)
            {
                LayoutElement le = PanelSizes[i];
                float w = Model.Fraction(i);
                if (Model.Horizontal) le.flexibleWidth = w;
                else le.flexibleHeight = w;
            }
        }

        /// <summary>The position along the split's axis, in canvas units from its start, that the pointer is at.</summary>
        internal float AxisAt(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, Displays.Pointer(e.position), e.pressEventCamera, out Vector2 p);
            return Model.Horizontal ? p.x : -p.y;
        }
    }

    /// <summary>
    /// A press on a split's handle and the drag after it: the model begins a drag, each move is the pointer's whole offset since the
    /// press, the release ends it (one save). A double-click collapses or restores.
    /// </summary>
    sealed class SplitHandleDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IPointerClickHandler
    {
        public SplitView View;
        public int Handle;
        float pressAt;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || View == null || View.Model == null) return;
            View.Refresh();
            if (!View.Model.BeginDrag(Handle)) return;
            pressAt = View.AxisAt(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (View == null || !View.Model.Dragging || View.Model.DraggedHandle != Handle || !Displays.SameDisplay(e)) return;
            View.Model.DragBy(View.AxisAt(e) - pressAt);
            View.Refresh();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && View != null && View.Model != null && View.Model.DraggedHandle == Handle) View.Model.EndDrag();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || e.clickCount != 2 || View == null || View.Model == null) return;
            if (View.Model.ToggleCollapse(Handle, KodeWindow.Pointer)) View.Refresh();
        }

        void OnDisable()
        {
            if (View != null && View.Model != null && View.Model.DraggedHandle == Handle) View.Model.EndDrag();
        }
    }

    public partial class KodeWindow
    {
        /// <summary>
        /// Resizable panels: <paramref name="panels"/> panels side by side (<paramref name="horizontal"/>) or one above the other,
        /// <paramref name="height"/> units high, with a handle between each pair that a drag moves. The panels' content roots are
        /// <see cref="SplitView.PanelOf"/>. Each panel's least and most size and whether it collapses are the model's
        /// (<see cref="Headless.SplitModel.Limit"/>): a double-click on a handle collapses or restores a collapsible neighbour.
        /// The sizes are saved through <paramref name="save"/> (once per drag) under <paramref name="id"/> and read back through
        /// <paramref name="load"/>. A split is pointer-only in game: its keys are the model's, for the bridge and the tests.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public SplitView Split(UIObject parent, int panels, bool horizontal, float height, string label = null, string id = null,
            Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null, Func<bool> enabled = null) =>
            Split(parent, panels, horizontal, height, out _, label, id, load, save, enabled);

        /// <summary><see cref="Split(UIObject, int, bool, float, string, string, Func{string, float[]}, Action{string, float[], Headless.ChangeSource, Headless.ChangeReason}, Func{bool})"/> that also gives the model it draws.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public SplitView Split(UIObject parent, int panels, bool horizontal, float height, out Headless.SplitModel model, string label = null,
            string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null,
            Func<bool> enabled = null)
        {
            // enabled while the caller's function and the groups above the handles allow it (the first handle's answer: they share
            // their parents)
            StyledPart first = null;
            var made = new Headless.SplitModel(panels, horizontal, id, load, save, () => (enabled == null || enabled()) && (first == null || first.GroupsAllowed));
            made.Label = Loc(label ?? LabelBefore(parent) ?? Behaviour.Frame.Label);
            model = made;
            int n = made.PanelCount;

            Layout box = parent.Add<Layout>("Split");
            if (horizontal) box.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, true).ChildAlignment(TextAnchor.UpperLeft);
            else box.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).ChildAlignment(TextAnchor.UpperLeft);
            box.Spacing(0);
            box.FlexibleLayout(true, false);
            box.Finish();
            var boxLe = box.gameObject.GetComponent<LayoutElement>() ?? box.gameObject.AddComponent<LayoutElement>();
            boxLe.preferredHeight = height;
            boxLe.minHeight = height;
            boxLe.flexibleWidth = 1;
            boxLe.flexibleHeight = 0;

            // the panels (recorded below, in order) nest in the split's node
            Record(parent, box.gameObject, KodeKit.Headless.SpecKinds.Split, made);
            var view = box.gameObject.AddComponent<SplitView>();
            view.Area = (RectTransform)box.transform;
            view.Model = made;
            view.PanelRoots = new Layout[n];
            view.PanelSizes = new LayoutElement[n];
            view.Handles = new Image[n - 1];
            var binder = new Headless.PartBinder(made);
            int layer = box.gameObject.layer;
            for (int i = 0; i < n; i++)
            {
                Layout panel = Panel(box);
                // a panel takes its share of what the handles leave, whatever its content asks for: weight, no preferred size
                var le = panel.gameObject.GetComponent<LayoutElement>() ?? panel.gameObject.AddComponent<LayoutElement>();
                le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = 0;
                le.flexibleWidth = horizontal ? made.Fraction(i) : 1;
                le.flexibleHeight = horizontal ? 1 : made.Fraction(i);
                // a collapsed or narrow panel shows no overflow
                panel.gameObject.AddComponent<RectMask2D>();
                view.PanelRoots[i] = panel;
                view.PanelSizes[i] = le;
                if (i == n - 1) break;

                var go = new GameObject("Handle " + i, typeof(RectTransform), typeof(Image)) { layer = layer };
                go.transform.SetParent(box.transform, false);
                Image img = go.GetComponent<Image>();
                var hle = go.AddComponent<LayoutElement>();
                if (horizontal)
                {
                    hle.minWidth = hle.preferredWidth = SplitView.HandleThickness;
                    hle.flexibleWidth = 0;
                    hle.flexibleHeight = 1;
                }
                else
                {
                    hle.minHeight = hle.preferredHeight = SplitView.HandleThickness;
                    hle.flexibleHeight = 0;
                    hle.flexibleWidth = 1;
                }
                StyledPart part = StyledPart.Add(go, Headless.StyleParts.SplitHandle, img).FollowGroups();
                if (first == null) first = part;
                binder.Bind(Headless.SplitModel.HandleSlot, i, part);
                var drag = go.AddComponent<SplitHandleDrag>();
                drag.View = view;
                drag.Handle = i;
                view.Handles[i] = img;
            }
            made.PartsChanged += view.Refresh;
            syncs.Add(() =>
            {
                made.Sync();
                view.Refresh();
            });
            return view;
        }
    }
}
