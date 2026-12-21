# Status — osm-bridges-tunnels

- **Base branch**: main
- **Session branch**: `forge/osm-bridges-tunnels`

## Log

started: 2026-12-21T23:20:00+01:00, mode: B, base: main
note: untracked leftover Assets/City/Osm/augsburg_big/ (not part of the session, left untouched)
T1 reviewed: approved
T2 review round 1: changes requested (underground ways, override number parsing, bounds order) -> fix dce855f6
T2 reviewed (round 2): approved
T14 reviewed: approved
B1 done (T1, T2, T14)
T3 reviewed: approved (CityImport tests 365/365)
T4 reviewed: approved (CityImport tests 367/367)
B2 done (T3, T4)

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->
- [ ] DriveTest, Play: the robot at the origin touches no ramp; the three ramps stand at x = 3.5 / 6 / 8.5 inside the walls (T1)
- [ ] DriveTest, Play: drive up, over the crest and down the 3 / 6 / 10 % ramps: no jolt at the joints, brake on the slope, the parking brake holds at standstill (T1)
- [ ] DriveTest, Play: from standstill on a slope the 5 deg steering hold works; note the grade where the drive stalls or slips (feeds the 6 % limit) (T1)
- [ ] Augsburg_largeSim (after T16), Play: mission with a map-pick start on a raised deck: the robot lands on the deck, no fall or clipping, the spawn ring sits on it (T14)
- [ ] CitySim, Play: mission with a map-pick start on flat ground behaves as before (y about 0, ring on the ground) (T14)

## Drive-by observations

- T14 review: a map pick under a `building:part` with `min_height` or under a deck over an allowed zone gets the top of that slab; mention in the T15 docs.

## Completion
- T1 done: slope ramps (3/6/10 %) added to DriveTest scene
- T2 done: bridge model, clearance table, bridge overrides (393eec1b)
- T14 done: SimLocations map picks take the surface height via injectable HeightLookup (default downward probe, 0 on no hit); 19 Locations tests pass.
- T3 done: 46 bridge model/override tests (BridgeModelTests, BridgeOverridesTests); CityImport assembly 365/365 pass
- T4 done: ParseOverrides skips the bridges section; 367/367 CityImport tests pass (0a0a1eae)
- T5 done: SurfaceGenerator builds cuttings (outline ground hole, cutting-floor, lowered line pieces, cutting railings); 367/367 CityImport tests pass (485dd75e)
