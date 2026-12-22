# Plan — osm-bridges-tunnels

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option B, narrowed by the research answers. Bridges get a per-bridge height model (rule-table default, per-bridge section in `overrides.json`).
The Gögginger Straße bridge in augsburg_large becomes a cutting: the deck stays at street level and what lies under the bridge outline (rails,
Localbahnstraße, the path) is lowered, with a hole in the chunk ground, retaining walls and railings. The 2D map keeps one level per cell, and the
deck wins. Footbridges (all short canal crossings) stay flat. An override can still raise a deck, so the plan also builds ramp geometry and a
height-relative export band (top surface wins), because that is the Option B contract. Export warns (not fails) when an allowed zone lies under a
deck. Map-coordinate spawns take the surface height. `Spawn_SouthWest` / `Goal_SouthWest` move into the main component. A slope test ramp in
DriveTest comes first. augsburg_large is re-imported and re-exported first; the core map PR and pin bump close the plan. Tunnels, trams, cyclists
and all core changes are not in this plan.

Assumptions: (1) "lowered" means a negative `TopHeight` for the lowered pieces plus a ground hole and walls, and the implementer picks the depth
from the rule table (rail 5.0-5.5 m). (2) The raised-deck path is only reachable through the `overrides.json` section; no rule-table default
raises a deck in the current maps. (3) The pure model lives in `DeliveryBot.CityImport` (no Editor refs). (4) augsburg and augsburg_koe stay
untouched except that their import output must not change (checked by T16).

## Tasks

### T1: Add a slope test ramp to the DriveTest scene

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scenes/DriveTest.unity`

Add a ramp (up, flat crest, down) of a few selectable grades (for example 3 %, 6 %, 10 %) on slab-like ground to the walled TestGround, so the
drive, brake, 5-degree steering hold and parking brake can be tried on real slopes before the 6 % design limit is fixed. Why first: the research
found no slope test anywhere, and the ramp limit in the plan must not be assumed. The ramp stays on the default layer (map content), away from the
robot's start. The `slip_probe.py` slope profile is a core follow-up.

### T2: Add the bridge model and height estimator

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/BridgeModel.cs`, `Assets/DeliveryBot/Scripts/CityImport/BridgeOverrides.cs`

Pure types: group parallel bridge ways into one bridge (shared `man_made=bridge` outline or shared end nodes, so Gögginger gets one height),
classify each bridge as flat (default for footbridges and crossings of water), cutting (deck over rails or streets) or raised (only by override),
and hold the clearance table (water, path, street, rail/tram, `layer` stacking, `maxheight` below plus margin). A node-to-ways index is built here,
since `OsmData` has none. `BridgeOverrides` parses a per-bridge section (like `TramOverrides`: way id to mode and optional deck height or depth),
with problems reported, not thrown. The ramp length rule (rise spread over the approach at most 6 %, "unreachable" flag if the approach is too
short) is a pure function of rise and available approach length. Output is deterministic (id order, no randomness). Tests are in T3.

### T3: Test the bridge model and overrides

- **Status**: done
- **Category**: test
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/BridgeModelTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/BridgeOverridesTests.cs`

Fixtures for: grouping by outline and by shared end nodes, flat canal footbridge, cutting over a rail way, `maxheight` and `layer` stacking, an
override beating the table, malformed override entries (reported, not fatal), a too-short approach (flag, no steep ramp), and two runs giving the
same result.

### T4: Let the classifier accept the bridge overrides section

- **Status**: done
- **Category**: implementation
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/CityClassifier.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/CityClassifierTests.cs`

`ParseOverrides` today rejects values that are not class names and reports unknown keys. Make the new bridges key a known section, next to
`trams`, so it is neither parsed as a class override nor reported. No change to `IsUnderground` or to the rule table (tunnels stay dropped,
`tunnel=covered` stays a separate follow-up). Tests included: key skipped, class overrides still win, unknown keys still reported.

### T5: Build the cutting under bridge outlines in the surface generator

- **Status**: done
- **Category**: implementation
- **Depends on**: T2, T4
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`

For bridges the model marks as cutting, keep the deck pieces at street level and give every non-deck piece inside the bridge outline (rail beds,
Localbahnstraße, the path) a lowered height from the model. Cut a hole in the chunk ground over the lowered footprint (chunk ground is exempt from
`CutByOutranking` today), so the deck's higher `TopHeight` hides the lowered pieces under it as the existing outranking rule already does. Extend
the railing builder so decks over a cutting get railings along the cutting edge, not only over water. Flat bridges and water-only bridges keep
today's output byte for byte. Zone codes and `SurfaceHeights` constants do not change (append-only, test contract). Tests are in T6.

### T6: Test the cutting and railings in the surface generator

- **Status**: done
- **Category**: test
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ZoneRasterizerTests.cs`

Cases: a bridge over a rail way lowers the rail bed and a crossing path, the ground has a hole, the deck keeps street height and a lowered piece
lies fully under or outside the deck; a canal bridge is unchanged (existing railing tests at `SurfaceHeights.Street` still pass); the zone raster
under the deck is the deck's zone, outside the deck the lowered piece's own zone; same input gives the same output.

### T7: Add retaining walls and cutting railings in the obstacle generator

- **Status**: done
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ObstacleGenerator.cs`

Build collider walls along the edge of the ground hole that are not covered by the deck, tall enough to be Occupied in the 0.08-0.6 m band, so the
2D map shows the cutting edge as a wall and never as free ground. Let the bridge railing builder take `DeckHeight` from the model (street level for
flat and cutting, raised for override decks). `building=bridge` skyways stay skipped. Tests are in T8.

### T7a: Keep cutting railings off neighbouring decks

- **Status**: done
- **Category**: implementation
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`

Added during execution (orchestrator, 2026-12-22, from the T7 review; for the user to confirm). `BuildRailings` puts a railing on both edges of
every deck way over a cutting, so where Gögginger's parallel decks touch or fan out, a railing can run across a neighbouring deck and close it
(the T7 review's approximation made the service deck 29323572 and the tram deck 343289691 unreachable end to end). Drop railing samples that lie
on another bridge deck piece, so railings stay on the outer edges of the deck group and along the open trench. Flat bridges without a cutting keep
today's output. Tests included: two adjacent decks over a cutting get railings only on their outer edges; a single deck keeps both; determinism.

### T8: Test the walls, railings and import determinism

- **Status**: done
- **Category**: test
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ObstacleGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ImportDeterminismTests.cs`

Walls exist on the open side of a cutting and not under the deck, railing base and top follow the model, `BuildingBridge_IsNotExtruded` still
holds. The determinism dump covers the new pieces (two runs identical) and the collider overlap census stays clean for augsburg.

### T9: Add the allowed-zone-under-deck finder

- **Status**: done
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ZoneRasterizer.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ZoneRasterizerTests.cs`

A pure helper that reports, for a set of surface pieces and the allowed zone list, every allowed piece whose area is covered in 2D by a higher deck
piece (count of cells or area and one location per case). The export uses it as a warning, never an error. Tests included (T6 already adds cases to
the same test file, so this task runs after it): a path under a deck is reported, a path beside it is not, a lowered non-allowed zone is not.

### T10: Build sloped deck and ramp geometry for raised bridges

- **Status**: done
- **Category**: implementation
- **Depends on**: T6, T8, T9
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`, `Assets/DeliveryBot/Editor/OsmCityImporter.cs`

Only for bridges that an override marks as raised. Extend the surface data model so a piece can carry a height per vertex (or a start/end height
along a centre line), spread the rise over the approach ways from each bridge end by the model's ramp rule, keep junction nodes at grade, and flag
bridges whose approach is too short instead of building a steep ramp. The Editor writer gets a sloped top-face path with correct normals, next to
`AddTop`; flat pieces still go through the existing path, so the default output is unchanged. Raised decks outrank what lies under them in
`CutByOutranking`. Why in this plan: it is the Option B contract, and it is exercised by the overrides only, so it can't change the maps today.
Tests are in T11.

### T11: Test ramp geometry and determinism

- **Status**: done
- **Category**: test
- **Depends on**: T10
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ImportDeterminismTests.cs`

Cases: slope never exceeds the limit, the height is continuous at the junction and at the deck end, the "unreachable" flag on a short approach,
raised deck cuts the street below it in the zone raster, byte-stable output on two runs. The mesh writer part is covered by the determinism dump
and the manual check.

### T12: Make the export band relative to the top surface and use the bridge overrides

- **Status**: done
- **Category**: implementation
- **Depends on**: T9, T10
- **Files**: `Assets/DeliveryBot/Editor/MapExport/OccupancyMapRasterizer.cs`, `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs`

Per cell: find the top walkable surface (raycast from above), then apply the same 0.08-0.6 m band above that hit; with nothing above the old
absolute behaviour remains, so flat cells give the same bytes. A ramp surface is then Free, a deck on a cutting stays Free and the cutting walls
Occupied. `ZoneSource.Load` reads the bridges section so zones and scene agree, and logs the T9 warning for every allowed zone under a deck. The
chunk skip rules and the zone raster contract do not change. Band settings keep their EditorPrefs keys. Tests are in T13.

### T13: Test the relative band, warnings and export determinism

- **Status**: in_progress (tests written, pending a test run: Editor was unresponsive)
- **Category**: test
- **Depends on**: T12
- **Files**: `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs`

Existing absolute-band cases stay green (0.3 m wall Occupied, 0.05 m curb Free, no ground gives Unknown). New: a ramp collider is Free, a wall on a
deck is Occupied relative to the deck, a deck over a hole shows the deck, the allowed-under-deck warning is logged and not an exception, and the
chunked export is byte-stable.

### T14: Take the surface height for map-coordinate spawns

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs`, `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs`

`BuildFromMap` places "map (x, y)" locations at Unity Y = 0. Resolve the height through an injectable lookup (a downward probe against the static
map content in Play, a plain function in tests), falling back to 0 where nothing is hit. Named waypoints keep their Transform. Tests included with a
fake lookup: raised point gets the height, no hit gives 0, existing locations unchanged.

### T15: Document bridges, the cutting and the relative band

- **Status**: pending
- **Category**: docs
- **Depends on**: T13, T14
- **Files**: `README.md`, `CLAUDE.md`, `Assets/City/LICENSES.md`

README: bridge handling in the OSM city import section (flat, cutting, raised, overrides section, rule table), the export band now relative to the
top surface (also the core's `ground.min_height` description), the warning, map-coordinate spawn height. CLAUDE.md: update the "Static map export"
and "OSM city" notes (band relative; bridges via overrides; tunnels still dropped). LICENSES.md only if wording about derived maps needs a bridge
note; no new data source. No topic or message changes, so no topic table task.

### T16: Add the Gögginger override, re-import augsburg_large, verify the other maps

- **Status**: pending
- **Category**: chore
- **Depends on**: T15
- **Files**: `Assets/City/Osm/augsburg_large/overrides.json`, `Assets/City/Augsburg_large/Augsburg_largeCity.prefab`, `Assets/City/Augsburg_large/Generated`, `Assets/City/Augsburg_large/import-summary.txt`

Pin Gögginger as a cutting via the new section if the rule table does not already pick it. Re-run Import OSM Map for augsburg_large only
(GUIDs stay stable) and check the summary for a bridges/cutting section and the railing count. Re-import of augsburg and augsburg_koe is not
committed, but run it once to verify the output is unchanged (6 railings each, no diff). Run the full EditMode suite after the import.

### T17: Move Spawn_SouthWest and Goal_SouthWest into the main component

- **Status**: pending
- **Category**: chore
- **Depends on**: T16
- **Files**: `Assets/DeliveryBot/Scenes/Augsburg_largeSim.unity`

After the re-import the Localbahnstraße path is split by the cutting. Move both waypoints to allowed cells of the main component (the largest
connected allowed component of the new zone raster) and keep Y at the surface. `ZoneWaypointCensusTests` must pass for the scene. Scene change
through the Editor only.

### T18: Re-export augsburg_large, core map PR and pin bump

- **Status**: pending
- **Category**: chore
- **Depends on**: T17
- **Files**: `.forge/sessions/osm-bridges-tunnels/status.md`

Lead task, like augsburg-large-map/T5. Tools > City > Export Occupancy Map (chunked) into `Build/maps/augsburg_large/`, check the export
warnings (the under-deck warning is expected for the Localbahnstraße path and must match the Gögginger bridge), copy the maps into the core's
`delivery_bot_map_server/maps/augsburg_large/` in `delivery_bot_core`, run its chunked-map tests and `scripts/check_core_build.sh`, open the core PR.
After the merge: bump the pin (committed by the lead, not as a file of this task), rebuild the image, `/load_map augsburg_large`. The task's only
listed file is the session status; the submodule is never edited from this repo.

## Execution batches

Mode B: sequential on `forge/osm-bridges-tunnels`. Parallel batches only document independence.

| Batch | Tasks    | Strategy   | Notes                                                                    |
| ----- | -------- | ---------- | ------------------------------------------------------------------------ |
| B1    | T1, T2, T14 | parallel | Disjoint files: DriveTest scene, pure model, SimLocations + tests       |
| B2    | T3, T4   | parallel   | Disjoint test and classifier files, both need only T2                    |
| B3    | T5       | sequential | Surface generator cutting                                                |
| B4    | T6, T7   | parallel   | Disjoint: SurfaceGeneratorTests + ZoneRasterizerTests vs ObstacleGenerator |
| B5    | T8       | sequential | Obstacle tests and determinism                                           |
| B5a   | T7a      | sequential | Added during execution: railings off neighbouring decks (SurfaceGenerator, before T10) |
| B6    | T9       | sequential | Shares ZoneRasterizerTests with T6                                       |
| B7    | T10      | sequential | Ramp geometry, shares SurfaceGenerator with T5                           |
| B8    | T11      | sequential | Shares test files with T6 and T8                                         |
| B9    | T12      | sequential | Export                                                                   |
| B10   | T13      | sequential | Export tests                                                             |
| B11   | T15      | sequential | Docs                                                                     |
| B12   | T16      | sequential | Re-import                                                                |
| B13   | T17      | sequential | Scene waypoints                                                          |
| B14   | T18      | sequential | Re-export, core PR, pin bump                                             |

## Critical path

T2 → T4 → T5 → T6/T7 → T8 → T9 → T10 → T11 → T12 → T13 → T15 → T16 → T17 → T18 (about 14 sequential steps; with T6/T7 counted once). T1, T3 and T14 are off the path.

If the raised-deck work (T10, T11) is dropped, T12 can depend on T9 only, and the path shortens by two steps. T10 and T11 are the first things to cut.

## Manual checks

- [ ] T1 – DriveTest – drive up and down each ramp grade, brake and stop on it, steer from standstill on it – no slide or stall, parking brake holds, grade limit noted for the docs.
- [ ] T10 – DriveTest or a scratch scene – import a raised override bridge and drive over it – smooth ramp, no kink, robot stays on the deck.
- [ ] T16 – Augsburg_largeSim, Scene view – look at Gögginger Straße – deck at street level, rails and Localbahnstraße lowered, walls and railings at the cutting edge, no gaps in the ground.
- [ ] T16 – Augsburg_largeSim, Play – drive over the Gögginger deck with the stack running – LiDAR and stereo see the railings, robot crosses without a collision.
- [ ] T17 – Augsburg_largeSim, Play – reset to Spawn_SouthWest and Goal_SouthWest – robot spawns on allowed ground in the main component.
- [ ] T14 – Augsburg_largeSim, Play – click a minimap point on the deck edge – robot is placed on the surface.
- [ ] T18 – Augsburg_largeSim, Play with the new core pin – plan and drive a mission across the Gögginger bridge – the planner crosses it and no route runs through the cutting.

## Out of scope

- Core follow-ups in `delivery_bot_core` (separate cards): scan filter ground stage on slopes (an uphill ramp ahead is kept as an obstacle at
  0.515 / s m), stereo `ground_max_z` in the base_link frame, an optional map height layer (README topic table + core together), a slope profile
  for `slip_probe.py`, MCL check on a ramp, and the `ground.min_height` doc wording. Only the map PR and pin bump (T18) touch core.
- Tunnels as geometry or levels (Option C), and the sunken-trench idea: rejected. `tunnel=covered` (at grade) stays a separate one-line follow-up.
- Importing the dropped `layer=-1` waterways (17 under bridges in augsburg_large, 3 in augsburg) and their railings.
- Raised or humped short footbridges: they stay flat.
- Trams and cyclists on decks or in the cutting (routes stay at Y = 0), including both tram ways on the Gögginger bridge.
- Option C multi-level maps (a usable street under a deck) and Option D elevation data (DGM/DOM).
- Re-export and core map bumps for augsburg and augsburg_koe (only verified unchanged in T16).
- `railway=rail` classified as `Tram`, `building=bridge` skyways with `building:min_level`, `ZoneSource` not applying tram overrides (drive-by findings).
- Skyway footway `way/144017122` (no connecting ways) stays as it is.

## Rollback strategy

Revert the session branch. The new model is inert without a cutting or raised bridge, so flat output is byte-identical to before. If the
cutting misbehaves, remove the bridge entry from `overrides.json` and re-import augsburg_large (GUIDs stay stable). The export band falls back to
absolute behaviour where nothing lies above, so the old maps still export unchanged. The core pin bump (T18) is a separate commit and reverts alone.
