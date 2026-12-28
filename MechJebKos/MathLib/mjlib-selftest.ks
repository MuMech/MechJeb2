// Checks ADDONS:MJLIB in the game, against kOS's own numbers. Copy it to Ships/Script, and run it while coasting out of the
// atmosphere with the engines off, in an elliptical orbit with an inclination and an eccentricity well above zero:
//
//   RUNPATH("0:/mjlib-selftest.ks").
//
// It adds one maneuver node and removes it again, unless there are nodes already.
@LAZYGLOBAL OFF.

LOCAL lib IS ADDONS:MJLIB.
LOCAL astro IS lib:ASTRO.
LOCAL burns IS lib:MANEUVERS.
LOCAL passed IS 0.
LOCAL failed IS 0.

FUNCTION check {
    PARAMETER name, ok, detail IS "".
    IF ok {
        SET passed TO passed + 1.
        PRINT "  ok    " + name.
    } ELSE {
        SET failed TO failed + 1.
        PRINT "  FAIL  " + name + " " + detail.
    }
}

FUNCTION near {
    PARAMETER name, got, want, tolerance.
    check(name, ABS(got - want) <= tolerance, "got " + got + ", want " + want).
}

// two angles, which can be either side of 0
FUNCTION nearAngle {
    PARAMETER name, got, want, tolerance.
    LOCAL diff IS MOD(got - want + 540, 360) - 180.
    check(name, ABS(diff) <= tolerance, "got " + got + ", want " + want).
}

FUNCTION nearVector {
    PARAMETER name, got, want, tolerance.
    check(name, (got - want):MAG <= tolerance, "off by " + (got - want):MAG).
}

LOCAL mu IS BODY:MU.
PRINT "ADDONS:MJLIB self-test".

IF SHIP:ORBIT:ECCENTRICITY < 0.01 OR SHIP:ORBIT:ECCENTRICITY > 0.95 OR SHIP:ORBIT:INCLINATION < 1 OR SHIP:ORBIT:INCLINATION > 179 {
    PRINT "Needs an eccentricity from 0.01 to 0.95 and an inclination from 1 to 179: the angles below mean little otherwise.".
}

// Raw axes turn while the vessel is low, so everything that is compared is read in one physics tick, right after a WAIT.
PRINT "Frames".
WAIT 0.
nearVector("prime vector is x", lib:TOINERTIAL(SOLARPRIMEVECTOR), V(1, 0, 0), 1e-9).
nearVector("north is z", lib:TOINERTIAL(V(0, 1, 0)), V(0, 0, 1), 1e-9).
nearVector("there and back", lib:FROMINERTIAL(lib:TOINERTIAL(V(1, 2, 3))), V(1, 2, 3), 1e-9).

PRINT "Elements, against ORBIT".
WAIT 0.
LOCAL t0 IS TIME:SECONDS.
LOCAL orb IS SHIP:ORBIT.
LOCAL el IS astro:KEPLERIANFROMSTATEVECTORS(mu, lib:STATEVECTORAT(orb, t0)).
LOCAL raw IS astro:KEPLERIANFROMSTATEVECTORS(mu, -BODY:POSITION, SHIP:VELOCITY:ORBIT).
near("semi-major axis", el:SMA, orb:SEMIMAJORAXIS, 1e-6 * orb:SEMIMAJORAXIS).
near("eccentricity", el:ECC, orb:ECCENTRICITY, 1e-6).
near("inclination", el:INC, orb:INCLINATION, 1e-4).
nearAngle("LAN", el:LAN, orb:LAN, 1e-3).
nearAngle("argument of periapsis", el:ARGP, orb:ARGUMENTOFPERIAPSIS, 1e-2).
nearAngle("true anomaly", el:NU, orb:TRUEANOMALY, 1e-2).
near("inclination, from raw vectors", raw:INC, orb:INCLINATION, 1e-2).
nearAngle("LAN, from raw vectors", raw:LAN, orb:LAN, 1e-1).

PRINT "Kepler, against kOS's prediction".
LOCAL dt IS SHIP:ORBIT:PERIOD * 0.3.
WAIT 0.
SET t0 TO TIME:SECONDS.
SET orb TO SHIP:ORBIT.
LOCAL s0 IS lib:STATEVECTORAT(orb, t0).
LOCAL s1 IS lib:STATEVECTORAT(orb, t0 + dt).
LOCAL k IS lib:KEPLER(mu, dt, s0).
nearVector("position", k:POSITION, s1:POSITION, 1e-6 * s1:POSITION:MAG).
nearVector("velocity", k:VELOCITY, s1:VELOCITY, 1e-6 * s1:VELOCITY:MAG).
IF NOT HASNODE AND NOT SHIP:ORBIT:HASNEXTPATCH {
    WAIT 0.
    SET t0 TO TIME:SECONDS.
    LOCAL viaShip IS lib:STATEVECTORAT(SHIP, t0 + dt).
    LOCAL viaKos IS POSITIONAT(SHIP, t0 + dt) - BODY:POSITION.
    nearVector("STATEVECTORAT(SHIP), against POSITIONAT", viaShip:POSITION, viaKos, 1e-6 * viaKos:MAG).
}

PRINT "Lambert".
LOCAL arc IS lib:LAMBERT(mu, s0, s1:POSITION, dt).
check("finds a transfer", arc:SUCCESS, arc:MESSAGE).
IF arc:SUCCESS {
    nearVector("it is this orbit, at the start", arc:V1, s0:VELOCITY, 1e-5 * s0:VELOCITY:MAG).
    nearVector("and at the end", arc:V2, s1:VELOCITY, 1e-5 * s1:VELOCITY:MAG).
}
LOCAL bad IS lib:LAMBERT(mu, s0, s1:POSITION, -1).
check("an impossible one doesn't end the script", NOT bad:SUCCESS).
PRINT "        (" + bad:MESSAGE + ")".

PRINT "Maneuvers".
LOCAL pos0 IS s0:POSITION.
LOCAL vel0 IS s0:VELOCITY.
LOCAL dv IS burns:CIRCULARIZE(mu, s0):DV.
near("circularize", astro:ECCFROMSTATEVECTORS(mu, pos0, vel0 + dv), 0, 1e-6).
SET dv TO burns:CHANGEAPOAPSIS(mu, s0, pos0:MAG * 1.5):DV.
near("change apoapsis", astro:APOAPSISFROMSTATEVECTORS(mu, pos0, vel0 + dv), pos0:MAG * 1.5, 1e-4 * pos0:MAG).
LOCAL newInc IS (ABS(astro:LATITUDEFROMBCI(pos0)) + 90) / 2.
SET dv TO burns:CHANGEINCLINATION(s0, newInc):DV.
near("change inclination", astro:INCFROMSTATEVECTORS(pos0, vel0 + dv), newInc, 1e-4).

IF HASNODE {
    PRINT "  skip  maneuver node (there are nodes already)".
} ELSE IF SHIP:ORBIT:HASNEXTPATCH {
    PRINT "  skip  maneuver node (the orbit leaves this body)".
} ELSE {
    // the same as makeNode in the README
    WAIT 0.
    LOCAL now IS TIME:SECONDS.
    LOCAL circ IS burns:CIRCULARIZEATAPOAPSIS(mu, lib:STATEVECTORAT(SHIP, now)).
    LOCAL there IS lib:STATEVECTORAT(SHIP, now + circ:DT).
    LOCAL nd IS NODE(now + circ:DT,
        circ:DV * VXCL(there:VELOCITY, there:POSITION):NORMALIZED,
        circ:DV * VCRS(there:VELOCITY, there:POSITION):NORMALIZED,
        circ:DV * there:VELOCITY:NORMALIZED).
    ADD nd.
    WAIT 0.
    near("node that circularizes at apoapsis", nd:ORBIT:ECCENTRICITY, 0, 1e-3).
    near("and keeps the inclination", nd:ORBIT:INCLINATION, SHIP:ORBIT:INCLINATION, 1e-2).
    REMOVE nd.
}

PRINT passed + " passed, " + failed + " failed.".
