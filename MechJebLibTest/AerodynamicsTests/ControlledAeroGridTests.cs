/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Aerodynamics;
using MechJebLib.Primitives;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class ControlledAeroGridTests
    {
        private const double ANGLE_STEP   = 10;
        private const double NEUTRAL_DRAG = 3;

        // between two points of the grids, below Mach 1, where they are linear in the Mach number
        private const double MACH = 0.75;

        private static readonly double[] _machs           = { 0.5, 1, 2, 5 };
        private static readonly double[] _altitudes       = { 0, 40000, 50000, 80000 };
        private static readonly double[] _coarseAltitudes = { 0, 80000 };

        private static readonly V3 _forward = new V3(0, 1, 0);

        // linear along each axis, so a grid must give it back exactly between its points
        private static AeroAreas Linear(double mach, double altitude, double angle) => new AeroAreas
        {
            Force       = new V3(angle, -10 - mach, altitude / 1000),
            PitchMoment = 3 * angle - mach
        };

        private static AeroAreas? LinearPoint(double mach, int altitude, double angle) => Linear(mach, _altitudes[altitude], angle);

        private static AeroAreas? PitchUpPoint(double mach, int altitude, double angle) => new AeroAreas
        {
            Force       = new V3(0, -1, 2),
            PitchMoment = -10 - mach
        };

        private static AeroAreas? PitchDownPoint(double mach, int altitude, double angle) => new AeroAreas
        {
            Force       = new V3(0, -3, -2),
            PitchMoment = 20 + mach
        };

        private static AeroGrid NeutralGrid(AeroGrid.Source source) => new AeroGrid(_machs, _altitudes, ANGLE_STEP, source);

        private static AeroGrid EffectGrid(AeroGrid.Source source) => new AeroGrid(_machs, _coarseAltitudes, ANGLE_STEP, source);

        private static ControlledAeroGrid WithControls() =>
            new ControlledAeroGrid(NeutralGrid(LinearPoint), EffectGrid(PitchUpPoint), EffectGrid(PitchDownPoint));

        // flying forward, with the same neutral drag everywhere and what each full command adds to it
        private static ControlledAeroGrid WithDrag(double dragUp, double dragDown)
        {
            AeroGrid neutral = NeutralGrid((mach, altitude, angle) => new AeroAreas { Force = -NEUTRAL_DRAG * _forward });
            AeroGrid pitchUp = EffectGrid((mach, altitude, angle) => new AeroAreas { Force = -dragUp * _forward });
            AeroGrid pitchDown = EffectGrid((mach, altitude, angle) => new AeroAreas { Force = -dragDown * _forward });
            return new ControlledAeroGrid(neutral, pitchUp, pitchDown);
        }

        private static double Drag(AeroAreas areas) => -V3.Dot(areas.Force, _forward);

        private static void AssertAreas(AeroAreas expected, AeroAreas? actual)
        {
            Assert.NotNull(actual);
            Assert.Equal(expected.Force.x, actual!.Value.Force.x, 9);
            Assert.Equal(expected.Force.y, actual.Value.Force.y, 9);
            Assert.Equal(expected.Force.z, actual.Value.Force.z, 9);
            Assert.Equal(expected.PitchMoment, actual.Value.PitchMoment, 9);
        }

        // Flying along y, a full command adds 1 m² of drag up and 3 m² down: the parabola through them and 0 is 2 c² - c. The lift, along z, and
        // the moment go in proportion.
        [Theory]
        [InlineData(0, 0, 0, 0)]
        [InlineData(1, 1, 2, -10.75)]
        [InlineData(0.5, 0, 1, -5.375)]
        [InlineData(-1, 3, -2, 20.75)]
        [InlineData(-0.5, 1, -1, 10.375)]
        [InlineData(-0.25, 0.375, -0.5, 5.1875)]
        public void ThePitchCommandsDragFollowsAParabolaAndTheRestIsInProportion(double command, double addedDrag, double addedLift,
            double addedMoment)
        {
            AeroAreas expected = Linear(MACH, 20000, 5);
            expected.Force       += new V3(0, -addedDrag, addedLift);
            expected.PitchMoment += addedMoment;
            AssertAreas(expected, WithControls().At(MACH, 20000, 5, command, _forward));
        }

        [Fact]
        public void HalfTheCommandCostsAQuarterOfTheDrag()
        {
            // the same drag, 4 m², at full command either way
            AeroAreas areas = WithDrag(4, 4).At(0.5, 0, 10, 0.5, _forward)!.Value;
            Assert.Equal(NEUTRAL_DRAG + 1, Drag(areas), 9);
        }

        // at an angle of attack, the drag and the lift both lie across the vessel's axes
        [Fact]
        public void TheParabolaIsForTheForceAlongTheFlightOnly()
        {
            var flight = new V3(0, 0.8, 0.6);
            var liftDirection = new V3(0, 0.6, -0.8);
            ControlledAeroGrid grid = WithControls();
            V3 fullUp = grid.At(MACH, 20000, 5, 1, flight)!.Value.Force - Linear(MACH, 20000, 5).Force;
            V3 fullDown = grid.At(MACH, 20000, 5, -1, flight)!.Value.Force - Linear(MACH, 20000, 5).Force;
            V3 halfUp = grid.At(MACH, 20000, 5, 0.5, flight)!.Value.Force - Linear(MACH, 20000, 5).Force;

            double dragOnParabola = 0.375 * V3.Dot(fullUp, flight) - 0.125 * V3.Dot(fullDown, flight);
            Assert.Equal(dragOnParabola, V3.Dot(halfUp, flight), 9);
            Assert.Equal(0.5 * V3.Dot(fullUp, liftDirection), V3.Dot(halfUp, liftDirection), 9);
        }

        [Fact]
        public void ThePitchCommandDoesNothingWithoutControls()
        {
            var grid = new ControlledAeroGrid(NeutralGrid(LinearPoint), null, null);
            Assert.False(grid.HasPitchControls);
            Assert.True(WithControls().HasPitchControls);
            AssertAreas(Linear(MACH, 20000, 5), grid.At(MACH, 20000, 5, 1, _forward));
        }

        [Fact]
        public void WithoutACommandTheEffectsAreNotAsked()
        {
            int asked = 0;

            AeroAreas? Count(double mach, int altitude, double angle)
            {
                asked++;
                return null;
            }

            var grid = new ControlledAeroGrid(NeutralGrid(LinearPoint), EffectGrid(Count), EffectGrid(Count));

            AssertAreas(Linear(MACH, 20000, 5), grid.At(MACH, 20000, 5, 0, _forward));
            AssertAreas(Linear(MACH, 20000, 5), grid.AtNeutral(MACH, 20000, 5));
            Assert.Equal(0, asked);
        }

        [Theory]
        [InlineData(0.5)]
        [InlineData(-0.5)]
        public void WithoutANeutralAnswerThereIsNoneAndTheNextCallAsksAgain(double command)
        {
            bool refuses = true;
            var grid = new ControlledAeroGrid(
                NeutralGrid((mach, altitude, angle) => refuses ? null : LinearPoint(mach, altitude, angle)),
                EffectGrid(PitchUpPoint),
                EffectGrid(PitchDownPoint));

            Assert.Null(grid.AtNeutral(MACH, 20000, 5));
            Assert.Null(grid.At(MACH, 20000, 5, command, _forward));

            refuses = false;
            AssertAreas(Linear(MACH, 20000, 5), grid.AtNeutral(MACH, 20000, 5));
            Assert.NotNull(grid.At(MACH, 20000, 5, command, _forward));
        }

        // the drag at a part command comes from both effects, whichever way the command goes
        [Theory]
        [InlineData(0.5, true)]
        [InlineData(0.5, false)]
        [InlineData(-0.5, true)]
        [InlineData(-0.5, false)]
        public void WithoutOneOfTheEffectsThereIsNoAnswerAndTheNextCallAsksAgain(double command, bool upRefuses)
        {
            bool refuses = true;
            var grid = new ControlledAeroGrid(
                NeutralGrid(LinearPoint),
                EffectGrid((mach, altitude, angle) => refuses && upRefuses ? null : PitchUpPoint(mach, altitude, angle)),
                EffectGrid((mach, altitude, angle) => refuses && !upRefuses ? null : PitchDownPoint(mach, altitude, angle)));

            Assert.Null(grid.At(MACH, 20000, 5, command, _forward));

            refuses = false;
            Assert.NotNull(grid.At(MACH, 20000, 5, command, _forward));
        }
    }
}
