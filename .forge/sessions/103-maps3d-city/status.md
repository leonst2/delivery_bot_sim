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
T7 done: 1ee3a90 (reviewed: approved after one round: gates and lift gates are passable, not obstacles). Real snapshot: 919 obstacle pieces, 4804 triangles, 0 problems
T8 done: 80aa8f5 (reviewed: approved; EditMode 585 passed, 65 new; determinism test runs the full snapshot twice)
T9 done: f797983 (reviewed: approved; EditMode 630 passed, 45 new; Build Surfaces re-run left git clean; City.prefab unchanged)
B4 done
T10 done: 6780416 (reviewed: approved; 84 chunks, 637 meshes, 26,281 triangles, import 1.3-1.8 s, re-import SHA-identical; reviewer verified wall winding outward by probes)
T11 done: 046da32 (reviewed: approved; EditMode 634 passed; Augsburg export 84 chunks + coarse 2800x1200, byte-identical across runs, coarse == core downsample of every chunk)
B5 done
T12 done: 8fe1df1 (reviewed: approved). T13 done: 56f0ba5 (reviewed: approved; nit: empty-city case not asserted). EditMode 644 passed.
B6 done
core#73: PR leonst2/delivery_bot_core#74 (feat/73-chunked-map), stack health OK with augsburg, window switch verified via /initialpose.
T14 done: 78832d4 (reviewed: approved; EditMode 644 passed; Play smoke: /load_map 'augsburg' ok). Waypoints (map x, y; chunk): Spawn_Centre (-105.5, 54.5) r04_c04, Goal_Centre (39.5, -124.5) r00_c07 (230 m); Spawn_West (-212.5, 101.5) r05_c02, Goal_West (-103.5, 84.5) r04_c04 (110 m); Spawn_East (194.5, -41.5) r02_c10, Goal_East (306.5, 59.5) r04_c13 (151 m). Placed by script on sidewalk slabs, >= 2 m from occupied coarse cells. Reviewer nit: no retry if /load_map fails (only logged).
B7 T14 done
T15 done: 993ed9a + review fixes fbc28b7 (reviewed: approved). Proposed issue texts for #108, core#65, core#66 in issue-edits.md (not posted; zone topic names are proposals).
B7 done: all tasks done
forge-diff 2026-12-15: 1556 files (+228492/-84), every file in the diff is declared by a done task (Generated/ and Surfaces/ as folders); no scope leaks, no missed promises. Pending before the PR: core PR #74 merge, submodule pin bump (chore), RosMessages regeneration if the bump changes them, manual checks below.

## Manual checks

- [ ] T10 – CitySim – Scene view over the section – streets, raised sidewalks, crosswalks, buildings, trees and water look right against the OSM map; no ground in water
- [ ] T10 – Tools > City > Import OSM Map twice – git shows no changes after the second run
- [ ] T10 – CitySim Scene view – gate locations (ways 1557915167, 1557915168 on service roads) are open; courtyard walls face inward; trees show trunk and crown; roof slabs have an underside
- [ ] T10 – CitySim Scene view – new textures (sett, grass, ground, water, facade, roof) tile seamlessly at a plausible scale
- [ ] T10 – CitySim Scene view – curb edges between touching slabs have no missing faces; roof undersides look right from below
- [ ] T10 – Play – robot on asphalt, slabs and curbs behaves as in DriveTest; water and tree crowns are not solid
- [ ] T11 – Tools > City > Export Occupancy Map (chunked) twice – identical files; coarse map rendered with `dbot-map render` matches the city; the 0.05 m fences are occupied cells, roof slabs at 3 m are not
- [ ] T14 – CitySim Play (stack running core#73) – `/load_map augsburg` succeeds; `/map` is about 150 × 150 m and moves when the robot crosses chunk borders
- [ ] T14 – CitySim Play – mission from a spawn to a goal more than 100 m away reaches the goal; costmap update times near today's
- [ ] T14 – CitySim Play – routes through footway gates (near the 0.9 m maxwidth node) and along service roads are not blocked
- [ ] T14 – CitySim Play – robot drives up and down the 0.05 m curbs without getting stuck
- [ ] T14 – CityTest Play – an old scenario runs on the old map as before
- [ ] T14 – CitySim Play – console shows `SimMapLoader: /load_map 'augsburg' ok`; after restarting the endpoint and reconnecting it appears again
- [ ] T14 – CitySim mission setup panel – 3 spawns and 3 goals; scenario list shows only "(none)"
- [ ] T14 – CitySim Scene view – the 6 waypoints sit on sidewalks (check Spawn_West, a crosswalk is near); the robot at Spawn_Centre stands on the slab, heading sensible
- [ ] T14 – CityTest Play – `/load_map 'city' ok`; all 8 scenarios listed and one still runs
- [ ] T14 – reset to each spawn – the robot stays on the sidewalk at y = 0.05

## Drive-by observations

- `scripts/fetch_osm.py` `dedupe()` docstring says shortest-JSON tie-break, the code keeps the larger serialisation (reviewer nit, T2).
- The snapshot's way nodes reach far outside the bbox (lat 48.237–48.380): T3/T5 must clip or ignore far-away geometry.
- T3 design for T5/T7: highway ways with `bridge=*` keep street/sidewalk class (read the tag for decks); `building:part` overlaps its outline (don't extrude twice); kerbs are Barrier but 0.05 m (drivable); playground/pitch are Ground.
- T5 deviations (accepted): footway/sidewalk lines use a tagged `width` (1-12 m), else 2.0 m; street width clamped to 1.5-40 m; overlapping water lines are shortened (small ground gaps possible at the stream along the pond, chunk r04_c12, map ~(260, 75)); water islands count as water (reported); holes crossing the section border are dropped (reported); Ground and Meadow areas share +1 mm (possible z-fighting).
- T5 for T10: geometry is CCW from above in map coordinates; FLU flips handedness, so T10 must fix the winding. Only ground is cut per chunk; other pieces are assigned to the chunk of their bounds centre.
- `ChunkGrid.TryParseName` accepts `r1_c02` but rejects `r1_c2` (inconsistent leniency). Harmless while names only come from `Name()`; tighten it if T11 or core parse chunk file names back.
- T7 skips (accepted for now): traffic-signal nodes (they sit on the carriageway, not at the pole), bollard rows mapped as ways (3), guard rails/handrails/chains (none in this snapshot), furniture on ways; furniture boxes are axis-aligned (no orientation data).
- `AddWalls` is duplicated in SurfaceGenerator and ObstacleGenerator (T7 could only touch one file); a shared helper is a later cleanup.
- A degenerate building footprint (collinear ring, single point) is dropped silently, not counted in Problems/Skipped (pinned by a T8 test). Reporting it is a small ObstacleGenerator follow-up.
- `CitySurfaceBuilder.LoadMaterial`/`LoadPhysicsMaterial` skip the URP shader null check that `Build()` has (only matters without URP).
- Generated meshes are ~10 MB of text YAML (637 files). If re-imports grow the history, consider Force Binary serialization for `Generated/` (project setting).
- OPEN: buildings rasterise hollow (1-cell wall outline, free interior), because their MeshColliders are hollow. Not a T11 defect. Fix proposed: interior fill slab (~0.3 m, collider only) per building footprint in ObstacleGenerator/importer, then re-import and re-export, before core#73 uses the map. User decided 2026-12-15: fix now as T16 (batch B5a).
- Chunked export deletes `map.yaml` in its folder; don't export chunked into a single-file export folder.
- Building passages (`tunnel=building_passage`, walkable since T3) run through solid building prisms in T7, so they are blocked. Check in the T10 Scene view; opening them would be a follow-up.

## Completion
- T16 done: building-fill collider-only slabs (193), 638 EditMode tests pass, import idempotent, chunked export run3/run4 identical (occupied cells 0.06M -> 0.54M coarse). Manual: none. Reviewed: approved.
- T17 done (4bc000f + doc fixup): surfaces cut by solid building footprints (322.6 m2), line barriers cut at buildings and by higher barriers, 1 lamp dropped, 2 crowns shrunk; census tests (<1 m2 under buildings, no overlap >0.1 m). 661 EditMode tests pass, import idempotent, chunked export run5/run6 identical (coarse occupied -75). Reviewed: approved (2 doc nits fixed). Manual: Scene view near Spawn_Centre, Play past building fronts and barriers.
