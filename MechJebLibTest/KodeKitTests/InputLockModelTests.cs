/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>A window's click-through lock policy (<see cref="InputLockModel"/>): when the lock is taken and given back.</summary>
    public class InputLockModelTests
    {
        private static InputLockModel Hovered()
        {
            var m = new InputLockModel();
            m.SetHovered(true);
            return m;
        }

        [Fact]
        public void ANewModelHoldsNothingAndAnswersNone()
        {
            var m = new InputLockModel();
            Assert.False(m.Hovered);
            Assert.False(m.Locked);
            Assert.Equal(InputLockReason.None, m.LastReason);
            Assert.Equal(InputLockAction.None, m.Step(true, false));
        }

        [Fact]
        public void ThePointerOverTheWindowTakesTheLock()
        {
            InputLockModel m = Hovered();
            Assert.Equal(InputLockAction.Lock, m.Step(true, false));
            Assert.True(m.Locked);
            Assert.Equal(InputLockReason.PointerOver, m.LastReason);
        }

        [Fact]
        public void AWindowThatHoldsTheLockAnswersNoneEachFrameAfter()
        {
            InputLockModel m = Hovered();
            m.Step(true, false);
            int parts = 0;
            m.PartsChanged += () => parts++;
            int version = m.PartsVersion;
            for (int i = 0; i < 5; i++) Assert.Equal(InputLockAction.None, m.Step(true, false));
            Assert.Equal(0, parts);
            Assert.Equal(version, m.PartsVersion);
        }

        [Fact]
        public void ARightDragThatStartsOverTheWindowDoesNotTakeTheLock()
        {
            InputLockModel m = Hovered();
            Assert.Equal(InputLockAction.None, m.Step(true, true));
            Assert.False(m.Locked);
            Assert.Equal(InputLockAction.Lock, m.Step(true, false));
        }

        [Fact]
        public void TheRightButtonGoingDownKeepsALockAlreadyTaken()
        {
            InputLockModel m = Hovered();
            m.Step(true, false);
            Assert.Equal(InputLockAction.None, m.Step(true, true));
            Assert.True(m.Locked);
        }

        [Fact]
        public void ThePointerLeavingGivesTheLockBack()
        {
            InputLockModel m = Hovered();
            m.Step(true, false);
            m.SetHovered(false);
            Assert.Equal(InputLockAction.Unlock, m.Step(true, false));
            Assert.False(m.Locked);
            Assert.Equal(InputLockReason.PointerLeft, m.LastReason);
        }

        [Fact]
        public void ThePointerLeavingWithTheRightButtonDownStillGivesTheLockBack()
        {
            InputLockModel m = Hovered();
            m.Step(true, false);
            m.SetHovered(false);
            Assert.Equal(InputLockAction.Unlock, m.Step(true, true));
        }

        [Fact]
        public void WhenTheHostOwnsTheLockTheWindowTakesNone()
        {
            InputLockModel m = Hovered();
            Assert.Equal(InputLockAction.None, m.Step(false, false));
            Assert.False(m.Locked);
        }

        [Fact]
        public void WhenTheHostTakesOverALockTheWindowHeldIsGivenBack()
        {
            InputLockModel m = Hovered();
            m.Step(true, false);
            Assert.Equal(InputLockAction.Unlock, m.Step(false, false));
            Assert.False(m.Locked);
            Assert.Equal(InputLockReason.HostOwnsLock, m.LastReason);
            Assert.True(m.Hovered);
        }

        [Fact]
        public void TheRightButtonIsOnlyNeededByAWindowThatCouldTakeTheLock()
        {
            var m = new InputLockModel();
            Assert.False(m.NeedsRightButton(true));
            m.SetHovered(true);
            Assert.True(m.NeedsRightButton(true));
            Assert.False(m.NeedsRightButton(false));
            m.Step(true, false);
            Assert.False(m.NeedsRightButton(true));
        }

        [Fact]
        public void ReleasingAHiddenWindowClearsTheHoverAndGivesTheLockBack()
        {
            InputLockModel m = Hovered();
            m.Step(true, false);
            Assert.Equal(InputLockAction.Unlock, m.Release());
            Assert.False(m.Hovered);
            Assert.False(m.Locked);
            Assert.Equal(InputLockReason.Disabled, m.LastReason);
        }

        [Fact]
        public void ReleasingAWindowThatHoldsNothingOnlyClearsTheHover()
        {
            InputLockModel m = Hovered();
            Assert.Equal(InputLockAction.None, m.Release());
            Assert.False(m.Hovered);
            Assert.Equal(InputLockReason.None, m.LastReason);
        }

        [Fact]
        public void TheLockIsTakenAgainAfterItWasGivenBack()
        {
            InputLockModel m = Hovered();
            m.Step(true, false);
            m.SetHovered(false);
            m.Step(true, false);
            m.SetHovered(true);
            Assert.Equal(InputLockAction.Lock, m.Step(true, false));
        }

        [Fact]
        public void ThePartIsOnWhileTheWindowHoldsTheLockAndTheVersionMovesEachTime()
        {
            InputLockModel m = Hovered();
            m.Label = "Ascent Guidance";
            int parts = 0;
            m.PartsChanged += () => parts++;
            int v0 = m.PartsVersion;
            m.Step(true, false);
            Assert.Equal(1, parts);
            Assert.NotEqual(v0, m.PartsVersion);
            var l = new List<PartDescription>();
            m.Describe(l);
            Assert.Single(l);
            Assert.Equal(PartRole.Status, l[0].Role);
            Assert.True(l[0].Has(PartFlags.On));
            m.SetHovered(false);
            m.Step(true, false);
            Assert.Equal(2, parts);
            l.Clear();
            m.Describe(l);
            Assert.False(l[0].Has(PartFlags.On));
        }

        [Fact]
        public void APartTakesNoPressHoverOrKey()
        {
            var m = new InputLockModel();
            Assert.False(m.Press(0, 0, ChangeSource.Agent));
            Assert.False(m.Hover(0, 0, true, ChangeSource.Agent));
            Assert.False(m.Key(0, 0, PartKey.Enter, ChangeSource.Agent));
        }
    }
}
