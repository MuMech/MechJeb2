/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The slider with two thumbs (<see cref="RangeSliderModel"/>).</summary>
    public class RangeSliderModelTests
    {
        private sealed class Rig
        {
            public FloatRange Value = new FloatRange(20, 60);
            public readonly List<FloatRange> Sets = new List<FloatRange>();
            public readonly List<string> Group = new List<string>();
            public RangeSliderModel M;
        }

        private static Rig Make(float min = 0, float max = 100, float step = 0, float gap = 0, ScaleKind scale = ScaleKind.Linear)
        {
            var r = new Rig();
            r.M = new RangeSliderModel(() => r.Value, (v, s) =>
            {
                r.Value = v;
                r.Sets.Add(v);
            }, min, max, step, gap, () => r.Group.Add("begin"), () => r.Group.Add("end"), null, scale);
            return r;
        }

        [Fact]
        public void TheLowThumbStopsAtTheHighOneAndDoesNotPushIt()
        {
            Rig r = Make();
            r.M.SetThumb(0, 90, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(60, 60), r.Value);
        }

        [Fact]
        public void TheHighThumbStopsAtTheLowOneAndDoesNotPushIt()
        {
            Rig r = Make();
            r.M.SetThumb(1, 5, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(20, 20), r.Value);
        }

        [Fact]
        public void TheThumbsStayAMinGapApart()
        {
            Rig r = Make(gap: 5);
            r.M.SetThumb(0, 90, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(55, 60), r.Value);
            r.M.SetThumb(1, 0, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(55, 60), r.Value);
        }

        [Fact]
        public void AMinGapWiderThanTheRangeIsTheRange()
        {
            Rig r = Make(0, 10, gap: 50);
            Assert.Equal(10f, r.M.MinGap);
            Assert.Equal(new FloatRange(0, 10), r.M.Constrain(new FloatRange(3, 4)));
        }

        [Fact]
        public void EachThumbIsClampedToTheRangeAndSnappedToTheStepGrid()
        {
            Rig r = Make(0, 100, 10);
            r.M.SetThumb(1, 200, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(20, 100), r.Value);
            r.M.SetThumb(0, 33, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(30, 100), r.Value);
        }

        [Fact]
        public void BothValuesGivenTogetherAreConstrainedAndPutInOrder()
        {
            Rig r = Make(0, 100, 0, 5);
            Assert.True(r.M.Set(new FloatRange(80, 20), ChangeSource.Agent));
            Assert.Equal(new FloatRange(20, 80), r.Value);
            r.M.Set(new FloatRange(50, 52), ChangeSource.Agent);
            Assert.Equal(new FloatRange(50, 55), r.Value);
            r.M.Set(new FloatRange(99, 100), ChangeSource.Agent);
            Assert.Equal(new FloatRange(95, 100), r.Value);
        }

        [Fact]
        public void AThumbStoppedByTheGapLandsOnTheStepGridRoundedInward()
        {
            Rig r = Make(0, 100, 10, 5);
            r.M.SetThumb(0, 90, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(50, 60), r.Value);
            r.M.SetThumb(1, 0, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(50, 60), r.Value);
            r.Value = new FloatRange(20, 60);
            r.M.SetThumb(1, 0, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(20, 30), r.Value);
            Assert.True(r.Value.Width >= 5);
            Assert.Equal(new FloatRange(50, 60), r.M.Constrain(new FloatRange(50, 52)));
            Assert.Equal(new FloatRange(90, 100), r.M.Constrain(new FloatRange(99, 100)));
        }

        [Fact]
        public void ALogThumbStoppedByTheGapLandsOnTheStepGridRoundedInward()
        {
            Rig r = Make(1, 1000, 0.1f, 0.05f, ScaleKind.Log);
            r.Value = new FloatRange(r.M.Scale.FromUnit(0.2f), r.M.Scale.FromUnit(0.6f));
            r.M.SetThumb(0, 1000, ChangeSource.Pointer);
            Assert.Equal(0.5f, r.M.Scale.ToUnit(r.Value.Low), 3);
            Assert.True(r.M.Scale.ToUnit(r.Value.High) - r.M.Scale.ToUnit(r.Value.Low) >= 0.05f - 1e-4f);
        }

        [Fact]
        public void ALogStepOrMinGapAboveOneIsRefusedAtConstruction()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new RangeSliderModel(() => default, (v, s) => { }, 1, 100, 2, 0, null, null, null, ScaleKind.Log));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new RangeSliderModel(() => default, (v, s) => { }, 1, 100, 0, 2, null, null, null, ScaleKind.Log));
            Assert.Equal(1f, new RangeSliderModel(() => default, (v, s) => { }, 1, 100, 1, 1, null, null, null, ScaleKind.Log).Step);
            // a linear slider may have any step
            Assert.Equal(2f, new RangeSliderModel(() => default, (v, s) => { }, 0, 100, 2, 2).Step);
        }

        [Fact]
        public void ANumberThatIsNotOneIsRefused()
        {
            Rig r = Make();
            Assert.False(r.M.SetThumb(0, float.NaN, ChangeSource.Agent));
            Assert.False(r.M.Set(new FloatRange(1, float.NaN), ChangeSource.Agent));
            Assert.False(r.M.SetThumb(2, 5, ChangeSource.Agent));
            Assert.Empty(r.Sets);
        }

        [Fact]
        public void APressOnTheTrackMovesTheNearerThumb()
        {
            Rig r = Make();
            Assert.Equal(0, r.M.PickThumb(5));
            Assert.Equal(0, r.M.PickThumb(35));
            Assert.Equal(1, r.M.PickThumb(45));
            Assert.Equal(1, r.M.PickThumb(99));
            r.M.PressTrack(45, ChangeSource.Pointer);
            Assert.Equal(new FloatRange(20, 45), r.Value);
        }

        [Fact]
        public void WithEqualThumbsAPressLeftOfThemMovesTheLowOneAndOneRightOfThemTheHighOne()
        {
            Rig r = Make();
            r.Value = new FloatRange(40, 40);
            Assert.Equal(0, r.M.PickThumb(10));
            Assert.Equal(1, r.M.PickThumb(70));
        }

        [Fact]
        public void WithEqualThumbsAtAnEndAPressPicksTheThumbThatCanMoveAway()
        {
            Rig r = Make();
            r.Value = new FloatRange(100, 100);
            Assert.Equal(0, r.M.PickThumb(100));
            Assert.Equal(0, r.M.PickThumb(50));
            r.Value = new FloatRange(0, 0);
            Assert.Equal(1, r.M.PickThumb(0));
            Assert.Equal(1, r.M.PickThumb(50));
            Assert.True(r.M.PressTrack(30, ChangeSource.Pointer));
            Assert.Equal(new FloatRange(0, 30), r.Value);
        }

        [Fact]
        public void APressMidwayBetweenTwoThumbsMovesTheLowOne()
        {
            Rig r = Make();
            Assert.Equal(0, r.M.PickThumb(40));
        }

        [Fact]
        public void NearerIsMeasuredAlongTheTrackSoOnALogScaleByRatio()
        {
            Rig r = Make(1, 1000000, 0, 0, ScaleKind.Log);
            r.Value = new FloatRange(10, 100000);
            // 10 and 100000 are a sixth and five sixths along the track: 5000 is nearer the high one, 300 the low one
            Assert.Equal(1, r.M.PickThumb(5000));
            Assert.Equal(0, r.M.PickThumb(300));
        }

        [Fact]
        public void ADragIsOneGroupAndEachMoveADragReason()
        {
            Rig r = Make();
            Assert.True(r.M.BeginDrag(1));
            Assert.False(r.M.BeginDrag(0));
            r.M.SetThumb(1, 70, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.Drag, r.M.LastReason);
            r.M.SetThumb(1, 80, ChangeSource.Pointer);
            Assert.True(r.M.EndDrag());
            Assert.False(r.M.EndDrag());
            Assert.Equal(new[] { "begin", "end" }, r.Group);
            Assert.Equal(2, r.Sets.Count);
        }

        [Fact]
        public void OneDragIsOneCommitOnACommitPath()
        {
            var path = new CommitPath("w", () => 1);
            FloatRange v = new FloatRange(20, 60);
            CommitTarget<FloatRange> t = path.Target("RangeSlider", () => v, x => v = x);
            var m = new RangeSliderModel(() => v, t.Set, 0, 100, 0, 0, () => t.BeginGroup(true), t.EndGroup);
            var settled = new List<Commit>();
            path.Settled += settled.Add;
            m.PressTrack(70, ChangeSource.Pointer); // the press moves a thumb before the drag begins
            m.BeginDrag(1);
            m.SetThumb(1, 75, ChangeSource.Pointer);
            m.SetThumb(1, 80, ChangeSource.Pointer);
            m.EndDrag();
            Commit last = settled[settled.Count - 1];
            Assert.Equal(new FloatRange(20, 80), last.New);
            Assert.Same(settled[0], last.Replaces);
            Assert.Equal(new FloatRange(20, 60), last.Old);
        }

        [Fact]
        public void AMoveOutsideADragIsAnItemPress()
        {
            Rig r = Make();
            r.M.SetThumb(0, 10, ChangeSource.Agent);
            Assert.Equal(ChangeReason.ItemPress, r.M.LastReason);
            Assert.Equal(ChangeSource.Agent, r.M.LastSource);
        }

        [Fact]
        public void TheThumbBeingDraggedIsTheActiveOne()
        {
            Rig r = Make();
            Assert.Equal(-1, r.M.ActiveThumb);
            r.M.BeginDrag(1);
            Assert.Equal(1, r.M.ActiveThumb);
            Assert.Equal(1, r.M.DraggedThumb);
            r.M.EndDrag();
            Assert.Equal(1, r.M.ActiveThumb);
            Assert.Equal(-1, r.M.DraggedThumb);
        }

        [Fact]
        public void AKeyMovesTheActiveThumbByAStepWithTheStepReason()
        {
            Rig r = Make(0, 100, 5);
            r.M.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(new FloatRange(25, 60), r.Value);
            Assert.Equal(ChangeReason.Step, r.M.LastReason);
            Assert.Equal(ChangeSource.Keyboard, r.M.LastSource);
            r.M.Key(PartKey.Tab, ChangeSource.Keyboard);
            r.M.Key(PartKey.Left, ChangeSource.Keyboard);
            Assert.Equal(new FloatRange(25, 55), r.Value);
        }

        [Fact]
        public void WithoutAStepAKeyMovesAHundredthOfTheRange()
        {
            Rig r = Make();
            r.M.Key(PartKey.Up, ChangeSource.Keyboard);
            Assert.Equal(21f, r.Value.Low, 4);
        }

        [Fact]
        public void TabMovesTheKeysBetweenTheThumbs()
        {
            Rig r = Make();
            Assert.True(r.M.Key(PartKey.Tab, ChangeSource.Keyboard));
            Assert.Equal(1, r.M.ActiveThumb);
            Assert.True(r.M.Key(PartKey.Tab, ChangeSource.Keyboard));
            Assert.Equal(0, r.M.ActiveThumb);
            Assert.Empty(r.Sets);
        }

        [Fact]
        public void HomeAndEndMoveTheActiveThumbToItsLimitsWithTheNavigationReason()
        {
            Rig r = Make(0, 100, 0, 5);
            r.M.Key(PartKey.End, ChangeSource.Keyboard);
            Assert.Equal(new FloatRange(55, 60), r.Value);
            Assert.Equal(ChangeReason.ListNavigation, r.M.LastReason);
            r.M.Key(PartKey.Home, ChangeSource.Keyboard);
            Assert.Equal(new FloatRange(0, 60), r.Value);
            r.M.Key(PartKey.Tab, ChangeSource.Keyboard);
            r.M.Key(PartKey.Home, ChangeSource.Keyboard);
            Assert.Equal(new FloatRange(0, 5), r.Value);
            r.M.Key(PartKey.End, ChangeSource.Keyboard);
            Assert.Equal(new FloatRange(0, 100), r.Value);
        }

        [Fact]
        public void PageKeysMoveByTheLargeStepOrTenSteps()
        {
            Rig r = Make(0, 100, 1);
            r.M.Key(PartKey.PageUp, ChangeSource.Keyboard);
            Assert.Equal(30f, r.Value.Low);
            r.M.LargeStep = 25;
            r.M.Key(PartKey.PageDown, ChangeSource.Keyboard);
            Assert.Equal(5f, r.Value.Low);
        }

        [Fact]
        public void AVerticalSliderTakesUpAndDownAndNotLeftAndRight()
        {
            Rig r = Make(0, 100, 5);
            r.M.Vertical = true;
            Assert.False(r.M.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.False(r.M.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Empty(r.Sets);
            Assert.True(r.M.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Equal(25f, r.Value.Low);
            Assert.True(r.M.Key(PartKey.Down, ChangeSource.Keyboard));
            Assert.Equal(20f, r.Value.Low);
        }

        [Fact]
        public void OnALogScaleAKeyMovesByAnEqualRatio()
        {
            Rig r = Make(1, 1000000, 0.05f, 0, ScaleKind.Log);
            r.Value = new FloatRange(1000, 63096);
            r.M.Key(PartKey.Right, ChangeSource.Keyboard);
            float lowRatio = r.Value.Low / 1000;
            r.M.Key(PartKey.Tab, ChangeSource.Keyboard);
            r.M.Key(PartKey.Right, ChangeSource.Keyboard);
            float highRatio = r.Value.High / 63096;
            Assert.Equal(lowRatio, highRatio, 2);
            Assert.True(lowRatio > 1.2f);
        }

        [Fact]
        public void AKeyAtTheLimitIsStillHandled()
        {
            Rig r = Make(0, 100, 5);
            r.Value = new FloatRange(0, 100);
            Assert.True(r.M.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(new FloatRange(0, 100), r.Value);
        }

        [Fact]
        public void AnotherKeyIsNotHandled()
        {
            Rig r = Make();
            Assert.False(r.M.Key(PartKey.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void AReadOnlyRangeRefusesEverySetDragAndKey()
        {
            Rig r = Make();
            r.M.Value.ReadOnlyWhen = () => true;
            Assert.False(r.M.SetThumb(0, 10, ChangeSource.Pointer));
            Assert.False(r.M.Set(new FloatRange(1, 2), ChangeSource.Agent));
            Assert.False(r.M.PressTrack(50, ChangeSource.Pointer));
            Assert.False(r.M.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.False(r.M.BeginDrag(0));
            Assert.False(r.M.Dragging);
            Assert.Empty(r.Group);
            Assert.Empty(r.Sets);
            Assert.Equal(-1, r.M.ActiveThumb);
            Assert.True(r.M.ReadOnly);
        }

        [Fact]
        public void ADisabledRangeBeginsNoDragAndOpensNoGroup()
        {
            bool on = false;
            var group = new List<string>();
            var m = new RangeSliderModel(() => new FloatRange(1, 2), (v, s) => { }, 0, 10, 0, 0, () => group.Add("begin"), () => group.Add("end"), () => on);
            Assert.False(m.BeginDrag(1));
            Assert.False(m.Dragging);
            Assert.Equal(-1, m.DraggedThumb);
            Assert.Equal(-1, m.ActiveThumb);
            Assert.Empty(group);
            on = true;
            Assert.True(m.BeginDrag(1));
            Assert.Equal(new[] { "begin" }, group);
        }

        [Fact]
        public void ADisabledRangeRefusesEverySet()
        {
            bool on = false;
            var m = new RangeSliderModel(() => new FloatRange(1, 2), (v, s) => { }, 0, 10, 0, 0, null, null, () => on);
            Assert.False(m.SetThumb(0, 0, ChangeSource.Pointer));
            Assert.False(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.False(m.Enabled);
        }

        [Fact]
        public void ThePartsReadGrabbedWhileDraggedAndHighlightedWhileActive()
        {
            Rig r = Make();
            r.M.Label = "Altitude";
            r.M.BeginDrag(0);
            Assert.True(r.M.Flags(RangeSliderModel.ThumbSlot, 0) == (PartFlags.Grabbed | PartFlags.Highlighted));
            Assert.Equal(PartFlags.None, r.M.Flags(RangeSliderModel.ThumbSlot, 1));
            r.M.EndDrag();
            Assert.Equal(PartFlags.Highlighted, r.M.Flags(RangeSliderModel.ThumbSlot, 0));
            Assert.Equal("minimum Altitude", r.M.LabelOf(RangeSliderModel.ThumbSlot, 0));
            Assert.Equal("maximum Altitude", r.M.LabelOf(RangeSliderModel.ThumbSlot, 1));
        }

        [Fact]
        public void AKeyOnAThumbPartMakesItTheActiveOne()
        {
            Rig r = Make(0, 100, 5);
            Assert.True(r.M.Key(RangeSliderModel.ThumbSlot, 1, PartKey.Right, ChangeSource.Agent));
            Assert.Equal(new FloatRange(20, 65), r.Value);
            Assert.False(r.M.Key(RangeSliderModel.TrackSlot, 0, PartKey.Right, ChangeSource.Agent));
        }

        [Fact]
        public void ThePartsVersionMovesWhenTheActiveThumbOrADragChanges()
        {
            Rig r = Make();
            int v = r.M.PartsVersion;
            r.M.BeginDrag(1);
            Assert.NotEqual(v, r.M.PartsVersion);
            v = r.M.PartsVersion;
            r.M.EndDrag();
            Assert.NotEqual(v, r.M.PartsVersion);
        }

        [Fact]
        public void TheAgentSeesARangeAndSetsBothEndsAsLowDotDotHigh()
        {
            var path = new CommitPath("w", () => 1);
            FloatRange v = new FloatRange(20, 60);
            CommitTarget<FloatRange> t = path.Target("RangeSlider", () => v, x => v = x);
            t.Model = new RangeSliderModel(() => v, t.Set, 0, 100, 0, 5) { Label = "Altitude" };
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("range", c.Kind);
            Assert.Equal("20..60", c.Value);
            Assert.Equal(new[] { "set" }, c.Actions);
            Assert.Null(ControlActions.Run(t, "set", new[] { "10..50" }));
            Assert.Equal(new FloatRange(10, 50), v);
            Assert.Null(ControlActions.Run(t, "set", new[] { "30,32" }));
            Assert.Equal(new FloatRange(30, 35), v);
            Assert.Null(ControlActions.Run(t, "set", new[] { "-5", "500" }));
            Assert.Equal(new FloatRange(0, 100), v);
            Assert.Equal("set takes low..high (two numbers)", ControlActions.Run(t, "set", new[] { "x" }));
            Assert.Equal("range", ControlInfo.KindOf(t));
        }

        [Fact]
        public void ADragAndAKeyAllocateNothing()
        {
            FloatRange held = new FloatRange(10, 90);
            var m = new RangeSliderModel(() => held, (v, s) => held = v, 0, 100, 1, 0, () => { }, () => { });
            m.BeginDrag(0);
            m.EndDrag();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                m.BeginDrag(1);
                for (int i = 0; i < 50; i++)
                {
                    m.SetThumb(1, 50 + i % 40, ChangeSource.Pointer);
                    m.Sync();
                }
                m.EndDrag();
                for (int i = 0; i < 20; i++)
                {
                    m.Key(PartKey.Right, ChangeSource.Keyboard);
                    m.Key(PartKey.Tab, ChangeSource.Keyboard);
                    m.PickThumb(i);
                }
            });
        }
    }
}
