/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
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
    }
}
