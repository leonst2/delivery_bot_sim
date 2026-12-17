# Plan — 108-sidewalk-zones

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option A from the brainstorm (sim issue #108, epic #103), with the answers in `research.md`. The chunked map export gets a second layer,
`zones`: a grid of small zone codes (sidewalk, marked crosswalk, traffic island, street, tram, water, ...) on the same grid, resolution and
origin as the occupancy map. The stack decides through a parameter which codes are allowed (default: sidewalk, marked crosswalk, traffic
island). The consumers (map server, costmap, planner, executive) are core work and are listed under Follow-ups (core); this plan covers
the sim repo only.

**Precondition:** session 103-maps3d-city T17 (overlap fixes in `SurfaceGenerator.cs` / `ObstacleGenerator.cs`, `AugsburgCity.prefab`,
`Generated/`) is done first on the same stack (this session's branch `forge/108-sidewalk-zones` is stacked on `forge/103-maps3d-city`).
No task here touches those files.

**Where the raster comes from:** the export re-runs `SurfaceGenerator` from the committed snapshot and rasterizes the resulting
`SurfacePiece` polygons. Why not at import time: the import would have to store the zones in the scene or the prefab, which churns
`Generated/` and `AugsburgCity.prefab` and ties zones to T17's regeneration. The export already owns the grid, chunks and index, the
generator is pure and deterministic, and the same snapshot gives the same pieces. Why not from the colliders: the importer groups meshes
by material, so the class is gone in the scene. Rasterization is pure polygon math (cell centre in polygon, holes honoured), not physics,
so it is fast and testable without a scene.

**Rules fixed here:** the piece with the highest `TopHeight` wins per cell; ties go to the higher class priority from the code table, then
the ordinal OSM key, then the kind. A cell no piece covers gets 0 (no data). The coarse map takes "allowed wins over forbidden" when
downsampling, so a 2 m marked crosswalk stays open at 0.25 m.

## Tasks

### T1: Add the zone code table

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ZoneCode.cs`

A pure class in the `DeliveryBot.CityImport` assembly, the single definition of the zone codes. 0 = no data / outside the city. It has one
code per ground class that matters, with unmarked crosswalk, marked crosswalk, traffic island, street, tram, meadow, water, bridge deck
with a sidewalk and background ground each distinct. It offers: the mapping from a `SurfacePiece` (class, `Marked`, bridge flag) to a
code, the class priority used for tie-breaks, the default allowed set, and the downsample priority used by the coarse rule (T5). Codes are
stable byte values, because they go straight into the PGM.

Why: one table the export, the tests and the README all refer to, so the core can document the same numbers.

### T2: Test the zone code table

- **Status**: done
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ZoneCodeTests.cs`

Check that every `CityClass` that can be a ground surface maps to a code, that codes are unique, non-zero and fit a byte, that the default
allowed set is exactly sidewalk, marked crosswalk, traffic island (and the sidewalk bridge deck), that unmarked crosswalk and `Ground` are
forbidden, and that the priority order is total (no two codes tie).

### T3: Rasterize surface pieces into a zone grid

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ZoneRasterizer.cs`

A pure rasterizer: surface pieces plus a grid window (origin, resolution, cell counts, as the export's `RasterSettings`/`ChunkGrid` give
them) in, a byte grid of zone codes out. Per cell centre it tests the piece polygons (outer ring minus holes), starting with a bounds
check so a chunk only looks at the pieces that overlap it, and keeps the winner by the rule in the Summary. A cell on a polygon edge
resolves by one fixed convention (documented in a comment). No `UnityEngine` physics, no randomness, no dependence on piece order in the
input list. Since 103 T17, `SurfacePiece.Polygon` still holds the uncut outline (only `Mesh` is cut by buildings), so the rasterizer
also takes the solid building footprints (the same `BuildingFootprintRule` T17 uses) and gives cells inside them a forbidden code, so a
street or sidewalk outline never shows as allowed under a building.

Why: this is the core of #108 and must be deterministic and independent of Unity so it runs in EditMode tests.

### T4: Test the zone rasterizer

- **Status**: done
- **Category**: test
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ZoneRasterizerTests.cs`

Small hand-made pieces, no snapshot:
- one polygon fills the expected cells, and the cell count matches the area within the edge convention;
- a hole stays 0 (or shows the piece below);
- overlaps: higher `TopHeight` wins; equal height goes to the class priority; equal class goes to the OSM key; shuffling the input order
  gives an identical grid;
- cells outside every piece are 0;
- a piece straddling a chunk border rasterizes identically from both chunks (no seam);
- a marked crosswalk strip crossing a street stays a crosswalk where it overlaps (it is higher than the street).

### T5: Add the coarse downsample rule

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ZoneDownsampler.cs`

A pure function that reduces a zone grid by an integer factor (5 cm to 0.25 m is 5, so 25 fine cells per coarse cell). Rule: if any fine
cell in the block holds an allowed code, the coarse cell takes the allowed code with the best downsample priority (so a narrow marked
crosswalk stays open); otherwise it takes the most frequent non-zero code, ties to the lower code; a block of only 0 stays 0. The rule is
documented in a comment and in T11's README text.

Why: "forbidden if any fine cell is forbidden" would close the edges of narrow crosswalks, and a path would no longer cross the street
at coarse resolution.

### T6: Test the coarse downsample rule

- **Status**: done
- **Category**: test
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ZoneDownsamplerTests.cs`

Cases: a 2 m wide crosswalk across a 6 m street stays a connected allowed band of at least 7 coarse cells; one allowed fine cell in a
forbidden block opens the coarse cell; two allowed codes in a block pick the priority one; an all-forbidden block takes the majority code
with the lower-code tie-break; a block of zeros stays 0; a grid size not divisible by the factor is handled the same way the occupancy
`Downsample` handles it.

### T7: Write the zone layer in the chunked export

- **Status**: done
- **Category**: implementation
- **Depends on**: T3, T5
- **Files**: `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs`, `Assets/DeliveryBot/Editor/MapExport/OccupancyGrid.cs`, `Assets/DeliveryBot/Editor/MapExport/OccupancyMapExportWindow.cs`

When the scene's city has an OSM snapshot (the area is named by the loaded city), the chunked export loads the snapshot, classification and
projection, runs `SurfaceGenerator` once, and rasterizes each chunk with `ZoneRasterizer`. It writes `zones/chunks/rRR_cCC.{pgm,yaml}` and
`zones/coarse.{pgm,yaml}` (coarse via `ZoneDownsampler`), on the same grid, origin and chunk set as the occupancy layer, and changes the
index to `layers: [zones]`. The zone YAML says in its comment which code table it uses. `OccupancyGrid` gets a writer path that stores
raw byte codes (not the occupancy inversion); the zone YAMLs carry `mode: raw` (the ROS map_server convention: cell value = pixel
value), so the core's loader can tell them from trinary maps. The window gets a "Write zones" toggle, on by default when a snapshot exists. Without a
snapshot (the hand-built city) nothing changes: `layers: []`, no `zones/` folder. Chunks that are entirely 0 are skipped the same way
empty occupancy chunks are, if the occupancy export does that; the choice must match so the layer's chunk set equals the map's.

Why: this is the deliverable the core's map server loads. Sharing `ChunkedMapExport` keeps the layers on one grid.

### T8: Test the zone export and the index

- **Status**: done
- **Category**: test
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs`

Update the index YAML test (it asserts `layers: []` today): with zones the index lists `layers: [zones]`, without a snapshot it still
lists none. New cases on a tiny synthetic city: the file layout and names of `zones/chunks` and `zones/coarse`, PGM values are the raw
codes, YAML resolution and origin equal the occupancy layer's, the set of chunks equals the occupancy set, and two exports of the same
input are byte-identical (determinism).

### T9: Check that every CitySim waypoint lies in an allowed zone

- **Status**: done
- **Category**: test
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Tests/Editor/ZoneWaypointCensusTests.cs`

An EditMode census: read the waypoint positions under `City/Waypoints` in `Scenes/CitySim.unity` (through `SimLocations`' model, opening
the scene additively and closing it again), rasterize the zones of the Augsburg snapshot at the cell of each point, and assert the code
is in the default allowed set. A failure lists the waypoint name, position and found code. If the scene cannot be opened in a test, the
implementer reads the positions via the setup that `SimLocations` uses and states the limit in the test's comment.

Why: research drive-by: the waypoints were placed by hand, and an unreachable goal would make every mission fail with no path.

### T10: Move waypoints that fail the census

- **Status**: done
- **Category**: chore
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Scenes/CitySim.unity`

Condition: if T9 reports waypoints outside the allowed zones, move each to the nearest allowed cell centre (preferring the middle of the
sidewalk), through the Editor, and rerun T9 until green. If T9 is green, this task changes nothing and is marked done with a note. Spawn
points are checked the same way if the census covers them.

### T11: Document the zone layer

- **Status**: done
- **Category**: docs
- **Depends on**: T8
- **Files**: `README.md`, `CLAUDE.md`

README: a "Zone layer" section in the OSM city and chunked map part (file layout, index `layers: [zones]`, the code table copied from
`ZoneCode`, the allowed default and that the stack makes the allowed set a parameter, the raster rule, the coarse "allowed wins" rule and
why); the topic table rows `/map/zones` and `/map/zones/coarse` lose the "proposal" mark (type `nav_msgs/OccupancyGrid`, cell values are
zone codes, transient local like `/map`), and the affected issues (#108, core#65, core#66) are named. CLAUDE.md: one gotcha line under the
static map export entry saying zones come from `SurfaceGenerator` pieces, not colliders, that the zone code table lives in `ZoneCode`,
and that changing codes needs the core parameter and README changed together.

### T12: Re-export Augsburg and record the path

- **Status**: done
- **Category**: chore
- **Depends on**: T10, T11
- **Files**: `.forge/sessions/108-sidewalk-zones/status.md`

Run Tools > City > Export Occupancy Map in chunked mode on `CitySim` with the zone layer on. The output goes outside the repo, and the
core maps folder takes it later in a core commit. This task writes only the export path, the date, the snapshot, the chunk count of both
layers and the exported checksum of `index.yaml` into `status.md`. Run the export twice and record that the outputs are byte-identical.

### T13: Make the drivable surfaces level

- **Status**: done
- **Category**: implementation
- **Depends on**: T12
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`, `Assets/City/Augsburg/Generated/`, `Assets/City/Augsburg/import-summary.txt`, `Assets/City/Augsburg/AugsburgCity.prefab`, `Assets/DeliveryBot/Scenes/CitySim.unity`, `README.md`, `CLAUDE.md`

Added 2026-12-17 on the user's request: the 0.05 m raised sidewalk slabs tilt the robot at spawn (a wheel on the slab, a wheel on the
street) and the user wants street, sidewalk and the rest at the same height. The slab top drops to a few millimetres, just above the
crosswalk height, so the fixed stacking order (and with it the zone raster) stays unchanged; curb faces of that height carry no meaning
any more and are dropped if the generator would otherwise emit degenerate walls. Re-import Augsburg, move the CitySim waypoints down to
the new surface height, re-export the chunked map (with zones) and record the export path in `status.md` (the core copy is a core-repo
follow-up). Docs: the curb wording in README (friction table, "curbs stay drivable") and the CLAUDE.md obstacle-band sentence.

Why: the robot must start level and drive across sidewalk/street borders without a step.

### T14: Hold the robot still at standstill

- **Status**: pending
- **Category**: implementation
- **Depends on**: T13
- **Files**: `Assets/DeliveryBot/Scripts/DeliveryBotDrive.cs`, `README.md`

Added 2026-12-17 from the user's Play test: after T13 the mission reset fails with "robot not at rest after 5.0 s" (|v| 1-3 mm/s).
At Spawn_West the wheels stand across the millimetre steps of street, crosswalk paint and sidewalk (0.15° roll), and with no command
the hub motors only damp the wheel speed, so the robot creeps. A parking brake on the rear wheels (position hold at standstill with a
zero command, released as soon as a speed is commanded; rear only, so the front wheels stay free while the steering turns) stops it.
README: the drive dynamics paragraph mentions the brake.

Why: a reset must settle on any slightly uneven ground, and a parked robot must not roll.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                                           |
| ----- | ------ | ---------- | --------------------------------------------------------------- |
| B1    | T1     | sequential | Code table; everything depends                                  |
| B2    | T2     | sequential | Tests for T1                                                    |
| B3    | T3     | sequential | Rasterizer                                                      |
| B4    | T4     | sequential | Tests for T3                                                    |
| B5    | T5     | sequential | Coarse rule                                                     |
| B6    | T6     | sequential | Tests for T5                                                    |
| B7    | T7     | sequential | Export (needs T3 and T5)                                        |
| B8    | T8, T9 | sequential | Disjoint files; Mode B runs them one after another              |
| B9    | T10    | sequential | Scene change, only if T9 fails                                  |
| B10   | T11    | sequential | Docs                                                            |
| B11   | T12    | sequential | Final export, `status.md` only                                 |
| B12   | T13    | sequential | Level surfaces (added 2026-12-17), re-import and re-export      |
| B13   | T14    | sequential | Parking brake (added 2026-12-17)                                |

## Critical path

T1 → T3 → T7 → T9 → T10 → T12 (6 tasks). T5, T6, T8 and T11 hang off it.

## Manual checks

- [ ] T7 – Unity, Tools > City > Export Occupancy Map, chunked, CitySim – run the export – a `zones/` folder with chunks and `coarse.pgm` appears and `index.yaml` shows `layers: [zones]`.
- [ ] T7 – any image viewer – open `zones/coarse.pgm` – sidewalks and crosswalks form a connected network, streets are a different value, and marked crosswalks connect the sidewalks on both sides.
- [ ] T10 – CitySim, Scene view – look at the waypoints – each sits on a sidewalk, crosswalk or island.
- [ ] T12 – shell – `diff -r` of the two exports – no differences.

## Out of scope

- **Follow-ups (core)** in `delivery_bot_core`, each its own change there (the submodule is a protected path); the pin is bumped here
  afterwards:
  1. Map server: load the `zones` layer from the index and publish `/map/zones` (window, same switching and hysteresis as `/map`) and
     `/map/zones/coarse` (latched), `nav_msgs/OccupancyGrid` with the zone codes as values. A map without `layers` publishes nothing.
  2. Costmap: a zone layer with a parameter for the allowed codes; every other non-zero code (and 0 outside the map) becomes lethal in the
     cached static part, once per window switch. The performance test must stay within the 50 Hz step budget.
  3. Planner: merge `/map/zones/coarse` into `coarse_costs` so the coarse search avoids forbidden cells too, with the matching `coarse.*`
     parameter for the allowed codes.
  4. Executive: snap a goal in a forbidden cell to the nearest allowed cell within 5 m, else refuse it with a clear message. Needs
     `/map/zones` there.
  5. Maps folder: replace the Augsburg export in core `maps/augsburg` with the T12 output (zone layer included).
  6. Step controller arc check (core#66) stays deferred until #109 shows tracking errors leaving the zone.
- Soft zone costs (brainstorm Option D) stay a parameter of core item 2.
- Violation measurement (#109).
- A Scene-view zone overlay (the importer groups by material, so class debugging in the scene isn't possible).
- Zones for the hand-built city (`CityTest`): it has no snapshot and keeps `layers: []`.

## Rollback strategy

The layer is additive. The occupancy files and `/map` are untouched, so the stack ignores `zones/` until the core consumes it. To undo,
revert the session's commits (export code, tests, docs, scene waypoints) and re-export; an index without `layers` behaves as today. The
waypoint moves in T10 are an isolated commit.
