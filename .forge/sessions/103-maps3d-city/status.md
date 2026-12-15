# Status — 103-maps3d-city

- **Base branch**: main
- **Session branch**: `forge/103-maps3d-city`

## Log

started: 2026-12-15T15:58:01Z, mode: B, base: main
validation warnings (5 × BOUNDARY_NEW_PATH) acknowledged by the user
T1 done: e7f7e1b (reviewed: approved after one change: pin 3.2.2, the resolved version, not 3.2.1)
T2 done: a8abcaf (reviewed: approved after one round: executable bit, duplicate elements merged in the script and the snapshot)
B1 done
T3 done: f23101d (reviewed: approved after one round: dates kept as strings, building_passage walkable, override names validated)
T4 done: b3b3d98 (reviewed: approved; EditMode 441 passed, 46 in CityImport.Tests)
B2 done
T5 done: 77e07cc (reviewed: approved after one round: invariant culture, water islands reported, constants named). Real snapshot: 642 pieces, 3543 triangles, 84 chunks (6 x 14), 0 dropped, deterministic
T6 done: 2406c3f (reviewed: approved; EditMode 520 passed, 79 new)
B3 done

## Manual checks

- [ ] T10 – CitySim – Scene view over the section – streets, raised sidewalks, crosswalks, buildings, trees and water look right against the OSM map; no ground in water
- [ ] T10 – Tools > City > Import OSM Map twice – git shows no changes after the second run
- [ ] T11 – Tools > City > Export Occupancy Map (chunked) twice – identical files; coarse map rendered with `dbot-map render` matches the city
- [ ] T14 – CitySim Play (stack running core#73) – `/load_map augsburg` succeeds; `/map` is about 150 × 150 m and moves when the robot crosses chunk borders
- [ ] T14 – CitySim Play – mission from a spawn to a goal more than 100 m away reaches the goal; costmap update times near today's
- [ ] T14 – CitySim Play – robot drives up and down the 0.05 m curbs without getting stuck
- [ ] T14 – CityTest Play – an old scenario runs on the old map as before

## Drive-by observations

- `scripts/fetch_osm.py` `dedupe()` docstring says shortest-JSON tie-break, the code keeps the larger serialisation (reviewer nit, T2).
- The snapshot's way nodes reach far outside the bbox (lat 48.237–48.380): T3/T5 must clip or ignore far-away geometry.
- T3 design for T5/T7: highway ways with `bridge=*` keep street/sidewalk class (read the tag for decks); `building:part` overlaps its outline (don't extrude twice); kerbs are Barrier but 0.05 m (drivable); playground/pitch are Ground.
- T5 deviations (accepted): footway/sidewalk lines use a tagged `width` (1-12 m), else 2.0 m; street width clamped to 1.5-40 m; overlapping water lines are shortened (small ground gaps possible at the stream along the pond, chunk r04_c12, map ~(260, 75)); water islands count as water (reported); holes crossing the section border are dropped (reported); Ground and Meadow areas share +1 mm (possible z-fighting).
- T5 for T10: geometry is CCW from above in map coordinates; FLU flips handedness, so T10 must fix the winding. Only ground is cut per chunk; other pieces are assigned to the chunk of their bounds centre.
- `ChunkGrid.TryParseName` accepts `r1_c02` but rejects `r1_c2` (inconsistent leniency). Harmless while names only come from `Name()`; tighten it if T11 or core parse chunk file names back.

## Completion
