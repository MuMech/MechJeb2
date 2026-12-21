/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    public class CanvasModelTests
    {
        // Four nodes on a 1000 x 1000 world seen through a 400 x 300 view at scale 1:
        //   A (0,0) 100 x 50, output "A.out" at its right middle     B (200,0), input "B.in" at its left middle
        //   C (200,100), input "C.in" and output "C.out"              D (50,40), over A, no ports
        private sealed class Scene
        {
            public readonly List<CanvasNode> Nodes = new List<CanvasNode>();
            public readonly List<CanvasLink> Links = new List<CanvasLink>();
            public readonly List<string> Moves = new List<string>();
            public readonly List<string> Connects = new List<string>();
            public readonly List<string> Removes = new List<string>();
            public bool Allow = true;
            public bool On = true;
            public CanvasModel Model;

            public Scene()
            {
                Nodes.Add(MakeNode("A", 0, 0, MakePort("A.out", true, 100, 25)));
                Nodes.Add(MakeNode("B", 200, 0, MakePort("B.in", false, 0, 25)));
                Nodes.Add(MakeNode("C", 200, 100, MakePort("C.in", false, 0, 25), MakePort("C.out", true, 100, 25)));
                Nodes.Add(MakeNode("D", 50, 40));
                Model = new CanvasModel(Nodes, Links,
                    (n, x, y, s) =>
                    {
                        Moves.Add(n.Id + "@" + x + "," + y + ":" + s);
                        n.X = x;
                        n.Y = y;
                    },
                    (a, b) => Allow,
                    (a, b, s) =>
                    {
                        Connects.Add(a.Id + ">" + b.Id + ":" + s);
                        Links.Add(new CanvasLink { Id = a.Id + "-" + b.Id, From = a.Id, To = b.Id });
                    },
                    (k, id, s) =>
                    {
                        Removes.Add(k + ":" + id + ":" + s);
                        if (k == CanvasSelection.Link) Links.RemoveAll(l => l.Id == id);
                        else
                        {
                            Links.RemoveAll(l => l.From.StartsWith(id) || l.To.StartsWith(id));
                            Nodes.RemoveAll(n => n.Id == id);
                        }
                    },
                    () => On) { Label = "Graph" };
                Model.SetWorld(0, 0, 1000, 1000);
                Model.SetView(400, 300);
            }

            public int Node(string id) => Nodes.FindIndex(n => n.Id == id);

            public PortRef P(string id) => Model.FindPort(id);
        }

        private static CanvasPort MakePort(string id, bool output, float x, float y) => new CanvasPort { Id = id, Output = output, X = x, Y = y };

        private static CanvasNode MakeNode(string id, float x, float y, params CanvasPort[] ports)
        {
            var n = new CanvasNode { Id = id, Label = "Node " + id, X = x, Y = y, Width = 100, Height = 50 };
            n.Ports.AddRange(ports);
            return n;
        }

        // ---- the pending link and the dragged node follow the host's objects, not their indexes ----

        [Fact]
        public void APendingLinkWhoseNodeIsRemovedEndsAndTheNextPortClickConnectsNothing()
        {
            var s = new Scene();
            Assert.True(s.Model.BeginLink(s.P("A.out")));
            Assert.True(s.Model.SelectNode(s.Node("A"), ChangeSource.Pointer));
            Assert.True(s.Model.RemoveSelected(ChangeSource.Pointer));
            // B moved to A's index: its port is not the link's start
            Assert.True(s.Model.LinkFrom.IsNone);
            Assert.False(s.Model.LinkTo(s.P("C.out"), ChangeSource.Pointer));
            Assert.Equal(LinkRefusal.NoSuchPort, s.Model.LastRefusal);
            Assert.Empty(s.Connects);
        }

        [Fact]
        public void APendingLinkStaysOnItsPortWhenTheHostInsertsANodeBeforeIt()
        {
            var s = new Scene();
            Assert.True(s.Model.BeginLink(s.P("A.out")));
            s.Nodes.Insert(0, MakeNode("E", 600, 600, MakePort("E.out", true, 100, 25)));
            s.Model.DataChanged();
            s.Model.Sync();
            Assert.Equal(s.P("A.out").Node, s.Model.LinkFrom.Node);
            Assert.True(s.Model.LinkTo(s.P("B.in"), ChangeSource.Pointer));
            Assert.Equal(new[] { "A.out>B.in:Pointer" }, s.Connects);
        }

        [Fact]
        public void ADragStaysOnItsNodeWhenTheHostListMovesAndEndsWithNoMoveWhenTheNodeGoes()
        {
            var s = new Scene();
            Assert.True(s.Model.BeginNodeDrag(s.Node("B"), ChangeSource.Pointer));
            // A goes: B is at index 0 now, C at B's old index
            s.Nodes.RemoveAt(s.Node("A"));
            s.Model.DataChanged();
            Assert.True(s.Model.DragNodeBy(10, 0));
            Assert.Equal(s.Node("B"), s.Model.DraggedNode);
            Assert.True(s.Model.EndNodeDrag());
            Assert.Equal(new[] { "B@210,0:Pointer" }, s.Moves);
            // the dragged node itself goes during the drag: no throw, no move
            Assert.True(s.Model.BeginNodeDrag(s.Node("D"), ChangeSource.Pointer));
            s.Nodes.RemoveAt(s.Node("D"));
            Assert.False(s.Model.DragNodeBy(10, 10));
            Assert.False(s.Model.EndNodeDrag());
            Assert.False(s.Model.Dragging);
            Assert.Single(s.Moves);
        }

        // ---- the agent's verbs (ControlActions.Canvas) ----

        [Fact]
        public void TheAgentsItemsListTheNodesPortsAndLinksByTheIdsItsVerbsTake()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "C.in" });
            Assert.Equal(new[]
            {
                "node A \"Node A\" 0,0", "port A.out out", "node B \"Node B\" 200,0", "port B.in in",
                "node C \"Node C\" 200,100", "port C.in in", "port C.out out", "node D \"Node D\" 50,40", "link l A.out -> C.in"
            }, ControlActions.CanvasItems(s.Model));
            // each listed id works with the verbs
            Assert.Null(ControlActions.Canvas(s.Model, "link", new[] { "C.out", "B.in" }));
            Assert.Null(ControlActions.Canvas(s.Model, "select", new[] { "link", "l" }));
            // a quote in a label is escaped, so the label's end stays readable
            s.Nodes[3].Label = "the \"D\" node";
            Assert.Equal("node D \"the \\\"D\\\" node\" 50,40", ControlActions.CanvasItems(s.Model)[7]);
        }

        [Fact]
        public void AnAgentSelectsANodeOrALinkByIdAndClearsTheSelection()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            Assert.Null(ControlActions.Canvas(s.Model, "select", new[] { "node", "B" }));
            Assert.Equal("node B", ControlActions.CanvasValue(s.Model));
            Assert.Equal(ChangeSource.Agent, s.Model.LastSource);
            Assert.Null(ControlActions.Canvas(s.Model, "select", new[] { "node", "B" }));
            Assert.Null(ControlActions.Canvas(s.Model, "select", new[] { "link", "l" }));
            Assert.Equal("link l", ControlActions.CanvasValue(s.Model));
            Assert.Null(ControlActions.Canvas(s.Model, "select", new[] { "none" }));
            Assert.Equal("", ControlActions.CanvasValue(s.Model));
            Assert.Contains("no node", ControlActions.Canvas(s.Model, "select", new[] { "node", "Z" }));
            Assert.Contains("node or link", ControlActions.Canvas(s.Model, "select", new[] { "port", "A.out" }));
        }

        [Fact]
        public void AnAgentLinksTwoPortsInEitherOrderThroughTheHostsConnect()
        {
            var s = new Scene();
            Assert.Null(ControlActions.Canvas(s.Model, "link", new[] { "B.in", "A.out" }));
            Assert.Equal(new[] { "A.out>B.in:Agent" }, s.Connects.ToArray());
            Assert.True(s.Model.LinkFrom.IsNone);
        }

        [Fact]
        public void ARefusedLinkIsAnErrorNamingTheRule()
        {
            var s = new Scene();
            Assert.Contains("SameDirection", ControlActions.Canvas(s.Model, "link", new[] { "A.out", "C.out" }));
            Assert.Contains("no port", ControlActions.Canvas(s.Model, "link", new[] { "A.out", "nope" }));
            s.Allow = false;
            Assert.Contains("Host", ControlActions.Canvas(s.Model, "link", new[] { "A.out", "B.in" }));
            Assert.Empty(s.Connects);
            Assert.True(s.Model.LinkFrom.IsNone);
        }

        [Fact]
        public void AnAgentMovesANodeToAWorldPointInOneMoveAsTheAgent()
        {
            var s = new Scene();
            s.Model.ZoomAt(2, 0, 0, ChangeSource.Pointer);
            Assert.Null(ControlActions.Canvas(s.Model, "move", new[] { "B", "300", "120" }));
            Assert.Equal(new[] { "B@300,120:Agent" }, s.Moves.ToArray());
            Assert.Null(ControlActions.Canvas(s.Model, "move", new[] { "B", "300", "120" }));
            Assert.Single(s.Moves);
            Assert.False(s.Model.Dragging);
            Assert.Contains("no node", ControlActions.Canvas(s.Model, "move", new[] { "Z", "1", "1" }));
            Assert.Contains("takes a node id", ControlActions.Canvas(s.Model, "move", new[] { "B", "x" }));
        }

        [Fact]
        public void AnAgentsMoveStaysInsideTheWorld()
        {
            var s = new Scene();
            Assert.Null(ControlActions.Canvas(s.Model, "move", new[] { "A", "5000", "-40" }));
            Assert.Equal(900f, s.Nodes[0].X);
            Assert.Equal(0f, s.Nodes[0].Y);
        }

        [Fact]
        public void AnAgentRemovesTheSelectionAndNothingSelectedIsAnError()
        {
            var s = new Scene();
            Assert.Contains("nothing is selected", ControlActions.Canvas(s.Model, "remove", null));
            ControlActions.Canvas(s.Model, "select", new[] { "node", "D" });
            Assert.Null(ControlActions.Canvas(s.Model, "remove", null));
            Assert.Equal(new[] { "Node:D:Agent" }, s.Removes.ToArray());
            Assert.Equal("", ControlActions.CanvasValue(s.Model));
        }

        [Fact]
        public void AnAgentZoomsAboutAPointPansAndResets()
        {
            var s = new Scene();
            Assert.Null(ControlActions.Canvas(s.Model, "zoom", new[] { "2", "100", "50" }));
            Assert.Equal(2.0, s.Model.ScaleX, 6);
            Assert.Null(ControlActions.Canvas(s.Model, "pan", new[] { "-40", "-20" }));
            Assert.Equal(ChangeSource.Pointer, s.Model.LastSource);
            Assert.False(s.Model.Panning);
            Assert.Null(ControlActions.Canvas(s.Model, "reset", null));
            Assert.Equal(1.0, s.Model.ScaleX, 6);
            Assert.Null(ControlActions.Canvas(s.Model, "reset", null));
            Assert.Contains("factor above 0", ControlActions.Canvas(s.Model, "zoom", new[] { "0" }));
            Assert.Contains("dx and dy", ControlActions.Canvas(s.Model, "pan", new[] { "1" }));
        }

        [Fact]
        public void ADisabledCanvasRefusesTheAgentAndAnUnknownVerbIsAnError()
        {
            var s = new Scene();
            Assert.Contains("takes select", ControlActions.Canvas(s.Model, "dance", null));
            s.On = false;
            Assert.Equal("the node canvas is disabled", ControlActions.Canvas(s.Model, "link", new[] { "A.out", "B.in" }));
        }

        // ---- the loose end and the labels ----

        [Fact]
        public void ThePointerOfAPendingLinkMovesOnlyTheLooseEndCounter()
        {
            var s = new Scene();
            s.Model.SetPointer(5, 5);
            Assert.Equal(0, s.Model.LooseEndMoves);
            s.Model.BeginLink(s.P("A.out"));
            int version = s.Model.Version;
            s.Model.SetPointer(10, 10);
            s.Model.SetPointer(20, 12);
            Assert.Equal(version + 2, s.Model.Version);
            Assert.Equal(2, s.Model.LooseEndMoves);
            s.Model.SetPointer(20, 12);
            Assert.Equal(2, s.Model.LooseEndMoves);
            s.Model.DataChanged();
            Assert.Equal(2, s.Model.LooseEndMoves);
        }

        [Fact]
        public void ALinkWithNoLabelIsNamedByItsPortsWithoutWritingToTheHostsLink()
        {
            var s = new Scene();
            var link = new CanvasLink { Id = "l", From = "A.out", To = "B.in" };
            s.Links.Add(link);
            Assert.Equal("A.out → B.in", s.Model.LabelOf(CanvasModel.LinkSlot, 0));
            Assert.Null(link.Label);
            link.To = "C.in";
            s.Model.DataChanged();
            Assert.Equal("A.out → C.in", s.Model.LabelOf(CanvasModel.LinkSlot, 0));
            link.Label = "Fuel";
            Assert.Equal("Fuel", s.Model.LabelOf(CanvasModel.LinkSlot, 0));
        }

        // ---- the view ----

        [Fact]
        public void TheViewStartsAtTheWorldsStartAtScaleOne()
        {
            var s = new Scene();
            Assert.Equal(1.0, s.Model.ScaleX, 6);
            Assert.Equal(1.0, s.Model.ScaleY, 6);
            Assert.Equal(0f, s.Model.NodeScreenX(0));
            Assert.Equal(200f, s.Model.NodeScreenX(1));
        }

        [Fact]
        public void APanDragMovesTheWindowByTheWholeOffsetSinceThePressTheOtherWay()
        {
            var s = new Scene();
            s.Model.SetView(400, 300);
            Assert.True(s.Model.BeginPan());
            Assert.True(s.Model.PanDragBy(-50, -20));
            Assert.Equal(50f, s.Model.NodeScreenX(0) * -1, 3);
            Assert.Equal(-20f, s.Model.NodeScreenY(0), 3);
            s.Model.PanDragBy(-50, -20);
            Assert.Equal(-50f, s.Model.NodeScreenX(0), 3);
            s.Model.PanDragBy(0, 0);
            Assert.Equal(0f, s.Model.NodeScreenX(0), 3);
            s.Model.EndPan();
            Assert.False(s.Model.Panning);
        }

        [Fact]
        public void APanStaysInsideTheWorld()
        {
            var s = new Scene();
            s.Model.BeginPan();
            s.Model.PanDragBy(5000, 5000);
            Assert.Equal(0.0, s.Model.X.Start, 6);
            s.Model.PanDragBy(-50000, -50000);
            Assert.Equal(600.0, s.Model.X.Start, 6);
            Assert.Equal(700.0, s.Model.Y.Start, 6);
        }

        [Fact]
        public void AZoomAboutThePointerKeepsTheWorldPointUnderItWhereItIs()
        {
            var s = new Scene();
            s.Model.BeginPan();
            s.Model.PanDragBy(-100, -50);
            s.Model.EndPan();
            double wx = s.Model.ToWorldX(120), wy = s.Model.ToWorldY(80);
            Assert.True(s.Model.Wheel(2, 120, 80, ChangeSource.Pointer));
            Assert.True(s.Model.ScaleX > 1);
            Assert.Equal(wx, s.Model.ToWorldX(120), 4);
            Assert.Equal(wy, s.Model.ToWorldY(80), 4);
            Assert.Equal(ChangeReason.Wheel, s.Model.LastReason);
        }

        [Fact]
        public void AZoomOutKeepsThePointUnderThePointerToo()
        {
            var s = new Scene();
            s.Model.Wheel(3, 300, 100, ChangeSource.Pointer);
            double wx = s.Model.ToWorldX(300), wy = s.Model.ToWorldY(100);
            Assert.True(s.Model.Wheel(-1, 300, 100, ChangeSource.Pointer));
            Assert.Equal(wx, s.Model.ToWorldX(300), 4);
            Assert.Equal(wy, s.Model.ToWorldY(100), 4);
        }

        [Fact]
        public void ZoomingInStopsAtMaxZoomTimesTheStartingScale()
        {
            var s = new Scene();
            for (int i = 0; i < 40; i++) s.Model.Wheel(5, 200, 150, ChangeSource.Pointer);
            Assert.Equal(4.0, s.Model.ScaleX, 4);
            Assert.False(s.Model.Wheel(5, 200, 150, ChangeSource.Pointer));
        }

        [Fact]
        public void ZoomingOutStopsAtTheWorld()
        {
            var s = new Scene();
            for (int i = 0; i < 40; i++) s.Model.Wheel(-5, 200, 150, ChangeSource.Pointer);
            Assert.Equal(0.4, s.Model.ScaleX, 4);
            Assert.Equal(s.Model.ScaleX, s.Model.ScaleY, 4);
            Assert.Equal(0.0, s.Model.X.Start, 6);
        }

        [Fact]
        public void AZoomedWindowKeepsItsScaleWhenTheViewResizes()
        {
            var s = new Scene();
            s.Model.Wheel(2, 200, 150, ChangeSource.Pointer);
            double scale = s.Model.ScaleX;
            s.Model.SetView(500, 300);
            Assert.Equal(scale, s.Model.ScaleX, 4);
        }

        [Fact]
        public void AResetAfterAResizeWhileZoomedShowsBothAxesAtTheNewSizesScale()
        {
            var s = new Scene();
            s.Model.Wheel(2, 200, 150, ChangeSource.Pointer);
            s.Model.SetView(500, 200);
            Assert.True(s.Model.Reset(ChangeSource.Keyboard));
            Assert.Equal(1.0, s.Model.ScaleX, 4);
            Assert.Equal(1.0, s.Model.ScaleY, 4);
        }

        [Fact]
        public void ZoomingNeedsAViewWithASize()
        {
            var m = new CanvasModel(new List<CanvasNode>(), new List<CanvasLink>(), null);
            Assert.False(m.ZoomAt(2, 10, 10, ChangeSource.Pointer));
            Assert.False(m.BeginPan());
        }

        [Fact]
        public void NodesAndLinksAreDrawnAtTheScaleOfTheWindow()
        {
            var s = new Scene();
            s.Model.Wheel(2, 0, 0, ChangeSource.Pointer);
            double k = s.Model.ScaleX;
            Assert.Equal((float)(200 * k), s.Model.NodeScreenX(1), 2);
            Assert.Equal((float)(100 * k), s.Model.NodeScreenWidth(1), 2);
        }

        // ---- hit tests ----

        [Fact]
        public void TheTopmostNodeUnderAPointIsHit()
        {
            var s = new Scene();
            Assert.Equal(s.Node("D"), s.Model.NodeAt(60, 45));
            Assert.Equal(s.Node("A"), s.Model.NodeAt(10, 10));
            Assert.Equal(-1, s.Model.NodeAt(150, 150));
        }

        [Fact]
        public void HitTestsAreInViewUnitsSoTheyFollowThePanAndTheZoom()
        {
            var s = new Scene();
            s.Model.BeginPan();
            s.Model.PanDragBy(-200, 0);
            s.Model.EndPan();
            Assert.Equal(s.Node("B"), s.Model.NodeAt(10, 10));
            s.Model.Wheel(2, 0, 0, ChangeSource.Pointer);
            double k = s.Model.ScaleX;
            Assert.Equal(s.Node("B"), s.Model.NodeAt(10, 10));
            Assert.Equal(-1, s.Model.NodeAt((float)(100 * k) + 10, 10));
        }

        [Fact]
        public void APortIsHitWithinItsSlopOfItsCentre()
        {
            var s = new Scene();
            PortRef p = s.Model.PortAt(100 + 5, 25 - 5);
            Assert.False(p.IsNone);
            Assert.Equal("A.out", s.Model.PortOf(p).Id);
            Assert.True(s.Model.PortAt(100 + 9, 25).IsNone);
        }

        [Fact]
        public void TheNearestPortWinsWhereTwoAreWithinSlop()
        {
            var s = new Scene();
            s.Nodes[2].Ports[1].X = 8;
            s.Nodes[2].Ports[1].Y = 25;
            // C.in at (200,125), C.out at (208,125): 207 is nearer the second
            Assert.Equal("C.out", s.Model.PortOf(s.Model.PortAt(207, 125)).Id);
            Assert.Equal("C.in", s.Model.PortOf(s.Model.PortAt(201, 125)).Id);
        }

        [Fact]
        public void ALinkIsHitNearItsCurveAndNotAwayFromIt()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            Assert.True(s.Model.LinkEnds(0, out float x0, out float y0, out float x1, out float y1));
            CanvasModel.CurvePoint(x0, y0, x1, y1, 6, out float mx, out float my);
            Assert.Equal(0, s.Model.LinkAt(mx, my + 2));
            Assert.Equal(-1, s.Model.LinkAt(mx, my + 40));
        }

        [Fact]
        public void ACurveLeavesAnOutputRightwardsAndArrivesAtAnInputFromTheLeft()
        {
            CanvasModel.CurvePoint(10, 20, 210, 120, 0, out float ax, out float ay);
            CanvasModel.CurvePoint(10, 20, 210, 120, CanvasModel.CurveSegments, out float bx, out float by);
            Assert.Equal(10f, ax, 3);
            Assert.Equal(20f, ay, 3);
            Assert.Equal(210f, bx, 3);
            Assert.Equal(120f, by, 3);
            CanvasModel.CurvePoint(10, 20, 210, 120, 1, out float nx, out _);
            Assert.True(nx > 10f);
        }

        [Fact]
        public void HitTestsAndADragAllocateNothing()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            s.Model.BeginNodeDrag(0, ChangeSource.Pointer);
            float d = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                d += 1;
                if (d > 100) d = 0;
                s.Model.NodeAt(60, 45);
                s.Model.PortAt(100, 25);
                s.Model.LinkAt(150, 25);
                s.Model.DragNodeBy(d, d);
                s.Model.SetPointer(d, d);
            });
            s.Model.CancelNodeDrag();
        }

        // ---- the selection ----

        [Fact]
        public void OneThingIsSelectedAtATimeAndTheChangeReportsItsIds()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            var seen = new List<ValueChange<string>>();
            s.Model.ValueChanged += seen.Add;
            Assert.True(s.Model.SelectNode(1, ChangeSource.Pointer));
            Assert.Equal(CanvasSelection.Node, s.Model.SelectedKind);
            Assert.Equal("B", s.Model.SelectedId);
            Assert.True(s.Model.SelectLink(0, ChangeSource.Agent));
            Assert.Equal(CanvasSelection.Link, s.Model.SelectedKind);
            Assert.Equal("l", s.Model.SelectedId);
            Assert.True(s.Model.ClearSelection(ChangeSource.Pointer));
            Assert.Null(s.Model.SelectedId);
            Assert.Equal(new[] { "->B", "B->l", "l->" }, seen.Select(c => (c.Old ?? "") + "->" + (c.New ?? "")).ToArray());
            Assert.Equal(ChangeSource.Agent, seen[1].Source);
            Assert.Equal(ChangeReason.ItemPress, seen[1].Reason);
        }

        [Fact]
        public void SelectingWhatIsSelectedAlreadyChangesNothing()
        {
            var s = new Scene();
            s.Model.SelectNode(1, ChangeSource.Pointer);
            int v = s.Model.Version;
            Assert.False(s.Model.SelectNode(1, ChangeSource.Pointer));
            Assert.Equal(v, s.Model.Version);
            Assert.False(s.Model.SelectNode(99, ChangeSource.Pointer));
            Assert.False(s.Model.SelectLink(0, ChangeSource.Pointer));
        }

        [Fact]
        public void ASelectionTheHostsDataNoLongerHoldsIsDroppedAtTheNextSync()
        {
            var s = new Scene();
            s.Model.SelectNode(3, ChangeSource.Pointer);
            s.Nodes.RemoveAt(3);
            s.Model.Sync();
            Assert.Equal(CanvasSelection.None, s.Model.SelectedKind);
        }

        // ---- a node dragged ----

        [Fact]
        public void ADraggedNodeShowsMovedAndTheHostIsToldOnceAtTheRelease()
        {
            var s = new Scene();
            Assert.True(s.Model.BeginNodeDrag(1, ChangeSource.Pointer));
            Assert.True(s.Model.DragNodeBy(30, 20));
            Assert.Equal(230f, s.Model.NodeScreenX(1));
            Assert.Equal(20f, s.Model.NodeScreenY(1));
            s.Model.DragNodeBy(50, 40);
            Assert.Empty(s.Moves);
            Assert.True(s.Model.EndNodeDrag());
            Assert.Equal(new[] { "B@250,40:Pointer" }, s.Moves.ToArray());
            Assert.Equal(ChangeReason.Drag, s.Model.LastReason);
            Assert.False(s.Model.Dragging);
        }

        [Fact]
        public void ADragIsMeasuredInWorldUnitsSoItFollowsTheZoom()
        {
            var s = new Scene();
            s.Model.Wheel(2, 0, 0, ChangeSource.Pointer);
            double k = s.Model.ScaleX;
            s.Model.BeginNodeDrag(1, ChangeSource.Pointer);
            s.Model.DragNodeBy((float)(k * 40), 0);
            s.Model.EndNodeDrag();
            Assert.Equal(240f, s.Nodes[1].X, 2);
        }

        [Fact]
        public void ADragThatComesBackToWhereItBeganMakesNoCommit()
        {
            var s = new Scene();
            s.Model.BeginNodeDrag(1, ChangeSource.Pointer);
            s.Model.DragNodeBy(30, 20);
            s.Model.DragNodeBy(0, 0);
            Assert.False(s.Model.EndNodeDrag());
            Assert.Empty(s.Moves);
        }

        [Fact]
        public void ANodeIsKeptInsideTheWorld()
        {
            var s = new Scene();
            s.Model.BeginNodeDrag(1, ChangeSource.Pointer);
            s.Model.DragNodeBy(-5000, -5000);
            s.Model.EndNodeDrag();
            Assert.Equal(0f, s.Nodes[1].X);
            Assert.Equal(0f, s.Nodes[1].Y);
            s.Model.BeginNodeDrag(1, ChangeSource.Pointer);
            s.Model.DragNodeBy(50000, 50000);
            s.Model.EndNodeDrag();
            Assert.Equal(900f, s.Nodes[1].X);
            Assert.Equal(950f, s.Nodes[1].Y);
        }

        [Fact]
        public void ACancelledDragMakesNoCommitAndPutsTheNodeBack()
        {
            var s = new Scene();
            s.Model.BeginNodeDrag(1, ChangeSource.Pointer);
            s.Model.DragNodeBy(30, 20);
            s.Model.CancelNodeDrag();
            Assert.Empty(s.Moves);
            Assert.Equal(200f, s.Model.NodeScreenX(1));
        }

        [Fact]
        public void OnlyOneNodeIsDraggedAtATime()
        {
            var s = new Scene();
            Assert.True(s.Model.BeginNodeDrag(0, ChangeSource.Pointer));
            Assert.False(s.Model.BeginNodeDrag(1, ChangeSource.Pointer));
            Assert.Equal(0, s.Model.DraggedNode);
        }

        [Fact]
        public void ALinkFollowsADraggedNodesPort()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            s.Model.LinkEnds(0, out float x0, out _, out _, out _);
            s.Model.BeginNodeDrag(0, ChangeSource.Pointer);
            s.Model.DragNodeBy(40, 0);
            s.Model.LinkEnds(0, out float moved, out _, out _, out _);
            Assert.Equal(x0 + 40, moved, 3);
        }

        // ---- links ----

        [Fact]
        public void ALinkGoesFromAnOutputToAnInputAndTheHostAddsIt()
        {
            var s = new Scene();
            Assert.True(s.Model.BeginLink(s.P("A.out")));
            Assert.Equal("A.out", s.Model.PortOf(s.Model.LinkFrom).Id);
            Assert.True(s.Model.LinkTo(s.P("B.in"), ChangeSource.Pointer));
            Assert.Equal(new[] { "A.out>B.in:Pointer" }, s.Connects.ToArray());
            Assert.True(s.Model.LinkFrom.IsNone);
            Assert.Equal(LinkRefusal.None, s.Model.LastRefusal);
        }

        [Fact]
        public void ALinkBegunAtAnInputEndedOnAnOutputIsStillFromTheOutputToTheInput()
        {
            var s = new Scene();
            s.Model.BeginLink(s.P("B.in"));
            Assert.True(s.Model.LinkTo(s.P("A.out"), ChangeSource.Pointer));
            Assert.Equal(new[] { "A.out>B.in:Pointer" }, s.Connects.ToArray());
        }

        [Fact]
        public void AnInputToAnInputLinkIsRefused()
        {
            var s = new Scene();
            s.Model.BeginLink(s.P("B.in"));
            Assert.False(s.Model.LinkTo(s.P("C.in"), ChangeSource.Pointer));
            Assert.Equal(LinkRefusal.SameDirection, s.Model.LastRefusal);
            Assert.Empty(s.Connects);
        }

        [Fact]
        public void AnOutputToAnOutputLinkIsRefused()
        {
            var s = new Scene();
            s.Model.BeginLink(s.P("A.out"));
            Assert.False(s.Model.LinkTo(s.P("C.out"), ChangeSource.Pointer));
            Assert.Equal(LinkRefusal.SameDirection, s.Model.LastRefusal);
        }

        [Fact]
        public void APortCannotBeLinkedToItself()
        {
            var s = new Scene();
            s.Model.BeginLink(s.P("A.out"));
            Assert.False(s.Model.LinkTo(s.P("A.out"), ChangeSource.Pointer));
            Assert.Equal(LinkRefusal.SamePort, s.Model.LastRefusal);
        }

        [Fact]
        public void TheSameTwoPortsAreNotLinkedTwice()
        {
            var s = new Scene();
            s.Model.BeginLink(s.P("A.out"));
            s.Model.LinkTo(s.P("B.in"), ChangeSource.Pointer);
            s.Model.BeginLink(s.P("A.out"));
            Assert.False(s.Model.LinkTo(s.P("B.in"), ChangeSource.Pointer));
            Assert.Equal(LinkRefusal.Duplicate, s.Model.LastRefusal);
            Assert.Single(s.Connects);
        }

        [Fact]
        public void AnOutputMayFeedSeveralInputs()
        {
            var s = new Scene();
            s.Model.BeginLink(s.P("A.out"));
            s.Model.LinkTo(s.P("B.in"), ChangeSource.Pointer);
            s.Model.BeginLink(s.P("A.out"));
            Assert.True(s.Model.LinkTo(s.P("C.in"), ChangeSource.Pointer));
            Assert.Equal(2, s.Connects.Count);
        }

        [Fact]
        public void TheHostsCanConnectHasTheLastWord()
        {
            var s = new Scene { Allow = false };
            s.Model.BeginLink(s.P("A.out"));
            Assert.False(s.Model.LinkTo(s.P("B.in"), ChangeSource.Pointer));
            Assert.Equal(LinkRefusal.Host, s.Model.LastRefusal);
            Assert.Empty(s.Connects);
        }

        [Fact]
        public void AFailedAttemptEndsThePendingLink()
        {
            var s = new Scene();
            s.Model.BeginLink(s.P("B.in"));
            s.Model.LinkTo(s.P("C.in"), ChangeSource.Pointer);
            Assert.True(s.Model.LinkFrom.IsNone);
            Assert.False(s.Model.LinkTo(s.P("A.out"), ChangeSource.Pointer));
            Assert.Equal(LinkRefusal.NoPendingLink, s.Model.LastRefusal);
        }

        [Fact]
        public void OnlyOneLinkIsPendingAtATime()
        {
            var s = new Scene();
            Assert.True(s.Model.BeginLink(s.P("A.out")));
            Assert.False(s.Model.BeginLink(s.P("B.in")));
            Assert.True(s.Model.CancelLink());
            Assert.True(s.Model.BeginLink(s.P("B.in")));
        }

        [Fact]
        public void CanLinkAsksTheRulesAndChangesNothing()
        {
            var s = new Scene();
            Assert.Equal(LinkRefusal.None, s.Model.CanLink(s.P("A.out"), s.P("B.in")));
            Assert.Equal(LinkRefusal.SameDirection, s.Model.CanLink(s.P("B.in"), s.P("C.in")));
            Assert.Equal(LinkRefusal.NoSuchPort, s.Model.CanLink(s.P("A.out"), PortRef.None));
            Assert.Empty(s.Connects);
            Assert.True(s.Model.LinkFrom.IsNone);
        }

        // ---- removal ----

        [Fact]
        public void RemoveSelectedAsksTheHostToDeleteTheSelectedLinkThenClearsTheSelection()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            s.Model.SelectLink(0, ChangeSource.Pointer);
            Assert.True(s.Model.RemoveSelected(ChangeSource.Pointer));
            Assert.Equal(new[] { "Link:l:Pointer" }, s.Removes.ToArray());
            Assert.Empty(s.Links);
            Assert.Equal(CanvasSelection.None, s.Model.SelectedKind);
        }

        [Fact]
        public void RemoveSelectedDeletesASelectedNodeThroughTheHostToo()
        {
            var s = new Scene();
            s.Model.SelectNode(3, ChangeSource.Agent);
            Assert.True(s.Model.RemoveSelected(ChangeSource.Agent));
            Assert.Equal(new[] { "Node:D:Agent" }, s.Removes.ToArray());
            Assert.Equal(3, s.Nodes.Count);
        }

        [Fact]
        public void RemoveSelectedNeedsASelection()
        {
            var s = new Scene();
            Assert.False(s.Model.RemoveSelected(ChangeSource.Pointer));
            Assert.Empty(s.Removes);
        }

        [Fact]
        public void ADisabledCanvasRefusesADragALinkAndARemovalButStillSelectsAndPans()
        {
            var s = new Scene();
            s.Model.SelectNode(1, ChangeSource.Pointer);
            s.On = false;
            Assert.False(s.Model.BeginNodeDrag(0, ChangeSource.Pointer));
            Assert.False(s.Model.BeginLink(s.P("A.out")));
            Assert.False(s.Model.RemoveSelected(ChangeSource.Pointer));
            Assert.True(s.Model.SelectNode(0, ChangeSource.Pointer));
            Assert.True(s.Model.BeginPan());
            Assert.Equal(LinkRefusal.Disabled, s.Model.CanLink(s.P("A.out"), s.P("B.in")));
        }

        // ---- keys: the model only, and never Delete ----

        [Fact]
        public void NoKeyRemovesTheSelectionAndEscapeOnlyClearsIt()
        {
            var s = new Scene();
            foreach (PartKey k in Enum.GetValues(typeof(PartKey)))
            {
                s.Model.SelectNode(1, ChangeSource.Pointer);
                s.Model.Key(k, ChangeSource.Keyboard);
                if (k == PartKey.Escape) Assert.Equal(CanvasSelection.None, s.Model.SelectedKind);
                else Assert.Equal(CanvasSelection.Node, s.Model.SelectedKind);
            }
            Assert.Empty(s.Removes);
        }

        [Fact]
        public void EscapeEndsAPendingLinkBeforeItClearsTheSelection()
        {
            var s = new Scene();
            s.Model.SelectNode(1, ChangeSource.Pointer);
            s.Model.BeginLink(s.P("A.out"));
            Assert.True(s.Model.Key(PartKey.Escape, ChangeSource.Agent));
            Assert.True(s.Model.LinkFrom.IsNone);
            Assert.Equal(CanvasSelection.Node, s.Model.SelectedKind);
            Assert.True(s.Model.Key(PartKey.Escape, ChangeSource.Agent));
            Assert.Equal(CanvasSelection.None, s.Model.SelectedKind);
            Assert.False(s.Model.Key(PartKey.Escape, ChangeSource.Agent));
        }

        [Fact]
        public void TheArrowsPanAPageKeyZoomsAndHomeResets()
        {
            var s = new Scene();
            Assert.True(s.Model.Key(PartKey.Right, ChangeSource.Agent));
            Assert.True(s.Model.X.Start > 0);
            Assert.True(s.Model.Key(PartKey.Down, ChangeSource.Agent));
            Assert.True(s.Model.Y.Start > 0);
            Assert.True(s.Model.Key(PartKey.PageUp, ChangeSource.Agent));
            Assert.True(s.Model.ScaleX > 1);
            Assert.True(s.Model.Key(PartKey.Home, ChangeSource.Agent));
            Assert.Equal(1.0, s.Model.ScaleX, 6);
            Assert.Equal(0.0, s.Model.X.Start, 6);
            Assert.Equal(0.0, s.Model.Y.Start, 6);
        }

        // ---- parts ----

        [Fact]
        public void ThePartsAreTheCanvasItsNodesItsLinksAndItsPortsNamedByTheirIds()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            var parts = new List<PartDescription>();
            s.Model.Describe(parts);
            Assert.Equal(new[]
            {
                "canvas", "node.A", "node.B", "node.C", "node.D", "link.l", "port.A.out", "port.B.in", "port.C.in", "port.C.out"
            }, parts.Select(p => p.Name).ToArray());
            Assert.Equal(PartRole.Region, parts[0].Role);
            Assert.Equal("A.out → B.in", parts.First(p => p.Name == "link.l").Label);
        }

        [Fact]
        public void ANodeIsOnWhenSelectedAndGrabbedWhileDraggedAndALinkIsOnWhenSelected()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            Assert.Equal(PartFlags.None, s.Model.Flags(CanvasModel.NodeSlot, 1));
            s.Model.SelectNode(1, ChangeSource.Pointer);
            Assert.Equal(PartFlags.On, s.Model.Flags(CanvasModel.NodeSlot, 1));
            s.Model.BeginNodeDrag(1, ChangeSource.Pointer);
            Assert.Equal(PartFlags.On | PartFlags.Grabbed, s.Model.Flags(CanvasModel.NodeSlot, 1));
            s.Model.CancelNodeDrag();
            s.Model.SelectLink(0, ChangeSource.Pointer);
            Assert.Equal(PartFlags.On, s.Model.Flags(CanvasModel.LinkSlot, 0));
            Assert.Equal(PartFlags.None, s.Model.Flags(CanvasModel.NodeSlot, 1));
        }

        [Fact]
        public void APortIsOnWhileItStartsThePendingLink()
        {
            var s = new Scene();
            int flat = 0;
            Assert.True(s.Model.Press(CanvasModel.PortSlot, flat, ChangeSource.Agent));
            Assert.Equal(PartFlags.On, s.Model.Flags(CanvasModel.PortSlot, flat));
            Assert.Equal(PartFlags.None, s.Model.Flags(CanvasModel.PortSlot, 1));
        }

        [Fact]
        public void PressingTwoPortsMakesALinkAsAnAgentWouldAndANodeOrALinkPressSelectsIt()
        {
            var s = new Scene();
            Assert.True(s.Model.Press(CanvasModel.PortSlot, 0, ChangeSource.Agent));
            Assert.True(s.Model.Press(CanvasModel.PortSlot, 1, ChangeSource.Agent));
            Assert.Equal(new[] { "A.out>B.in:Agent" }, s.Connects.ToArray());
            Assert.True(s.Model.Press(CanvasModel.LinkSlot, 0, ChangeSource.Agent));
            Assert.Equal("A.out-B.in", s.Model.SelectedId);
            Assert.True(s.Model.Press(CanvasModel.NodeSlot, 2, ChangeSource.Agent));
            Assert.Equal("C", s.Model.SelectedId);
        }

        [Fact]
        public void ADisabledCanvasIsDisabledOnItsRootAndItsNodes()
        {
            var s = new Scene { On = false };
            Assert.Equal(PartFlags.Disabled, s.Model.Flags(CanvasModel.CanvasSlot, 0));
            Assert.Equal(PartFlags.Disabled, s.Model.Flags(CanvasModel.NodeSlot, 0));
            s.On = true;
            Assert.Equal(PartFlags.None, s.Model.Flags(CanvasModel.NodeSlot, 0));
        }

        [Fact]
        public void DataChangedMovesThePartsVersionWhenTheCountsStayTheSame()
        {
            var s = new Scene();
            s.Model.SelectNode(s.Node("B"), ChangeSource.Pointer);
            int v = s.Model.PartsVersion;
            // the host swaps A and B: the selected node's index and every part name per index change, the counts don't
            CanvasNode a = s.Nodes[0];
            s.Nodes[0] = s.Nodes[1];
            s.Nodes[1] = a;
            s.Model.DataChanged();
            Assert.True(s.Model.PartsVersion > v);
            Assert.Equal(PartFlags.On, s.Model.Flags(CanvasModel.NodeSlot, 0) & PartFlags.On);
        }

        [Fact]
        public void ThePartsVersionMovesWithTheSelectionButNotWithAPan()
        {
            var s = new Scene();
            int v = s.Model.PartsVersion;
            s.Model.SelectNode(1, ChangeSource.Pointer);
            Assert.True(s.Model.PartsVersion > v);
            v = s.Model.PartsVersion;
            s.Model.BeginPan();
            s.Model.PanDragBy(-30, -30);
            s.Model.Wheel(1, 100, 100, ChangeSource.Pointer);
            Assert.Equal(v, s.Model.PartsVersion);
            Assert.True(s.Model.Version > 0);
        }

        [Fact]
        public void ReadingThePartsAllocatesNothing()
        {
            var s = new Scene();
            s.Links.Add(new CanvasLink { Id = "l", From = "A.out", To = "B.in" });
            s.Model.SelectNode(1, ChangeSource.Pointer);
            var parts = new List<PartDescription>();
            s.Model.Describe(parts);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int slot = 0; slot < s.Model.SlotCount; slot++)
                {
                    int n = s.Model.ItemCount(slot);
                    for (int i = 0; i < n; i++)
                    {
                        s.Model.Flags(slot, i);
                        s.Model.LabelOf(slot, i);
                    }
                }
                s.Model.Sync();
            });
        }
    }
}
