/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Threading;
using MechJebLib.Functions;
using MechJebLib.HoverslamSimulation;
using MechJebLib.Primitives;
using MechJebLib.TwoBody;
using Xunit;

namespace MechJebLibTest
{
    public class HoverslamTests
    {
        [Fact]
        private void VerticalDropApolloMoon15Km()
        {
            double mu = 4.9028e12;
            double rbody = 1737400;
            double t0 = 0;
            var r0 = new V3(rbody + 15000, 0, 0);
            V3 w = 2.6617e-6 * V3.northpole;
            var v0 = V3.Cross(w, r0);

            var manager = new HoverslamSimulation.HoverslamSimulationManager();
            var hoverslam = new HoverslamSimulation();

            manager.AddStage(15095, 15095 - 8200, 45040, 311, 0, 0)
               .Initial(r0, v0, t0, mu, w)
               .TargetConditions(rbody, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(rbody, 1e-8);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf), 1e-8);
            (hoverslam.IgnitionUT - t0).ShouldEqual(94.755557526153552, 1e-8);
            hoverslam.Dv.ShouldEqual(313.25595938006933, 1e-8);
        }

        [Fact]
        private void MunLander()
        {
            var r0 = new V3(277180.537135037, 68093.9480158941, -0.0292773955469599);
            var v0 = new V3(-89.2646837517975, 208.578761949662, -0.000384582381211831);
            double t0 = 103226.904130211;
            double mu = 65138397520.7807;
            var w = new V3(0, 0, 4.52078533000628E-05);
            double height = 203258.308103023;

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, 0)
               .AddStage(2223.31037385158, 870.000015944242, 78784.6518490292, 246.202054544791, 0, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            (hoverslam.IgnitionUT - t0).ShouldEqual(430.07250464949175, 1e-5);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf), 1e-8);
            hoverslam.Dv.ShouldEqual(487.37958512603763, 1e-5);

            AssertionExtensions.ShouldNotAllocate(() =>
            {
                manager.Reset()
                   .Initial(r0, v0, t0, mu, w)
                   .TargetConditions(height, 0)
                   .AddStage(2223.31037385158, 870.000015944242, 78784.6518490292, 246.202054544791, 0, 0)
                   .Reconfigure(hoverslam);

                hoverslam.Run();

                hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
                (hoverslam.IgnitionUT - t0).ShouldEqual(430.07250464949175, 1e-5);
                hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf), 1e-8);
                hoverslam.Dv.ShouldEqual(487.37958512603763, 1e-5);
            });
        }

        [Fact]
        private void MunLanderHyperbolic()
        {
            var r0 = new V3(-2118481.777241, -1066356.47144701, -4.04795492273187E-07);
            var v0 = new V3(255.065239081993, 74.1893623591615, 8.88384130349409E-11);
            double t0 = 103527.484130273;
            double mu = 65138397520.7807;
            var w = new V3(0, 0, 4.52078533000628E-05);
            double height = 203258.308103023;

            var manager = new HoverslamSimulation.HoverslamSimulationManager();
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, 0)
               .AddStage(2207.15807097463, 870.000015944242, 11817.6925209644, 246.201945036659, 0, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            (hoverslam.IgnitionUT - t0).ShouldEqual(6295.6858380440681, 1e-5);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf), 1e-6);
            hoverslam.Dv.ShouldEqual(887.5077419925741, 1e-3);
        }

        [Fact]
        private void MunLanderTwoStage()
        {
            var r0 = new V3(276714.567061612, 53069.6146485938, 0.00770833757526462);
            var v0 = new V3(-116.600502880196, 177.393895536045, 7.72615181983542E-05);
            double t0 = 104033.944130376;
            double mu = 65138397520.7807;
            var w = new V3(0, 0, 4.52078533000628E-05);
            double height = 203079.078627833;
            double descentSpeed = 111.496373594304;

            var manager = new HoverslamSimulation.HoverslamSimulationManager();
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, descentSpeed)
               .AddStage(1631.71526258703, 1478.0574232488, 64000.011946753, 290.00005572948, 2, 2)
               .AddStage(1041.14351191796, 733.827833241511, 64000.0112782489, 290.000052700321, 0, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            (hoverslam.IgnitionUT - t0).ShouldEqual(352.36724527248589, 1e-4);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf) - descentSpeed * hoverslam.Rf.normalized, 1e-6);
            hoverslam.Dv.ShouldEqual(384.35183735858374, 1e-5);
        }

        // the path of the reported trajectory runs from the start to the end of the burn, in time order, with no jump
        [Fact]
        private void MunLanderTwoStagePath()
        {
            var r0 = new V3(276714.567061612, 53069.6146485938, 0.00770833757526462);
            var v0 = new V3(-116.600502880196, 177.393895536045, 7.72615181983542E-05);
            double t0 = 104033.944130376;
            double mu = 65138397520.7807;
            var w = new V3(0, 0, 4.52078533000628E-05);
            double height = 203079.078627833;
            double descentSpeed = 111.496373594304;

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, descentSpeed)
               .AddStage(1631.71526258703, 1478.0574232488, 64000.011946753, 290.00005572948, 2, 2)
               .AddStage(1041.14351191796, 733.827833241511, 64000.0112782489, 290.000052700321, 0, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            int n = hoverslam.PathR.Count;
            Assert.True(n > 60, $"{n} points");
            Assert.Equal(n, hoverslam.PathUT.Count);

            hoverslam.PathR[0].ShouldEqual(r0, 1e-9);
            hoverslam.PathUT[0].ShouldEqual(t0, 1e-12);
            hoverslam.PathR[n - 1].ShouldEqual(hoverslam.Rf, 1e-9);
            hoverslam.PathUT[n - 1].ShouldEqual(hoverslam.LandingUT, 1e-12);

            // no step longer than the fastest speed on the way could cover between the two points' times, with some slack
            double vmax = Math.Max(v0.magnitude, Math.Sqrt(v0.sqrMagnitude + 2 * mu * (1 / height - 1 / r0.magnitude)));
            for (int i = 1; i < n; i++)
            {
                double dt = hoverslam.PathUT[i] - hoverslam.PathUT[i - 1];
                Assert.True(dt >= 0, $"time goes back at {i}");
                Assert.True((hoverslam.PathR[i] - hoverslam.PathR[i - 1]).magnitude <= 1.01 * vmax * dt + 1e-6, $"jump at {i}");
            }
        }

        [Fact]
        private void MunLanderTwoStageWithCoast()
        {
            var r0 = new V3(277354.901930395, 52073.8040485903, 0.00727448590091598);
            var v0 = new V3(-112.093343687681, 178.249208847387, 7.73831475858213E-05);
            double t0 = 104028.344130375;
            double mu = 65138397520.7807;
            var w = new V3(0, 0, 4.52078533000628E-05);
            double height = 203079.452561372;
            double descentSpeed = 111.503169115681;

            var manager = new HoverslamSimulation.HoverslamSimulationManager();
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, descentSpeed)
               .AddStage(1631.71526258703, 1478.0574232488, 64000.0164757482, 290.000076251489, 2, 2)
               .AddCoast(1041.14351191796, 1041.14351191796, 0.5625, 0, 0)
               .AddStage(1041.14351191796, 733.827833241511, 64000.0092904123, 290.000043692936, 0, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            (hoverslam.IgnitionUT - t0).ShouldEqual(357.69288233217958, 1e-5);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf) - descentSpeed * hoverslam.Rf.normalized, 1e-6);
            hoverslam.Dv.ShouldEqual(384.68994637708414, 1e-4);
        }

        // just after liftoff (RSS Earth, TWR 1.5 booster under a TWR 0.8 upper stage) rising at 2.4 m/s with the
        // apoapsis 17 m above the target.  the ignition-at-apoapsis end of the bracket starts the burn at the steering
        // singularity, which used to stall the integrator and silently stage into the upper stage.
        [Fact]
        private void EarthJustAfterLiftoff()
        {
            var r0 = new V3(3389860.0273185601, -4449010.3867283156, 3050620.4984540241);
            var v0 = new V3(325.72327517256559, 245.49004963244238, 1.1570437177537884);
            double t0 = 672013.328102888;
            double mu = 398600435436096;
            var w = new V3(0, 0, 7.2921151467069236E-05);
            double height = 6371100;

            var manager = new HoverslamSimulation.HoverslamSimulationManager();
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, 0)
               .AddStage(554824.110033946, 146637.331161474, 8227080.50761488, 311.002968391946, 3, 3)
               .AddCoast(120917.292904309, 120917.292904309, 0.5625, 1, 1)
               .AddStage(120917.292904309, 14247.8429972215, 934119.950817851, 348.000880643115, 1, 1)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            (hoverslam.IgnitionUT - t0).ShouldEqual(1.3423393998527899, 1e-5);
            (hoverslam.LandingUT - t0).ShouldEqual(3.4388401878532022, 1e-5);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf), 1e-8);
            hoverslam.Dv.ShouldEqual(31.246996798903844, 1e-5);
        }

        // a direct impact from outside the sphere of influence follows a hyperbola, which the simulation plans as it plans an ellipse
        [Fact]
        private void HyperbolicImpactMoon()
        {
            double mu = 4.9028e12;
            double rbody = 1737400;
            double t0 = 0;
            var r0 = new V3(rbody + 200000, 0, 0);
            V3 w = 2.6617e-6 * V3.northpole;
            var v0 = new V3(-2500, 300, 0);

            Astro.EccFromStateVectors(mu, r0, v0).ShouldBeGreaterThan(1);

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.AddStage(15095, 3095, 450400, 311, 0, 0)
               .Initial(r0, v0, t0, mu, w)
               .TargetConditions(rbody, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(rbody, 1e-6);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf), 1e-6);
            hoverslam.IgnitionUT.ShouldBeGreaterThan(t0);
            hoverslam.LandingUT.ShouldBeGreaterThan(hoverslam.IgnitionUT);
        }

        // Kerbal X's last stage during its circularization burn on Kerbin at 3.2x scale: 145 km up, 3,640 m/s, a 67.9 m/s final
        // descent.  The root solve probes ignition times whose burns reach the target velocity well above the ground, where the
        // steering against the velocity error flips direction from one step to the next.  The burn has to end there instead of
        // the integrator running out of RHS evaluations, at every thrust.
        [Theory]
        [InlineData(1.0)]
        [InlineData(2.0)]
        [InlineData(4.0)]
        private void KerbinCircularizationBurn(double thrustScale)
        {
            var r0 = new V3(69551.341128464323, 2063946.3488512621, -3331.5916838324542);
            var v0 = new V3(-3636.4884221251632, 127.9998718873436, 0.9007171150732709);
            double t0 = 4832.68000001265;
            double mu = 36163584000000.1;
            var w = new V3(0, 0, 0.0001943071088145276);
            double height = 1917604.26105962;
            double descentSpeed = 67.8845000234014;

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, descentSpeed)
               .AddStage(13272.5352332957, 7244.987074194, 249999.998417907 * thrustScale, 350.000018530989, 2, 2)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf) - descentSpeed * hoverslam.Rf.normalized, 1e-6);
            hoverslam.IgnitionUT.ShouldBeGreaterThan(t0);
            hoverslam.LandingUT.ShouldBeGreaterThan(hoverslam.IgnitionUT);
        }

        // A Falcon 9 just before BECO (RSS Earth, 67°), from a debug log: 4 t of propellant left in the booster, under a TWR 0.8
        // upper stage.  Igniting at the apoapsis, 109 s out, ends 113 km below the target, so the upper stage has to ignite on the
        // way up, 1.5 s out.  The search used to start at the apoapsis and failed to bracket a root every cycle.
        [Fact]
        private void FalconNineAtBecoIgnitesBeforeApoapsis()
        {
            var r0 = new V3(-3626469.7902521691, -4247393.9215891249, 3182016.5085892561);
            var v0 = new V3(1524.5812960131307, -613.63036735859805, 2714.6154341399078);
            double t0 = 739430.044230688;
            double mu = 398600435436096;
            var w = new V3(0, 0, 7.2921151467069236E-05);
            double height = 6371100;
            double descentSpeed = 22.4714577042764;

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, w)
               .TargetConditions(height, descentSpeed)
               .AddStage(149797.409051593, 145657.464645449, 8227079.9788932, 311.14825559866, 3, 3)
               .AddCoast(120917.05657943, 120917.05657943, 0.5625, 1, 1)
               .AddStage(120917.05657943, 14247.8616646372, 934120.190221791, 348.000704095542, 1, 1)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf) - descentSpeed * hoverslam.Rf.normalized, 1e-6);
            (hoverslam.IgnitionUT - t0).ShouldBeLessThan(Astro.TimeToNextApoapsis(mu, r0, v0));
            (hoverslam.IgnitionUT - t0).ShouldEqual(1.5490269472356886, 1e-5);
            (hoverslam.LandingUT - t0).ShouldEqual(305.60734391061123, 1e-5);
            hoverslam.Dv.ShouldEqual(4012.0582078650391, 1e-5);
        }

        // The same Falcon 9 earlier, with 28 t of propellant left in the booster: even igniting now, the burn ends 22 km below
        // the target, and 142 km below once the vessel has coasted 120 s on, past its apoapsis.  No ignition lands, so the
        // simulation says to ignite now instead of failing to bracket a root.
        [Theory]
        [InlineData(0)]
        [InlineData(120)]
        private void FalconNineTooLateIgnitesNow(double dt)
        {
            var r0 = new V3(-3639409.4584768461, -4242004.0932683712, 3159206.6426269831);
            var v0 = new V3(1335.7765860868881, -577.41995037047252, 2329.7213166105125);
            double t0 = 739420.984230679;
            double mu = 398600435436096;
            var w = new V3(0, 0, 7.2921151467069236E-05);
            double height = 6371100;
            double descentSpeed = 22.4714577042764;

            (V3 r1, V3 v1) = Shepperd.Solve(mu, dt, r0, v0);

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r1, v1, t0 + dt, mu, w)
               .TargetConditions(height, descentSpeed)
               .AddStage(174179.643063018, 145716.371847787, 8227079.9788932, 311.021564364408, 3, 3)
               .AddCoast(120917.0769579, 120917.0769579, 0.5625, 1, 1)
               .AddStage(120917.0769579, 14247.853031072, 934120.190221791, 348.000704095372, 1, 1)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.IgnitionUT.ShouldEqual(t0 + dt, 0);
            hoverslam.Rf.magnitude.ShouldBeLessThan(height);
            hoverslam.LandingUT.ShouldBeGreaterThan(hoverslam.IgnitionUT);
        }

        // The same Falcon 9 earlier still, with 132 t of propellant left in the booster, ignites 115 s out, after its apoapsis.
        // Coasted on past that, the simulation finds the same ignition, in the past (a negative countdown), also once the coast
        // has taken the vessel below the target height, where the next time of the target radius is on the far side of the
        // planet.
        [Theory]
        [InlineData(0)]
        [InlineData(130)]
        [InlineData(141)]
        private void FalconNineCoastingKeepsTheIgnition(double dt)
        {
            var r0 = new V3(-3678793.8653503247, -4221718.8548339587, 3093357.0492668888);
            var v0 = new V3(745.36602320589793, -492.03551242704145, 1186.4584312884731);
            double t0 = 739382.411525309;
            double mu = 398600435436096;
            var w = new V3(0, 0, 7.2921151467069236E-05);
            double height = 6371100;
            double descentSpeed = 60.2357999705925;

            (V3 r1, V3 v1) = Shepperd.Solve(mu, dt, r0, v0);

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r1, v1, t0 + dt, mu, w)
               .TargetConditions(height, descentSpeed)
               .AddStage(278275.169509146, 145967.901189525, 8227079.9788932, 311.004566271706, 3, 3)
               .AddCoast(120917.159558271, 120917.159558271, 0.5625, 1, 1)
               .AddStage(120917.159558271, 14247.8429972215, 934120.190221791, 348.000785527152, 1, 1)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            hoverslam.Vf.ShouldEqual(V3.Cross(w, hoverslam.Rf) - descentSpeed * hoverslam.Rf.normalized, 1e-6);
            (hoverslam.IgnitionUT - t0).ShouldEqual(115.18867923936341, 1e-6);
            (hoverslam.LandingUT - t0).ShouldEqual(156.42870721442159, 1e-6);
        }

        // A lander over a small body that doesn't rotate, on a steep trajectory.  Igniting only at the target radius is far too
        // late: the burn falls on toward the body's centre, with more velocity error than burning nearly all of the stage's mass
        // could null.  That end of the search has to come out below the target, not as a NaN.
        [Fact]
        private void IgnitionFarTooLateStillBracketsTheLanding()
        {
            var r0 = new V3(97550.68467889163, 10267.520356879246, 15326.521521653736);
            var v0 = new V3(121.60925059906428, 60.447476676160136, 50.035758332511207);
            double t0 = 1000;
            double mu = 1765800000;
            double height = 60109.276278870777;
            double descentSpeed = 16.660430512217747;

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            manager.Initial(r0, v0, t0, mu, V3.zero)
               .TargetConditions(height, descentSpeed)
               .AddStage(4395.5184625373913, 925.54944657890246, 6507.5538937004339, 362.53235559562796, 0, 0)
               .Reconfigure(hoverslam);

            hoverslam.Run();

            hoverslam.Rf.magnitude.ShouldEqual(height, 1e-6);
            hoverslam.Vf.ShouldEqual(-descentSpeed * hoverslam.Rf.normalized, 1e-6);
            hoverslam.IgnitionUT.ShouldBeGreaterThan(t0);
            hoverslam.LandingUT.ShouldBeGreaterThan(hoverslam.IgnitionUT);
        }

        // a body of Kerbin's size at 3.2 times the scale, and a 6 t lander over it
        private const double GRAVITY = 9.81;
        private const double AIR_BODY_RADIUS = 1920000;
        private const double AIR_BODY_MU = GRAVITY * AIR_BODY_RADIUS * AIR_BODY_RADIUS;
        private const double AIR_DEPTH = 98000;
        private const double SEA_LEVEL_DENSITY = 1.225;
        private const double SEA_LEVEL_PRESSURE = 101.325;
        private const double AIR_TARGET_ALTITUDE = 100;
        private const double LANDER_MASS = 6000;
        private const double LANDER_DRY_MASS = 2000;
        private const double LANDER_THRUST = 215000;
        private const double LANDER_ISP = 320;

        private static readonly V3 _airBodyRotation = 2 * Math.PI / 86400 * V3.northpole;

        private static readonly HoverslamAtmosphere _thinningAir = new HoverslamAtmosphere(AIR_BODY_RADIUS, AIR_DEPTH, 257, altitude =>
        {
            double share = Math.Exp(-altitude / 10000);
            return (SEA_LEVEL_DENSITY * share, SEA_LEVEL_PRESSURE * share, 300);
        });

        private static readonly HoverslamAtmosphere _evenAir =
            new HoverslamAtmosphere(AIR_BODY_RADIUS, AIR_DEPTH, 257, _ => (SEA_LEVEL_DENSITY, SEA_LEVEL_PRESSURE, 300));

        private static HoverslamAerodynamics Lander(HoverslamAtmosphere air, double dragArea, double groundThrustRatio)
        {
            double[] machs = { 0.1, 0.8, 1.1, 2, 25 };
            double[] bodyAreas = { 0, 0, 0, 0, 0 };
            double[] surfaceAreas = { dragArea, dragArea, 4 * dragArea, 2 * dragArea, 1.5 * dragArea };
            return new HoverslamAerodynamics(air, machs, bodyAreas, surfaceAreas, _ => 1, SEA_LEVEL_PRESSURE, groundThrustRatio);
        }

        // the drag area that gives the lander this terminal speed at sea level, below Mach 0.8
        private static double DragAreaForTerminalSpeed(double terminalSpeed) =>
            2 * LANDER_MASS * GRAVITY / (SEA_LEVEL_DENSITY * terminalSpeed * terminalSpeed);

        /// <param name="lander">Its drag and thrust</param>
        /// <param name="altitude">Where it starts, over sea level</param>
        /// <param name="fall">Its speed downwards there</param>
        /// <param name="sideways">Its speed sideways there, over the ground</param>
        /// <param name="finalSpeed">The final descent speed</param>
        /// <param name="vacuumThrust">Its engines' thrust in vacuum</param>
        private static HoverslamSimulation LandInAir(HoverslamAerodynamics lander, double altitude, double fall, double sideways,
            double finalSpeed, double vacuumThrust = LANDER_THRUST)
        {
            var r0 = new V3(AIR_BODY_RADIUS + altitude, 0, 0);
            V3 v0 = V3.Cross(_airBodyRotation, r0) + new V3(-fall, sideways, 0);

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();
            manager.Initial(r0, v0, 0, AIR_BODY_MU, _airBodyRotation)
               .TargetConditions(AIR_BODY_RADIUS + AIR_TARGET_ALTITUDE, finalSpeed)
               .AddStage(LANDER_MASS, LANDER_DRY_MASS, vacuumThrust, LANDER_ISP, 0, 0, new Lazy<HoverslamAerodynamics>(() => lander))
               .Reconfigure(hoverslam);
            hoverslam.Run();
            return hoverslam;
        }

        private static void ShouldLand(HoverslamSimulation hoverslam, double finalSpeed)
        {
            hoverslam.TooLate.ShouldBeFalse();
            hoverslam.Rf.magnitude.ShouldEqual(AIR_BODY_RADIUS + AIR_TARGET_ALTITUDE, 1e-6);
            hoverslam.Vf.ShouldEqual(V3.Cross(_airBodyRotation, hoverslam.Rf) - finalSpeed * hoverslam.Rf.normalized, 1e-5);
        }

        // the air alone slows it below the final descent speed: no burn, and the "ignition" is the arrival, tail first
        private static void ShouldArriveWithoutABurn(HoverslamSimulation hoverslam)
        {
            hoverslam.TooLate.ShouldBeFalse();
            hoverslam.Rf.magnitude.ShouldEqual(AIR_BODY_RADIUS + AIR_TARGET_ALTITUDE, 1e-6);
            hoverslam.LandingUT.ShouldEqual(hoverslam.IgnitionUT, 1e-6);
            hoverslam.Dv.ShouldEqual(0, 1e-6);
            V3.Dot(hoverslam.IgnitionAttitude, hoverslam.Rf.normalized).ShouldBeGreaterThan(0.99);
        }

        private static int LastPointBeforeIgnition(HoverslamSimulation hoverslam) =>
            hoverslam.PathUT.FindLastIndex(t => t <= hoverslam.IgnitionUT);

        private static double FallSpeedAt(HoverslamSimulation hoverslam, int i) =>
            (hoverslam.PathR[i - 1].magnitude - hoverslam.PathR[i].magnitude) / (hoverslam.PathUT[i] - hoverslam.PathUT[i - 1]);

        [Fact]
        private void DragFollowsTheMachNumberAndTheBodiesFactor()
        {
            const double SPEED = 450; // Mach 1.5
            var lander = new HoverslamAerodynamics(_evenAir, new[] { 1.0, 2.0 }, new[] { 2.0, 4.0 }, new[] { 10.0, 20.0 },
                densityTimesSpeed => densityTimesSpeed / 1000, SEA_LEVEL_PRESSURE, 0.8);

            double bodyDragFactor = SEA_LEVEL_DENSITY * SPEED / 1000;
            double area = 3 * bodyDragFactor + 15;
            lander.Drag(AIR_BODY_RADIUS, SPEED).ShouldEqual(0.5 * SEA_LEVEL_DENSITY * SPEED * SPEED * area, 1e-12);
            lander.Drag(AIR_BODY_RADIUS + AIR_DEPTH, SPEED).ShouldEqual(0);
        }

        [Fact]
        private void ThrustRatioFollowsThePressure()
        {
            HoverslamAerodynamics lander = Lander(_thinningAir, 5, 0.8);

            lander.ThrustRatio(AIR_BODY_RADIUS).ShouldEqual(0.8, 1e-12);
            lander.ThrustRatio(AIR_BODY_RADIUS + 10000).ShouldEqual(1 - 0.2 / Math.E, 1e-3);
            lander.ThrustRatio(AIR_BODY_RADIUS + AIR_DEPTH).ShouldEqual(1);
        }

        [Fact]
        private void AirFallReachesTerminalSpeed()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_evenAir, DragAreaForTerminalSpeed(140), 1), 20000, 0, 0, 40);

            ShouldLand(hoverslam, 40);
            FallSpeedAt(hoverslam, LastPointBeforeIgnition(hoverslam)).ShouldEqual(140, 2e-3);
        }

        [Fact]
        private void AirDelaysTheIgnition()
        {
            HoverslamSimulation withDrag = LandInAir(Lander(_thinningAir, 9, 1), 90000, 100, 800, 40);
            HoverslamSimulation without = LandInAir(Lander(_thinningAir, 0, 1), 90000, 100, 800, 40);

            ShouldLand(withDrag, 40);
            ShouldLand(without, 40);
            withDrag.IgnitionUT.ShouldBeGreaterThan(without.IgnitionUT + 60);
            withDrag.Dv.ShouldBeLessThan(0.2 * without.Dv);
        }

        [Fact]
        private void ThrustLostToThePressureNeedsAnEarlierIgnition()
        {
            HoverslamSimulation full = LandInAir(Lander(_thinningAir, 0, 1), 10000, 0, 0, 40);
            HoverslamSimulation less = LandInAir(Lander(_thinningAir, 0, 0.78), 10000, 0, 0, 40);

            ShouldLand(full, 40);
            ShouldLand(less, 40);
            less.IgnitionUT.ShouldBeLessThan(full.IgnitionUT - 1);
        }

        // twenty times slower than the orbit's fall
        [Fact]
        private void AirFallMuchLongerThanTheOrbitStillFindsAnIgnition()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, 2000, 0.78), 60000, 0, 0, 5);

            ShouldLand(hoverslam, 5);
            hoverslam.IgnitionUT.ShouldBeGreaterThan(1000);
        }

        [Fact]
        private void AirAloneBrakesEnough()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, 200, 0.78), 20000, 0, 0, 40);

            ShouldArriveWithoutABurn(hoverslam);
        }

        // slower than the final descent speed from the start: it isn't late, it never has to burn
        [Fact]
        private void SlowerThanTheFinalSpeedFromTheStartIsNotLate()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_evenAir, 200, 0.78), 1000, 20, 0, 40);

            ShouldArriveWithoutABurn(hoverslam);
            hoverslam.IgnitionUT.ShouldBeGreaterThan(40);
        }

        // fast sideways, where a burn from now would push against the drag to the final descent speed all the way to the ground
        [Fact]
        private void AirAloneBrakesEnoughWhenABurnFromNowIsTooWeak()
        {
            double weakThrust = 1.2 * LANDER_MASS * GRAVITY / 0.78;

            HoverslamSimulation hoverslam =
                LandInAir(Lander(_thinningAir, DragAreaForTerminalSpeed(20), 0.78), 1000, 10, 800, 40, weakThrust);

            ShouldArriveWithoutABurn(hoverslam);
        }

        [Fact]
        private void FallingAtTwiceTheTerminalSpeedFindsTheIgnition()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, DragAreaForTerminalSpeed(100), 0.78), 3000, 200, 0, 50);

            ShouldLand(hoverslam, 50);
            hoverslam.IgnitionUT.ShouldBeGreaterThan(20);
        }

        [Theory]
        [InlineData(8, 3000)]
        [InlineData(15, 3000)]
        [InlineData(25, 3000)]
        [InlineData(60, 3000)]
        [InlineData(8, 10000)]
        private void FallingSlowlyAtTerminalSpeedFindsTheIgnition(double terminal, double altitude)
        {
            double finalSpeed = 0.5 * terminal;

            HoverslamSimulation hoverslam =
                LandInAir(Lander(_evenAir, DragAreaForTerminalSpeed(terminal), 0.78), altitude, 1.001 * terminal, 0, finalSpeed);

            ShouldLand(hoverslam, finalSpeed);
            hoverslam.IgnitionUT.ShouldEqual((altitude - AIR_TARGET_ALTITUDE) / terminal, 0.02);
        }

        // The autopilot's throttle reads how late it is from an ignition before now. The coast back to it has no drag, so the vessel is
        // slower there than it really was, and the burn shorter: at the terminal speed, where the drag equals the weight, the time back
        // is the vessel's lateness times the thrust's share of the thrust and the drag.
        [Theory]
        [InlineData(0.5)]
        [InlineData(1)]
        [InlineData(2)]
        private void LateInTheAirIgnitesBeforeNowInProportion(double lateBy)
        {
            const double TERMINAL = 140;
            const double THRUST_RATIO = 0.78;
            HoverslamAerodynamics lander = Lander(_evenAir, DragAreaForTerminalSpeed(TERMINAL), THRUST_RATIO);
            HoverslamSimulation onTime = LandInAir(lander, 5000, TERMINAL, 0, 40);
            double ignitionAltitude = 5000 - TERMINAL * onTime.IgnitionUT;

            HoverslamSimulation late = LandInAir(lander, ignitionAltitude - TERMINAL * lateBy, TERMINAL, 0, 40);

            double thrust = THRUST_RATIO * LANDER_THRUST;
            double drag = LANDER_MASS * GRAVITY;
            ShouldLand(late, 40);
            late.IgnitionUT.ShouldEqual(-lateBy * thrust / (thrust + drag), 0.1);
        }

        // without drag the vessel falls faster by the second, and what is left to burn grows with it
        [Fact]
        private void TheDeltaVOfALateIgnitionIsWhatIsLeftFromNow()
        {
            const double LATE_BY = 1;
            HoverslamAerodynamics lander = Lander(_evenAir, 0, 1);
            HoverslamSimulation onTime = LandInAir(lander, 5000, 0, 0, 40);
            double fall = GRAVITY * onTime.IgnitionUT;
            double fallen = 0.5 * GRAVITY * onTime.IgnitionUT * onTime.IgnitionUT;

            double lateFall = fall + GRAVITY * LATE_BY;
            double lateFallen = fallen + fall * LATE_BY + 0.5 * GRAVITY * LATE_BY * LATE_BY;
            HoverslamSimulation late = LandInAir(lander, 5000 - lateFallen, lateFall, 0, 40);

            late.IgnitionUT.ShouldEqual(-LATE_BY, 0.15); // gravity isn't quite even
            late.Dv.ShouldBeGreaterThan(onTime.Dv + GRAVITY * LATE_BY);
        }

        // a kilometre up at 900 m/s: the burn had to start long ago, from higher up
        [Fact]
        private void FarTooLateInTheAirIgnitesLongBeforeNow()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, 0.5, 0.78), 1000, 900, 0, 40);

            ShouldLand(hoverslam, 40);
            hoverslam.IgnitionUT.ShouldBeLessThan(-5);
        }

        // less thrust than weight, and too little drag: no ignition lands, straight down or fast sideways
        [Theory]
        [InlineData(0)]
        [InlineData(1500)]
        private void TooWeakToLandIsTooLate(double sideways)
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, 1, 0.5), 5000, 300, sideways, 40, 60000);

            hoverslam.TooLate.ShouldBeTrue();
            hoverslam.IgnitionUT.ShouldBeLessThanOrEqual(0);
        }

        // the burn from now ends a few metres below the target, less than a hundred thousandth of its radius
        [Fact]
        private void JustTooLateIsTooLate()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, 0.5, 0.78), 300, 0, 280, 0);

            hoverslam.TooLate.ShouldBeTrue();
            hoverslam.IgnitionUT.ShouldEqual(0);
            (AIR_BODY_RADIUS + AIR_TARGET_ALTITUDE - hoverslam.Rf.magnitude).ShouldBeLessThan(1e-5 * AIR_BODY_RADIUS);
        }

        // weaker than its weight at the ground: the burn lasts until the mass is nearly gone, where drag slows it at once, and the solver
        // gets to the end of it
        [Fact]
        private void TooWeakAtTheGroundFinishes()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, 5, 0.2), 20000, 300, 0, 40, 60000);

            double.IsNaN(hoverslam.IgnitionUT).ShouldBeFalse();
        }

        // A vessel on its way up: with little drag; with so much that it is down again before its orbit's apoapsis; just off the ground;
        // and with less thrust than weight.
        [Theory]
        [InlineData(5000, 1000, 1, LANDER_THRUST)]
        [InlineData(5000, 1000, 60, LANDER_THRUST)]
        [InlineData(1000, 1000, 60, LANDER_THRUST)]
        [InlineData(200, 5, 9, LANDER_THRUST)]
        [InlineData(5000, 300, 9, 50000)]
        private void RisingInAirFindsTheIgnition(double altitude, double climb, double dragArea, double vacuumThrust)
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, dragArea, 1), altitude, -climb, 0, 20, vacuumThrust);

            ShouldLand(hoverslam, 20);
            hoverslam.IgnitionUT.ShouldBeGreaterThan(0);
        }

        [Fact]
        private void RisingInAirThatBrakesEnoughArrivesWithoutABurn()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_thinningAir, 200, 1), 1000, -1000, 0, 40);

            ShouldArriveWithoutABurn(hoverslam);
        }

        // the orbit rises above the target, but the air stops the vessel before that
        [Fact]
        private void RisingInAirToBelowTheTargetIsTooLate()
        {
            HoverslamSimulation hoverslam = LandInAir(Lander(_evenAir, 200, 1), 0, -60, 0, 40);

            hoverslam.TooLate.ShouldBeTrue();
            hoverslam.IgnitionUT.ShouldEqual(0);
        }

        [Fact]
        private void OrbitAboveTheAirThatNeverComesDownFails()
        {
            double circularSpeed = Math.Sqrt(AIR_BODY_MU / (AIR_BODY_RADIUS + 120000));

            Assert.Throws<InvalidOperationException>(() => LandInAir(Lander(_thinningAir, 5, 1), 120000, 0, circularSpeed, 40));
        }

        [Fact]
        private void EachStageHasItsOwnDrag()
        {
            const double LOWER_DRY_MASS = 5800;
            HoverslamSimulation draggy = LandOnTwoStages(LOWER_DRY_MASS, new Lazy<HoverslamAerodynamics>(() => Lander(_evenAir, 10, 1)));
            HoverslamSimulation slim = LandOnTwoStages(LOWER_DRY_MASS, new Lazy<HoverslamAerodynamics>(() => Lander(_evenAir, 0, 1)));

            ShouldLand(draggy, 20);
            ShouldLand(slim, 20);
            slim.IgnitionUT.ShouldBeLessThan(draggy.IgnitionUT);
            slim.Dv.ShouldBeGreaterThan(draggy.Dv);
        }

        // working out a stage's aerodynamics is the costly part of a run
        [Fact]
        private void TheAerodynamicsOfAStageNeverFlownAreNotAskedFor()
        {
            var upper = new Lazy<HoverslamAerodynamics>(() => Lander(_evenAir, 10, 1));

            HoverslamSimulation hoverslam = LandOnTwoStages(LANDER_DRY_MASS, upper);

            ShouldLand(hoverslam, 20);
            upper.IsValueCreated.ShouldBeFalse();
        }

        // the vessel changed while its aerodynamics were worked out: that is no failure, after which the last plan would be cleared
        [Fact]
        private void ARunWithoutItsAerodynamicsIsCancelled()
        {
            var r0 = new V3(AIR_BODY_RADIUS + 8000, 0, 0);
            V3 v0 = V3.Cross(_airBodyRotation, r0);
            var gone = new Lazy<HoverslamAerodynamics>(() => throw new OperationCanceledException());
            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();
            manager.Initial(r0, v0, 0, AIR_BODY_MU, _airBodyRotation)
               .TargetConditions(AIR_BODY_RADIUS + AIR_TARGET_ALTITUDE, 20)
               .AddStage(LANDER_MASS, LANDER_DRY_MASS, LANDER_THRUST, LANDER_ISP, 0, 0, gone)
               .Reconfigure(hoverslam);

            hoverslam.TryStartJob().ShouldBeTrue();
            SpinWait.SpinUntil(() => hoverslam.IsStopped, 10000).ShouldBeTrue();

            hoverslam.IsCancelled.ShouldBeTrue();
        }

        /// <param name="lowerDryMass">Of the first stage</param>
        /// <param name="upper">The second stage's aerodynamics</param>
        private static HoverslamSimulation LandOnTwoStages(double lowerDryMass, Lazy<HoverslamAerodynamics> upper)
        {
            var r0 = new V3(AIR_BODY_RADIUS + 8000, 0, 0);
            V3 v0 = V3.Cross(_airBodyRotation, r0) + new V3(-300, 0, 0);
            HoverslamAerodynamics lower = Lander(_evenAir, 3, 1);

            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();
            manager.Initial(r0, v0, 0, AIR_BODY_MU, _airBodyRotation)
               .TargetConditions(AIR_BODY_RADIUS + AIR_TARGET_ALTITUDE, 20)
               .AddStage(LANDER_MASS, lowerDryMass, LANDER_THRUST, LANDER_ISP, 1, 1, new Lazy<HoverslamAerodynamics>(() => lower))
               .AddStage(4000, LANDER_DRY_MASS, 0.4 * LANDER_THRUST, LANDER_ISP, 0, 0, upper)
               .Reconfigure(hoverslam);
            hoverslam.Run();
            return hoverslam;
        }

        // the drag table and the air samples are straight lines between points: the solver must not grind to a halt on their corners
        [Fact]
        private void FastEntryThroughMachOneIsSolvedWithoutAllocating()
        {
            HoverslamAerodynamics lander = Lander(_thinningAir, 9, 0.78);
            var aerodynamics = new Lazy<HoverslamAerodynamics>(() => lander);
            var r0 = new V3(AIR_BODY_RADIUS + 103000, 0, 0);
            V3 v0 = V3.Cross(_airBodyRotation, r0) + new V3(-50, 2500, 0);
            var manager = new HoverslamSimulation.HoverslamSimulationManager(false);
            var hoverslam = new HoverslamSimulation();

            void Solve()
            {
                manager.Reset()
                   .Initial(r0, v0, 0, AIR_BODY_MU, _airBodyRotation)
                   .TargetConditions(AIR_BODY_RADIUS + AIR_TARGET_ALTITUDE, 40)
                   .AddStage(LANDER_MASS, LANDER_DRY_MASS, LANDER_THRUST, LANDER_ISP, 0, 0, aerodynamics)
                   .Reconfigure(hoverslam);
                hoverslam.Run();
            }

            Solve();
            ShouldLand(hoverslam, 40);
            AssertionExtensions.ShouldNotAllocate(Solve);
        }
    }
}
