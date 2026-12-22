using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // A plot picked with the pointer: the pixel under it, a click, a box dragged to zoom
    public class PlotModelTests
    {
        private readonly List<string> told = new List<string>();

        private PlotModel Plot(int width = 200, int height = 100)
        {
            var m = new PlotModel((x, y) => told.Add($"click {x},{y}"), (x0, x1, y0, y1) => told.Add($"zoom {x0}-{x1},{y0}-{y1}"));
            m.SetSize(width, height);
            return m;
        }

        [Fact]
        public void TheHoveredPixelIsTheTexturesWithinItsEdges()
        {
            PlotModel m = Plot();
            m.Hover(0.5f, 0.25f);
            Assert.Equal(new[] { 100, 25 }, m.HoveredPoint);
            m.Hover(1, 1);
            Assert.Equal(new[] { 199, 99 }, m.HoveredPoint);
            m.Hover(-0.1f, 0);
            Assert.Equal(new[] { 0, 0 }, m.HoveredPoint);
            Assert.Empty(told);
        }

        [Fact]
        public void HoveringKeepsOneBuffer()
        {
            PlotModel m = Plot();
            m.Hover(0.1f, 0.1f);
            int[] first = m.HoveredPoint;
            m.Hover(0.9f, 0.9f);
            Assert.Same(first, m.HoveredPoint);
        }

        [Fact]
        public void ThePointIsUnderThePointerOnlyWhileItIsOnThePlot()
        {
            PlotModel m = Plot();
            Assert.Null(m.UnderPointer);
            bool on = true;
            m.PointerOn(() => on);
            m.Hover(0.5f, 0.5f);
            Assert.Equal(new[] { 100, 50 }, m.UnderPointer);
            on = false;
            Assert.Null(m.UnderPointer);
            Assert.Equal(new[] { 100, 50 }, m.HoveredPoint);
        }

        [Fact]
        public void APressAndReleaseInPlaceSelectsThePointReleasedOn()
        {
            PlotModel m = Plot();
            m.Press(0.5f, 0.5f);
            Assert.True(m.Pressed);
            m.Release(0.51f, 0.5f);
            Assert.False(m.Pressed);
            Assert.Equal(new[] { 102, 50 }, m.SelectedPoint);
            Assert.Equal(new[] { "click 102,50" }, told);
        }

        [Fact]
        public void ABoxLargerThanFivePixelsBothWaysZoomsFromItsLowCorner()
        {
            PlotModel m = Plot();
            m.Press(0.5f, 0.75f);
            m.Press(0.4f, 0.5f); // the pointer dragged on: the press stays where it began
            Assert.Equal(0.5f, m.PressX);
            Assert.Equal(0.75f, m.PressY);
            m.Release(0.25f, 0.25f);
            Assert.Null(m.SelectedPoint);
            Assert.Equal(new[] { "zoom 50-100,25-75" }, told);
        }

        [Theory]
        [InlineData(0.025f, 0.5f)] // 5 pixels wide
        [InlineData(0.5f, 0.05f)] // 5 pixels high
        public void ABoxOfFivePixelsOneWayIsAClick(float right, float up)
        {
            PlotModel m = Plot();
            m.Press(0, 0);
            m.Release(right, up);
            Assert.Single(told);
            Assert.StartsWith("click", told[0]);
        }

        [Fact]
        public void AReleaseWithNoPressDoesNothing()
        {
            PlotModel m = Plot();
            m.Release(0.5f, 0.5f);
            Assert.Empty(told);
            Assert.Null(m.SelectedPoint);
        }

        [Fact]
        public void APlotNeedsNoListener()
        {
            var m = new PlotModel(null, null);
            m.SetSize(10, 10);
            m.Press(0, 0);
            m.Release(1, 1);
            m.Press(0, 0);
            m.Release(0, 0);
            Assert.Equal(new[] { 0, 0 }, m.SelectedPoint);
        }

        [Fact]
        public void APictureHasASizeAndAName()
        {
            var p = new PictureModel(18, 14, "Swatch");
            Assert.Equal(18, p.Width);
            Assert.Equal(14, p.Height);
            Assert.Equal("Swatch", p.Name);
            Assert.Throws<ArgumentNullException>(() => SpecRecorders.Canvas(new WindowSpec("w").Root, null));
        }
    }
}
