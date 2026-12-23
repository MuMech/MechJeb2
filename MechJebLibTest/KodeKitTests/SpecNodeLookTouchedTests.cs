using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // A look written on a node that has a view goes to the window's renderer at once, named; what a view's look helpers write
    public class SpecNodeLookTouchedTests
    {
        static SpecNode Drawn(out List<Look> told)
        {
            var spec = new WindowSpec("w");
            var looks = new List<Look>();
            spec.LookTouched = (node, look) => looks.Add(look);
            SpecNode n = spec.Root.Add(SpecKinds.Row);
            n.View = new object();
            told = looks;
            return n;
        }

        [Fact]
        public void ALookOfADrawnNodeIsToldAtOnceAndNotQueued()
        {
            SpecNode n = Drawn(out List<Look> told);
            n.Stretch = false;
            n.Spacing = 3;
            n.Align = TableAlignment.Right;
            Assert.Equal(new[] { Look.Place, Look.Group, Look.Align }, told.ToArray());
            Assert.Equal(0, n.Spec.TouchedLooks.Count);
        }

        [Fact]
        public void ALookWrittenWhileItsRendererBuildsIsNotTold()
        {
            SpecNode n = Drawn(out List<Look> told);
            n.Rendering = true;
            n.Width = 40;
            n.Rendering = false;
            Assert.Empty(told);
            n.MinWidth = 10;
            Assert.Equal(new[] { Look.Place }, told.ToArray());
        }

        [Fact]
        public void TheLooksWrittenWhileItsRendererBuildsAreKeptForTheRendererOnceEachInOrder()
        {
            SpecNode n = Drawn(out List<Look> told);
            n.Rendering = true;
            n.Padding = 6;
            n.SetTip(() => "a tip", null, TipPlace.Part);
            n.Padding = 4;
            n.Rendering = false;
            Assert.Empty(told);
            Assert.Equal(new[] { Look.Padding, Look.Tip }, n.TakeRenderLooks());
            Assert.Empty(n.TakeRenderLooks());
            n.Padding = 2;
            Assert.Empty(n.TakeRenderLooks());
        }

        [Fact]
        public void ALookOfANodeWithNoViewIsKeptAndNotTold()
        {
            var spec = new WindowSpec("w");
            var told = new List<Look>();
            spec.LookTouched = (node, look) => told.Add(look);
            SpecNode n = spec.Root.Add(SpecKinds.Label);
            n.SetWrap(WrapKind.ToWidth);
            n.SetTone(StatusTone.Bad);
            Assert.Empty(told);
            Assert.True(n.Wraps);
            Assert.Equal(StatusTone.Bad, n.ToneNow);
        }

        [Fact]
        public void AWidthIsGivenWithHowItHoldsInOneLook()
        {
            SpecNode n = Drawn(out List<Look> told);
            SpecNode row = n.Spec.Root.Add(SpecKinds.Row);
            n.SetWidth(70, true, row);
            Assert.Equal(new[] { Look.Place }, told.ToArray());
            Assert.Equal(70, n.Width);
            Assert.True(n.WidthLoose);
            Assert.Same(row, n.WidthIn);
        }

        [Fact]
        public void FlexAndSizeAreEachOneLook()
        {
            SpecNode n = Drawn(out List<Look> told);
            n.SetFlex(true, false);
            n.SetSize(24, 18);
            n.KeepsWidth = true;
            n.Share = true;
            Assert.Equal(new[] { Look.Place, Look.Place, Look.Place, Look.Place }, told.ToArray());
            Assert.True(n.TakesWidth);
            Assert.False(n.TakesHeight);
            Assert.True(n.HasSize);
            Assert.Equal(24, n.SizeWidth);
            Assert.Equal(18, n.SizeHeight);
        }

        [Fact]
        public void ATonesFunctionIsItsNodesToneAndAFixedOneIsKept()
        {
            SpecNode n = Drawn(out List<Look> told);
            StatusTone now = StatusTone.Warn;
            n.SetTone(() => now, true);
            Assert.Equal(StatusTone.Warn, n.ToneNow);
            Assert.Null(n.FixedTone);
            Assert.True(n.TextOfButton);
            n.SetTone(StatusTone.Good);
            Assert.Equal(StatusTone.Good, n.FixedTone);
            Assert.Equal(StatusTone.Good, n.ToneNow);
            Assert.Equal(new[] { Look.Tone, Look.Tone }, told.ToArray());
        }

        [Fact]
        public void ShowWhenAddsTheConditionAndTellsTheRenderer()
        {
            SpecNode n = Drawn(out List<Look> told);
            bool shown = false;
            n.ShowWhen(() => shown, true);
            Assert.False(n.VisibleNow);
            shown = true;
            Assert.True(n.VisibleNow);
            Assert.True(n.ShownWhenText);
            Assert.Equal(new[] { Look.Visible }, told.ToArray());
            Assert.Throws<ArgumentNullException>(() => n.ShowWhen(null));
        }

        [Fact]
        public void GateWhenIsTheNodesEnableConditionWithHowItShows()
        {
            SpecNode n = Drawn(out List<Look> told);
            bool free = false;
            var control = new object();
            n.GateWhen(() => free, Gate.Control, control);
            Assert.False(n.EnabledNow);
            free = true;
            Assert.True(n.EnabledNow);
            Assert.Equal(Gate.Control, n.Gate);
            Assert.Same(control, n.GateControl);
            Assert.Equal(new[] { Look.Gate }, told.ToArray());
        }

        [Fact]
        public void ATipIsReadFromTheNodeAndItsSourceKeptForTheRenderer()
        {
            SpecNode n = Drawn(out List<Look> told);
            n.SetTip(() => "shown", "#key", TipPlace.Text);
            Assert.Equal("shown", n.Tip());
            Assert.Equal("#key", n.TipSource);
            Assert.Equal(TipPlace.Text, n.TipPlace);
            Assert.Equal(new[] { Look.Tip }, told.ToArray());
        }

        [Fact]
        public void TextLooksAreTold()
        {
            SpecNode n = Drawn(out List<Look> told);
            n.Overflows = true;
            n.CatchesPointer = true;
            n.StrikeWhen(() => true);
            n.SetTextColor(new object(), false);
            n.Padding = 3;
            n.SetWrap(WrapKind.Cell);
            Assert.Equal(new[] { Look.Text, Look.Text, Look.Strike, Look.Color, Look.Padding, Look.WrapKind }, told.ToArray());
            Assert.True(n.Struck());
            Assert.Equal(WrapKind.Cell, n.WrapKind);
        }

        [Fact]
        public void ButtonAndScrollLooksAreTold()
        {
            SpecNode n = Drawn(out List<Look> told);
            int ended = 0;
            n.SetRole(StyleParts.ButtonDanger);
            n.SetName("p0/#Go");
            n.OnEditEnd(() => ended++);
            n.ScrollToTop();
            Assert.Equal(new[] { Look.Role, Look.Name, Look.EditEnd, Look.ScrollTop }, told.ToArray());
            Assert.Equal(StyleParts.ButtonDanger, n.Part);
            Assert.Equal("p0/#Go", n.Name);
            Assert.Equal(0, ended);
            n.EditEnded();
            Assert.Equal(1, ended);
            Assert.Throws<ArgumentNullException>(() => n.OnEditEnd(null));
        }

        [Fact]
        public void GrowIsWhatAPageReadsAndNoLookOfTheObject()
        {
            SpecNode n = Drawn(out List<Look> told);
            n.Grow = true;
            Assert.Equal(new[] { Look.Other }, told.ToArray());
        }

        [Fact]
        public void APartShownByHandIsHiddenOnItsNodeAndToldOnlyWhenItChanges()
        {
            SpecNode n = Drawn(out List<Look> told);
            Action<bool> show = n.ShowByHand();
            Assert.True(n.VisibleNow);
            Assert.True(n.ShownByHand);
            show(true);
            Assert.Empty(told);
            show(false);
            show(false);
            Assert.False(n.VisibleNow);
            Assert.False(n.ShownByHand);
            show(true);
            Assert.True(n.VisibleNow);
            Assert.Equal(new[] { Look.Shown, Look.Shown }, told.ToArray());
        }

        [Fact]
        public void TheToneOfItsTextsIsEachNodesInItAndOneLookOfThePart()
        {
            SpecNode n = Drawn(out List<Look> told);
            SpecNode cell = n.Add(SpecKinds.Label), inner = n.Add(SpecKinds.Row).Add(SpecKinds.Readout);
            cell.View = new object();
            SpecNode beside = n.Spec.Root.Add(SpecKinds.Label);
            n.SetToneOfTexts(StatusTone.Dim);
            foreach (SpecNode d in new[] { n, cell, inner })
            {
                Assert.Equal(StatusTone.Dim, d.ToneNow);
                Assert.Equal(StatusTone.Dim, d.FixedTone);
            }
            Assert.Null(beside.Tone);
            Assert.Equal(new[] { Look.ToneOfTexts }, told.ToArray());
        }

        [Fact]
        public void ANodeDrawnBeforeAnotherKeepsItsPlaceAmongTheNodes()
        {
            SpecNode n = Drawn(out List<Look> told);
            SpecNode rule = n.Add(SpecKinds.Rule), row = n.Add(SpecKinds.Row);
            row.View = new object();
            row.SetDrawnBefore(rule);
            Assert.Same(rule, row.DrawnBefore);
            Assert.Equal(new[] { rule, row }, n.Children);
            Assert.Equal(new[] { Look.Order }, told.ToArray());
            Assert.Throws<ArgumentException>(() => row.SetDrawnBefore(row));
            Assert.Throws<ArgumentException>(() => row.SetDrawnBefore(n));
            Assert.Throws<ArgumentNullException>(() => row.SetDrawnBefore(null));
        }

        // an object moved to an index leaves its own first, so those after it come one down
        [Theory]
        [InlineData(4, 2, 2)] // made after it: takes its index
        [InlineData(1, 3, 2)] // made before it
        [InlineData(2, 3, 2)] // just before it already
        public void AnObjectGoesJustBeforeItsSiblingFromEitherSide(int own, int before, int expected)
        {
            Assert.Equal(expected, SpecNode.IndexBefore(own, before));
            var order = new List<int> { 0, 1, 2, 3, 4 };
            order.RemoveAt(own);
            order.Insert(expected, own);
            Assert.Equal(order.IndexOf(before) - 1, order.IndexOf(own));
        }

        [Fact]
        public void TheRoomTheWidthAndThePlaceOfAPartAreEachOneLook()
        {
            SpecNode n = Drawn(out List<Look> told);
            object width = new object(), arrows = new object();
            var place = new FloatPlace(1, 1, -6, -6) { Over = n.Spec.Root };
            n.SetInsets(1, 2, 3, 4);
            n.SetThemedWidth(width);
            n.SetLabels(new[] { "#a", "b" });
            n.FloatAt(place);
            n.SetSideArrows(arrows);
            Assert.Equal(new[] { Look.Insets, Look.ThemedWidth, Look.Labels, Look.Float, Look.SideArrows }, told.ToArray());
            Assert.Equal(new[] { 1, 2, 3, 4 }, n.Insets);
            Assert.Same(width, n.ThemedWidth);
            Assert.Equal(new[] { "#a", "b" }, n.Labels);
            Assert.Same(place, n.Floats);
            Assert.Same(arrows, n.SideArrows);
        }

        [Fact]
        public void AWindowsThemeAndTitleAreLooksOfItsRoot()
        {
            SpecNode root = Drawn(out List<Look> told).Spec.Root;
            var theme = new object();
            int read = 0;
            // no renderer: kept, the title not read
            root.SetTheme(theme);
            root.TitleFrom(() => "title " + ++read);
            Assert.Empty(told);
            Assert.Equal(0, read);
            root.View = new object();
            root.SetTheme(theme);
            root.TitleFrom(() => "title " + ++read);
            Assert.Equal(new[] { Look.Theme, Look.Title }, told.ToArray());
            Assert.Same(theme, root.Theme);
            Assert.Equal("title 1", root.Title());
            Assert.Throws<ArgumentNullException>(() => root.TitleFrom(null));
        }
    }
}
