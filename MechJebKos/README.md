- To build this use the Release-kOS target instead of Release.
- This is HEAVILY EXPERIMENTAL, I can almost promise I'll break your scripts with API changes.
- No documentation, except for `ADDONS:MJLIB` below. For now, you need to be able to read the code and figure out the API yourself.

# ADDONS:MJLIB

MechJeb's math for scripts: a Lambert solver, a Kepler solver, maneuver calculators and orbital mechanics functions. Where
`ADDONS:MECHJEB` drives MechJeb's autopilots on a vessel, this only calculates, and needs no MechJeb on the vessel.

There is one Lambert solver and one Kepler solver, the best MechJeb has. Which algorithm that is can change.

It can't be installed together with the older kOS-MechJebLib, which uses the same name.

## Conventions

- **SI units and degrees**, also for mean and eccentric anomalies. kOS gives masses in tonnes and thrust in kN, which is fine as
  long as both are.
- **Apsides are radii** from the center of the body, not altitudes: add `BODY:RADIUS`.
- **Vectors are kOS's own raw vectors.** Positions are from the center of the body: `-BODY:POSITION` and `SHIP:VELOCITY:ORBIT` for
  this vessel. Raw axes turn with the body while the vessel is low, so read the vectors of one calculation in one physics tick, and
  keep any for later with `TOINERTIAL` and `FROMINERTIAL`.
- **A state vector can replace a position and a velocity** in any function: `KEPLER(mu, dt, r, v)` is also `KEPLER(mu, dt, state)`.
- **Solvers return a result.** Lambert, the maneuvers and the functions with several answers have `:SUCCESS`, and `:MESSAGE` for why
  not. Check it first: a script can't catch an error, and reading a value of a failed result is one. The other functions end
  the script when there is no answer, such as the time to the apoapsis of a hyperbola.
- **Negative inclinations go south**, as elsewhere in MechJeb.
- Call a function without arguments to have the error show how it is called. `:SUFFIXNAMES` lists the names.

## Functions

```
ADDONS:MJLIB
    LAMBERT(mu, r1, v1, r2, dt, [direction], [nrev])    :V1 :V2
        direction: PROGRADE (default), RETROGRADE, SHORTWAY, LONGWAY
        nrev: full revolutions, + for the long-period solution and - for the short-period one
    KEPLER(mu, dt, r, v)                                a state vector
    STATEVECTOR(r, v)                                   :POSITION (:POS) :VELOCITY (:VEL)
    STATEVECTORAT(orbit | vessel | body, ut)            from the center of the body it orbits then
    ELEMENTS(sma, ecc, inc, lan, argp, nu)              :SMA :ECC :INC :LAN :ARGP :NU :L
    TOINERTIAL(raw)  FROMINERTIAL(inertial)             right-handed, SOLARPRIMEVECTOR is x, north is z

ADDONS:MJLIB:MANEUVERS                                  :DV, and :DT seconds until the burn
    CIRCULARIZE(mu, r, v)                               the burns at r, v
    ELLIPTICIZE(mu, r, v, peR, apR)
    CHANGEPERIAPSIS(mu, r, v, peR)  CHANGEAPOAPSIS(mu, r, v, apR)  CHANGEAPSIS(mu, r, v, apsisR)
    CHANGESMA(mu, r, v, sma)  CHANGEECC(mu, r, v, ecc)
    CHANGEAPOAPSISPROGRADE(mu, r, v, apR)
    CHANGEINCLINATION(r, v, inc)  CHANGEFPA(r, v, fpa)
    CIRCULARIZEAFTER(mu, r, v, dt)                      the burns further on
    CIRCULARIZEATPERIAPSIS(mu, r, v)  CIRCULARIZEATAPOAPSIS(mu, r, v)
    LAUNCHINCLINATION(mu, r, v, inc, rotationPeriod, apR)               :DV :HEADING
    TWOIMPULSE(mu, r1, v1, r2, v2, [options])                           :DV :DT :DV2 :DT2
        options: LEXICON of RENDEZVOUS, CAPTURE, COPLANAR (all TRUE), FIXEDTIME (FALSE), LAGTIME
    MOONRETURN(planetMu, moonMu, moonR, moonV, moonSOI, r, v, peR, [inc])
    COURSECORRECTION(mu, r, v, targetMu, targetR, targetV, targetSOI, coast, peR, [options])    :DV :DT :COAST
        options: LEXICON of MAXDT, INC

ADDONS:MJLIB:ASTRO
    KEPLERIANFROMSTATEVECTORS(mu, r, v)                 as ELEMENTS
    STATEVECTORSFROMKEPLERIAN(mu, elements)  STATEVECTORSFROMKEPLERIAN(mu, l, ecc, inc, lan, argp, nu)
    STATEVECTORSATTRUEANOMALY(mu, r, v, nu)  STATEVECTORSATDISTANCE(mu, r, v, distance)
    PERIAPSISFROMSTATEVECTORS  APOAPSISFROMSTATEVECTORS  SMAFROMSTATEVECTORS  ECCFROMSTATEVECTORS  ECCVECFROMSTATEVECTORS
    SLRFROMSTATEVECTORS  PERIODFROMSTATEVECTORS  TRUEANOMALYFROMSTATEVECTORS    all (mu, r, v)
    INCFROMSTATEVECTORS(r, v)
    SMAFROMAPSIDES(peR, apR)  ECCFROMAPSIDES(peR, apR)  PERIAPSISFROMKEPLERIAN(sma, ecc)  APOAPSISFROMKEPLERIAN(sma, ecc)
    HMAGFROMKEPLERIAN(mu, sma, ecc)  EVECFROMKEPLERIAN(ecc, inc, lan, argp)

    TIMETONEXTPERIAPSIS(mu, r, v)  TIMETONEXTAPOAPSIS(mu, r, v)
    TIMETONEXTTRUEANOMALY(mu, r, v, nu)  TIMETOPREVTRUEANOMALY(mu, r, v, nu)
    TIMETONEXTRADIUS(mu, r, v, radius)  TIMETOLASTRADIUS(mu, r, v, radius)
    SYNODICPERIOD(mu, r1, v1, r2, v2)
    TIMETOPLANE(rotationPeriod, latitude, celestialLongitude, lan, inc)
    MINIMUMTIMETOPLANE(rotationPeriod, latitude, celestialLongitude, lan, inc)  :TIME :INC

    ESCAPEVELOCITY(mu, radius)  CIRCULARVELOCITY(mu, radius)  VMAGFROMVISVIVA(mu, sma, radius)  MEANMOTION(mu, sma)

    FLIGHTPATHANGLE(r, v)  PITCHANGLE(v, up)  HEADINGFORVELOCITY(r, v)  ECITOPITCHHEADING(r, v)  :PITCH :HEADING
    LATITUDEFROMBCI(r)  LONGITUDEFROMBCI(r)  RHATFROMLATLNG(latitude, celestialLongitude)
    HEADINGFORINCLINATION(inc, r | latitude)
    VELOCITYFORHEADING(r, v, heading)  VELOCITYFORINCLINATION(r, v | speed, inc)  VELOCITYFORFPA(r, v, fpa)
    ESCAPEVELOCITYFORINCLINATION(mu, r, inc)
    FPATARGETFROMAPSIDES(peR, apR, radius, mu)  FPATARGETFROMKEPLERIAN(sma, ecc, radius, mu)    :SPEED :FPA

    TRUEANOMALYFROMMEAN(manom, ecc)  MEANANOMALYFROMTRUE(nu, ecc)
    TRUEANOMALYFROMECCENTRIC(eanom, ecc)  ECCENTRICANOMALYFROMTRUE(nu, ecc)
    TRUEANOMALYFROMRADIUS(mu, r, v, radius)  RADIUSFROMTRUEANOMALY(mu, r, v, nu)
    TIMESINCEPERIAPSISFROMECCENTRICANOMALY(mu, sma, ecc, eanom)

    HOHMANN(mu, radius1, radius2)                       :DV1 :DV2 :DT :PHASE
    HYPERBOLICBURN(mu, r, v, vInf)                      :DV :DT :BEFORE :AFTER
    MINIMUMSEPARATION(mu, r1, v1, r2, v2, maxDT)        :DT :DISTANCE

    ISPFROMMASSESTHRUSTBURNTIME(m0, mf, thrust, burnTime)  THRUSTFROMMASSESISPBURNTIME(m0, mf, isp, burnTime)
    DELTAVFROMMASSTHRUSTISPBURNTIME(m0, thrust, isp, burnTime)  MASSFROMMASSTHRUSTISPBURNTIME(m0, thrust, isp, burnTime)
```

The game waits while a function runs. That is nothing for most of them (a Lambert solve takes around 10 microseconds), but `TWOIMPULSE`,
`MOONRETURN` and `COURSECORRECTION` run an optimizer: 10 to 75 milliseconds in tests outside the game.

## Example

An intercept of the target 40 minutes after a burn 10 minutes from now:

```
LOCAL lib IS ADDONS:MJLIB.

// the node for a burn dv, a raw vector, at a time
FUNCTION makeNode {
    PARAMETER ut, dv.
    LOCAL s IS lib:STATEVECTORAT(SHIP, ut).
    RETURN NODE(ut,
        dv * VXCL(s:VELOCITY, s:POSITION):NORMALIZED,   // radial out
        dv * VCRS(s:VELOCITY, s:POSITION):NORMALIZED,   // normal
        dv * s:VELOCITY:NORMALIZED).                    // prograde
}

WAIT 0.     // start a new physics tick
LOCAL ut IS TIME:SECONDS + 600.
LOCAL dt IS 2400.
LOCAL ship1 IS lib:STATEVECTORAT(SHIP, ut).
LOCAL target2 IS lib:STATEVECTORAT(TARGET, ut + dt).
LOCAL arc IS lib:LAMBERT(BODY:MU, ship1, target2:POSITION, dt).

IF arc:SUCCESS {
    ADD makeNode(ut, arc:V1 - ship1:VELOCITY).
} ELSE {
    PRINT "No transfer: " + arc:MESSAGE.
}
```

`MathLib/mjlib-selftest.ks` checks these functions in the game against kOS's own numbers.
