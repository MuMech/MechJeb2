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
    /// <summary>
    /// A node canvas as the window draws it (<see cref="KodeWindow.NodeCanvas(UIObject, float, CanvasModel)"/>): a clipped area with the
    /// nodes as panels, their ports as dots, the links as curves, a × on the selected node or link and a loose end while a link is made.
    /// The behaviour is <see cref="Model"/> (<see cref="CanvasModel"/>); this draws what it says once a frame it changes and turns the
    /// pointer's gestures into its calls.
    /// <list type="bullet">
    /// <item>Pointer: a press on a node selects it and a drag moves it (one commit at the release); a drag from a port makes a link, ended
    /// on another port; a drag on the empty canvas pans; the wheel zooms about the pointer; a click on a link selects it and one on the
    /// empty canvas clears the selection. There is no key: the canvas has no keyboard scope, and Delete is KSP's docking-mode key.</item>
    /// <item>Nodes, ports and links are pooled: a node or link added or removed shows or hides one, nothing is built again and no restyle
    /// is registered for an object that is later destroyed.</item>
    /// <item>The state looks are the skin's rules (<see cref="StyleParts.CanvasNode"/>, <see cref="StyleParts.CanvasPort"/>,
    /// <see cref="StyleParts.CanvasLink"/>) painted from the model's part flags through a <see cref="PartBinder"/>. A link is a
    /// <see cref="LineSeriesGraphic"/>, which isn't an Image: a hidden Image beside it takes the part's fill, and the line copies it.</item>
    /// <item>The curves are drawn on graphics larger than the area (by <see cref="Margin"/>), so a link that runs out of the view keeps
    /// its shape; the area's mask clips them.</item>
    /// </list>
    /// </summary>
    public sealed class NodeCanvasView
    {
        /// <summary>How far past the area a link's graphic reaches, so a curve leaving the view keeps its shape.</summary>
        public const float Margin = 2048;

        const float PortSize = 12;

        sealed class NodeGo
        {
            public RectTransform Rect;
            public TMP_Text Label;
            public StyledPart Part;
            public readonly List<PortGo> Ports = new List<PortGo>();
        }

        sealed class PortGo
        {
            public RectTransform Rect;
            public StyledPart Part;
        }

        sealed class LinkGo
        {
            public LineSeriesGraphic Line;
            public CurveSource Source;
            public StyledPart Look;
            public Image Carrier;
        }

        /// <summary>A curve's points for a <see cref="LineSeriesGraphic"/>, in the area's units (y up), read without allocation.</summary>
        sealed class CurveSource : IGraphSource
        {
            readonly float[] xs = new float[CanvasModel.CurveSegments + 1], ys = new float[CanvasModel.CurveSegments + 1];
            public int Count { get; private set; }

            public double X(int i) => xs[i];
            public double Y(int i) => ys[i];

            public void Set(float x0, float y0, float x1, float y1, float width, float height)
            {
                Count = xs.Length;
                for (int k = 0; k < xs.Length; k++)
                {
                    CanvasModel.CurvePoint(x0, y0, x1, y1, k, out float x, out float y);
                    xs[k] = Mathf.Clamp(x, -Margin, width + Margin);
                    ys[k] = height - Mathf.Clamp(y, -Margin, height + Margin);
                }
            }

            public void Clear() => Count = 0;
        }

        readonly RectTransform area;
        readonly RectTransform linkLayer, nodeLayer;
        readonly List<NodeGo> nodes = new List<NodeGo>();
        readonly List<LinkGo> links = new List<LinkGo>();
        readonly PartBinder binder;
        readonly LinkGo rubber;
        readonly RectTransform removeRect;
        readonly Image removeImage;
        int shownVersion = -1, shownLoose;
        float shownW = -1, shownH = -1;

        public CanvasModel Model { get; }

        /// <summary>The clipped area (its rectangle is the view).</summary>
        public RectTransform Area => area;

        /// <summary>
        /// Whether the CanvasGroups above the canvas allowed interaction at their last change: true with no node shown, else the first
        /// node's <see cref="StyledPart.GroupsAllowed"/>, the same for every node since they share their parents. The first node is
        /// shown whenever any is: the hidden ones are the last.
        /// </summary>
        public bool GroupsAllowed => nodes.Count == 0 || nodes[0].Part.GroupsAllowed;

        internal NodeCanvasView(KodeWindow w, RectTransform area, CanvasModel model)
        {
            this.area = area;
            Model = model;
            binder = new PartBinder(model);
            binder.BindRows(CanvasModel.NodeSlot, i => i >= 0 && i < nodes.Count ? nodes[i].Part : null);
            binder.BindRows(CanvasModel.LinkSlot, i => i >= 0 && i < links.Count ? links[i].Look : null);
            binder.BindRows(CanvasModel.PortSlot, PortPart);

            linkLayer = Layer("Links");
            nodeLayer = Layer("Nodes");
            rubber = MakeLink(linkLayer, "Loose end", true);
            removeRect = MakeRemove(out removeImage);
            area.gameObject.AddComponent<CanvasAreaHandler>().View = this;
            // the model outlives the view: the window closing detaches the binder
            DestroyHook.On(area.gameObject, binder.Detach);
            w.AddSync(Sync);
        }

        StyledPart PortPart(int flat)
        {
            PortRef p = Model.PortAtIndex(flat);
            if (p.IsNone || p.Node >= nodes.Count || p.Port >= nodes[p.Node].Ports.Count) return null;
            return nodes[p.Node].Ports[p.Port].Part;
        }

        RectTransform Layer(string name)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = area.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(area, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        // a link's line, on a graphic larger than the area; the hidden image beside it carries the part's look
        LinkGo MakeLink(RectTransform parent, string name, bool selected)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)) { layer = area.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-Margin, -Margin);
            rt.offsetMax = new Vector2(Margin, Margin);
            var line = go.AddComponent<LineSeriesGraphic>();
            line.raycastTarget = false;
            line.Unclamped = true;
            line.Thickness = 2;
            var source = new CurveSource();
            line.Source = source;

            var look = new GameObject("Look", typeof(RectTransform), typeof(Image)) { layer = area.gameObject.layer };
            var lrt = (RectTransform)look.transform;
            lrt.SetParent(rt, false);
            lrt.anchorMin = lrt.anchorMax = Vector2.zero;
            lrt.sizeDelta = Vector2.zero;
            var carrier = look.GetComponent<Image>();
            carrier.raycastTarget = false;
            StyledPart part = StyledPart.Add(look, StyleParts.CanvasLink, carrier);
            // the loose end is always the selected look
            if (selected) part.Set(StyleFlags.On, true);
            go.SetActive(false);
            return new LinkGo { Line = line, Source = source, Look = part, Carrier = carrier };
        }

        RectTransform MakeRemove(out Image cross)
        {
            var go = new GameObject("Remove", typeof(RectTransform), typeof(Image), typeof(Button)) { layer = area.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(area, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(18, 18);
            var img = go.GetComponent<Image>();
            Button b = KodeWindow.NoSelect(go.GetComponent<Button>());
            b.onClick.AddListener(() => Model.RemoveSelected(KodeWindow.Pointer));
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)) { layer = area.gameObject.layer };
            var irt = (RectTransform)icon.transform;
            irt.SetParent(rt, false);
            irt.anchorMin = new Vector2(0.15f, 0.15f);
            irt.anchorMax = new Vector2(0.85f, 0.85f);
            irt.offsetMin = irt.offsetMax = Vector2.zero;
            cross = icon.GetComponent<Image>();
            cross.sprite = Sprites.Cross;
            cross.raycastTarget = false;
            cross.preserveAspect = true;
            StyledPart.Add(go, StyleParts.TitleClose, img, b, null, new[] { cross });
            Tooltips.Add(go, KodeKitHost.LocPrefix + "CanvasRemove");
            KodeWindow.NameButton(go, KodeKitHost.LocPrefix + "CanvasRemove");
            go.SetActive(false);
            return rt;
        }

        NodeGo NodeAt(int i)
        {
            while (nodes.Count <= i)
            {
                int index = nodes.Count;
                var go = new GameObject("Node", typeof(RectTransform), typeof(Image)) { layer = area.gameObject.layer };
                var rt = (RectTransform)go.transform;
                rt.SetParent(nodeLayer, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0, 1);
                var img = go.GetComponent<Image>();
                var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)) { layer = area.gameObject.layer };
                var lrt = (RectTransform)labelGo.transform;
                lrt.SetParent(rt, false);
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = new Vector2(6, 2);
                lrt.offsetMax = new Vector2(-6, -2);
                var label = labelGo.GetComponent<TextMeshProUGUI>();
                label.raycastTarget = false;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.alignment = TextAlignmentOptions.Center;
                KodeWindow.Styled(labelGo, th => th.ApplyText(label));
                StyledPart part = StyledPart.Add(go, StyleParts.CanvasNode, img, null, new TMP_Text[] { label }).FollowGroups();
                go.AddComponent<CanvasNodeHandler>().Init(this, index);
                nodes.Add(new NodeGo { Rect = rt, Label = label, Part = part });
            }
            return nodes[i];
        }

        PortGo PortAt(NodeGo node, int k, int nodeIndex)
        {
            while (node.Ports.Count <= k)
            {
                int port = node.Ports.Count;
                var go = new GameObject("Port", typeof(RectTransform), typeof(Image)) { layer = area.gameObject.layer };
                var rt = (RectTransform)go.transform;
                rt.SetParent(node.Rect, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(PortSize, PortSize);
                // no fade of its own: a port fades with its node
                StyledPart part = StyledPart.Add(go, StyleParts.CanvasPort, go.GetComponent<Image>());
                go.AddComponent<CanvasPortHandler>().Init(this, nodeIndex, port);
                node.Ports.Add(new PortGo { Rect = rt, Part = part });
            }
            return node.Ports[k];
        }

        LinkGo LinkAt(int i)
        {
            while (links.Count <= i) links.Add(MakeLink(linkLayer, "Link", false));
            return links[i];
        }

        // ---- once a frame ----

        void Sync()
        {
            if (area == null) return;
            Rect r = area.rect;
            Model.SetView(r.width, r.height);
            Model.Sync();
            if (shownVersion != Model.Version || shownW != r.width || shownH != r.height)
            {
                // every change since the last draw was the loose end following the pointer: only that end is drawn again
                bool looseOnly = shownVersion >= 0 && shownW == r.width && shownH == r.height && !Model.LinkFrom.IsNone
                    && Model.Version - shownVersion == Model.LooseEndMoves - shownLoose;
                shownVersion = Model.Version;
                shownLoose = Model.LooseEndMoves;
                shownW = r.width;
                shownH = r.height;
                if (looseOnly) ArrangeLooseEnd(r.width, r.height);
                else Arrange(r.width, r.height);
            }
            // a skin switch repaints the carriers without a change of the model: the lines follow their colour
            for (int i = 0; i < links.Count; i++)
                if (links[i].Line.gameObject.activeSelf && links[i].Line.color != links[i].Carrier.color)
                    links[i].Line.color = links[i].Carrier.color;
            if (rubber.Line.gameObject.activeSelf && rubber.Line.color != rubber.Carrier.color) rubber.Line.color = rubber.Carrier.color;
        }

        void Arrange(float width, float height)
        {
            IReadOnlyList<CanvasNode> data = Model.Nodes;
            for (int i = 0; i < data.Count; i++)
            {
                NodeGo n = NodeAt(i);
                if (!n.Rect.gameObject.activeSelf) n.Rect.gameObject.SetActive(true);
                n.Rect.anchoredPosition = new Vector2(Model.NodeScreenX(i), -Model.NodeScreenY(i));
                n.Rect.sizeDelta = new Vector2(data[i].Width, data[i].Height);
                n.Rect.localScale = new Vector3((float)Model.ScaleX, (float)Model.ScaleY, 1);
                string text = data[i].Label ?? data[i].Id;
                if (n.Label.text != text) n.Label.text = text;
                List<CanvasPort> ports = data[i].Ports;
                for (int k = 0; k < ports.Count; k++)
                {
                    PortGo p = PortAt(n, k, i);
                    if (!p.Rect.gameObject.activeSelf) p.Rect.gameObject.SetActive(true);
                    p.Rect.anchoredPosition = new Vector2(ports[k].X, -ports[k].Y);
                }
                for (int k = ports.Count; k < n.Ports.Count; k++) n.Ports[k].Rect.gameObject.SetActive(false);
            }
            for (int i = data.Count; i < nodes.Count; i++) nodes[i].Rect.gameObject.SetActive(false);

            for (int i = 0; i < Model.Links.Count; i++)
            {
                LinkGo l = LinkAt(i);
                if (!Model.LinkEnds(i, out float x0, out float y0, out float x1, out float y1))
                {
                    if (l.Line.gameObject.activeSelf) l.Line.gameObject.SetActive(false);
                    continue;
                }
                if (!l.Line.gameObject.activeSelf) l.Line.gameObject.SetActive(true);
                Draw(l, x0, y0, x1, y1, width, height);
            }
            for (int i = Model.Links.Count; i < links.Count; i++) links[i].Line.gameObject.SetActive(false);

            ArrangeLooseEnd(width, height);
            ArrangeRemove();
            binder.Repaint();
        }

        // the loose end of the link being made
        void ArrangeLooseEnd(float width, float height)
        {
            PortRef from = Model.LinkFrom;
            if (from.IsNone)
            {
                if (rubber.Line.gameObject.activeSelf) rubber.Line.gameObject.SetActive(false);
            }
            else
            {
                if (!rubber.Line.gameObject.activeSelf) rubber.Line.gameObject.SetActive(true);
                float px = Model.PortScreenX(from), py = Model.PortScreenY(from);
                if (Model.PortOf(from).Output) Draw(rubber, px, py, Model.PointerX, Model.PointerY, width, height);
                else Draw(rubber, Model.PointerX, Model.PointerY, px, py, width, height);
            }
        }

        static void Draw(LinkGo l, float x0, float y0, float x1, float y1, float width, float height)
        {
            LineSeriesGraphic line = l.Line;
            line.XMin = -Margin;
            line.XMax = width + Margin;
            line.YMin = -Margin;
            line.YMax = height + Margin;
            l.Source.Set(x0, y0, x1, y1, width, height);
            line.SetVerticesDirty();
        }

        // the × sits on the selected node's top-right corner or the middle of the selected link
        void ArrangeRemove()
        {
            bool show = Model.SelectedKind != CanvasSelection.None && Model.Enabled;
            float x = 0, y = 0;
            int i = Model.SelectedIndex;
            if (show && i < 0) show = false;
            if (show && Model.SelectedKind == CanvasSelection.Node)
            {
                x = Model.NodeScreenX(i) + Model.NodeScreenWidth(i);
                y = Model.NodeScreenY(i);
            }
            else if (show)
            {
                show = Model.LinkEnds(i, out float x0, out float y0, out float x1, out float y1);
                if (show) CanvasModel.CurvePoint(x0, y0, x1, y1, Model.CurveCount / 2, out x, out y);
            }
            if (removeRect.gameObject.activeSelf != show) removeRect.gameObject.SetActive(show);
            if (!show) return;
            removeRect.anchoredPosition = new Vector2(x, -y);
            removeRect.SetAsLastSibling();
        }

        // ---- the pointer ----

        /// <summary>
        /// An event's raw screen position (<c>position</c>, <c>pressPosition</c>) as a point of the view: canvas units from its top-left
        /// corner, y down.
        /// </summary>
        internal Vector2 ViewPoint(Vector2 raw, Camera cam)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, Displays.Pointer(raw), cam, out Vector2 p);
            Rect r = area.rect;
            return new Vector2(p.x - r.xMin, r.yMax - p.y);
        }

        /// <summary>The node panel of node <paramref name="index"/> (a test or the agent presses it), or null.</summary>
        public RectTransform NodeRect(int index) => index >= 0 && index < nodes.Count && nodes[index].Rect.gameObject.activeSelf ? nodes[index].Rect : null;

        /// <summary>The dot of port <paramref name="port"/> of node <paramref name="node"/>, or null.</summary>
        public RectTransform PortRect(int node, int port) =>
            node >= 0 && node < nodes.Count && port >= 0 && port < nodes[node].Ports.Count ? nodes[node].Ports[port].Rect : null;

        /// <summary>The line of link <paramref name="index"/>, or null.</summary>
        public LineSeriesGraphic LinkLine(int index) => index >= 0 && index < links.Count ? links[index].Line : null;

        /// <summary>The × on the selected item (null while none shows).</summary>
        public RectTransform RemoveButton => removeRect.gameObject.activeSelf ? removeRect : null;

        /// <summary>The hidden image of a link that takes its look from the skin's rules (for tests).</summary>
        public Image LinkLook(int index) => index >= 0 && index < links.Count ? links[index].Carrier : null;

        // ---- handlers ----

        /// <summary>On the canvas's area: the view, for whoever finds it in a window (the agent bridge) and the gestures on the empty canvas.</summary>
        internal sealed class CanvasAreaHandler : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
        {
            public NodeCanvasView View;

            public void OnPointerClick(PointerEventData e)
            {
                if (e.button != PointerEventData.InputButton.Left || e.dragging) return;
                Vector2 p = View.ViewPoint(e.position, e.pressEventCamera);
                CanvasModel m = View.Model;
                int link = m.LinkAt(p.x, p.y);
                if (link >= 0) m.SelectLink(link, KodeWindow.Pointer);
                else
                {
                    m.CancelLink();
                    m.ClearSelection(KodeWindow.Pointer);
                }
            }

            public void OnBeginDrag(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Left) View.Model.BeginPan();
            }

            public void OnDrag(PointerEventData e)
            {
                if (!View.Model.Panning || !Displays.SameDisplay(e)) return;
                Vector2 from = View.ViewPoint(e.pressPosition, e.pressEventCamera), now = View.ViewPoint(e.position, e.pressEventCamera);
                View.Model.PanDragBy(now.x - from.x, now.y - from.y);
            }

            public void OnEndDrag(PointerEventData e) => View.Model.EndPan();

            public void OnScroll(PointerEventData e)
            {
                Vector2 p = View.ViewPoint(e.position, e.enterEventCamera);
                View.Model.Wheel(e.scrollDelta.y, p.x, p.y, KodeWindow.Pointer);
            }

            void OnDisable()
            {
                if (View != null) View.Model.EndPan();
            }
        }

        sealed class CanvasNodeHandler : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            NodeCanvasView view;
            int index;
            // this handler began the model's drag: the model keeps the node, wherever the host's list moves it
            bool dragging;

            public void Init(NodeCanvasView v, int i)
            {
                view = v;
                index = i;
            }

            public void OnPointerDown(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Left) view.Model.SelectNode(index, KodeWindow.Pointer);
            }

            public void OnBeginDrag(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Left) dragging = view.Model.BeginNodeDrag(index, KodeWindow.Pointer);
            }

            public void OnDrag(PointerEventData e)
            {
                if (!dragging || !Displays.SameDisplay(e)) return;
                Vector2 from = view.ViewPoint(e.pressPosition, e.pressEventCamera), now = view.ViewPoint(e.position, e.pressEventCamera);
                view.Model.DragNodeBy(now.x - from.x, now.y - from.y);
            }

            public void OnEndDrag(PointerEventData e)
            {
                if (!dragging) return;
                dragging = false;
                view.Model.EndNodeDrag();
            }

            void OnDisable()
            {
                if (!dragging) return;
                dragging = false;
                if (view != null) view.Model.CancelNodeDrag();
            }
        }

        sealed class CanvasPortHandler : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            NodeCanvasView view;
            int node, port;

            public void Init(NodeCanvasView v, int n, int p)
            {
                view = v;
                node = n;
                port = p;
            }

            public void OnPointerClick(PointerEventData e)
            {
                if (e.button != PointerEventData.InputButton.Left || e.dragging) return;
                CanvasModel m = view.Model;
                // a click begins a link, or ends the pending one here
                if (m.LinkFrom.IsNone) m.BeginLink(new PortRef(node, port));
                else m.LinkTo(new PortRef(node, port), KodeWindow.Pointer);
            }

            public void OnBeginDrag(PointerEventData e)
            {
                if (e.button != PointerEventData.InputButton.Left) return;
                view.Model.CancelLink();
                if (view.Model.BeginLink(new PortRef(node, port))) Follow(e);
            }

            public void OnDrag(PointerEventData e) => Follow(e);

            void Follow(PointerEventData e)
            {
                if (!Displays.SameDisplay(e)) return;
                Vector2 p = view.ViewPoint(e.position, e.pressEventCamera);
                view.Model.SetPointer(p.x, p.y);
            }

            public void OnEndDrag(PointerEventData e)
            {
                CanvasModel m = view.Model;
                if (m.LinkFrom.IsNone) return;
                Vector2 p = view.ViewPoint(e.position, e.pressEventCamera);
                // released on another monitor: on no port
                PortRef target = Displays.SameDisplay(e) ? m.PortAt(p.x, p.y) : PortRef.None;
                if (target.IsNone) m.CancelLink();
                else m.LinkTo(target, KodeWindow.Pointer);
            }
        }
    }

    public partial class KodeWindow
    {
        /// <summary>
        /// A node canvas over the host's nodes and links: <paramref name="height"/> units high, nodes as panels, ports as dots, links as
        /// curves. <paramref name="move"/> is told the new corner of a dragged node (once, at the release), <paramref name="canConnect"/>
        /// whether an output may be linked to an input, <paramref name="connect"/> to add a link, <paramref name="remove"/> to delete the
        /// selected node or link (a × on it); the host calls <see cref="CanvasModel.DataChanged"/> after it changes its data. The canvas is
        /// pointer-only in game (no key, no Delete). The model is enabled while <paramref name="enabled"/> and the CanvasGroups above the
        /// canvas allow it (<see cref="NodeCanvasView.GroupsAllowed"/>).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public NodeCanvasView NodeCanvas(UIObject parent, float height, IReadOnlyList<CanvasNode> nodes, IReadOnlyList<CanvasLink> links,
            Action<CanvasNode, float, float, ChangeSource> move, Func<CanvasPort, CanvasPort, bool> canConnect,
            Action<CanvasPort, CanvasPort, ChangeSource> connect, Action<CanvasSelection, string, ChangeSource> remove, out CanvasModel model, string label = null,
            Func<bool> enabled = null)
        {
            NodeCanvasView view = null;
            var made = new CanvasModel(nodes, links, move, canConnect, connect, remove, () => (enabled == null || enabled()) && (view == null || view.GroupsAllowed))
                { Label = ShownLabel(label ?? LabelBefore(parent)) ?? Behaviour.Frame.Label };
            model = made;
            view = NodeCanvas(parent, height, made);
            return view;
        }

        /// <summary>
        /// A node canvas drawn from a model the host made. Its nodes (and their ports with them) dim while the model is disabled or a CanvasGroup above is off; the model's enabled
        /// function is the host's, which reads <see cref="NodeCanvasView.GroupsAllowed"/> for the canvas to refuse there too.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public NodeCanvasView NodeCanvas(UIObject parent, float height, CanvasModel model)
        {
            if (string.IsNullOrEmpty(model.Label)) model.Label = Behaviour.Frame.Label;
            UIEmpty box = parent.Add<UIEmpty>("NodeCanvas");
            box.FlexibleLayout(true, false);
            box.Finish();
            GameObject go = box.gameObject;
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            le.flexibleWidth = 1;
            le.flexibleHeight = 0;
            var img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
            StyledPart.Add(go, Headless.StyleParts.CanvasArea, img);
            go.AddComponent<RectMask2D>();
            Record(parent, go, KodeKit.Headless.SpecKinds.Canvas, model, Headless.StyleParts.CanvasArea);
            return new NodeCanvasView(this, (RectTransform)go.transform, model);
        }
    }
}
