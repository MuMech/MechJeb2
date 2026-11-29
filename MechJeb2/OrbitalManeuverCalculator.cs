using System;
using System.Collections.Generic;
using MechJebLib.Lambert;
using MechJebLib.Maneuvers;
using MechJebLib.Primitives;
using MechJebLib.Rootfinding;
using MechJebLibBindings;
using Smooth.Pools;
using UnityEngine;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MuMech
{
    public static class OrbitalManeuverCalculator
    {
        //Computes the deltaV of the burn needed to circularize an orbit at a given UT.
        public static Vector3d DeltaVToCircularize(Orbit o, double ut)
        {
            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(ut);

            V3 dv = Simple.DeltaVToCircularize(o.referenceBody.gravParameter, r, v);

            return dv.V3ToWorld();
        }

        //Computes the deltaV of the burn needed to set a given PeR and ApR at at a given UT.
        public static Vector3d DeltaVToEllipticize(Orbit o, double ut, double newPeR, double newApR)
        {
            double radius = o.Radius(ut);

            //sanitize inputs
            newPeR = Clamp(newPeR, 0 + 1, radius - 1);
            newApR = Max(newApR, radius + 1);

            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(ut);

            V3 dv = Simple.DeltaVToEllipticize(o.referenceBody.gravParameter, r, v, newPeR, newApR);

            return dv.V3ToWorld();
        }

        //Computes the delta-V of the burn required to attain a given periapsis, starting from
        //a given orbit and burning at a given UT.
        public static Vector3d DeltaVToChangePeriapsis(Orbit o, double ut, double newPeR)
        {
            double radius = o.Radius(ut);

            //sanitize input
            newPeR = Clamp(newPeR, 0 + 1, radius - 1);

            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(ut);

            V3 dv = ChangeOrbitalElement.ChangePeriapsis(o.referenceBody.gravParameter, r, v, newPeR);

            return dv.V3ToWorld();
        }

        //Computes the delta-V of the burn at a given UT required to change an orbits apoapsis to a given value.
        //Note that you can pass in a negative apoapsis if the desired final orbit is hyperbolic
        public static Vector3d DeltaVToChangeApoapsis(Orbit o, double ut, double newApR)
        {
            double radius = o.Radius(ut);

            //sanitize input
            if (newApR > 0) newApR = Max(newApR, radius + 1);

            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(ut);

            V3 dv = ChangeOrbitalElement.ChangeApoapsis(o.referenceBody.gravParameter, r, v, newApR);

            return dv.V3ToWorld();
        }

        public static Vector3d DeltaVToChangeEccentricity(Orbit o, double ut, double newEcc)
        {
            //sanitize input
            if (newEcc < 0) newEcc = 0;

            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(ut);

            V3 dv = ChangeOrbitalElement.ChangeECC(o.referenceBody.gravParameter, r, v, newEcc);

            return dv.V3ToWorld();
        }

        public static Vector3d DeltaVForSemiMajorAxis(Orbit o, double ut, double newSMA)
        {
            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(ut);

            V3 dv = ChangeOrbitalElement.ChangeSMA(o.referenceBody.gravParameter, r, v, newSMA);

            return dv.V3ToWorld();
        }

        //See #676
        //Computes the heading for a ground launch at the specified latitude accounting for the body rotation.
        //Both inputs are in degrees.
        //Convention: At equator, inclination    0 => heading 90 (east)
        //                        inclination   90 => heading 0  (north)
        //                        inclination  -90 => heading 180 (south)
        //                        inclination ±180 => heading 270 (west)
        //Returned heading is in degrees and in the range 0 to 360.
        //If the given latitude is too large, so that an orbit with a given inclination never attains the
        //given latitude, then this function returns either 90 (if -90 < inclination < 90) or 270.
        public static double HeadingForLaunchInclination(Orbit o, double inclinationDegrees, double desiredApoapsis)
        {
            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(Planetarium.GetUniversalTime());
            double rotFreq = TAU / o.referenceBody.rotationPeriod;

            return Rad2Deg(Simple.HeadingForLaunchInclination(o.referenceBody.gravParameter, r, v, Deg2Rad(inclinationDegrees), rotFreq, o.referenceBody.Radius
                + desiredApoapsis));
        }

        //Computes the delta-V of the burn required to change an orbit's inclination to a given value
        //at a given UT. If the latitude at that time is too high, so that the desired inclination
        //cannot be attained, the burn returned will achieve as low an inclination as possible (namely, inclination = latitude).
        //The input inclination is in degrees.
        //Note that there are two orbits through each point with a given inclination. The convention used is:
        //   - first, clamp newInclination to the range -180, 180
        //   - if newInclination > 0, do the cheaper burn to set that inclination
        //   - if newInclination < 0, do the more expensive burn to set that inclination
        public static Vector3d DeltaVToChangeInclination(Orbit o, double ut, double newInclination)
        {
            (V3 r, V3 v) = o.RightHandedStateVectorsAtUT(ut);

            // as the comment above says: the sign picks the burn, so 200 must be -160
            V3 dv = Simple.DeltaVToChangeInclination(r, v, Deg2Rad(Clamp180(newInclination)));

            return dv.V3ToWorld();
        }

        //Computes the delta-V and time of a burn to match planes with the target orbit. The output burnUT
        //will be equal to the time of the first ascending node with respect to the target after the given UT.
        //burnUT is infinite if o is hyperbolic and doesn't have an ascending node relative to the target, and can be before UT.
        public static Vector3d DeltaVAndTimeToMatchPlanesAscending(Orbit o, Orbit target, double UT, out double burnUT)
        {
            burnUT = o.TimeOfAscendingNode(target, UT);
            var desiredHorizontal = Vector3d.Cross(target.OrbitNormal(), o.Up(burnUT));
            var actualHorizontalVelocity = Vector3d.Exclude(o.Up(burnUT), o.WorldOrbitalVelocityAtUT(burnUT));
            Vector3d desiredHorizontalVelocity = actualHorizontalVelocity.magnitude * desiredHorizontal;
            return desiredHorizontalVelocity - actualHorizontalVelocity;
        }

        //Computes the delta-V and time of a burn to match planes with the target orbit. The output burnUT
        //will be equal to the time of the first descending node with respect to the target after the given UT.
        //burnUT is infinite if o is hyperbolic and doesn't have a descending node relative to the target, and can be before UT.
        public static Vector3d DeltaVAndTimeToMatchPlanesDescending(Orbit o, Orbit target, double UT, out double burnUT)
        {
            burnUT = o.TimeOfDescendingNode(target, UT);
            var desiredHorizontal = Vector3d.Cross(target.OrbitNormal(), o.Up(burnUT));
            var actualHorizontalVelocity = Vector3d.Exclude(o.Up(burnUT), o.WorldOrbitalVelocityAtUT(burnUT));
            Vector3d desiredHorizontalVelocity = actualHorizontalVelocity.magnitude * desiredHorizontal;
            return desiredHorizontalVelocity - actualHorizontalVelocity;
        }

        //Computes the delta-V and time of a burn to match planes with the target orbit at a node after the given UT:
        //the first one, unless the other costs at least a tenth less. Returns false if there is no node ahead,
        //which is what a hyperbolic orbit past its nodes has.
        public static bool DeltaVAndTimeToMatchPlanes(Orbit o, Orbit target, double UT, out Vector3d dV, out double burnUT)
        {
            bool Ahead(double nodeUT) => nodeUT >= UT && !double.IsInfinity(nodeUT);

            bool ascendingAhead = o.AscendingNodeExists(target) && Ahead(o.TimeOfAscendingNode(target, UT));
            bool descendingAhead = o.DescendingNodeExists(target) && Ahead(o.TimeOfDescendingNode(target, UT));

            dV = Vector3d.zero;
            burnUT = UT;
            if (!ascendingAhead && !descendingAhead)
                return false;

            if (!descendingAhead)
            {
                dV = DeltaVAndTimeToMatchPlanesAscending(o, target, UT, out burnUT);
                return true;
            }

            if (!ascendingAhead)
            {
                dV = DeltaVAndTimeToMatchPlanesDescending(o, target, UT, out burnUT);
                return true;
            }

            Vector3d ascendingDV = DeltaVAndTimeToMatchPlanesAscending(o, target, UT, out double ascendingUT);
            Vector3d descendingDV = DeltaVAndTimeToMatchPlanesDescending(o, target, UT, out double descendingUT);

            bool ascendingFirst = ascendingUT < descendingUT;
            bool useFirst = (ascendingFirst ? descendingDV : ascendingDV).magnitude >= 0.9 * (ascendingFirst ? ascendingDV : descendingDV).magnitude;
            bool ascending = useFirst == ascendingFirst;

            dV = ascending ? ascendingDV : descendingDV;
            burnUT = ascending ? ascendingUT : descendingUT;
            return true;
        }

        //Computes the time and dV of a Hohmann transfer injection burn such that at apoapsis the transfer
        //orbit passes as close as possible to the target.
        //The output burnUT will be the first transfer window found after the given UT.
        //Assumes o and target are in approximately the same plane, and orbiting in the same direction.
        //Also assumes that o is a perfectly circular orbit (though result should be OK for small eccentricity).
        public static ( Vector3d dV1, double UT1, Vector3d dV2, double UT2) DeltaVAndTimeForHohmannTransfer(Orbit o, Orbit target, double ut,
            double lagTime = double.NaN, bool fixedTime = false,
            bool coplanar = true, bool rendezvous = true, bool capture = true)
        {
            (V3 r1, V3 v1) = o.RightHandedStateVectorsAtUT(ut);
            (V3 r2, V3 v2) = target.RightHandedStateVectorsAtUT(ut);

            (V3 dv1, double dt1, V3 dv2, double dt2) =
                TwoImpulseTransfer.NextManeuver(o.referenceBody.gravParameter, r1, v1, r2, v2, lagTime: lagTime, coplanar: coplanar,
                    rendezvous: rendezvous, capture: capture, fixedTime: fixedTime);

            return (dv1.V3ToWorld(), ut + dt1, dv2.V3ToWorld(), ut + dt2);
        }

        // Computes the delta-V of a burn at a given time that will put an object with a given orbit on a
        // course to intercept a target at a specific interceptUT.
        //
        // offsetDistance: this is used by the Rendezvous Autopilot and is only going to be valid over very short distances
        // prograde: select the prograde or retrograde transfer arc to feed into the Lambert solver
        //
        public static (Vector3d v1, Vector3d v2) DeltaVToInterceptAtTime(Orbit o, double t0, Orbit target, double dt,
            double offsetDistance = 0, bool prograde = true)
        {
            (V3 ri, V3 vi) = o.RightHandedStateVectorsAtUT(t0);
            (V3 rf, V3 vf) = target.RightHandedStateVectorsAtUT(t0 + dt);

            TransferGeometry direction = prograde ? TransferGeometry.Prograde : TransferGeometry.Retrograde;

            if (offsetDistance != 0)
                rf -= offsetDistance * V3.Cross(vf, rf).normalized;

            (V3 transferVi, V3 transferVf) = Russell.Solve(o.referenceBody.gravParameter, ri, rf, dt, direction, 0, V3.Cross(ri, vi));

            return ((transferVi - vi).V3ToWorld(), (vf - transferVf).V3ToWorld());
        }

        // This does a line-search to find the burnUT for the cheapest course correction that will intercept exactly
        public static Vector3d DeltaVAndTimeForCheapestCourseCorrection(Orbit o, double UT, Orbit target, out double burnUT)
        {
            double closestApproachTime = o.MinimumSeparationTime(target, UT + 2); //+2 so that closestApproachTime is definitely > UT

            burnUT = UT;
            (Vector3d dV, _) = DeltaVToInterceptAtTime(o, burnUT, target, closestApproachTime - burnUT);

            // FIXME: replace with BrentRoot's 1-d minimization algorithm
            const int fineness = 20;
            for (double step = 0.5; step < fineness; step += 1.0)
            {
                double testUT = UT + (closestApproachTime - UT) * step / fineness;
                (Vector3d testDV, _) = DeltaVToInterceptAtTime(o, testUT, target, closestApproachTime - testUT);

                if (testDV.magnitude < dV.magnitude)
                {
                    dV = testDV;
                    burnUT = testUT;
                }
            }

            return dV;
        }

        public static (Vector3d dv, double dt1) DeltaVAndTimeForCourseCorrectionToCelestial(Orbit o, double ut, CelestialBody targetBody, double per, double dt = double.NaN, double inc = double.NaN)
        {
            Orbit target = targetBody.orbit;
            double mu0 = o.referenceBody.gravParameter;
            double mu1 = targetBody.gravParameter;
            double soi = targetBody.sphereOfInfluence;
            // the coast from the burn: to the end of the patch, or, on a closed orbit with no encounter yet (FINAL, whose EndUT is one
            // period after its start), one period from the burn
            double tsoi = o.patchEndTransition == Orbit.PatchTransitionType.FINAL && o.eccentricity < 1 ? o.period : o.EndUT - ut;

            (V3 r0, V3 v0) = o.RightHandedStateVectorsAtUT(ut);
            (V3 r1, V3 v1) = target.RightHandedStateVectorsAtUT(ut);

            var maneuver = new FineTuneClosestApproachToCelestial();
            (V3 dv, double dt1, double _) = maneuver.Maneuver(mu0, r0, v0, mu1, r1, v1, soi, tsoi, Clamp(per, 0, soi), dt, Deg2Rad(inc));

            return (dv.V3ToWorld(), dt1);
        }

        // This is the entry point for the course-correction to a target orbit which is not a celestial
        public static Vector3d DeltaVAndTimeForCheapestCourseCorrection(Orbit o, double UT, Orbit target, double caDistance, out double burnUT)
        {
            Vector3d collisionDV = DeltaVAndTimeForCheapestCourseCorrection(o, UT, target, out burnUT);
            Orbit collisionOrbit = o.PerturbedOrbit(burnUT, collisionDV);
            double collisionUT = collisionOrbit.MinimumSeparationTime(target, burnUT);
            Vector3d targetPos = target.WorldPositionAtUT(collisionUT);

            Vector3d interceptTarget = targetPos + target.NormalPlus(collisionUT) * caDistance;

            var ri = o.WorldBCIPositionAtUT(burnUT).ToV3();
            var vi = o.WorldOrbitalVelocityAtUT(burnUT).ToV3();
            var rf = (interceptTarget - o.referenceBody.position).ToV3();
            (V3 velAfterBurn, _) = Russell.Solve(o.referenceBody.gravParameter, ri,
                rf, collisionUT - burnUT, TransferGeometry.Prograde, 0, V3.Cross(ri, vi));

            Vector3d deltaV = velAfterBurn.ToVector3d() - o.WorldOrbitalVelocityAtUT(burnUT);
            return deltaV;
        }

        public static (Vector3d dv, double dt) DeltaVAndTimeForMoonReturnEjection(Orbit o, double ut, double peR, double inc = double.NaN)
        {
            var solver = new ReturnFromMoon();

            CelestialBody moon = o.referenceBody;
            CelestialBody primary = moon.referenceBody;
            (V3 moonR0, V3 moonV0) = moon.orbit.RightHandedStateVectorsAtUT(ut);
            double moonSOI = moon.sphereOfInfluence;
            (V3 r0, V3 v0) = o.RightHandedStateVectorsAtUT(ut);
            double planetSOI = primary.sphereOfInfluence;

            (V3 dv, double dt) = solver.NextManeuver(primary.gravParameter, moon.gravParameter, moonR0,
                moonV0, moonSOI, r0, v0, Clamp(peR, 0, planetSOI), Deg2Rad(inc));

            return (dv.V3ToWorld(), ut + dt);
        }

        //Computes the delta-V of the burn at a given time required to zero out the difference in orbital velocities
        //between a given orbit and a target.
        public static Vector3d DeltaVToMatchVelocities(Orbit o, double UT, Orbit target) =>
            target.WorldOrbitalVelocityAtUT(UT) - o.WorldOrbitalVelocityAtUT(UT);

        // Computes the one or two burns, the first at or after a given UT, that reach a circular orbit of a given radius.
        // Nothing is plotted here, so a failure leaves the player's nodes alone.
        public static List<ManeuverParameters> ManeuversToCircularOrbit(Orbit o, double UT, double radius)
        {
            // A hyperbola's ApR is negative. It crosses the radius ahead only on the way in, or on the way out from below it: one burn there.
            // Otherwise the first burn, now, leaves an ellipse whose apoapsis is here and whose periapsis is at the radius (circularizing here,
            // then lowering the periapsis, in one burn), and the second circularizes at that periapsis.
            if (o.eccentricity >= 1)
            {
                if (o.PeR <= radius)
                {
                    double crossUT = o.NextTimeOfRadius(UT, radius);
                    if (crossUT >= UT)
                        return new List<ManeuverParameters> { new ManeuverParameters(DeltaVToCircularize(o, crossUT), crossUT) };
                }

                Vector3d circularize = DeltaVToCircularize(o, UT);
                Vector3d lower = DeltaVToChangePeriapsis(o.PerturbedOrbit(UT, circularize), UT, radius);
                Orbit descent = o.PerturbedOrbit(UT, circularize + lower);
                double peUT = descent.NextPeriapsisTime(UT);
                return new List<ManeuverParameters>
                {
                    new ManeuverParameters(circularize + lower, UT), new ManeuverParameters(DeltaVToCircularize(descent, peUT), peUT)
                };
            }

            if (o.ApR >= radius && o.PeR <= radius)
            {
                double burnUT = o.NextTimeOfRadius(UT, radius);
                return new List<ManeuverParameters> { new ManeuverParameters(DeltaVToCircularize(o, burnUT), burnUT) };
            }

            bool raise = o.ApR < radius;
            Vector3d dV1 = raise ? DeltaVToChangeApoapsis(o, UT, radius) : DeltaVToChangePeriapsis(o, UT, radius);
            Orbit transferOrbit = o.PerturbedOrbit(UT, dV1);
            double UT2 = raise ? transferOrbit.NextApoapsisTime(UT) : transferOrbit.NextPeriapsisTime(UT);

            return new List<ManeuverParameters>
            {
                new ManeuverParameters(dV1, UT), new ManeuverParameters(DeltaVToCircularize(transferOrbit, UT2), UT2)
            };
        }

        // Computes the delta-V of the burn at the given time required to enter an orbit whose period is f times the starting orbit's period.
        // The period depends only on the semi-major axis, so this works wherever the burn is.
        public static Vector3d DeltaVToResonantOrbit(Orbit o, double UT, double f) =>
            DeltaVForSemiMajorAxis(o, UT, ResonantOrbitSemiMajorAxis(o, f));

        // The semi-major axis of the orbit whose period is f times the starting orbit's period
        public static double ResonantOrbitSemiMajorAxis(Orbit o, double f) => Pow(f, 2d / 3) * o.semiMajorAxis;

        // Compute the angular distance between two points on a unit sphere
        public static double Distance(double lat_a, double long_a, double lat_b, double long_b)
        {
            // Using Great-Circle Distance 2nd computational formula from http://en.wikipedia.org/wiki/Great-circle_distance
            // Note the switch from degrees to radians and back
            double lat_a_rad = UtilMath.Deg2Rad * lat_a;
            double lat_b_rad = UtilMath.Deg2Rad * lat_b;
            double long_diff_rad = UtilMath.Deg2Rad * (long_b - long_a);

            return UtilMath.Rad2Deg * Atan2(Sqrt(Pow(Cos(lat_b_rad) * Sin(long_diff_rad), 2) +
                    Pow(
                        Cos(lat_a_rad) * Sin(lat_b_rad) - Sin(lat_a_rad) * Cos(lat_b_rad) *
                        Cos(long_diff_rad), 2)),
                Sin(lat_a_rad) * Sin(lat_b_rad) + Cos(lat_a_rad) * Cos(lat_b_rad) * Cos(long_diff_rad));
        }

        // Compute an angular heading from point a to point b on a unit sphere
        public static double Heading(double lat_a, double long_a, double lat_b, double long_b)
        {
            // Using Great-Circle Navigation formula for initial heading from http://en.wikipedia.org/wiki/Great-circle_navigation
            // Note the switch from degrees to radians and back
            // Original equation returns 0 for due south, increasing clockwise. We add 180 and clamp to 0-360 degrees to map to compass-type headings
            double lat_a_rad = UtilMath.Deg2Rad * lat_a;
            double lat_b_rad = UtilMath.Deg2Rad * lat_b;
            double long_diff_rad = UtilMath.Deg2Rad * (long_b - long_a);

            return Clamp360(180.0 / PI * Atan2(
                Sin(long_diff_rad),
                Cos(lat_a_rad) * Tan(lat_b_rad) - Sin(lat_a_rad) * Cos(long_diff_rad)));
        }

        //Computes the deltaV of the burn needed to set a given LAN at a given UT.
        public static Vector3d DeltaVToShiftLAN(Orbit o, double UT, double newLAN)
        {
            Vector3d pos = o.WorldPositionAtUT(UT);
            // Burn position in the same reference frame as LAN
            double burn_latitude = o.referenceBody.GetLatitude(pos);
            double burn_longitude = o.referenceBody.GetLongitude(pos) + o.referenceBody.rotationAngle;

            const double target_latitude = 0; // Equator
            double target_longitude = 0; // Prime Meridian

            // Select the location of either the descending or ascending node.
            // If the descending node is closer than the ascending node, or there is no ascending node, target the reverse of the newLAN
            // Otherwise target the newLAN
            if (o.AscendingNodeEquatorialExists() && o.DescendingNodeEquatorialExists())
            {
                if (o.TimeOfDescendingNodeEquatorial(UT) < o.TimeOfAscendingNodeEquatorial(UT))
                {
                    // DN is closer than AN
                    // Burning for the AN would entail flipping the orbit around, and would be very expensive
                    // therefore, burn for the corresponding Longitude of the Descending Node
                    target_longitude = Clamp360(newLAN + 180.0);
                }
                else
                {
                    // DN is closer than AN
                    target_longitude = Clamp360(newLAN);
                }
            }
            else if (o.AscendingNodeEquatorialExists() && !o.DescendingNodeEquatorialExists())
            {
                // No DN
                target_longitude = Clamp360(newLAN);
            }
            else if (!o.AscendingNodeEquatorialExists() && o.DescendingNodeEquatorialExists())
            {
                // No AN
                target_longitude = Clamp360(newLAN + 180.0);
            }
            else
            {
                throw new ArgumentException("OrbitalManeuverCalculator.DeltaVToShiftLAN: No Equatorial Nodes");
            }

            double desiredHeading = Clamp360(Heading(burn_latitude, burn_longitude, target_latitude, target_longitude));
            var actualHorizontalVelocity = Vector3d.Exclude(o.Up(UT), o.WorldOrbitalVelocityAtUT(UT));
            Vector3d eastComponent = actualHorizontalVelocity.magnitude * Sin(UtilMath.Deg2Rad * desiredHeading) * o.East(UT);
            Vector3d northComponent = actualHorizontalVelocity.magnitude * Cos(UtilMath.Deg2Rad * desiredHeading) * o.North(UT);
            Vector3d desiredHorizontalVelocity = eastComponent + northComponent;
            return desiredHorizontalVelocity - actualHorizontalVelocity;
        }

        public static Vector3d DeltaVToShiftNodeLongitude(Orbit o, double UT, double newNodeLong)
        {
            // Get the location underneath the burn location at the current moment.
            // Note that this does NOT account for the rotation of the body that will happen between now
            // and when the vessel reaches the apoapsis.
            Vector3d pos = o.WorldPositionAtUT(UT);
            double burnRadius = o.Radius(UT);
            double oppositeRadius = 0;

            // Back out the rotation of the body to calculate the longitude of the apoapsis when the vessel reaches the node
            double degreeRotationToNode = (UT - Planetarium.GetUniversalTime()) * 360 / o.referenceBody.rotationPeriod;
            double NodeLongitude = o.referenceBody.GetLongitude(pos) - degreeRotationToNode;

            // Amount we need to shift the Ap's longitude, in the direction the body turns it: west under a body that rotates
            // prograde, east under one that rotates retrograde (a negative rotationPeriod). It is 0 to 360, so the period is positive.
            double rotationPeriod  = Abs(o.referenceBody.rotationPeriod);
            double LongitudeOffset = Clamp360((NodeLongitude - newNodeLong) * Sign(o.referenceBody.rotationPeriod));

            // Calculate a semi-major axis that gives us an orbital period that will rotate the body to place
            // the burn location directly over the newNodeLong longitude, over the course of one full orbit.
            // N tracks the number of full body rotations desired in a vessal orbit.
            // If N=0, we calculate the SMA required to let the body rotate less than a full local day.
            // If the resulting SMA would drop us under the 5x time warp limit, we deem it to be too low, and try again with N+1.
            // In other words, we allow the body to rotate more than 1 day, but less then 2 days.
            // As long as the resulting SMA is below the 5x limit, we keep increasing N until we find a viable solution.
            // This may place the apside out the sphere of influence, however.
            // TODO: find the cheapest SMA, instead of the smallest
            int N = -1;
            double target_sma = 0;

            while (oppositeRadius - o.referenceBody.Radius < o.referenceBody.timeWarpAltitudeLimits[4] && N < 20)
            {
                N++;
                double target_period = rotationPeriod * (LongitudeOffset / 360 + N);
                target_sma = Pow(o.referenceBody.gravParameter * target_period * target_period / (4 * PI * PI), 1.0 / 3.0); // cube roo
                oppositeRadius = 2 * target_sma - burnRadius;
            }

            return DeltaVForSemiMajorAxis(o, UT, target_sma);
        }

        //
        // Global OrbitPool for re-using Orbit objects
        //

        public static readonly Pool<Orbit> OrbitPool = new Pool<Orbit>(createOrbit, resetOrbit);
        private static Orbit createOrbit()       => new Orbit();
        private static void  resetOrbit(Orbit o) { }

        private static readonly PatchedConics.SolverParameters solverParameters = new PatchedConics.SolverParameters();

        // Runs the PatchedConicSolver to do initial value "shooting" given an initial orbit, a maneuver dV and UT to execute, to a target Celestial's SOI
        //
        // initial   : initial parkig orbit
        // target    : the Body whose SOI we are shooting towards
        // dV        : the dV of the manuever off of the parking orbit
        // burnUT    : the time of the maneuver off of the parking orbit
        // arrivalUT : this is really more of an upper clamp on the simulation so that if we miss and never hit the body SOI it stops
        // intercept : this is the final computed intercept orbit, it should be in the SOI of the target body, but if it never hits it then the
        //             e.g. heliocentric orbit is returned instead, so the caller needs to check.
        //
        // FIXME: NREs when there's no next patch
        // FIXME: duplicates code with OrbitExtensions.CalculateNextOrbit()
        //
        public static void PatchedConicInterceptBody(Orbit initial, CelestialBody target, Vector3d dV, double burnUT, double arrivalUT,
            out Orbit intercept)
        {
            Orbit orbit = OrbitPool.Borrow();
            orbit.UpdateFromStateVectors(initial.getRelativePositionAtUT(burnUT), initial.getOrbitalVelocityAtUT(burnUT) + dV.xzy,
                initial.referenceBody, burnUT);
            orbit.StartUT = burnUT;
            orbit.EndUT = orbit.eccentricity >= 1.0 ? orbit.period : burnUT + orbit.period;
            Orbit next_orbit = OrbitPool.Borrow();

            bool ok = PatchedConics.CalculatePatch(orbit, next_orbit, burnUT, solverParameters, null);
            while (ok && orbit.referenceBody != target && orbit.EndUT < arrivalUT)
            {
                OrbitPool.Release(orbit);
                orbit = next_orbit;
                next_orbit = OrbitPool.Borrow();

                ok = PatchedConics.CalculatePatch(orbit, next_orbit, orbit.StartUT, solverParameters, null);
            }

            intercept = orbit;
            intercept.UpdateFromOrbitAtUT(orbit, arrivalUT, orbit.referenceBody);
            OrbitPool.Release(orbit);
            OrbitPool.Release(next_orbit);
        }

        // This solves a planet-to-planet or moon-to-moon ejection maneuver.  It is not a global optimizer.
        // It needs to already have a guess at the correct epoch of the ejection burn (and it may return a burn in the
        // "past" of the epoch, though never before minUT).  It needs a decent guess at the arrivalUT and supports bounds around the arrivalUT.
        // The target may be a Celestial or a Vessel or Asteroid (so technically you can use this to eject from a moon
        // to rendezvous with a station in orbit around the planet).
        public static List<ManeuverParameters> OptimizeEjectionToTarget(Orbit o, MechJebModuleTargetController target, double targetPeR, double epoch, double arrivalDt, double arrivalDtLower = 0, double arrivalDtUpper = double.PositiveInfinity, double inc = double.NaN, double minUT = double.NegativeInfinity)
        {
            Orbit targetOrbit = target.TargetOrbit;
            var targetBody = target.Target as CelestialBody;
            CelestialBody sourceBody = o.referenceBody;
            Orbit sourceOrbit = sourceBody.orbit;

            (V3 r0, V3 v0) = o.RightHandedStateVectorsAtUT(epoch);
            double mu1 = sourceBody.gravParameter;
            (V3 r1, V3 v1) = sourceOrbit.RightHandedStateVectorsAtUT(epoch);
            double soi1 = sourceBody.sphereOfInfluence;
            double mu2 = targetBody?.gravParameter ?? 0;
            (V3 r2, V3 v2) = targetOrbit.RightHandedStateVectorsAtUT(epoch);
            double soi2 = targetBody?.sphereOfInfluence ?? 0;
            double mu3 = sourceOrbit.referenceBody.gravParameter;
            double per = Clamp(targetPeR, 0, soi2);

            var maneuver = new InterplanetaryTransfer();
            (V3 dv, double dt, double _, double _) = maneuver.Maneuver(
                r0, v0, mu1, r1, v1, soi1, mu2, r2, v2, soi2, mu3, arrivalDt, arrivalDtLower, arrivalDtUpper, per, Deg2Rad(inc), dt1Min: minUT - epoch
            );

            return new List<ManeuverParameters> { new ManeuverParameters(dv.V3ToWorld(), epoch + dt) };
        }

        // Takes an e.g. heliocentric orbit and a target planet celestial and finds the time of the SOI intercept.
        //
        //
        //
        public static void SOI_intercept(Orbit transfer, CelestialBody target, double UT1, double UT2, out double UT)
        {
            if (transfer.referenceBody != target.orbit.referenceBody)
                throw new ArgumentException("[MechJeb] SOI_intercept: transfer orbit must be in the same SOI as the target celestial");
            Func<double, object, double> f = delegate(double UT, object ign)
            {
                return (transfer.getRelativePositionAtUT(UT) - target.orbit.getRelativePositionAtUT(UT)).magnitude - target.sphereOfInfluence;
            };
            UT = 0;
            try { UT = BrentRoot.Solve(f, UT1, UT2, null); }
            // BrentRoot throws InvalidOperationException when it runs out of iterations, not TimeoutException
            catch (InvalidOperationException) { Debug.Log("[MechJeb] Brents method ran out of iterations (supressed)"); }
        }
    }
}
