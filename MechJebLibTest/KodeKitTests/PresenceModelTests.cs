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
    /// <summary>The timing of an object that comes and goes (PresenceModel): phases, the ease, a turn round half way, animations off.</summary>
    public class PresenceModelTests
    {
        private static PresenceModel Animated(float duration = 1f) => new PresenceModel { Animations = true, Duration = duration };

        private static PresencePhase[] Phases(PresenceModel m, params double[] times)
        {
            var seen = new List<PresencePhase>();
            foreach (double t in times)
            {
                m.Tick(t);
                seen.Add(m.Phase);
            }
            return seen.ToArray();
        }

        [Fact]
        public void ItStartsHiddenAndNotPresent()
        {
            var m = new PresenceModel();
            Assert.Equal(PresencePhase.Hidden, m.Phase);
            Assert.False(m.Present);
            Assert.False(m.Shown);
            Assert.Equal(0f, m.Progress);
        }

        [Fact]
        public void AnimationsAreOffByDefaultSoShowAndHideJump()
        {
            var m = new PresenceModel();
            Assert.False(m.Animations);
            Assert.True(m.Show(0));
            Assert.Equal(PresencePhase.Shown, m.Phase);
            Assert.Equal(1f, m.Progress);
            Assert.True(m.Hide(0));
            Assert.Equal(PresencePhase.Hidden, m.Phase);
            Assert.False(m.Present);
            Assert.Equal(0f, m.Progress);
        }

        [Fact]
        public void WithAnimationsOffNoPhaseTicksAndTickDoesNothing()
        {
            var m = new PresenceModel();
            m.Show(0);
            Assert.False(m.Animating);
            Assert.False(m.Tick(5));
        }

        [Fact]
        public void ShowEntersThenTheTimeMakesItShown()
        {
            PresenceModel m = Animated();
            Assert.True(m.Show(10));
            Assert.Equal(PresencePhase.Entering, m.Phase);
            Assert.True(m.Present);
            Assert.True(m.Animating);
            Assert.Equal(new[] { PresencePhase.Entering, PresencePhase.Entering, PresencePhase.Shown }, Phases(m, 10.25, 10.75, 11));
            Assert.Equal(1f, m.Progress);
            Assert.False(m.Animating);
        }

        [Fact]
        public void HideExitsAndItIsPresentUntilTheExitEnds()
        {
            PresenceModel m = Animated();
            m.Show(0);
            m.Tick(2);
            Assert.True(m.Hide(5));
            Assert.Equal(PresencePhase.Exiting, m.Phase);
            m.Tick(5.5);
            Assert.True(m.Present);
            Assert.False(m.Shown);
            m.Tick(6);
            Assert.Equal(PresencePhase.Hidden, m.Phase);
            Assert.False(m.Present);
            Assert.Equal(0f, m.Progress);
        }

        [Fact]
        public void TheProgressIsEasedAndRisesMonotonicallyFromZeroToOne()
        {
            PresenceModel m = Animated();
            m.Show(0);
            float last = 0;
            for (int i = 1; i <= 9; i++)
            {
                m.Tick(i / 10.0);
                Assert.True(m.Progress > last, "at " + i);
                last = m.Progress;
            }
            PresenceModel half = Animated();
            half.Show(0);
            half.Tick(0.5);
            Assert.Equal(0.5f, half.Progress, 3);
            PresenceModel start = Animated();
            start.Show(0);
            start.Tick(0.25);
            // a smooth step: slower than a line at the start
            Assert.True(start.Progress < 0.25f);
        }

        [Fact]
        public void TheDurationScalesTheTime()
        {
            PresenceModel m = Animated(2f);
            m.Show(0);
            m.Tick(1);
            Assert.Equal(0.5f, m.Progress, 3);
            Assert.Equal(PresencePhase.Entering, m.Phase);
            m.Tick(2);
            Assert.Equal(PresencePhase.Shown, m.Phase);
        }

        [Fact]
        public void AHideHalfWayTurnsRoundFromWhereItIsAndTakesOnlyTheWayBack()
        {
            PresenceModel m = Animated();
            m.Show(0);
            m.Tick(0.25);
            Assert.True(m.Hide(0.25));
            Assert.Equal(PresencePhase.Exiting, m.Phase);
            m.Tick(0.4);
            Assert.True(m.Progress < Ease(0.25));
            Assert.Equal(PresencePhase.Exiting, m.Phase);
            // a quarter of the way in takes a quarter of the duration to go back out
            m.Tick(0.5);
            Assert.Equal(PresencePhase.Hidden, m.Phase);
        }

        [Fact]
        public void AShowHalfWayThroughAnExitTurnsRoundToo()
        {
            PresenceModel m = Animated();
            m.Show(0);
            m.Tick(1);
            m.Hide(10);
            m.Tick(10.5);
            Assert.True(m.Show(10.5));
            Assert.Equal(PresencePhase.Entering, m.Phase);
            m.Tick(10.75);
            Assert.True(m.Progress > 0.5f);
            m.Tick(11);
            Assert.Equal(PresencePhase.Shown, m.Phase);
        }

        [Fact]
        public void ATurnRoundUsesTheTimeItIsAskedAtNotTheLastTick()
        {
            PresenceModel m = Animated();
            m.Show(0);
            m.Hide(0.5);
            m.Tick(0.5);
            Assert.True(m.Progress > 0.4f && m.Progress < 0.6f);
        }

        [Fact]
        public void ShowWhenShownOrComingAndHideWhenHiddenOrGoingDoNothing()
        {
            PresenceModel m = Animated();
            Assert.False(m.Hide(0));
            Assert.True(m.Show(0));
            Assert.False(m.Show(0.1));
            m.Tick(2);
            Assert.False(m.Show(3));
            Assert.True(m.Hide(3));
            Assert.False(m.Hide(3.1));
        }

        [Fact]
        public void TurningAnimationsOffFinishesAPhaseAtOnce()
        {
            PresenceModel m = Animated();
            m.Show(0);
            m.Animations = false;
            Assert.Equal(PresencePhase.Shown, m.Phase);
            Assert.Equal(1f, m.Progress);
            m.Animations = true;
            m.Hide(1);
            m.Animations = false;
            Assert.Equal(PresencePhase.Hidden, m.Phase);
            Assert.False(m.Present);
        }

        [Fact]
        public void ChangedFiresForAPhaseAndForTheProgressAndNotForATickThatChangesNothing()
        {
            PresenceModel m = Animated();
            int n = 0;
            m.Changed += () => n++;
            m.Show(0);
            Assert.Equal(1, n);
            m.Tick(0.5);
            Assert.Equal(2, n);
            m.Tick(0.5);
            Assert.Equal(2, n);
            m.Tick(1);
            Assert.Equal(3, n);
            m.Tick(2);
            Assert.Equal(3, n);
        }

        [Fact]
        public void ATimeBeforeTheStartIsTheStart()
        {
            PresenceModel m = Animated();
            m.Show(10);
            m.Tick(5);
            Assert.Equal(0f, m.Progress);
            Assert.Equal(PresencePhase.Entering, m.Phase);
        }

        [Fact]
        public void TheDurationIsAtLeastAHundredthOfASecond()
        {
            var m = new PresenceModel { Duration = 0 };
            Assert.Equal(0.01f, m.Duration);
        }

        [Fact]
        public void TickAllocatesNothingWhileAPhaseRunsAndWhileNone()
        {
            PresenceModel m = Animated(100f);
            double t = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) m.Tick(t += 0.01);
            });
            m.Show(0);
            m.Tick(1);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) m.Tick(t += 0.01);
            });
        }

        [Fact]
        public void ItIsAHelperNotAWidget()
        {
            Assert.NotNull(System.Attribute.GetCustomAttribute(typeof(PresenceModel), typeof(NotAWidgetAttribute)));
        }

        private static double Ease(double t) => PresenceModel.Ease(t);
    }
}
