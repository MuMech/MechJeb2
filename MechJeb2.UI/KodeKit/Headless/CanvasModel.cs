#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here (see ChoiceModel.cs).
namespace KodeKit.Headless
{
    /// <summary>A connection point of a canvas node: an output on its right or an input on its left, as the host places it.</summary>
    [NotAWidget("data: a port of a canvas node, the host's")]
    public sealed class CanvasPort
    {
        /// <summary>Unique on the canvas.</summary>
        public string Id;

        /// <summary>What the port is called to a player or an agent (null: its id).</summary>
        public string Label;

        /// <summary>True for an output, false for an input: a link goes from an output to an input.</summary>
        public bool Output;

        /// <summary>The port's centre from the node's top-left corner, in canvas units at scale 1.</summary>
        public float X, Y;
    }

    /// <summary>A node of a canvas: its box in canvas units and its ports. The host owns it and changes its position when the model asks (<see cref="CanvasModel"/>).</summary>
    [NotAWidget("data: a node of a canvas, the host's")]
    public sealed class CanvasNode
    {
        /// <summary>Unique on the canvas.</summary>
        public string Id;

        /// <summary>What the node shows and is called.</summary>
        public string Label;

        /// <summary>The top-left corner and the size, in canvas units.</summary>
        public float X, Y, Width, Height;

        public readonly List<CanvasPort> Ports = new List<CanvasPort>();
    }

    /// <summary>A link between an output and an input, by port id.</summary>
    [NotAWidget("data: a link of a canvas, the host's")]
    public sealed class CanvasLink
    {
        /// <summary>Unique on the canvas.</summary>
        public string Id;

        /// <summary>The id of the output port the link leaves, and of the input port it enters.</summary>
        public string From, To;

        /// <summary>What the link is called to an agent (null: "from → to", made once).</summary>
        public string Label;
    }

    /// <summary>What is selected on a canvas.</summary>
    public enum CanvasSelection { None, Node, Link }

    /// <summary>Why a link was refused.</summary>
    public enum LinkRefusal { None, Disabled, NoPendingLink, NoSuchPort, SamePort, SameDirection, Duplicate, Host }

    /// <summary>A port of a canvas as an index of its node and an index among that node's ports; <see cref="Node"/> is -1 for none.</summary>
    public struct PortRef
    {
        public int Node, Port;

        public PortRef(int node, int port)
        {
            Node = node;
            Port = port;
        }

        public static PortRef None => new PortRef(-1, -1);

        public bool IsNone => Node < 0;

        public bool Equals(PortRef o) => Node == o.Node && Port == o.Port;
    }

    /// <summary>
    /// A 2-D canvas of nodes and links, without Unity: the view's pan and zoom, what is under a point, what is selected, a node dragged,
    /// a link made. KodeKit's <c>NodeCanvas</c> draws it.
    /// <list type="bullet">
    /// <item>The nodes, their ports and the links are the host's data, read live (<see cref="CanvasNode"/>, <see cref="CanvasLink"/>); the
    /// host calls <see cref="DataChanged"/> after it changes them. A canvas has a world (<see cref="SetWorld"/>, canvas units) and a view
    /// (<see cref="SetView"/>, the size of the area shown, in the same units at scale 1): two <see cref="ViewportModel"/> hold the
    /// window on each axis, with its rules (a zoom keeps the point under the pointer where it is, the window stays inside the world,
    /// the narrowest span is <see cref="MaxZoom"/> times closer than the default). <see cref="ToScreenX"/> and <see cref="ToWorldX"/>
    /// convert; points in the view are in canvas units from its top-left corner, y down.</item>
    /// <item><see cref="Wheel"/> and <see cref="ZoomAt"/> zoom about a point of the view; a pan drag (<see cref="BeginPan"/>,
    /// <see cref="PanDragBy"/> with the pointer's whole offset since the press, <see cref="EndPan"/>) moves the window.</item>
    /// <item>Hit tests (<see cref="NodeAt"/>, <see cref="PortAt"/>, <see cref="LinkAt"/>) take a point of the view and give an index, the
    /// topmost node first; a link is hit within <see cref="LinkSlop"/> of its curve, a port within <see cref="PortSlop"/>. They allocate nothing.</item>
    /// <item>One node or one link is selected (<see cref="SelectNode"/>, <see cref="SelectLink"/>, <see cref="ClearSelection"/>). A
    /// selection the host's data no longer holds is dropped at <see cref="Sync"/>.</item>
    /// <item>A node drag (<see cref="BeginNodeDrag"/>, <see cref="DragNodeBy"/> with the pointer's whole offset since the press,
    /// <see cref="EndNodeDrag"/>) shows the node moved, kept inside the world, and makes one commit: the host's move delegate at the end,
    /// with the reason <see cref="ChangeReason.Drag"/>, and none when the node came back to where it was.</item>
    /// <item>A link (<see cref="BeginLink"/>, <see cref="LinkTo"/>) goes from an output to an input, whichever is pressed first, never
    /// from a port to itself, never twice between the same two ports, and only when the host's <c>canConnect</c> agrees
    /// (<see cref="LastRefusal"/> says which rule). An attempt that fails ends the pending link. The host's <c>connect</c> adds the link.</item>
    /// <item>The pending link's port and the dragged node are kept as the host's objects (or their ids), not as indexes: a node removed,
    /// added or reordered moves neither to another node, and one that is gone ends the link or the drag (with no commit).</item>
    /// <item><see cref="RemoveSelected"/> asks the host's <c>remove</c> to delete the selected node or link (the host deletes a node's
    /// links too) and clears the selection. In game it is a pointer × on the selected item: there is no Delete key (KSP's docking-mode key) and
    /// the canvas has no keyboard scope.</item>
    /// <item>Disabled, it refuses node drags, links and removal; the view can still be moved and an item selected.</item>
    /// <item><see cref="Key"/> (model only, as the graph's: in game a canvas is pointer-only) pans on the arrows, zooms on Page Up and
    /// Page Down, resets on Home, and Escape ends a pending link or clears the selection.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the canvas (a region), a <c>node.&lt;id&gt;</c> (On when selected, Grabbed while
    /// dragged), a <c>link.&lt;id&gt;</c> (On when selected) and a <c>port.&lt;id&gt;</c> (On while it starts a pending link), all
    /// buttons: a press selects a node or a link, and presses a port as a click does (the first starts a link, the second ends it).</item>
    /// </list>
    /// </summary>
    public sealed class CanvasModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a node canvas, the selection ("node id", "link id", or empty) as the value, its nodes and links counted in
        // the description and listed with their ports as the items (the ids its verbs take); ControlActions.Canvas's verbs ----

        string IAgentControl.Kind(CommitTarget target) => "canvas";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "canvas";
            into.Label = AgentControl.Clean(Label ?? "");
            into.Enabled = Enabled;
            into.Description = Nodes.Count + " nodes, " + Links.Count + " links";
            into.Value = ControlActions.CanvasValue(this);
            into.Items = ControlActions.CanvasItems(this);
            into.Actions = ControlActions.CanvasActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = ControlActions.Canvas(this, action, args);
            return true;
        }

        /// <summary>How many segments a link's curve has (it has one more point).</summary>
        public const int CurveSegments = 12;

        readonly IReadOnlyList<CanvasNode> nodes;
        readonly IReadOnlyList<CanvasLink> links;
        readonly Action<CanvasNode, float, float, ChangeSource> move;
        readonly Func<CanvasPort, CanvasPort, bool> canConnect;
        readonly Action<CanvasPort, CanvasPort, ChangeSource> connect;
        readonly Action<CanvasSelection, string, ChangeSource> remove;
        readonly Func<bool> enabled;
        readonly PartsClock clock = new PartsClock();

        // the label of each link the host gave none: "from → to", made once per link until the host's data changes (never written to the host's link)
        readonly Dictionary<CanvasLink, string> linkLabels = new Dictionary<CanvasLink, string>();
        PartSlot[] slots;

        float viewW, viewH;
        double panStartX, panStartY, panScaleX, panScaleY;
        bool panning;
        // the dragged node: the host's object, and its index as last found (DragIndex finds it again after the host's list changed)
        CanvasNode dragged;
        int dragNode = -1;
        float dragX, dragY;
        ChangeSource dragSource;
        CanvasSelection selKind;
        string selId;
        // the port the pending link leaves: the host's object, and its place as last found (Pending finds it again)
        CanvasPort pendingPort;
        PortRef pending = PortRef.None;
        float pointerX, pointerY;
        double maxZoom = 4;

        /// <param name="nodes">The nodes, the host's list, read live.</param>
        /// <param name="links">The links, the host's list, read live.</param>
        /// <param name="move">Moves a node to a new top-left corner (the host writes its data): called once at the end of a drag.</param>
        /// <param name="canConnect">Whether an output port may be linked to an input port (null: any pair).</param>
        /// <param name="connect">Adds a link from an output port to an input port (the host writes its data).</param>
        /// <param name="remove">Deletes the selected node or link by id (the host writes its data).</param>
        public CanvasModel(IReadOnlyList<CanvasNode> nodes, IReadOnlyList<CanvasLink> links, Action<CanvasNode, float, float, ChangeSource> move,
            Func<CanvasPort, CanvasPort, bool> canConnect = null, Action<CanvasPort, CanvasPort, ChangeSource> connect = null,
            Action<CanvasSelection, string, ChangeSource> remove = null, Func<bool> enabled = null)
        {
            this.nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
            this.links = links ?? throw new ArgumentNullException(nameof(links));
            this.move = move;
            this.canConnect = canConnect;
            this.connect = connect;
            this.remove = remove;
            this.enabled = enabled;
            X = new ViewportModel(0, 1000) { AutoFollow = false, ResetFollows = false };
            Y = new ViewportModel(0, 1000) { AutoFollow = false, ResetFollows = false };
            Touch();
        }

        /// <summary>What the canvas is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The window on each axis, in canvas units.</summary>
        public ViewportModel X { get; }

        public ViewportModel Y { get; }

        public bool Enabled => enabled == null || enabled();

        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        public ChangeReason LastReason { get; private set; } = ChangeReason.Unspecified;

        /// <summary>Moves with every change the view draws: the window, the selection, a dragged node, a pending link, the host's data.</summary>
        public int Version { get; private set; }

        /// <summary>The selected node or link changed: its id before and after (null: none), the source and the reason.</summary>
        public event Action<ValueChange<string>> ValueChanged;

        public IReadOnlyList<CanvasNode> Nodes => nodes;

        public IReadOnlyList<CanvasLink> Links => links;

        /// <summary>How far in a zoom goes, as a multiple of the scale a reset shows (at least 1).</summary>
        public double MaxZoom
        {
            get => maxZoom;
            set
            {
                maxZoom = Math.Max(1, value);
                ApplyLimits();
            }
        }

        /// <summary>How near a point must be to a link's curve to hit it, in canvas units of the view.</summary>
        public float LinkSlop = 6;

        /// <summary>How near a point must be to a port's centre to hit it.</summary>
        public float PortSlop = 8;

        // ---- the world and the view ----

        /// <summary>The area the nodes live in, in canvas units: a pan stays inside it and a node is kept inside it.</summary>
        public void SetWorld(float x0, float y0, float x1, float y1)
        {
            bool changed = X.SetData(x0, x1);
            changed |= Y.SetData(y0, y1);
            if (changed) Version++;
        }

        /// <summary>
        /// The size of the area shown at scale 1 (its width and height in canvas units). A zoomed window keeps its scale when the area
        /// resizes; both axes take the new size as their default span (what <see cref="Reset"/> shows) and their zoom limit first,
        /// zoomed or not, so a reset after a resize shows both at the new size's scale.
        /// </summary>
        public void SetView(float width, float height)
        {
            if (float.IsNaN(width) || float.IsNaN(height) || width <= 0 || height <= 0) return;
            if (width == viewW && height == viewH) return;
            float oldW = viewW, oldH = viewH;
            bool zoomedX = oldW > 0 && X.Zoomed, zoomedY = oldH > 0 && Y.Zoomed;
            double spanX = X.Span, spanY = Y.Span;
            viewW = width;
            viewH = height;
            X.SetDefaultSpan(width);
            Y.SetDefaultSpan(height);
            ApplyLimits();
            if (zoomedX) X.Show(X.Start, X.Start + spanX * width / oldW, ChangeSource.Program);
            if (zoomedY) Y.Show(Y.Start, Y.Start + spanY * height / oldH, ChangeSource.Program);
            Version++;
        }

        void ApplyLimits()
        {
            if (viewW > 0) X.MinSpan = viewW / maxZoom;
            if (viewH > 0) Y.MinSpan = viewH / maxZoom;
        }

        public float ViewWidth => viewW;

        public float ViewHeight => viewH;

        /// <summary>Canvas units of the view per world unit, along x and y (0 before the view's size is known).</summary>
        public double ScaleX => viewW > 0 && X.Span > 0 ? viewW / X.Span : 0;

        public double ScaleY => viewH > 0 && Y.Span > 0 ? viewH / Y.Span : 0;

        /// <summary>Where a world x falls in the view.</summary>
        public float ToScreenX(double wx) => (float)((wx - X.Start) * ScaleX);

        public float ToScreenY(double wy) => (float)((wy - Y.Start) * ScaleY);

        /// <summary>The world x at a point of the view.</summary>
        public double ToWorldX(float px) => ScaleX > 0 ? X.Start + px / ScaleX : X.Start;

        public double ToWorldY(float py) => ScaleY > 0 ? Y.Start + py / ScaleY : Y.Start;

        /// <summary>Zooms in by <paramref name="factor"/> (below 1: out) about the point (<paramref name="px"/>, <paramref name="py"/>) of the view. True when the window changed.</summary>
        public bool ZoomAt(double factor, float px, float py, ChangeSource source) => Zoom(factor, px, py, source, ChangeReason.Step);

        /// <summary>Wheel notches over the view (positive: away from the player, zooms in) at a point of it.</summary>
        public bool Wheel(double notches, float px, float py, ChangeSource source)
        {
            if (notches == 0 || double.IsNaN(notches) || double.IsInfinity(notches)) return false;
            double factor = Math.Pow(X.WheelZoom, Math.Max(-10, Math.Min(10, notches)));
            return Zoom(factor, px, py, source, ChangeReason.Wheel);
        }

        bool Zoom(double factor, float px, float py, ChangeSource source, ChangeReason reason)
        {
            if (viewW <= 0 || viewH <= 0 || !(factor > 0) || double.IsInfinity(factor)) return false;
            // both axes zoom by the same factor, held to what the tighter of them allows, so the scale stays alike on both
            double most = Math.Min(X.MinSpan > 0 ? X.Span / X.MinSpan : double.MaxValue, Y.MinSpan > 0 ? Y.Span / Y.MinSpan : double.MaxValue);
            double least = Math.Max(X.Span / WidestSpan(X), Y.Span / WidestSpan(Y));
            if (least > most) return false;
            factor = Math.Max(least, Math.Min(most, factor));
            bool a = X.ZoomAt(factor, px / viewW, source);
            bool b = Y.ZoomAt(factor, py / viewH, source);
            if (!a && !b) return false;
            Moved(source, reason);
            return true;
        }

        // the widest span a zoom out reaches: the world, or the span the view started at when that is wider
        static double WidestSpan(ViewportModel v) => Math.Max(v.Extent, v.DefaultSpan > 0 && !double.IsInfinity(v.DefaultSpan) ? v.DefaultSpan : v.Extent);

        /// <summary>Back to the scale the view started at, at the world's start.</summary>
        public bool Reset(ChangeSource source)
        {
            bool a = X.Reset(source);
            bool b = Y.Reset(source);
            if (!a && !b) return false;
            Moved(source, ChangeReason.KeyPress);
            return true;
        }

        void Moved(ChangeSource source, ChangeReason reason)
        {
            LastSource = source;
            LastReason = reason;
            Version++;
        }

        /// <summary>A pan drag begins (the pointer went down on the empty canvas).</summary>
        public bool BeginPan()
        {
            if (panning || viewW <= 0 || viewH <= 0) return false;
            panning = true;
            panStartX = X.Start;
            panStartY = Y.Start;
            panScaleX = ScaleX;
            panScaleY = ScaleY;
            return true;
        }

        /// <summary>The pointer is (<paramref name="dx"/>, <paramref name="dy"/>) from where it pressed, in canvas units of the view: the window moves the other way. False outside a pan.</summary>
        public bool PanDragBy(float dx, float dy)
        {
            if (!panning) return false;
            bool a = X.PanTo(panStartX - dx / panScaleX, ChangeSource.Pointer);
            bool b = Y.PanTo(panStartY - dy / panScaleY, ChangeSource.Pointer);
            if (!a && !b) return false;
            Moved(ChangeSource.Pointer, ChangeReason.Drag);
            return true;
        }

        public void EndPan() => panning = false;

        public bool Panning => panning;

        // ---- what is under a point ----

        float NodeLeft(int i) => nodes[i].X + (i == DragIndex ? dragX : 0);

        float NodeTop(int i) => nodes[i].Y + (i == DragIndex ? dragY : 0);

        // the same port or node of the host: the object, or one with its id (a host that rebuilt its lists)
        static bool Same(CanvasPort a, CanvasPort b) => a != null && (ReferenceEquals(a, b) || b.Id != null && a.Id == b.Id);

        static bool Same(CanvasNode a, CanvasNode b) => a != null && (ReferenceEquals(a, b) || b.Id != null && a.Id == b.Id);

        // where the pending link's port is now (none: no link pending, or its port is gone); allocates nothing
        PortRef Pending
        {
            get
            {
                if (pendingPort == null) return PortRef.None;
                if (Same(PortOf(pending), pendingPort)) return pending;
                for (int n = 0; n < nodes.Count; n++)
                {
                    List<CanvasPort> ports = nodes[n].Ports;
                    for (int k = 0; k < ports.Count; k++)
                        if (Same(ports[k], pendingPort))
                            return pending = new PortRef(n, k);
                }
                return PortRef.None;
            }
        }

        // where the dragged node is now (-1: no drag, or the node is gone); allocates nothing
        int DragIndex
        {
            get
            {
                if (dragged == null) return -1;
                if (dragNode >= 0 && dragNode < nodes.Count && Same(nodes[dragNode], dragged)) return dragNode;
                for (int i = 0; i < nodes.Count; i++)
                    if (Same(nodes[i], dragged))
                        return dragNode = i;
                return -1;
            }
        }

        /// <summary>A node's left edge and top in the view (a dragged node where it is shown).</summary>
        public float NodeScreenX(int i) => ToScreenX(NodeLeft(i));

        public float NodeScreenY(int i) => ToScreenY(NodeTop(i));

        /// <summary>A node's size in the view.</summary>
        public float NodeScreenWidth(int i) => (float)(nodes[i].Width * ScaleX);

        public float NodeScreenHeight(int i) => (float)(nodes[i].Height * ScaleY);

        /// <summary>A port's centre in the view.</summary>
        public float PortScreenX(PortRef p) => ToScreenX(NodeLeft(p.Node) + nodes[p.Node].Ports[p.Port].X);

        public float PortScreenY(PortRef p) => ToScreenY(NodeTop(p.Node) + nodes[p.Node].Ports[p.Port].Y);

        public CanvasPort PortOf(PortRef p) => p.Node >= 0 && p.Node < nodes.Count && p.Port >= 0 && p.Port < nodes[p.Node].Ports.Count ? nodes[p.Node].Ports[p.Port] : null;

        /// <summary>The topmost node under the point (the last in the list is drawn last), or -1.</summary>
        public int NodeAt(float px, float py)
        {
            double wx = ToWorldX(px), wy = ToWorldY(py);
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                float l = NodeLeft(i), t = NodeTop(i);
                if (wx >= l && wx <= l + nodes[i].Width && wy >= t && wy <= t + nodes[i].Height) return i;
            }
            return -1;
        }

        /// <summary>The port whose centre is nearest the point and within <see cref="PortSlop"/>, or none.</summary>
        public PortRef PortAt(float px, float py)
        {
            PortRef best = PortRef.None;
            float bestD = PortSlop * PortSlop;
            for (int n = nodes.Count - 1; n >= 0; n--)
            {
                List<CanvasPort> ports = nodes[n].Ports;
                for (int k = 0; k < ports.Count; k++)
                {
                    var p = new PortRef(n, k);
                    float dx = PortScreenX(p) - px, dy = PortScreenY(p) - py, d = dx * dx + dy * dy;
                    if (d > bestD) continue;
                    bestD = d;
                    best = p;
                }
            }
            return best;
        }

        /// <summary>The port with the id <paramref name="id"/>, or none.</summary>
        public PortRef FindPort(string id)
        {
            if (id == null) return PortRef.None;
            for (int n = 0; n < nodes.Count; n++)
            {
                List<CanvasPort> ports = nodes[n].Ports;
                for (int k = 0; k < ports.Count; k++)
                    if (ports[k].Id == id)
                        return new PortRef(n, k);
            }
            return PortRef.None;
        }

        /// <summary>The link with the id <paramref name="id"/> (an index), or -1.</summary>
        public int FindLink(string id)
        {
            for (int i = 0; i < links.Count; i++)
                if (links[i].Id == id)
                    return i;
            return -1;
        }

        /// <summary>The node with the id <paramref name="id"/> (an index), or -1.</summary>
        public int FindNode(string id)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].Id == id)
                    return i;
            return -1;
        }

        /// <summary>A link's two ends in the view; false when one of its ports isn't there.</summary>
        public bool LinkEnds(int link, out float x0, out float y0, out float x1, out float y1)
        {
            PortRef a = FindPort(links[link].From), b = FindPort(links[link].To);
            if (a.IsNone || b.IsNone)
            {
                x0 = y0 = x1 = y1 = 0;
                return false;
            }
            x0 = PortScreenX(a);
            y0 = PortScreenY(a);
            x1 = PortScreenX(b);
            y1 = PortScreenY(b);
            return true;
        }

        /// <summary>The segments of a link's curve: <see cref="CurveSegments"/>.</summary>
        public int CurveCount => CurveSegments;

        /// <summary>Point <paramref name="k"/> (0 to <see cref="CurveCount"/>) of the curve from (x0, y0) to (x1, y1): a cubic that leaves rightwards and arrives from the left.</summary>
        public static void CurvePoint(float x0, float y0, float x1, float y1, int k, out float x, out float y)
        {
            float t = k / (float)CurveSegments, u = 1 - t;
            float reach = Math.Max(30f, Math.Abs(x1 - x0) * 0.5f);
            float c1 = x0 + reach, c2 = x1 - reach;
            x = u * u * u * x0 + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * x1;
            y = u * u * u * y0 + 3 * u * u * t * y0 + 3 * u * t * t * y1 + t * t * t * y1;
        }

        /// <summary>The link whose curve passes within <see cref="LinkSlop"/> of the point (the nearest), or -1.</summary>
        public int LinkAt(float px, float py)
        {
            int best = -1;
            float bestD = LinkSlop * LinkSlop;
            for (int i = 0; i < links.Count; i++)
            {
                if (!LinkEnds(i, out float x0, out float y0, out float x1, out float y1)) continue;
                CurvePoint(x0, y0, x1, y1, 0, out float ax, out float ay);
                for (int k = 1; k <= CurveSegments; k++)
                {
                    CurvePoint(x0, y0, x1, y1, k, out float bx, out float by);
                    float d = SegmentDistance(px, py, ax, ay, bx, by);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = i;
                    }
                    ax = bx;
                    ay = by;
                }
            }
            return best;
        }

        // the squared distance from a point to a segment
        static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, len = dx * dx + dy * dy;
            float t = len > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * dx + (py - ay) * dy) / len)) : 0;
            float cx = ax + t * dx - px, cy = ay + t * dy - py;
            return cx * cx + cy * cy;
        }

        // ---- the selection ----

        public CanvasSelection SelectedKind => selKind;

        /// <summary>The id of the selected node or link, or null.</summary>
        public string SelectedId => selKind == CanvasSelection.None ? null : selId;

        /// <summary>Selects node <paramref name="index"/> (reason <see cref="ChangeReason.ItemPress"/>); false when it isn't there or is selected already.</summary>
        public bool SelectNode(int index, ChangeSource source) => index >= 0 && index < nodes.Count && Select(CanvasSelection.Node, nodes[index].Id, source);

        public bool SelectLink(int index, ChangeSource source) => index >= 0 && index < links.Count && Select(CanvasSelection.Link, links[index].Id, source);

        public bool ClearSelection(ChangeSource source) => selKind != CanvasSelection.None && Select(CanvasSelection.None, null, source);

        bool Select(CanvasSelection kind, string id, ChangeSource source)
        {
            if (kind == selKind && id == selId) return false;
            string old = SelectedId;
            selKind = kind;
            selId = id;
            LastSource = source;
            LastReason = ChangeReason.ItemPress;
            Version++;
            Touch();
            using (CommitPath.Because(ChangeReason.ItemPress)) ValueChanged?.Invoke(new ValueChange<string>(old, SelectedId, source, ChangeReason.ItemPress));
            return true;
        }

        /// <summary>The index of the selected node (-1: none) or link.</summary>
        public int SelectedIndex => selKind == CanvasSelection.Node ? FindNode(selId) : selKind == CanvasSelection.Link ? FindLink(selId) : -1;

        /// <summary>
        /// Deletes the selected node or link through the host's <c>remove</c> (it deletes a node's links too), then clears the selection.
        /// False with nothing selected, no host delegate, or while disabled.
        /// </summary>
        public bool RemoveSelected(ChangeSource source)
        {
            if (!Enabled || selKind == CanvasSelection.None || remove == null) return false;
            CanvasSelection kind = selKind;
            string id = selId;
            LastSource = source;
            LastReason = ChangeReason.ItemPress;
            using (CommitPath.Because(ChangeReason.ItemPress)) remove(kind, id, source);
            Version++;
            Select(CanvasSelection.None, null, source);
            return true;
        }

        // ---- a node dragged ----

        /// <summary>The node being dragged (-1: none).</summary>
        public int DraggedNode => DragIndex;

        public bool Dragging => DragIndex >= 0;

        /// <summary>A drag of node <paramref name="index"/> begins. False while disabled, during another drag, or for a node that isn't there.</summary>
        public bool BeginNodeDrag(int index, ChangeSource source)
        {
            if (!Enabled || dragged != null || index < 0 || index >= nodes.Count || move == null) return false;
            dragged = nodes[index];
            dragNode = index;
            dragX = dragY = 0;
            dragSource = source;
            Version++;
            Touch();
            return true;
        }

        /// <summary>The pointer is (<paramref name="dx"/>, <paramref name="dy"/>) from where it pressed, in canvas units of the view: the node is shown moved, inside the world. Allocates nothing.</summary>
        public bool DragNodeBy(float dx, float dy)
        {
            int i = DragIndex;
            if (i < 0 || ScaleX <= 0 || ScaleY <= 0) return false;
            CanvasNode n = nodes[i];
            float nx = Clamp(n.X + (float)(dx / ScaleX), (float)X.DataMin, (float)X.DataMax - n.Width);
            float ny = Clamp(n.Y + (float)(dy / ScaleY), (float)Y.DataMin, (float)Y.DataMax - n.Height);
            if (nx - n.X == dragX && ny - n.Y == dragY) return false;
            dragX = nx - n.X;
            dragY = ny - n.Y;
            Version++;
            return true;
        }

        static float Clamp(float v, float lo, float hi) => hi < lo ? lo : v < lo ? lo : v > hi ? hi : v;

        /// <summary>The drag ends: the host's move delegate runs once with the new corner, unless the node is where it began. True when it ran.</summary>
        public bool EndNodeDrag()
        {
            if (dragged == null) return false;
            int i = DragIndex;
            if (i < 0)
            {
                // the node went during the drag: nothing to move
                CancelNodeDrag();
                return false;
            }
            CanvasNode n = nodes[i];
            float nx = n.X + dragX, ny = n.Y + dragY;
            bool moved = dragX != 0 || dragY != 0;
            ChangeSource source = dragSource;
            if (moved)
            {
                LastSource = source;
                LastReason = ChangeReason.Drag;
                using (CommitPath.Because(ChangeReason.Drag)) move(n, nx, ny, source);
            }
            dragged = null;
            dragNode = -1;
            dragX = dragY = 0;
            Version++;
            Touch();
            return moved;
        }

        /// <summary>The drag ends with no move.</summary>
        public void CancelNodeDrag()
        {
            if (dragged == null) return;
            dragged = null;
            dragNode = -1;
            dragX = dragY = 0;
            Version++;
            Touch();
        }

        // ---- a link made ----

        /// <summary>The port the pending link leaves (none: no link is being made).</summary>
        public PortRef LinkFrom => Pending;

        /// <summary>The last pointer position given to <see cref="SetPointer"/>: where the pending link's loose end is drawn.</summary>
        public float PointerX => pointerX;

        public float PointerY => pointerY;

        /// <summary>Why the last <see cref="LinkTo"/> or <see cref="CanLink"/> refused (None when it didn't).</summary>
        public LinkRefusal LastRefusal { get; private set; }

        /// <summary>The loose end of a pending link follows the pointer.</summary>
        public void SetPointer(float px, float py)
        {
            if (px == pointerX && py == pointerY) return;
            pointerX = px;
            pointerY = py;
            if (pendingPort == null) return;
            Version++;
            LooseEndMoves++;
        }

        /// <summary>
        /// How many of <see cref="Version"/>'s changes were only the pending link's loose end following the pointer: a view whose
        /// <see cref="Version"/> and this moved by the same amount since it drew redraws just that end.
        /// </summary>
        public int LooseEndMoves { get; private set; }

        /// <summary>A link begins at a port. False while disabled, with a link pending, or for a port that isn't there.</summary>
        public bool BeginLink(PortRef port)
        {
            if (!Enabled || pendingPort != null || PortOf(port) == null) return false;
            pending = port;
            pendingPort = PortOf(port);
            Version++;
            Touch();
            return true;
        }

        /// <summary>The pending link is dropped.</summary>
        public bool CancelLink()
        {
            if (pendingPort == null) return false;
            pending = PortRef.None;
            pendingPort = null;
            Version++;
            Touch();
            return true;
        }

        /// <summary>Which rule a link between <paramref name="a"/> and <paramref name="b"/> breaks (None: it may be made). Sets nothing.</summary>
        public LinkRefusal CanLink(PortRef a, PortRef b)
        {
            if (!Enabled) return LinkRefusal.Disabled;
            CanvasPort pa = PortOf(a), pb = PortOf(b);
            if (pa == null || pb == null) return LinkRefusal.NoSuchPort;
            if (pa == pb) return LinkRefusal.SamePort;
            if (pa.Output == pb.Output) return LinkRefusal.SameDirection;
            CanvasPort from = pa.Output ? pa : pb, to = pa.Output ? pb : pa;
            for (int i = 0; i < links.Count; i++)
                if (links[i].From == from.Id && links[i].To == to.Id)
                    return LinkRefusal.Duplicate;
            return canConnect != null && !canConnect(from, to) ? LinkRefusal.Host : LinkRefusal.None;
        }

        /// <summary>
        /// Ends the pending link on <paramref name="target"/>: the host's <c>connect</c> runs with the output and the input when the
        /// rules allow it (<see cref="CanLink"/>). The pending link ends either way. False when refused (<see cref="LastRefusal"/>).
        /// </summary>
        public bool LinkTo(PortRef target, ChangeSource source)
        {
            if (pendingPort == null)
            {
                LastRefusal = LinkRefusal.NoPendingLink;
                return false;
            }
            // where its port is now: none when the host removed it (refused, NoSuchPort)
            PortRef from = Pending;
            pending = PortRef.None;
            pendingPort = null;
            LinkRefusal why = CanLink(from, target);
            if (why == LinkRefusal.None && connect == null) why = LinkRefusal.Host;
            LastRefusal = why;
            Version++;
            Touch();
            if (why != LinkRefusal.None) return false;
            CanvasPort pa = PortOf(from), pb = PortOf(target);
            LastSource = source;
            LastReason = ChangeReason.ItemPress;
            using (CommitPath.Because(ChangeReason.ItemPress)) connect(pa.Output ? pa : pb, pa.Output ? pb : pa, source);
            return true;
        }

        // ---- keys (the bridge and the tests) ----

        /// <summary>The arrows pan by a tenth of the window, Page Up and Page Down zoom about the middle, Home resets, Escape ends a pending link or clears the selection.</summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            switch (key)
            {
                case PartKey.Left: return Pan(-X.KeyPan, 0, source);
                case PartKey.Right: return Pan(X.KeyPan, 0, source);
                case PartKey.Up: return Pan(0, -Y.KeyPan, source);
                case PartKey.Down: return Pan(0, Y.KeyPan, source);
                case PartKey.PageUp: return Zoom(X.KeyZoom, viewW / 2, viewH / 2, source, ChangeReason.KeyPress);
                case PartKey.PageDown: return Zoom(1 / X.KeyZoom, viewW / 2, viewH / 2, source, ChangeReason.KeyPress);
                case PartKey.Home: return Reset(source);
                case PartKey.Escape: return CancelLink() || ClearSelection(source);
                default: return false;
            }
        }

        bool Pan(double fx, double fy, ChangeSource source)
        {
            bool a = fx != 0 && X.PanBy(fx, source);
            bool b = fy != 0 && Y.PanBy(fy, source);
            if (!a && !b) return false;
            Moved(source, ChangeReason.KeyPress);
            return true;
        }

        // ---- the host's data ----

        /// <summary>
        /// The host changed a node, a port or a link: the view draws again, and <see cref="PartsVersion"/> moves (the part names and
        /// flags per index may have changed with the same counts: a reorder, a rename, a node replaced).
        /// </summary>
        public void DataChanged()
        {
            linkLabels.Clear();
            Version++;
            Touch();
            clock.Bump();
        }

        // ---- part props ----

        /// <summary>The slots of the canvas, its nodes, its links and its ports.</summary>
        public const int CanvasSlot = 0, NodeSlot = 1, LinkSlot = 2, PortSlot = 3;

        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>
        /// Once a frame: a selection the host's data no longer holds is dropped, a pending link whose port went is dropped, and the
        /// parts' stamp is read again. True when the parts' flags changed.
        /// </summary>
        public bool Sync()
        {
            int before = clock.Version;
            if (selKind == CanvasSelection.Node && FindNode(selId) < 0) Select(CanvasSelection.None, null, ChangeSource.Program);
            else if (selKind == CanvasSelection.Link && FindLink(selId) < 0) Select(CanvasSelection.None, null, ChangeSource.Program);
            if (pendingPort != null && Pending.IsNone) CancelLink();
            if (dragged != null && DragIndex < 0) CancelNodeDrag();
            Touch();
            return clock.Version != before;
        }

        void Touch()
        {
            PortRef from = Pending;
            int h = PartsClock.Mix(PartsClock.Mix((int)selKind, selId == null ? 0 : selId.GetHashCode()), DragIndex);
            h = PartsClock.Mix(PartsClock.Mix(h, from.Node * 64 + from.Port), Enabled ? 1 : 0);
            clock.Touch(PartsClock.Mix(PartsClock.Mix(h, nodes.Count), links.Count + PortTotal * 1024));
        }

        public int SlotCount => 4;

        public PartSlot Slot(int slot) =>
            (slots ?? (slots = new[]
            {
                new PartSlot("canvas", PartRole.Region, style: StyleParts.CanvasArea),
                new PartSlot("node", PartRole.Button, true, nameOf: i => "node." + nodes[i].Id, style: StyleParts.CanvasNode),
                new PartSlot("link", PartRole.Button, true, nameOf: i => "link." + links[i].Id, style: StyleParts.CanvasLink),
                new PartSlot("port", PartRole.Button, true, nameOf: i => "port." + PortOf(PortAtIndex(i)).Id, style: StyleParts.CanvasPort)
            }))[slot];

        int PortTotal
        {
            get
            {
                int n = 0;
                for (int i = 0; i < nodes.Count; i++) n += nodes[i].Ports.Count;
                return n;
            }
        }

        /// <summary>The <paramref name="flat"/>th port counting through the nodes in order.</summary>
        public PortRef PortAtIndex(int flat)
        {
            for (int n = 0; n < nodes.Count; n++)
            {
                int c = nodes[n].Ports.Count;
                if (flat < c) return flat >= 0 ? new PortRef(n, flat) : PortRef.None;
                flat -= c;
            }
            return PortRef.None;
        }

        public int ItemCount(int slot) => slot == CanvasSlot ? 1 : slot == NodeSlot ? nodes.Count : slot == LinkSlot ? links.Count : slot == PortSlot ? PortTotal : 0;

        /// <summary>
        /// The canvas: Disabled. A node: On while selected, Grabbed while dragged, Disabled with the canvas (its ports fade with it). A
        /// link: On while selected. A port: On while it starts the pending link.
        /// </summary>
        public PartFlags Flags(int slot, int item)
        {
            switch (slot)
            {
                case CanvasSlot:
                    return PartProps.If(!Enabled, PartFlags.Disabled);
                case NodeSlot:
                    if (item < 0 || item >= nodes.Count) return PartFlags.None;
                    return PartProps.If(selKind == CanvasSelection.Node && nodes[item].Id == selId, PartFlags.On) | PartProps.If(item == DragIndex, PartFlags.Grabbed) |
                           PartProps.If(!Enabled, PartFlags.Disabled);
                case LinkSlot:
                    if (item < 0 || item >= links.Count) return PartFlags.None;
                    return PartProps.If(selKind == CanvasSelection.Link && links[item].Id == selId, PartFlags.On);
                case PortSlot:
                    PortRef p = PortAtIndex(item);
                    return PartProps.If(!p.IsNone && p.Equals(Pending), PartFlags.On);
                default:
                    return PartFlags.None;
            }
        }

        public string LabelOf(int slot, int item)
        {
            switch (slot)
            {
                case NodeSlot:
                    return item >= 0 && item < nodes.Count ? nodes[item].Label ?? nodes[item].Id : null;
                case LinkSlot:
                    if (item < 0 || item >= links.Count) return null;
                    CanvasLink l = links[item];
                    if (l.Label != null) return l.Label;
                    if (!linkLabels.TryGetValue(l, out string label)) linkLabels[l] = label = l.From + " → " + l.To;
                    return label;
                case PortSlot:
                    CanvasPort port = PortOf(PortAtIndex(item));
                    return port == null ? null : port.Label ?? port.Id;
                default:
                    return Label;
            }
        }

        /// <summary>A press selects a node or a link; on a port it starts a link, or ends the pending one there.</summary>
        public bool Press(int slot, int item, ChangeSource source)
        {
            if (slot == NodeSlot) return SelectNode(item, source);
            if (slot == LinkSlot) return SelectLink(item, source);
            if (slot != PortSlot) return false;
            PortRef p = PortAtIndex(item);
            if (p.IsNone) return false;
            return pendingPort == null ? BeginLink(p) : LinkTo(p, source);
        }

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
