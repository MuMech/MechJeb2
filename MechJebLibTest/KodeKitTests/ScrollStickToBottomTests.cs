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
    /// <summary>A scroll area that sticks to its end (ScrollAreaModel.StickToBottom): opt-in, follows within a threshold, new content, the jump.</summary>
    public class ScrollStickToBottomTests
    {
        // a 200-high viewport on 500 of content, at the end, sticking
        private static ScrollAreaModel Sticking(out List<ValueChange<float>> moves)
        {
            var list = moves = new List<ValueChange<float>>();
            var m = new ScrollAreaModel { StickToBottom = true };
            m.SetExtents(500, 200);
            m.SetOffset(300, ChangeSource.Program);
            // the first layout is answered, so each fact starts from content already shown
            m.ContentGrew();
            m.ValueChanged += list.Add;
            return m;
        }

        // a line is added: the content grows and the view calls ContentGrew once the layout has it
        private static bool Grow(ScrollAreaModel m, float by)
        {
            m.SetExtents(m.ContentExtent + by, m.ViewportExtent);
            return m.ContentGrew();
        }

        [Fact]
        public void ItIsOffByDefaultAndTheAreaStaysWhereItIsWhenContentGrows()
        {
            var m = new ScrollAreaModel();
            m.SetExtents(500, 200);
            m.SetOffset(300, ChangeSource.Program);
            Assert.False(m.StickToBottom);
            Assert.False(m.Following);
            m.SetExtents(600, 200);
            Assert.False(m.ContentGrew());
            Assert.Equal(300, m.Offset);
            Assert.False(m.HasNewContent);
            Assert.Equal(3, m.SlotCount);
            Assert.Equal(0, m.ItemCount(ScrollAreaModel.JumpSlot));
        }

        [Fact]
        public void ItFollowsWhileAtTheEndAndScrollsToTheEndWhenContentGrows()
        {
            ScrollAreaModel m = Sticking(out List<ValueChange<float>> moves);
            Assert.True(m.Following);
            Assert.True(m.AtBottom);
            Assert.True(Grow(m, 20));
            Assert.Equal(320, m.Offset);
            Assert.True(m.AtBottom);
            Assert.Single(moves);
            Assert.Equal(ChangeSource.Program, moves[0].Source);
            Assert.Equal(ChangeReason.Programmatic, moves[0].Reason);
        }

        [Fact]
        public void ItStillFollowsWithinTheThresholdOfTheEnd()
        {
            ScrollAreaModel m = Sticking(out _);
            m.SetOffset(280, ChangeSource.Pointer);
            Assert.False(m.AtBottom);
            Assert.True(m.Following);
            Assert.True(Grow(m, 20));
            Assert.Equal(320, m.Offset);
        }

        [Fact]
        public void AContentClearedAtTheTopFollowsAgainAndTheNextLinesAreFollowed()
        {
            ScrollAreaModel m = Sticking(out _);
            // the player scrolls to the top, and a line comes: not following, new content
            m.SetOffset(0, ChangeSource.Pointer);
            Grow(m, 20);
            Assert.False(m.Following);
            Assert.True(m.HasNewContent);
            // the host clears the log: the offset stays 0, the content fits
            m.SetExtents(0, 200);
            Assert.Equal(0, m.Offset);
            Assert.True(m.Following);
            Assert.False(m.HasNewContent);
            // lines come again until it overflows: the end stays in view
            for (int i = 0; i < 15; i++) Grow(m, 20);
            Assert.True(m.Following);
            Assert.True(m.AtBottom);
            Assert.Equal(100, m.Offset);
        }

        [Fact]
        public void AScrollByThePlayerFurtherFromTheEndThanTheThresholdStopsFollowing()
        {
            ScrollAreaModel m = Sticking(out _);
            m.SetOffset(100, ChangeSource.Pointer, ChangeReason.Wheel);
            Assert.False(m.Following);
            Assert.False(Grow(m, 20));
            Assert.Equal(100, m.Offset);
        }

        [Fact]
        public void TheThresholdIsTwentyFourUnitsByDefaultAndCanBeSet()
        {
            ScrollAreaModel m = Sticking(out _);
            Assert.Equal(24f, m.Threshold);
            m.SetOffset(270, ChangeSource.Pointer);
            Assert.False(m.Following);
            m.Threshold = 40;
            m.SetOffset(265, ChangeSource.Pointer);
            Assert.True(m.Following);
        }

        [Fact]
        public void ContentThatGrewWhileNotFollowingIsNewContentAndAddsTheJumpPart()
        {
            ScrollAreaModel m = Sticking(out _);
            m.JumpLabel = "New lines";
            m.SetOffset(0, ChangeSource.Pointer);
            int version = m.PartsVersion;
            Grow(m, 20);
            Assert.True(m.HasNewContent);
            Assert.Equal(1, m.ItemCount(ScrollAreaModel.JumpSlot));
            Assert.Equal("New lines", m.LabelOf(ScrollAreaModel.JumpSlot, 0));
            Assert.True(m.PartsVersion > version);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Equal("jump", parts[parts.Count - 1].Name);
            Assert.Equal(PartRole.Button, parts[parts.Count - 1].Role);
        }

        [Fact]
        public void NoNewContentWhileFollowingWhateverTheGrowth()
        {
            ScrollAreaModel m = Sticking(out _);
            Grow(m, 20);
            Grow(m, 500);
            Assert.False(m.HasNewContent);
            Assert.True(m.AtBottom);
        }

        [Fact]
        public void ScrollingBackToTheEndByHandClearsTheNewContentAndFollowsAgain()
        {
            ScrollAreaModel m = Sticking(out _);
            m.SetOffset(0, ChangeSource.Pointer);
            Grow(m, 20);
            Assert.True(m.HasNewContent);
            m.SetOffset(m.MaxOffset, ChangeSource.Pointer, ChangeReason.Drag);
            Assert.False(m.HasNewContent);
            Assert.True(m.Following);
            Assert.True(Grow(m, 20));
        }

        [Fact]
        public void ScrollToBottomGoesToTheEndFollowsAndClearsTheNewContent()
        {
            ScrollAreaModel m = Sticking(out List<ValueChange<float>> moves);
            m.SetOffset(0, ChangeSource.Pointer);
            Grow(m, 20);
            moves.Clear();
            Assert.True(m.ScrollToBottom(ChangeSource.Pointer));
            Assert.Equal(m.MaxOffset, m.Offset);
            Assert.True(m.Following);
            Assert.False(m.HasNewContent);
            Assert.Equal(ChangeSource.Pointer, moves[0].Source);
            Assert.Equal(0, m.ItemCount(ScrollAreaModel.JumpSlot));
        }

        [Fact]
        public void ThePressOfTheJumpPartIsScrollToBottomAndNothingWithoutNewContent()
        {
            ScrollAreaModel m = Sticking(out List<ValueChange<float>> moves);
            Assert.False(m.Press(ScrollAreaModel.JumpSlot, 0, ChangeSource.Pointer));
            m.SetOffset(0, ChangeSource.Pointer);
            Grow(m, 20);
            moves.Clear();
            Assert.True(m.Press(ScrollAreaModel.JumpSlot, 0, ChangeSource.Agent));
            Assert.Equal(m.MaxOffset, m.Offset);
            Assert.Equal(ChangeSource.Agent, moves[0].Source);
            Assert.Equal(ChangeReason.ItemPress, moves[0].Reason);
            Assert.False(m.Press(ScrollAreaModel.JumpSlot, 0, ChangeSource.Agent));
        }

        [Fact]
        public void ContentGrewIsAnsweredOncePerGrowth()
        {
            ScrollAreaModel m = Sticking(out List<ValueChange<float>> moves);
            m.SetExtents(540, 200);
            Assert.True(m.ContentGrew());
            Assert.False(m.ContentGrew());
            Assert.Single(moves);
        }

        [Fact]
        public void ContentThatDidNotGrowMovesNothingEvenNearTheEnd()
        {
            ScrollAreaModel m = Sticking(out _);
            m.SetOffset(285, ChangeSource.Pointer);
            m.SetExtents(500, 200);
            Assert.False(m.ContentGrew());
            Assert.Equal(285, m.Offset);
        }

        [Fact]
        public void AViewsReadOfTheUnchangedPositionBetweenTheGrowthAndTheFollowDoesNotDropFollowing()
        {
            // ScrollAreaView.Read: SetExtents (the layout's new size), then SetOffset with what the ScrollRect has (still the old
            // position, a Program read), then ContentGrew
            ScrollAreaModel m = Sticking(out var moves);
            m.SetExtents(m.ContentExtent + 100, m.ViewportExtent);
            Assert.False(m.SetOffset(m.Offset, ChangeSource.Program, ChangeReason.Programmatic));
            Assert.True(m.Following);
            Assert.True(m.ContentGrew());
            Assert.Equal(400, m.Offset);
            Assert.True(m.Following);
            Assert.False(m.HasNewContent);
            Assert.Single(moves);
        }

        [Fact]
        public void ABigGrowthInOneFrameStillFollows()
        {
            ScrollAreaModel m = Sticking(out _);
            Assert.True(Grow(m, 4000));
            Assert.Equal(4300, m.Offset);
            Assert.True(m.Following);
        }

        [Fact]
        public void AContentThatDoesNotYetOverflowFollowsFromTheFirstLineThatDoes()
        {
            var m = new ScrollAreaModel { StickToBottom = true };
            m.SetExtents(100, 200);
            Assert.True(m.Following);
            Assert.False(Grow(m, 50));
            Assert.True(Grow(m, 120));
            Assert.Equal(70, m.Offset);
        }

        [Fact]
        public void AProgramsMoveAwayFromTheEndAlsoStopsFollowing()
        {
            ScrollAreaModel m = Sticking(out _);
            m.SetOffset(0, ChangeSource.Program);
            Assert.False(m.Following);
        }

        [Fact]
        public void TurningTheOptionOnReadsWhereTheAreaIsAndOffClearsTheNewContent()
        {
            var m = new ScrollAreaModel();
            m.SetExtents(500, 200);
            m.SetOffset(0, ChangeSource.Program);
            m.StickToBottom = true;
            Assert.False(m.Following);
            m.SetExtents(600, 200);
            Assert.True(m.HasNewContent);
            m.StickToBottom = false;
            Assert.False(m.HasNewContent);
            Assert.False(m.Following);
        }

        [Fact]
        public void TheCommandsAskTheViewToReadFirstAsTheOthersDo()
        {
            ScrollAreaModel m = Sticking(out _);
            int reads = 0;
            m.Reading += () => reads++;
            m.ScrollToBottom(ChangeSource.Pointer);
            Assert.Equal(1, reads);
        }

        [Fact]
        public void FollowingAndGrowingAllocateNothing()
        {
            // no subscriber: a change's record is the subscriber's, not the model's
            var m = new ScrollAreaModel { StickToBottom = true };
            m.SetExtents(500, 200);
            m.ContentGrew();
            float h = 500;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++)
                {
                    h += 20;
                    m.SetExtents(h, 200);
                    m.ContentGrew();
                    bool unused = m.Following || m.AtBottom || m.HasNewContent;
                }
            });
        }
    }
}
