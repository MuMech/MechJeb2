using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // A gesture declared on a node: what it holds, when the window's renderer is told of it, and its cancel
    public class NodeBehaviourTests
    {
        private static SpecNode Node(bool drawn, out List<Look> told)
        {
            var spec = new WindowSpec("w");
            var looks = new List<Look>();
            spec.LookTouched = (node, look) => looks.Add(look);
            SpecNode n = spec.Root.Add(SpecKinds.List);
            if (drawn) n.View = new object();
            told = looks;
            return n;
        }

        private static ReorderDrag Reorder() => new ReorderDrag(new ReorderModel(() => 3, (from, to) => { }), i => "row " + i);

        [Fact]
        public void AGestureOfADrawnNodeIsToldToItsRendererAtOnce()
        {
            SpecNode n = Node(true, out List<Look> told);
            ReorderDrag drag = Reorder();
            n.Behave(drag);
            Assert.Equal(new[] { Look.Behaviour }, told.ToArray());
            Assert.Equal(new NodeBehaviour[] { drag }, n.Behaviours);
            Assert.Same(n, drag.Node);
        }

        [Fact]
        public void ARightPressHoldsWhatItRunsAndRefusesNothing()
        {
            SpecNode n = Node(true, out List<Look> told);
            int pressed = 0;
            var press = new RightPress(() => pressed++);
            n.Behave(press);
            Assert.Equal(new[] { Look.Behaviour }, told.ToArray());
            Assert.Equal(0, pressed);
            press.Pressed();
            Assert.Equal(1, pressed);
            Assert.Throws<ArgumentNullException>(() => new RightPress(null));
        }

        [Fact]
        public void AGestureOfANodeWithNoViewIsKeptForWhenItIsDrawn()
        {
            SpecNode n = Node(false, out List<Look> told);
            n.Behave(Reorder());
            Assert.Empty(told);
            Assert.Single(n.Behaviours);
            Assert.Null(n.Behaviours[0].Attached);
        }

        [Fact]
        public void AGestureDeclaredWhileTheRendererBuildsIsKeptForTheFinishedObject()
        {
            SpecNode n = Node(false, out List<Look> told);
            n.Rendering = true;
            n.Behave(Reorder());
            n.Rendering = false;
            Assert.Empty(told);
            Assert.Equal(new[] { Look.Behaviour }, n.TakeRenderLooks());
        }

        [Fact]
        public void ANodeHoldsItsGesturesInTheOrderDeclared()
        {
            SpecNode n = Node(false, out _);
            Assert.Empty(n.Behaviours);
            ReorderDrag drag = Reorder();
            var cards = new RowCards(new object());
            n.Behave(drag);
            n.Behave(cards);
            Assert.Equal(new NodeBehaviour[] { drag, cards }, n.Behaviours);
        }

        [Fact]
        public void AGestureBelongsToOneNode()
        {
            SpecNode n = Node(false, out _);
            ReorderDrag drag = Reorder();
            n.Behave(drag);
            Assert.Throws<InvalidOperationException>(() => n.Behave(drag));
            Assert.Throws<InvalidOperationException>(() => n.Spec.Root.Behave(drag));
            Assert.Throws<ArgumentNullException>(() => n.Behave(null));
            Assert.Single(n.Behaviours);
        }

        [Fact]
        public void AGestureIsAttachedOncePerObjectAndAgainWhenItsNodeIsAnotherOne()
        {
            ReorderDrag drag = Reorder();
            object first = new object(), second = new object();
            int made = 0, cleared = 0;
            object Attach()
            {
                made++;
                drag.Cancelled += () => cleared++;
                return "handler " + made;
            }
            drag.AttachTo(first, Attach);
            drag.AttachTo(first, Attach);
            Assert.Equal(1, made);
            Assert.True(drag.Model.Begin(1));
            drag.AttachTo(second, Attach);
            Assert.Equal("handler 2", drag.Attached);
            // the drag went with the first object, and only what draws the second is told of a cancel
            Assert.False(drag.Dragging);
            Assert.Equal(0, cleared);
            drag.Cancel();
            Assert.Equal(1, cleared);
        }

        [Fact]
        public void TheGesturesOfANodeAnotherStandsForGoToThatOne()
        {
            SpecNode n = Node(false, out List<Look> told);
            SpecNode kept = n.Spec.Root.Add(SpecKinds.List);
            kept.View = new object();
            ReorderDrag drag = Reorder();
            n.Behave(drag);
            n.MoveBehaviours(kept);
            Assert.Empty(n.Behaviours);
            Assert.Equal(new NodeBehaviour[] { drag }, kept.Behaviours);
            Assert.Same(kept, drag.Node);
            Assert.Equal(new[] { Look.Behaviour }, told.ToArray());
        }

        [Fact]
        public void CancellingAReorderEndsTheModelsDragThenTellsWhatDrawsIt()
        {
            ReorderDrag drag = Reorder();
            bool? draggingWhenTold = null;
            drag.Cancelled += () => draggingWhenTold = drag.Model.Dragging;
            Assert.True(drag.Model.Begin(1));
            Assert.True(drag.Dragging);
            drag.Cancel();
            Assert.False(drag.Dragging);
            Assert.False(draggingWhenTold);
        }

        [Fact]
        public void ATransferNamesTheListItDropsInAndCancelsWithNothingDrawn()
        {
            SpecNode source = Node(false, out _);
            SpecNode target = source.Spec.Root.Add(SpecKinds.List);
            int inserted = 0;
            var drag = new TransferDrag(new TransferModel(() => 4, () => 2, (from, at) => inserted++), target, i => "item " + i);
            source.Behave(drag);
            Assert.Same(target, drag.Into);
            Assert.Equal("item 2", drag.Label(2));
            Assert.True(drag.Model.Begin(2));
            Assert.True(drag.Dragging);
            drag.Cancel();
            Assert.False(drag.Dragging);
            Assert.False(drag.Model.Drop().Done);
            Assert.Equal(0, inserted);
        }

        [Fact]
        public void AContextMenuReadsItsLabelAndItsEntriesWhenAsked()
        {
            string about = "Apoapsis";
            var menu = new ContextMenuOf(() => about, () => new List<MenuEntry> { MenuEntry.Item("Copy", s => { }) });
            about = "Periapsis";
            Assert.Equal("Periapsis", menu.Label());
            Assert.Single(menu.Entries());
        }

        [Fact]
        public void AResizeKnowsNoWindowWidthUntilARendererMeasuresIt()
        {
            var model = new ResizeModel();
            float width = 0;
            bool done = false;
            var resize = new ResizeDrag(model, (w, h) => width = w, () => done = true);
            Assert.Null(resize.WindowWidth);
            resize.Measure = () => 240;
            Assert.Equal(240f, resize.WindowWidth);
            resize.Resized(320, 100);
            resize.Done();
            Assert.Equal(320, width);
            Assert.True(done);
            Assert.Same(model, resize.Model);
        }

        [Fact]
        public void AGestureNeedsItsModel()
        {
            Assert.Throws<ArgumentNullException>(() => new ReorderDrag(null, null));
            Assert.Throws<ArgumentNullException>(() => new TransferDrag(null, Node(false, out _), null));
            Assert.Throws<ArgumentNullException>(() => new TransferDrag(new TransferModel(() => 1, () => 1, (a, b) => { }), null, null));
            Assert.Throws<ArgumentNullException>(() => new RowCards(null));
            Assert.Throws<ArgumentNullException>(() => new ContextMenuOf(null, null));
            Assert.Throws<ArgumentNullException>(() => new ResizeDrag(null, (w, h) => { }, () => { }));
        }
    }
}
