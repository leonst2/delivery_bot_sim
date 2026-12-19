# Research — 103-maps3d-city

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option B: generate the navigable city in the Unity editor from an OpenStreetMap snapshot (Overpass), with classes,
colliders, materials and a zone layer that agree by construction (epic #103; data source changed from maps3d.io).

## Code map

### Data (sample fetched 2026-12-14, first section)

- `.forge/sessions/103-maps3d-city/section.geojson` — first section: rectangle lon 10.89730–10.90568, lat
  48.35765–48.36025, about 620 × 290 m (central Augsburg). The file also holds a ~1 m circle drawn by accident.
- `.forge/sessions/103-maps3d-city/overpass-section.overpassql` — the query for that section (bbox form);
  `overpass-query.overpassql` + `area.geojson` — the whole drawn area (2.2 × 2.0 km, 2.65 km², polygon form).
- Overpass returns OSM JSON (`out body; >; out skel qt;`): 5,815 nodes, 1,093 ways, 7 relations, 892 KB. Ways that
  cross the bbox come back whole, so geometry extends past the section. GeoJSON is only produced by overpass-turbo's
  export (osmtogeojson), not by the API.
- Tag findings in the section (counts):
  - **highway ways:** footway 162, service 94, path 67, secondary 36, steps 30, residential 13, living_street 11,
    cycleway 8, platform 7, unclassified 4, tertiary 3, pedestrian 2. Width on 19 of 437, lanes on 46.
  - **sidewalks:** 30 `footway=sidewalk` ways; on streets `sidewalk=separate` (8) plus `sidewalk:left/right=separate`
    (10/22), `sidewalk=both` 8, `right` 2, `no` 6, `sidewalk:left=yes` 3.
  - **crossings:** 37 `highway=crossing` nodes — `crossing=traffic_signals` + `crossing:markings=dashes` 31,
    `uncontrolled` + dashes 1, `unmarked` + `no` 5; 8 `footway=crossing` ways (uncontrolled, dashes);
    11 `railway=tram_crossing` nodes; 24 `highway=traffic_signals` nodes.
  - **areas:** `area:highway=traffic_island` 34 ways + 1 relation, `area:highway=footway` 1.
  - **tram:** 45 `railway=tram` ways (in the streets), 5 platforms.
  - **buildings:** 205 (apartments 88, garage 45, yes 31, roof 10, …, `building=bridge` 1); `building:levels` on
    103, `height` on 1.
  - **water:** 25 `waterway` ways (stream), 24 of them underground (`tunnel=culvert`/`yes` or `layer<0`); canal and
    stream relations 4; 1 `natural=water` area; 1 weir.
  - **bridges/tunnels:** 6 highway ways with `bridge=*`, 2 `man_made=bridge` outlines; 9 highway ways underground;
    `layer` on 44 ways.
  - **green:** `landuse=grass` 31 (+4 `grass;gravel`), flowerbed 3, `leisure=park` 6 + 1 relation, playground 4,
    garden 3, pitch 1; `natural=tree` nodes 197, tree_row 6, wood 2.
  - **barriers:** fence 24, hedge 22, `barrier=kerb` ways 22 (+6 nodes), retaining_wall 15, wall 7, bollard 13,
    gates 14; `kerb=lowered` 13 nodes.
  - **street furniture:** bench 40, vending_machine 12, waste_basket 9, bicycle_parking 5, `highway=street_lamp` 77.
  - **surface:** on 370 ways — asphalt 182, paving_stones 76, sett 60, pebblestone 13, concrete 10, compacted 6, …

### Unity: today's city and the tools around it

- `Assets/City/City.prefab` — hand-built city (58 objects): Ground, `Plane` (streets, MeshCollider), `Block_0..3`
  (BoxCollider), houses `House_<b>_<A..C>`, `Markings` with `Crosswalk*`, `TrafficLights`, `Waypoints` (spawn/goal
  points). Its `Waypoints` child carries `SimLocations`.
- `Assets/City/LICENSES.md` — table of third-party assets (currently none).
- `Assets/DeliveryBot/Scenes/CitySim.unity` — main scene; references the City prefab instance (line ~1680).
- `Assets/DeliveryBot/Editor/CitySurfaceBuilder.cs` — `Tools > City > Build Surfaces`: generates textures,
  materials and physics materials into `Assets/City/Surfaces` (stable GUIDs, idempotent), then assigns them in
  `City.prefab` **by object name** (`Plane`, `Block_0..3`, exactly 4 `Crosswalk*`), logging an error and
  `ok = false` when a name is missing (`CitySurfaceBuilder.cs:186-230`).
- `Assets/DeliveryBot/Scripts/CitySurfaces/` (asmdef `DeliveryBot.CitySurfaces`) — `SurfacePatterns` (procedural
  slab/asphalt textures, seeded), `SurfaceTiling` (tiling for the fixed `BlockTopSize`/`StreetPlaneSize`).
- `Assets/DeliveryBot/Editor/MapExport/` (asmdef `DeliveryBot.MapExport.Editor`, Editor only, refs ROS-TCP-Connector):
  - `OccupancyMapExportWindow.cs` — `Tools > City > Export Occupancy Map`; writes `map.pgm`/`map.yaml` and 20 m
    benchmark tiles (`SaveTiles`, `:139-151`).
  - `OccupancyMapRasterizer.cs` — `CollectStaticColliders` (all enabled non-trigger colliders, minus `Robot`,
    `Dynamic`, Ignore Raycast; `:54-59`, `:85-95`), `FootprintOf`, `CreateGrid`, `Rasterize`: **per cell** one
    `OverlapBox` in the obstacle band and one downward `Raycast` for ground (no ground → unknown) (`:136-174`).
  - `OccupancyGrid.cs` — grid, `Crop`, `Count`, `Save`.
- `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs` — spawn (tag `Respawn`) and goal (tag `Finish`) points are
  the direct children of `City/Waypoints`; ids are GameObject names (`Goal_School`, `Spawn_West`, …).
- `Assets/DeliveryBot/Scripts/SimScenario.cs` + `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/*.json` (8
  scenarios) — static obstacles and cyclist routes in **map coordinates of the current city** (e.g.
  `static_obstacles.json`: "South street", x −15.06, y −1.91).
- `Assets/DeliveryBot/Scripts/DynamicObjectSpawner.cs`, `CyclistAgent.cs` — cyclists on the `Dynamic` layer,
  following scenario waypoints.
- `Assets/DeliveryBot/Scripts/MinimapPanel.cs` — renders the city top-down; view = `mapBoundsMin/Max` (default
  ±50 m, `:50-51`) grown to the static collider bounds when `autoFitBounds` (`:419-430`).
- `Assets/DeliveryBot/Scripts/Mission/` (asmdef `DeliveryBot.Mission`) — `MissionResult` (JsonUtility, public
  fields), `MissionStats`, `MissionEvaluator`: where #109's violation numbers would be reported.

### Core (read-only here; changes are follow-ups in delivery_bot_core)

- `delivery_bot_map_server` (Python) — publishes latched `/map` from `maps/city/map.{pgm,yaml}` (2000 × 2000,
  0.05 m, origin −50, −50) and serves `/load_map`; `maps/city/tiles/` benchmark tiles; `test/test_city_map.py`
  tests the bundled map. CLI `dbot-map` (validate, crop, downsample, diff, render).
- `/map` consumers: `delivery_bot_costmap` (`costmap_node.cpp:187`; republishes the **whole** map as latched
  `/costmap/global` on every `/costmap/update`, `:204`), `delivery_bot_localization` (MCL likelihood field: "about
  0.7 s for the 2000 × 2000 city map", 4 MB), `delivery_bot_tracker` (static-point rejection), and
  `delivery_bot_evaluation` (static clearance).
- `delivery_bot_planner` — reads `/costmap/global` (`planner_node.cpp:45,90`); costs: footprint swept check,
  `occupied_threshold` 100 for the planner, unknown is lethal (`unknown_is_lethal` true).

## Contracts to respect

- **Map frame:** map origin = Unity world origin; axes FLU (x = Unity +Z, y = Unity −X), converted only via
  `To<FLU>()` (`OccupancyMapRasterizer.cs:79-82`). The city root stays at the world origin (CLAUDE.md).
- **Map format** (map_server README): P5 PGM 0 = occupied / 254 = free / 205 = unknown, image row 0 = highest y,
  `negate: 0`, `occupied_thresh: 0.65`, `free_thresh: 0.1`, origin yaw 0 (costmap requires it).
- **Obstacle band** 0.08–0.6 m above Unity Y = 0; curbs 0.05 m; ground = something the down-raycast hits, otherwise
  unknown (`RasterSettings`, `OccupancyMapRasterizer.cs:136-174`). Water without a floor therefore exports as
  unknown, which the planner treats as lethal.
- **Layers:** `Robot` (8), `Dynamic` (9); everything else with a solid collider is map content.
- **Determinism:** same scene → byte-identical export; generated assets keep stable GUIDs (`CitySurfaceBuilder`
  loads and updates in place).
- **Topic table** (README "ROS interface", `README.md:84`) fixes names/types; a zone layer topic is a README table
  change plus core issue edits (#108, core#65, core#66).
- **Friction table** (`README.md:466-480`): tyres `Rubber` 1.0 Multiply, so the ground material's friction is the
  effective one.
- **Assemblies:** code under test needs its own asmdef (test assemblies can't reference `Assembly-CSharp-Editor`);
  existing pattern: runtime/pure asmdef under `Scripts/<Topic>` + editor asmdef + `Tests/Editor/<Topic>`.
- **Protected:** `ros2_ws/src/delivery_bot_core/` (map files, map server, planner live there), `RosMessages/`.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs` (asmdef `DeliveryBot.MapExport.Tests`) — rasterizer
  and grid behaviour; changes if export gains a zone raster or tiling/size changes.
- `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfacePatternsTests.cs`, `SurfaceTilingTests.cs` — tiling assumes
  the fixed block/street sizes.
- `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs` — loads `Assets/City/City.prefab` and expects its
  spawn/goal children.
- `Assets/DeliveryBot/Tests/Editor/Minimap/*` — view fitting (bounds defaults ±50 m).
- Scenario JSONs — coordinates only make sense in the current city.
- Core: `delivery_bot_map_server/test/test_city_map.py` (bundled map), costmap/localization timings documented for
  2000 × 2000.

## External constraints

- **Overpass API** (overpass-api.de): free, fair-use; one section query took seconds. Results change as OSM is
  edited, so reproducible imports need a committed snapshot.
- **License:** OSM data is ODbL; attribution "© OpenStreetMap contributors". Derived databases (occupancy and zone
  rasters) fall under share-alike.
- **JSON parsing in Unity:** `JsonUtility` can't read OSM JSON's free-form `tags` objects. `com.unity.nuget.newtonsoft-json`
  3.2.1 is present only as a dependency of `com.unity.ai.assistant` (`Packages/packages-lock.json:9-20`), not pinned
  in `manifest.json`.
- **Sizes:** the section at 0.05 m is 12,400 × 5,780 ≈ 72 M cells (≈ 72 MB per `OccupancyGrid` message) vs 4 M today
  (×18). The whole area is ≈ 44,000 × 39,000 ≈ 1.7 G cells. Effects with today's code: the costmap republishes the
  whole global grid on every `/costmap/update` (each grid step), MCL's field build scales with cells (0.7 s → ~13 s
  estimated), the Unity export rasterizes per cell with physics queries, and the PGM files live in the core repo.
- **Projection:** at 600 m extent a local tangent-plane projection (equirectangular around the origin) errs < 1 cm;
  Unity float precision at ±600 m is ~0.06 mm.
- **OSM modelling gaps:** streets are centre lines (width must be defaulted per class or from `lanes`); building
  heights mostly from `building:levels`; underground ways (`tunnel`, `layer<0`) must not become surface geometry;
  ways extend past the section bbox.

## Open questions

1. **Map size:** the 620 × 290 m section is 18× today's map at 0.05 m. Should the first import (a) cover a smaller
   part of the section, about 200 × 200 m (16 M cells), (b) keep the full section at 0.1 m (18 M cells), or (c) keep
   the full section at 0.05 m and make the core consumers (costmap republish, MCL field) scale, which is a core card?
2. **Old city:** does the hand-built `City.prefab` stay as a second, small test city (its scenarios, spawn/goal tests
   and the bundled core map depend on it), or does the OSM city replace it in CitySim?
3. **Spawn/goal points and scenarios for the new city:** placed by hand in the generated city, or generated from OSM
   (for example named shops/amenities as goals)? The 8 scenarios would need new coordinates or a per-city split.
4. **Zone layer contract** (brainstorm Q4): new latched `/map/zones` as `nav_msgs/OccupancyGrid` with class codes,
   or a custom message in `delivery_bot_interfaces`?
5. **Licence** (brainstorm Q5): OK that the exported map files in delivery_bot_core are ODbL?
6. **JSON:** pin `com.unity.nuget.newtonsoft-json` explicitly in `manifest.json`, or read the snapshot with a small
   own parser?
7. **Snapshot format and place:** commit Overpass's raw OSM JSON (892 KB for the section, needs multipolygon
   assembly for the 7 relations in the importer) or an overpass-turbo GeoJSON export (relations already assembled,
   but a manual export step); and where (`Assets/City/Osm/`)?

## Drive-by observations

- `CitySurfaceBuilder` hard-codes the hand-built city's object names and counts (exactly 4 crosswalks), so it can't
  serve a second city without a change in how it finds objects.
- `MinimapPanel` defaults its bounds to ±50 m; with `autoFitBounds` it grows to colliders, fine for larger maps but
  the render texture resolution may not be.

## Answers (2026-12-15)

1. **Map size:** the whole section (620 × 290 m) at 0.05 m, **chunked**: 50 m chunks exported by Unity; the stack loads
   a chunk's 5 cm grid only when it is the robot's chunk or one of the 4 adjacent ones, and the costmap covers only
   that window. The global route is planned on a coarse 0.25 m map of the whole city. Tracked in #113 (export) and
   delivery_bot_core#73 (map server, costmap, planner).
2. **Old city:** stays as a small test city in its own scene; the OSM city goes into CitySim.
3. **Spawn/goal points:** placed by hand; scenarios get a per-city split. Choosing them on the map is #112 (later).
4. **Zone layer:** latched `/map/zones`, `nav_msgs/OccupancyGrid` with class codes (session for #108).
5. **Licence:** ODbL for the exported maps is fine; attribution in both repos.
6. **JSON:** pin `com.unity.nuget.newtonsoft-json` in `manifest.json`.
7. **Snapshot:** raw Overpass OSM JSON, fetched by a script, committed under `Assets/City/Osm/`; the importer assembles
   multipolygons.

Also filed for later: #111 (minimap generated from the imported city), #112 (choose spawn and goal on the map).
