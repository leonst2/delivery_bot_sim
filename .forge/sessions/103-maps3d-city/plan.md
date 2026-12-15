# Plan — 103-maps3d-city

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option B from the brainstorm (epic #103), with the answers in `research.md`. The Unity editor generates the
navigable city from a committed OpenStreetMap snapshot (Overpass, central Augsburg, the 620 × 290 m section in
`section.geojson`). This covers #104 (fetch + import), #105 (classification), #106 (surfaces, curbs, water,
bridges, obstacles, colliders) and #107 (materials). The static map is exported in 50 m chunks plus a coarse
0.25 m route map (#113), so the stack only loads the 5 cm grid around the robot. The stack side of that is
delivery_bot_core#73, built in the core repo between T11 and T14; see Out of scope.

The pure logic lives in a new asmdef, `DeliveryBot.CityImport`, with EditMode tests:
- parsing, projection, ring assembly, classification
- buffering, triangulation, surface and obstacle generation
- the chunk grid

The importer and the material assignment are thin editor code on top. CitySim gets the generated city and
hand-placed spawn and goal points. The hand-built city moves to a test scene, scenarios are split per city, and
each scene loads its own map through `/load_map`.

## Tasks

### T1: Pin Newtonsoft JSON

- **Status**: done
- **Category**: chore
- **Depends on**: none
- **Files**: `Packages/manifest.json`, `Packages/packages-lock.json`

Add `com.unity.nuget.newtonsoft-json` 3.2.2 (the version Unity already resolves) to the manifest. Why: the OSM snapshot has free-form `tags` objects that
`JsonUtility` can't read. Today the package is only a transitive dependency of the AI Assistant package, so it would
disappear with it.

### T2: Add the OSM fetch script and the Augsburg snapshot

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `scripts/fetch_osm.py`, `Assets/City/Osm/augsburg/area.json`, `Assets/City/Osm/augsburg/query.overpassql`, `Assets/City/Osm/augsburg/snapshot.osm.json`, `Assets/City/LICENSES.md`
- **Creates directory**: true

**The script** uses only the Python standard library. It reads an area definition with:
- the city id
- the bbox of the section
- the projection origin: lat/lon at the section's centre, rounded to 1e-5°
- the query template, taken from `overpass-section.overpassql`

It posts the query to Overpass with a generic user agent, then sorts the elements by type and id and writes the
snapshot with stable formatting. Overpass's `timestamp_osm_base` and copyright notice are kept in it.

**Why:** the snapshot makes imports reproducible, because OSM changes daily, and the importer never goes online.
LICENSES.md gets the OSM entry: source, area, snapshot date, "© OpenStreetMap contributors", ODbL, and a note that
the exported maps are derived data.

### T3: Add the CityImport model: parsing, projection, rings, classification

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/DeliveryBot.CityImport.asmdef`, `Assets/DeliveryBot/Scripts/CityImport/OsmData.cs`, `Assets/DeliveryBot/Scripts/CityImport/GeoProjection.cs`, `Assets/DeliveryBot/Scripts/CityImport/RingAssembler.cs`, `Assets/DeliveryBot/Scripts/CityImport/CityClass.cs`, `Assets/DeliveryBot/Scripts/CityImport/CityClassifier.cs`, `Assets/City/Osm/augsburg/overrides.json`
- **Creates directory**: true

A new asmdef, autoReferenced, with no `UnityEditor` dependency. It references Newtonsoft and ROS-TCP-Connector for
`FLU`.

- **Parsing:** OSM JSON into nodes, ways and relations, in id order.
- **Projection:** local equirectangular around the origin, to map metres (x east, y north). Map ↔ Unity goes only
  through `To<FLU>()` / `From<FLU>()`.
- **Rings:** multipolygon relations are assembled into outer and inner rings. Ways are joined end to end, and
  orientation is normalised.
- **Underground filter:** elements with `tunnel` or a negative `layer` are left out.
- **Classes:** street, sidewalk, crosswalk (marked / unmarked), traffic island, tram, meadow/park, water, bridge,
  building, vegetation, barrier, furniture, steps, ground.
- **Classifier:** one ordered tag→class table. "Marked" means `crossing:markings` is present and not `no`, or
  `crossing=marked/zebra/traffic_signals` without `markings=no`. Overrides come from `overrides.json`, keyed by
  `type/id`. It produces a summary of unclassified elements, sorted by id.

Why: everything the robot and the map depend on is decided here, deterministically and testably (#105).

### T4: Test the CityImport model

- **Status**: done
- **Category**: test
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/DeliveryBot.CityImport.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/CityImport/OsmDataTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/GeoProjectionTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/RingAssemblerTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/CityClassifierTests.cs`
- **Creates directory**: true

Small inline OSM fixtures, no network:
- **Parsing:** nodes, ways and relations; missing tags.
- **Projection:** a known distance at Augsburg's latitude (within 1 cm over 600 m); the axis directions in Unity.
- **Rings:** split outer ways joined, inner holes, an open ring rejected.
- **Classification:** every class from real tag combinations of the sample (`sidewalk=separate` streets, dashed
  traffic-signal crossings, unmarked crossings, traffic islands, trams); underground ways dropped.
- **Overrides:** applied by id, and they survive a re-run; the unclassified summary.

### T5: Generate surfaces and the chunk grid

- **Status**: done
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/LineBuffer.cs`, `Assets/DeliveryBot/Scripts/CityImport/Triangulator.cs`, `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`, `Assets/DeliveryBot/Scripts/CityImport/ChunkGrid.cs`

Pure geometry: polygons and triangle meshes in map coordinates, plus the class and surface tag of each.

- **Buffering:** a line is buffered to a polygon with joined corners.
- **Triangulation:** ear clipping with holes, deterministic vertex order.
- **Streets:** buffered to a width: `width` when tagged, otherwise `lanes` × 3.0 m, otherwise a default per class
  (secondary 9, tertiary 7, residential/unclassified 6, living street 5, service 4 m; values in one table).
- **Sidewalks:** `footway=sidewalk` lines buffered to 2.0 m and raised 0.05 m as slabs with side faces (the curb).
  Streets with `sidewalk=both/left/right` (not `separate`) get generated strips along their edges.
- **Crosswalks:** a strip 3 m wide across the street at each crossing node, or along each crossing way, flagged
  marked or unmarked.
- **Areas:** traffic islands raised like sidewalks; meadows, parks and squares as flat areas.
- **Ground and water:** the base ground of each chunk, with water polygons cut out as holes. Water itself is a
  surface without a collider.
- **Bridges:** decks at street level with railings along the edges where they cross water.
- **Overlaps:** a fixed height order (ground 0, area +1 mm, street +2 mm, crosswalk +3 mm; sidewalks and islands
  0.05 m). Each walkable surface has its own collider and the top one carries the wheel.

**Chunk grid:** 50 m chunks aligned to the map origin, with the index ↔ bounds math and the `rRR_cCC` naming. The
export (T11) and the importer's grouping (T10) share it. Geometry is cut at chunk borders only for the ground.

### T6: Test surfaces and the chunk grid

- **Status**: done
- **Category**: test
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/LineBufferTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/TriangulatorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ChunkGridTests.cs`

- **Buffer:** width, corners, a U-turn line.
- **Triangulator:** area preserved, holes, collinear points, identical output on a repeat.
- **Street widths:** from tags and from defaults.
- **Sidewalk height:** 0.05 m, which must stay below the 0.08 m band.
- **Crosswalk:** placement and marked flag.
- **Water:** a hole leaves no ground.
- **Height order:** respected.
- **Chunk grid:** indices for negative coordinates, borders, names.

### T7: Generate obstacles

- **Status**: done
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ObstacleGenerator.cs`

- **Buildings:** extruded from their footprints (outer ring minus holes); height = `height`, else `building:levels` ×
  3 m, else 10 m. `building=roof` becomes a roof slab 3 m up, no walls, so it isn't a wall in the map.
- **Trees:** nodes become 0.3 m trunks plus a crown without a collider; `tree_row` lines get trees every 8 m.
- **Lines:** walls, fences, hedges and retaining walls become thin boxes. `barrier=kerb` lines are skipped, because
  the sidewalk slab is the curb.
- **Point obstacles:** bollards, benches, waste baskets, bicycle parking, vending machines, street lamps and poles
  become small boxes or cylinders.
- **Steps:** buffered and raised 0.3 m, an obstacle.

All of it is static (map content). Why: the occupancy map and the LiDAR need these obstacles where they really are
(#106).

### T8: Test obstacles and import determinism

- **Status**: done
- **Category**: test
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ObstacleGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ImportDeterminismTests.cs`

- **Obstacles:** building heights from the tags and defaults; roofs without walls; inner courtyards stay open; tree
  rows spaced; kerb lines skipped; steps above the obstacle band.
- **Determinism:** the full pipeline (T3, T5, T7) run twice on a fixture made from the committed snapshot's first
  elements gives identical vertex and index arrays.

### T9: Add materials for every surface class

- **Status**: done
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/CitySurfaces/SurfacePatterns.cs`, `Assets/DeliveryBot/Scripts/CitySurfaces/SurfaceCatalog.cs`, `Assets/DeliveryBot/Editor/CitySurfaceBuilder.cs`, `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfaceCatalogTests.cs`, `Assets/City/Surfaces/`

**`SurfaceCatalog`** (pure) maps a class plus the OSM `surface` tag to a material name and a friction pair:
- asphalt
- paving stones / concrete slabs
- sett / cobblestone
- grass
- water
- curb
- bridge deck
- building
- crosswalk paint
- generic ground

**`SurfacePatterns`** gets seeded generators for the new textures.

**`CitySurfaceBuilder`** builds the new materials and physics materials in `Assets/City/Surfaces` the same way as
today: in place, with stable GUIDs. It exposes a lookup by catalog name for the importer. The name-based assignment
for the hand-built `City.prefab` stays unchanged.

Friction values follow the README's ground table. New grounds get values in the same range, with grass lower
(0.55 / 0.5); the README table is updated in T15. Why: #107. The importer (T10) assigns by class through this lookup.

### T10: Add the OSM city importer and generate the Augsburg city

- **Status**: done
- **Category**: implementation
- **Depends on**: T4, T6, T8, T9
- **Files**: `Assets/DeliveryBot/Editor/OsmCityImporter.cs`, `Assets/City/Augsburg/AugsburgCity.prefab`, `Assets/City/Augsburg/Generated/`, `Assets/City/Augsburg/import-summary.txt`
- **Creates directory**: true

**Tools > City > Import OSM Map** runs T3, T5 and T7 on the area's snapshot. It writes:
- one mesh asset per chunk and class under `Generated/`, named by chunk and class, updated in place (stable GUIDs)
- `AugsburgCity.prefab`, root at the world origin, children `Chunk_rRR_cCC/<Class>`, with MeshColliders for walkable
  surfaces and obstacles
- the import summary: element counts per class and the unclassified list

**Layers and materials:** everything is on Default (static map content), with materials from T9's lookup. Moving
things are never generated.

**Re-import:** a second run must leave git clean. Hand-placed objects are not part of the generated prefab.

The file lives in `Assembly-CSharp-Editor` because it calls `CitySurfaceBuilder`; all logic it calls is in the
tested asmdef. Run it once and commit the generated city.

### T11: Export the map in chunks with a coarse route map

- **Status**: done
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Editor/MapExport/DeliveryBot.MapExport.Editor.asmdef`, `Assets/DeliveryBot/Editor/MapExport/OccupancyGrid.cs`, `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs`, `Assets/DeliveryBot/Editor/MapExport/OccupancyMapExportWindow.cs`, `Assets/DeliveryBot/Tests/Editor/DeliveryBot.MapExport.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs`

The export window gets a "Chunked (50 m)" mode (#113). It rasterizes chunk by chunk with the existing
`OccupancyMapRasterizer.Rasterize`, using T5's `ChunkGrid`, so memory stays at one chunk. It writes:
- `chunks/rRR_cCC.{pgm,yaml}` for every chunk with any ground
- `coarse.{pgm,yaml}` at 0.25 m, built from each fine chunk with `OccupancyGrid`'s new block downsample (occupied if
  any cell is occupied, else unknown if any cell is unknown, else free; the same rule as core's `dbot-map downsample`)
- an index `map.yaml` with `format: chunked`, `chunk_size`, `rows`, `cols`, `resolution`, `origin`, the coarse file,
  and an empty `layers` list reserved for zones (#108)

The single-file mode stays for the test city.

Tests cover:
- the downsample rule
- the chunk file set and index
- identical bytes across two exports of a test scene

After this task: export the Augsburg map and build delivery_bot_core#73 in the core repo (see Out of scope).

### T16: Fill building interiors in the collision map

- **Status**: done
- **Category**: implementation
- **Depends on**: T10, T11
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ObstacleGenerator.cs`, `Assets/DeliveryBot/Editor/OsmCityImporter.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ObstacleGeneratorTests.cs`, `Assets/City/Augsburg/AugsburgCity.prefab`, `Assets/City/Augsburg/Generated/`, `Assets/City/Augsburg/import-summary.txt`

Added after T11's review (user decision 2026-12-15): buildings rasterise hollow, because a non-convex MeshCollider is
only a shell, so the export sees a 1-cell outline with free cells inside.

- **Generator:** every building with walls (not `building=roof`) also gets a fill piece: its footprint (outer ring
  minus holes, so courtyards stay open), from the building base to base + 0.3 m, with a collider only and no
  visible mesh. A building whose base is above the obstacle band gets no fill (it is a passage-like overhang).
- **Importer:** fill pieces go into a per-chunk collider-only group (MeshCollider, no MeshRenderer), on the default
  layer like the other static content, with stable asset names.
- **Tests:** a fill piece exists per walled building, spans the footprint, keeps courtyard holes open, is absent for
  roofs, and the pipeline stays deterministic.
- **Re-import and re-export:** re-run Tools > City > Import OSM Map (twice: no git diff the second time) and the
  chunked export (twice: byte-identical); building interiors are occupied in the coarse map.

### T12: Filter scenarios per city in the mission setup model

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionSetupModel.cs`

A pure filter in `MissionSetupModel`: given the scenario names with their cities and the current city, it returns
the selectable list. "none" always stays. A scenario without a city stays in every city. The order is stable, and a
refill keeps the previous choice by name as today. Why: the hand-built city's 8 scenarios have coordinates that only
make sense there. `MissionSetupPanel` uses the filter in T14.

### T13: Test scenario filtering per city

- **Status**: done
- **Category**: test
- **Depends on**: T12
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionSetupModelTests.cs`

Tests cover:
- "none" kept
- scenarios without a city kept
- other cities' scenarios removed
- order stable
- the previous choice kept, or the fallback when it was filtered out

### T14: Wire the cities into scenes and load each scene's map

- **Status**: done
- **Category**: implementation
- **Depends on**: T10, T11, T12
- **Files**: `Assets/DeliveryBot/Scripts/SimMapLoader.cs`, `Assets/DeliveryBot/Scripts/SimScenario.cs`, `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/cyclist_crossing.json`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/cyclist_oncoming.json`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/cyclist_overtaking.json`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/empty_street.json`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/multi_stop.json`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/narrow_passage.json`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/static_obstacles.json`, `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/u_turn.json`, `Assets/DeliveryBot/Scenes/CitySim.unity`, `Assets/DeliveryBot/Scenes/CityTest.unity`

**`SimMapLoader`** (scene component): it holds the scene's map name (`city` for the test city, `augsburg` for CitySim).
Once `RosBridgeStatus.IsConnected`, it calls `/load_map` with that name once per connection and logs the response.
It is the scene's city id for scenario filtering.

**Scenarios:** `SimScenario` gains a `city` field (empty = any city). The 8 existing scenarios are set to `city`.
`MissionSetupPanel` lists only the scenarios of the current scene's city, through T12's filter.

**Scenes:**
- `CityTest.unity`: a copy of today's CitySim with the hand-built city and `SimMapLoader("city")`.
- `CitySim.unity`: gets the `AugsburgCity` instance plus a hand-placed `Waypoints` object with `SimLocations` (3
  spawns and 3 goals on sidewalks, spread over several chunks, at least one goal more than 100 m from a spawn), and
  `SimMapLoader("augsburg")`.
- Build Settings stay CitySim only.

Depends on the `/load_map` by name from delivery_bot_core#73.

### T15: Document the OSM import, chunked map and new materials

- **Status**: done
- **Category**: docs
- **Depends on**: T14
- **Files**: `README.md`, `CLAUDE.md`

**README:**
- the OSM workflow (fetch script → snapshot → Import OSM Map → Build Surfaces → chunked export → core map)
- the chunked map (50 m chunks, coarse 0.25 m route map, the 5 active chunks)
- the friction table with the new grounds
- the topic table: `/map` is the active window; `/map/coarse` is new
- the scenes (CitySim = Augsburg, CityTest = hand-built)

**CLAUDE.md gotchas:**
- re-import keeps GUIDs; generated files are never edited by hand
- the chunk size is shared by the importer and the export
- each scene loads its map by name
- the OSM licence

The issues affected by the topic-table change (#108, core#65, core#66) are edited to match. Part of #110.

### T17: Resolve overlapping generated geometry

- **Status**: pending
- **Category**: implementation
- **Depends on**: T16
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`, `Assets/DeliveryBot/Scripts/CityImport/ObstacleGenerator.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ObstacleGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ImportDeterminismTests.cs`, `Assets/City/Augsburg/AugsburgCity.prefab`, `Assets/City/Augsburg/Generated/`, `Assets/City/Augsburg/import-summary.txt`

Added after the user's Play-mode test (2026-12-15): "some obstacles are glitched into others". A census on the
Augsburg snapshot found streets, sidewalks and meadows reaching into building footprints (about 320 m2 in total),
line barriers (walls, fences, hedges) running into buildings, steps and each other, and a few point obstacles
(lamps, hedges) inside buildings. Buildings are authoritative, because their footprints are the most precise data.

- **Surfaces:** walkable and street surfaces are clipped by building footprints, so no surface lies under a building.
  Ground keeps its role as the base. Courtyards stay open.
- **Line barriers:** walls, fences and hedges are cut where they enter a building footprint. Where two barriers or a
  barrier and steps overlap, a fixed rule keeps one: the higher one, ties by OSM key.
- **Point obstacles:** trees, furniture and lamps whose footprint intersects a building are dropped and counted in
  the import summary. A tree crown (visual only) is shrunk so it doesn't reach into a building wall.
- **Tests:** an overlap census over the committed snapshot finds no collider pieces overlapping by more than 0.1 m,
  except a building inside another building (left as is, reported), and no surface under a building. Determinism
  holds.
- **Re-import and re-export:** re-import twice (no git diff the second time), chunked export twice (byte-identical).
  The new export replaces `maps/augsburg` on the core branch `feat/73-chunked-map` (a separate commit there).

## Execution batches

| Batch | Tasks          | Strategy   | Notes                                                                    |
| ----- | -------------- | ---------- | ------------------------------------------------------------------------ |
| B1    | T1, T2         | parallel   | Disjoint files; run one after another (Mode B)                            |
| B2    | T3, T4         | sequential | Model, then its tests                                                    |
| B3    | T5, T6         | sequential | Surfaces and chunk grid, then tests                                      |
| B4    | T7, T8, T9     | sequential | T9 only needs T3 but shares nothing; kept in order for Mode B            |
| B5    | T10, T11       | sequential | Import the city, then the chunked export; then core#73 in the core repo |
| B5a   | T16            | sequential | Building fill (after T11 review); then the export core#73 uses           |
| B5b   | T17            | sequential | Overlap fixes from the user's test; then re-export for core#73         |
| B6    | T12, T13       | sequential | Scenario filter and its tests (independent of the city)                  |
| B7    | T14, T15       | sequential | Needs core#73's `/load_map` by name                                      |

## Critical path

T1 → T3 → T5 → T7 → T8 → T10 → T14 → T15 (8 tasks), plus delivery_bot_core#73 between T11 and T14.

## Manual checks

- [ ] T10 – CitySim – Scene view over the section – streets, raised sidewalks, crosswalks, buildings, trees and water look right against the OSM map; no ground in water
- [ ] T10 – Tools > City > Import OSM Map twice – git shows no changes after the second run
- [ ] T11 – Tools > City > Export Occupancy Map (chunked) twice – identical files; coarse map rendered with `dbot-map render` matches the city
- [ ] T16 – coarse map: building interiors are occupied, courtyards free
- [ ] T14 – CitySim Play (stack running core#73) – `/load_map augsburg` succeeds; `/map` is about 150 × 150 m and moves when the robot crosses chunk borders
- [ ] T14 – CitySim Play – mission from a spawn to a goal more than 100 m away reaches the goal; costmap update times near today's
- [ ] T14 – CitySim Play – robot drives up and down the 0.05 m curbs without getting stuck
- [ ] T14 – CityTest Play – an old scenario runs on the old map as before

## Out of scope

- **delivery_bot_core#73** (map server chunk loading, active window, coarse map, `/load_map` by name, costmap window,
  planner on the coarse map, `maps/augsburg/`). Built in the core repo on its own branch, after T11's export, with
  its own PR. Afterwards the submodule pin bump is a separate chore commit here (protected path).
- Zones and sidewalk-only planning: #108, delivery_bot_core#65, delivery_bot_core#66 (next session; the export's
  `layers` entry is reserved).
- Zone-violation measurement: #109.
- Minimap from the imported city: #111.
- Choosing spawn and goal on the map: #112.
- Importing the whole drawn area (2.2 × 2.0 km); dynamic actors (cyclists) in the new city; real terrain heights.

## Rollback strategy

Revert the session's merge commit. The hand-built city and its map stay untouched in CityTest and in core
`maps/city`, so reverting CitySim's scene change and the scenario field restores today's behaviour. On the core
side, the single-file map format keeps working, so core#73 can stay merged.
