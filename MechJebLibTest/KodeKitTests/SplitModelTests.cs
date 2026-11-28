/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    public class SplitModelTests
    {
        private sealed class Saves
        {
            public readonly List<string> Log = new List<string>();
            public float[] Last;

            public void Save(string id, float[] sizes, ChangeSource source, ChangeReason reason)
            {
                Log.Add(id + ":" + source + ":" + reason);
                Last = sizes;
            }
        }

        // two panels in a row, 206 units long with 6-unit handles: 200 to share, 100 each
        private static SplitModel Two(Saves saves = null, bool extent = true, Func<bool> enabled = null)
        {
            var m = new SplitModel(2, true, "gallery", null, saves != null ? saves.Save : (Action<string, float[], ChangeSource, ChangeReason>)null, enabled)
            {
                Label = "Panels"
            };
            if (extent) m.SetExtent(206, 6);
            return m;
        }

        private static SplitModel Three(Saves saves = null)
        {
            var m = new SplitModel(3, true, "three", null, saves != null ? saves.Save : (Action<string, float[], ChangeSource, ChangeReason>)null) { Label = "Panels" };
            m.SetExtent(312, 6); // 300 to share
            return m;
        }

        [Fact]
        public void EveryPanelStartsWithTheSameShareAndTheSharesAddUpToOne()
        {
            SplitModel m = Three();
            Assert.Equal(1f / 3, m.Fraction(0), 5);
            Assert.Equal(1f, m.Fraction(0) + m.Fraction(1) + m.Fraction(2), 5);
            Assert.Equal(100f, m.Size(1), 3);
        }

        [Fact]
        public void ASplitHasAtLeastTwoPanelsAndOneHandleLess()
        {
            var m = new SplitModel(1, false);
            Assert.Equal(2, m.PanelCount);
            Assert.Equal(1, m.HandleCount);
        }

        [Fact]
        public void TheExtentLeavesRoomForTheHandles()
        {
            SplitModel m = Two();
            Assert.Equal(200f, m.Available, 3);
            Assert.Equal(6f, m.HandleThickness, 3);
        }

        [Fact]
        public void NothingMovesBeforeAnExtentIsKnown()
        {
            SplitModel m = Two(extent: false);
            Assert.False(m.BeginDrag(0));
            Assert.False(m.SetSize(0, 50, ChangeSource.Agent));
            Assert.False(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.False(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(0f, m.Size(0));
        }

        [Fact]
        public void ADragMovesTheBoundaryByTheOffsetFromThePress()
        {
            SplitModel m = Two();
            Assert.True(m.BeginDrag(0));
            Assert.True(m.DragBy(30));
            Assert.Equal(130f, m.Size(0), 3);
            Assert.Equal(70f, m.Size(1), 3);
            Assert.True(m.DragBy(-20));
            Assert.Equal(80f, m.Size(0), 3);
            Assert.True(m.Dragging);
            Assert.True(m.EndDrag());
            Assert.False(m.Dragging);
        }

        [Fact]
        public void ADragIsClampedToTheLeastAndMostOfBothPanels()
        {
            SplitModel m = Two().Limit(0, 40, 150).Limit(1, 60, 180);
            m.BeginDrag(0);
            m.DragBy(500);
            Assert.Equal(140f, m.Size(0), 3); // the other panel keeps its 60
            m.DragBy(-500);
            Assert.Equal(40f, m.Size(0), 3);
            m.EndDrag();
        }

        [Fact]
        public void ADragMovesOnlyThePanelsNextToTheHandle()
        {
            SplitModel m = Three();
            m.BeginDrag(0);
            m.DragBy(40);
            Assert.Equal(140f, m.Size(0), 3);
            Assert.Equal(60f, m.Size(1), 3);
            Assert.Equal(100f, m.Size(2), 3);
            m.EndDrag();
        }

        [Fact]
        public void APairWhoseLimitsCannotBothHoldTakesTheMiddleOfThem()
        {
            // 200 to share, but 150 + 150 asked for
            SplitModel m = Two().Limit(0, 150).Limit(1, 150);
            Assert.Equal(100f, m.Size(0), 3);
            Assert.Equal(1f, m.Fraction(0) + m.Fraction(1), 5);
        }

        [Fact]
        public void ACollapsiblePanelDraggedBelowHalfItsLeastCollapses()
        {
            SplitModel m = Two().Limit(0, 60, float.PositiveInfinity, true);
            m.BeginDrag(0);
            m.DragBy(-75); // 25 < 30
            Assert.True(m.IsCollapsed(0));
            Assert.Equal(0f, m.Size(0));
            Assert.Equal(200f, m.Size(1), 3);
            m.EndDrag();
        }

        [Fact]
        public void APanelNotCollapsibleStopsAtItsLeast()
        {
            SplitModel m = Two().Limit(0, 60);
            m.BeginDrag(0);
            m.DragBy(-95);
            Assert.False(m.IsCollapsed(0));
            Assert.Equal(60f, m.Size(0), 3);
            m.EndDrag();
        }

        [Fact]
        public void ACollapsedPanelDraggedBackPastHalfItsLeastOpensAtItsLeast()
        {
            SplitModel m = Two().Limit(0, 60, float.PositiveInfinity, true);
            m.BeginDrag(0);
            m.DragBy(-90);
            Assert.True(m.IsCollapsed(0));
            m.DragBy(-65); // 35 >= 30
            Assert.False(m.IsCollapsed(0));
            Assert.Equal(60f, m.Size(0), 3);
            m.EndDrag();
        }

        [Fact]
        public void TheSameOffsetGivesTheSameSizesSoACollapseUndoesItselfInTheSameDrag()
        {
            SplitModel m = Two().Limit(0, 60, float.PositiveInfinity, true);
            m.BeginDrag(0);
            m.DragBy(-30);
            float before = m.Size(0);
            m.DragBy(-90);
            Assert.True(m.IsCollapsed(0));
            m.DragBy(-30);
            Assert.False(m.IsCollapsed(0));
            Assert.Equal(before, m.Size(0), 3);
            m.EndDrag();
        }

        [Fact]
        public void ADoubleClickCollapsesTheFirstCollapsibleNeighbourAndRestoresItToItsSize()
        {
            SplitModel m = Two().Limit(0, 60, float.PositiveInfinity, true);
            m.BeginDrag(0);
            m.DragBy(20);
            m.EndDrag(); // 120
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.True(m.IsCollapsed(0));
            Assert.Equal(200f, m.Size(1), 3);
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.False(m.IsCollapsed(0));
            Assert.Equal(120f, m.Size(0), 3);
        }

        [Fact]
        public void ADoubleClickCollapsesTheNextPanelWhenOnlyItCollapses()
        {
            SplitModel m = Two().Limit(1, 60, float.PositiveInfinity, true);
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.True(m.IsCollapsed(1));
            Assert.Equal(200f, m.Size(0), 3);
        }

        [Fact]
        public void ADoubleClickWithNothingCollapsibleDoesNothing()
        {
            SplitModel m = Two();
            Assert.False(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.Equal(100f, m.Size(0), 3);
        }

        [Fact]
        public void ARestoredPanelIsNeverBelowItsLeast()
        {
            // a panel saved collapsed remembers no size: it opens at its share, or at its least when that is more
            var m = new SplitModel(2, true, "k", id => new[] { 0f, 1f });
            m.SetExtent(206, 6);
            m.Limit(0, 150, float.PositiveInfinity, true);
            Assert.True(m.IsCollapsed(0));
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.Equal(150f, m.Size(0), 3);
        }

        [Fact]
        public void OneDragIsOneSaveWithTheReasonDrag()
        {
            var saves = new Saves();
            SplitModel m = Two(saves);
            m.BeginDrag(0);
            m.DragBy(10);
            m.DragBy(20);
            m.DragBy(30);
            Assert.Empty(saves.Log);
            m.EndDrag();
            Assert.Equal(new[] { "gallery:Pointer:Drag" }, saves.Log);
            Assert.Equal(0.65f, saves.Last[0], 4);
            Assert.Equal(1f, saves.Last[0] + saves.Last[1], 5);
        }

        [Fact]
        public void ADragThatChangedNothingSavesNothing()
        {
            var saves = new Saves();
            SplitModel m = Two(saves);
            m.BeginDrag(0);
            m.DragBy(0);
            m.EndDrag();
            Assert.Empty(saves.Log);
        }

        [Fact]
        public void ADragThatEndsWhereItBeganSavesNothing()
        {
            var saves = new Saves();
            SplitModel m = Two(saves);
            m.BeginDrag(0);
            m.DragBy(30);
            m.DragBy(60);
            m.DragBy(0);
            m.EndDrag();
            Assert.Empty(saves.Log);
            Assert.Equal(100f, m.Size(0), 3);
        }

        [Fact]
        public void ADragThatCollapsesAndComesBackToTheStartSavesNothing()
        {
            var saves = new Saves();
            SplitModel m = Two(saves).Limit(0, 60, float.PositiveInfinity, true);
            m.BeginDrag(0);
            m.DragBy(-90);
            Assert.True(m.IsCollapsed(0));
            m.DragBy(0);
            m.EndDrag();
            Assert.False(m.IsCollapsed(0));
            Assert.Empty(saves.Log);
        }

        [Fact]
        public void ADoubleClickAndASetSizeAreOneSaveEach()
        {
            var saves = new Saves();
            SplitModel m = Two(saves).Limit(0, 60, float.PositiveInfinity, true);
            m.SetSize(0, 80, ChangeSource.Agent);
            m.ToggleCollapse(0, ChangeSource.Pointer);
            Assert.Equal(new[] { "gallery:Agent:ItemPress", "gallery:Pointer:ItemPress" }, saves.Log);
        }

        [Fact]
        public void TheHostsSaveRunsInsideTheReasonScope()
        {
            ChangeReason seen = ChangeReason.Unspecified;
            var m = new SplitModel(2, true, "x", null, (id, sizes, source, reason) => seen = CommitPath.ReasonFor(source));
            m.SetExtent(206, 6);
            m.BeginDrag(0);
            m.DragBy(5);
            m.EndDrag();
            Assert.Equal(ChangeReason.Drag, seen);
        }

        [Fact]
        public void ASplitWithNoIdSavesNothing()
        {
            var saves = new Saves();
            var m = new SplitModel(2, true, null, null, saves.Save);
            m.SetExtent(206, 6);
            m.SetSize(0, 40, ChangeSource.Agent);
            Assert.Empty(saves.Log);
        }

        [Fact]
        public void TheExtentGrowingOrShrinkingSavesNothing()
        {
            var saves = new Saves();
            SplitModel m = Two(saves).Limit(0, 80);
            m.SetExtent(106, 6); // 100 to share: 80 at least for the first
            m.SetExtent(406, 6);
            Assert.Empty(saves.Log);
        }

        [Fact]
        public void AShrunkExtentClampsThePairToItsLimits()
        {
            SplitModel m = Two().Limit(0, 80).Limit(1, 80);
            m.BeginDrag(0);
            m.DragBy(-20); // 80 and 120
            m.EndDrag();
            m.SetExtent(166, 6); // 160 to share: 80 and 80
            Assert.Equal(80f, m.Size(0), 3);
            Assert.Equal(80f, m.Size(1), 3);
        }

        [Fact]
        public void LoadedSizesAreUsedAndScaledToAddUpToOne()
        {
            var m = new SplitModel(2, true, "k", id => new[] { 1f, 3f });
            m.SetExtent(206, 6);
            Assert.Equal(0.25f, m.Fraction(0), 5);
            Assert.Equal(150f, m.Size(1), 3);
        }

        [Fact]
        public void LoadedSizesOfTheWrongShapeAreIgnored()
        {
            foreach (float[] bad in new[] { new[] { 1f }, new[] { 1f, 1f, 1f }, new[] { -1f, 2f }, new[] { float.NaN, 1f }, new[] { 0f, 0f }, null })
            {
                var m = new SplitModel(2, true, "k", id => bad);
                Assert.Equal(0.5f, m.Fraction(0), 5);
            }
        }

        [Fact]
        public void APanelLoadedAtZeroIsCollapsed()
        {
            var m = new SplitModel(2, true, "k", id => new[] { 0f, 1f });
            Assert.True(m.IsCollapsed(0));
        }

        [Fact]
        public void TheInitialSizeIsAppliedOnceWithTheFirstExtentAndNotSaved()
        {
            var saves = new Saves();
            var m = new SplitModel(2, true, "k", null, saves.Save).Initial(0, 60);
            m.SetExtent(206, 6);
            Assert.Equal(60f, m.Size(0), 3);
            m.SetExtent(406, 6);
            Assert.Equal(0.3f, m.Fraction(0), 5); // a share from then on, not 60 units
            Assert.Empty(saves.Log);
        }

        [Fact]
        public void TheInitialSizeYieldsToLoadedSizes()
        {
            var m = new SplitModel(2, true, "k", id => new[] { 1f, 1f }).Initial(0, 60);
            m.SetExtent(206, 6);
            Assert.Equal(100f, m.Size(0), 3);
        }

        [Fact]
        public void ADisabledSplitRefusesEverything()
        {
            bool on = false;
            SplitModel m = Two(enabled: () => on).Limit(0, 10, float.PositiveInfinity, true);
            Assert.False(m.BeginDrag(0));
            Assert.False(m.SetSize(0, 50, ChangeSource.Agent));
            Assert.False(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.False(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(100f, m.Size(0), 3);
        }

        [Fact]
        public void AnArrowOfTheAxisMovesTheHandleByTheKeyStepWithTheReasonStep()
        {
            var saves = new Saves();
            SplitModel m = Two(saves);
            m.KeyStep = 15;
            Assert.True(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(115f, m.Size(0), 3);
            Assert.True(m.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(100f, m.Size(0), 3);
            Assert.Equal(ChangeReason.Step, m.LastReason);
            Assert.Equal(ChangeSource.Keyboard, m.LastSource);
            Assert.Equal(2, saves.Log.Count);
            Assert.Equal("gallery:Keyboard:Step", saves.Log[0]);
        }

        [Fact]
        public void AVerticalSplitTakesUpAndDownAndIgnoresLeftAndRight()
        {
            var m = new SplitModel(2, false) { KeyStep = 10 };
            m.SetExtent(206, 6);
            Assert.False(m.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.False(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.True(m.Key(PartKey.Down, ChangeSource.Keyboard));
            Assert.Equal(110f, m.Size(0), 3);
            Assert.True(m.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Equal(100f, m.Size(0), 3);
        }

        [Fact]
        public void HomeAndEndTakeTheFirstPanelToItsLeastAndMost()
        {
            SplitModel m = Two().Limit(0, 30, 150).Limit(1, 40);
            m.Key(PartKey.Home, ChangeSource.Keyboard);
            Assert.Equal(30f, m.Size(0), 3);
            Assert.Equal(ChangeReason.ListNavigation, m.LastReason);
            m.Key(PartKey.End, ChangeSource.Keyboard);
            Assert.Equal(150f, m.Size(0), 3);
        }

        [Fact]
        public void EnterCollapsesAndRestoresLikeADoubleClick()
        {
            SplitModel m = Two().Limit(0, 60, float.PositiveInfinity, true);
            Assert.True(m.Key(PartKey.Enter, ChangeSource.Keyboard));
            Assert.True(m.IsCollapsed(0));
            Assert.Equal(ChangeReason.Enter, m.LastReason);
            m.Key(PartKey.Enter, ChangeSource.Keyboard);
            Assert.False(m.IsCollapsed(0));
        }

        [Fact]
        public void TabHandsTheKeysToTheNextHandleAndAKeyOnAHandleMakesItActive()
        {
            SplitModel m = Three();
            Assert.Equal(0, m.ActiveHandle);
            Assert.True(m.Key(PartKey.Tab, ChangeSource.Keyboard));
            Assert.Equal(1, m.ActiveHandle);
            m.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(110f, m.Size(1), 3);
            Assert.True(m.Key(PartKey.Tab, ChangeSource.Keyboard));
            Assert.Equal(0, m.ActiveHandle);
            Assert.True(m.Key(SplitModel.HandleSlot, 1, PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(1, m.ActiveHandle);
        }

        [Fact]
        public void TabWithOneHandleIsLeftToTheHost()
        {
            Assert.False(Two().Key(PartKey.Tab, ChangeSource.Keyboard));
        }

        [Fact]
        public void AnotherKeyIsNotHandled()
        {
            Assert.False(Two().Key(PartKey.Escape, ChangeSource.Keyboard));
        }

        [Fact]
        public void SetSizeSharesWhatThePairHeldAndTheLastPanelUsesItsNeighbour()
        {
            SplitModel m = Three();
            Assert.True(m.SetSize(2, 140, ChangeSource.Agent));
            Assert.Equal(140f, m.Size(2), 3);
            Assert.Equal(60f, m.Size(1), 3);
            Assert.Equal(100f, m.Size(0), 3);
        }

        [Fact]
        public void SetSizeRefusesWhatChangesNothingAndANumberThatIsNone()
        {
            SplitModel m = Two();
            Assert.False(m.SetSize(0, 100, ChangeSource.Agent));
            Assert.False(m.SetSize(0, float.NaN, ChangeSource.Agent));
            Assert.False(m.SetSize(5, 10, ChangeSource.Agent));
        }

        [Fact]
        public void ADragCannotBeginOnAHandleThatIsNotThereOrWhileAnotherIsOpen()
        {
            SplitModel m = Three();
            Assert.False(m.BeginDrag(2));
            Assert.True(m.BeginDrag(1));
            Assert.False(m.BeginDrag(0));
            Assert.Equal(1, m.DraggedHandle);
            m.EndDrag();
            Assert.Equal(-1, m.DraggedHandle);
            Assert.False(m.EndDrag());
            Assert.False(m.DragBy(5));
        }

        [Fact]
        public void KeysAndSetsAreRefusedDuringADrag()
        {
            SplitModel m = Two();
            m.BeginDrag(0);
            Assert.False(m.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.False(m.SetSize(0, 30, ChangeSource.Agent));
            m.EndDrag();
        }

        [Fact]
        public void EveryChangeMovesTheVersionAndRaisesSizesChangedOnce()
        {
            SplitModel m = Two();
            int raised = 0, version = m.Version;
            m.SizesChanged += () => raised++;
            m.BeginDrag(0);
            m.DragBy(10);
            m.DragBy(10); // no change
            m.DragBy(20);
            m.EndDrag();
            Assert.Equal(2, raised);
            Assert.Equal(version + 2, m.Version);
        }

        [Fact]
        public void TheLastSourceAndReasonOfADragArePointerAndDrag()
        {
            SplitModel m = Two();
            Assert.Equal(ChangeSource.Program, m.LastSource);
            Assert.Equal(ChangeReason.Programmatic, m.LastReason);
            m.BeginDrag(0);
            m.DragBy(10);
            m.EndDrag();
            Assert.Equal(ChangeSource.Pointer, m.LastSource);
            Assert.Equal(ChangeReason.Drag, m.LastReason);
        }

        [Fact]
        public void ADraggedHandleIsGrabbedAndAHandleBesideACollapsedPanelIsNotExpanded()
        {
            SplitModel m = Two().Limit(0, 60, float.PositiveInfinity, true);
            Assert.Equal(PartFlags.Expanded, m.Flags(SplitModel.HandleSlot, 0));
            m.BeginDrag(0);
            Assert.Equal(PartFlags.Expanded | PartFlags.Grabbed, m.Flags(SplitModel.HandleSlot, 0));
            m.EndDrag();
            m.ToggleCollapse(0, ChangeSource.Pointer);
            Assert.Equal(PartFlags.None, m.Flags(SplitModel.HandleSlot, 0));
        }

        [Fact]
        public void ADisabledSplitIsDisabledAtTheRootAndItsHandles()
        {
            bool on = false;
            SplitModel m = Two(enabled: () => on);
            Assert.Equal(PartFlags.Disabled, m.Flags(SplitModel.SplitSlot, 0));
            Assert.True((m.Flags(SplitModel.HandleSlot, 0) & PartFlags.Disabled) != 0);
            Assert.False(PartProps.Enabled(m));
        }

        [Fact]
        public void ThePartsVersionMovesWhenAHandleIsGrabbedOrAPanelCollapsesButNotWithEveryDragMove()
        {
            SplitModel m = Two().Limit(0, 60, float.PositiveInfinity, true);
            int v = m.PartsVersion;
            m.BeginDrag(0);
            Assert.True(m.PartsVersion > v);
            v = m.PartsVersion;
            m.DragBy(10);
            m.DragBy(20);
            Assert.Equal(v, m.PartsVersion);
            m.DragBy(-90);
            Assert.True(m.PartsVersion > v);
        }

        [Fact]
        public void ThePartsAreTheSplitItsPanelsAndItsHandlesWithTheirLabels()
        {
            var parts = new List<PartDescription>();
            Three().Describe(parts);
            string[] names = { "split", "panel.0", "panel.1", "panel.2", "handle.0", "handle.1" };
            Assert.Equal(names.Length, parts.Count);
            for (int i = 0; i < names.Length; i++) Assert.Equal(names[i], parts[i].Name);
            Assert.Equal(PartRole.Separator, parts[4].Role);
            Assert.True(parts[4].Focusable);
            Assert.Equal("Panels splitter 1", parts[4].Label);
            Assert.Equal("Panels panel 2", parts[2].Label);
        }

        [Fact]
        public void AHandlesKeysFollowTheAxis()
        {
            var horizontal = new List<PartDescription>();
            var vertical = new List<PartDescription>();
            Two().Describe(horizontal);
            var v = new SplitModel(2, false) { Label = "Rows" };
            v.Describe(vertical);
            Assert.Contains(PartKey.Left, horizontal[3].Keys);
            Assert.DoesNotContain(PartKey.Up, horizontal[3].Keys);
            Assert.Contains(PartKey.Up, vertical[3].Keys);
            Assert.DoesNotContain(PartKey.Left, vertical[3].Keys);
        }

        [Fact]
        public void ADragMoveAllocatesNothing()
        {
            SplitModel m = Three().Limit(0, 30, float.PositiveInfinity, true);
            m.BeginDrag(0);
            float at = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    at += 3;
                    m.DragBy(at % 60 - 20);
                }
            });
            m.EndDrag();
        }

        [Fact]
        public void AKeyAndAFlagReadAllocateNothing()
        {
            SplitModel m = Three();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                m.Key(PartKey.Right, ChangeSource.Keyboard);
                m.Key(PartKey.Left, ChangeSource.Keyboard);
                m.Flags(SplitModel.HandleSlot, 0);
                m.ItemCount(SplitModel.PanelSlot);
                m.LabelOf(SplitModel.HandleSlot, 1);
                m.Size(1);
            });
        }

        [Fact]
        public void ADragThatCollapsesTheSecondPanelRemembersTheSecondPanelsSizeNotTheFirsts()
        {
            SplitModel m = Two().Limit(1, 60, float.PositiveInfinity, true);
            Assert.True(m.SetSize(0, 140, ChangeSource.Agent)); // 140 and 60
            m.BeginDrag(0);
            m.DragBy(40); // the second panel is 20, below half its least of 60
            Assert.True(m.IsCollapsed(1));
            m.EndDrag();
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.False(m.IsCollapsed(1));
            Assert.Equal(140f, m.Size(0), 3);
            Assert.Equal(60f, m.Size(1), 3);
        }

        [Fact]
        public void ADragThatStartsWithTheSecondPanelCollapsedKeepsItsSizeFromBeforeThatCollapse()
        {
            SplitModel m = Two().Limit(1, 60, float.PositiveInfinity, true);
            m.SetSize(0, 140, ChangeSource.Agent);
            m.BeginDrag(0);
            m.DragBy(40);
            m.EndDrag(); // collapsed, from 60
            m.BeginDrag(0);
            m.DragBy(-100); // opens it
            Assert.False(m.IsCollapsed(1));
            m.DragBy(80); // and shuts it again
            Assert.True(m.IsCollapsed(1));
            m.EndDrag();
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.Equal(60f, m.Size(1), 3);
        }

        [Fact]
        public void ADoubleClickOnAHandleOfThreePanelsCollapsesAndRestoresThePairOfThatHandle()
        {
            SplitModel m = Three().Limit(1, 60, float.PositiveInfinity, true);
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.True(m.IsCollapsed(1));
            Assert.Equal(200f, m.Size(0), 3); // the first panel took the room, not the third
            Assert.Equal(0f, m.Size(1), 3);
            Assert.Equal(100f, m.Size(2), 3);
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.Equal(100f, m.Size(0), 3);
            Assert.Equal(100f, m.Size(1), 3);
            Assert.Equal(100f, m.Size(2), 3);
        }

        [Fact]
        public void AMiddlePanelDraggedShutAndOpenedByTheSameHandleRestoresThePair()
        {
            SplitModel m = Three().Limit(1, 60, float.PositiveInfinity, true);
            m.BeginDrag(0);
            m.DragBy(90); // the middle panel is 10
            m.EndDrag();
            Assert.True(m.IsCollapsed(1));
            Assert.Equal(200f, m.Size(0), 3);
            Assert.Equal(100f, m.Size(2), 3);
            Assert.True(m.ToggleCollapse(0, ChangeSource.Pointer));
            Assert.Equal(100f, m.Size(0), 3);
            Assert.Equal(100f, m.Size(1), 3);
            Assert.Equal(100f, m.Size(2), 3);
        }

        [Fact]
        public void TheInitialSizeIsNotAppliedAgainWhenTheExtentGoesToZeroAndComesBack()
        {
            var m = new SplitModel(2, true).Initial(0, 60);
            m.SetExtent(206, 6);
            Assert.Equal(60f, m.Size(0), 3);
            Assert.True(m.SetSize(0, 120, ChangeSource.Agent));
            m.SetExtent(0, 6);
            m.SetExtent(206, 6);
            Assert.Equal(120f, m.Size(0), 3);
        }

        [Fact]
        public void SyncAndAnExtentAllocateNothing()
        {
            SplitModel m = Three().Limit(0, 30, float.PositiveInfinity, true);
            m.SetExtent(412, 6);
            float length = 312;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    m.Sync();
                    m.SetExtent(412, 6); // the same or a new one: the panels clamp again
                    length = length == 312 ? 412 : 312;
                    m.SetExtent(length, 6);
                }
            });
        }
    }
}
