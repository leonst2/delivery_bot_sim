# Research — 108-sidewalk-zones

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: the Unity export writes the zones as a second chunked layer (5 cm chunks + 0.25 m coarse). The map server publishes it as
`/map/zones` (same window as `/map`) and `/map/zones/coarse`, and the costmap makes forbidden cells lethal, so both planner searches avoid
them. Picked by Claude on the user's instruction (2026-12-15).

## Code map

### Sim (this repo)

- `Assets/DeliveryBot/Scripts/CityImport/CityClass.cs`: the `CityClass` enum. Ground 2, Street 3, Sidewalk 4, Crosswalk 5 (with
  `Classification.Marked`), TrafficIsland 6, Tram 7, Meadow 8, Water 9, Bridge 10, Building 11, Vegetation 12, Barrier 13, Furniture 14,
  Steps 15. The sidewalk class already covers footways, paths, pedestrian zones and platforms.
- `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`:
  - `SurfaceGenerator.Generate(OsmData, CityClassification, GeoProjection, ChunkGrid)` (l. 260) returns the `SurfacePiece`s.
  - `SurfacePiece` (l. 156) has Class, Kind, Surface, Marked, OsmKey, BaseHeight, TopHeight, HasCollider, IsBridge, Row, Col, Bounds,
    Polygon and Mesh.
  - The background fill is `Class = Ground, Kind = "chunk-ground"` (l. 815), one piece per chunk with water cut out. It covers everything
    OSM doesn't describe (courtyards, unmapped grass).
  - Overlaps are resolved by fixed heights, so the piece with the highest `TopHeight` is the one the wheel touches. T17 (session 103)
    clips surfaces with building footprints.
- `Assets/DeliveryBot/Editor/OsmCityImporter.cs`: groups meshes per chunk and **material** (`Group`, l. 247), not per class. The class is
  therefore lost in the scene: an asphalt sidewalk and a street share the `Asphalt` group. Zones can't be read back from the colliders.
- `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs`:
  - `Export(RasterSettings, ChunkGrid, directory, comment, …)` (l. 62) rasterizes the colliders chunk by chunk with
    `OccupancyMapRasterizer.Rasterize` (OverlapBox + ground ray per cell) and writes the coarse map with `Downsample`/`Blit`.
  - `IndexYaml` (l. 125) writes `layers: []`, which is reserved for #108.
- `Assets/DeliveryBot/Editor/MapExport/OccupancyGrid.cs`: the grid and PGM/YAML writer used by both exports.
- Tests: `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs` (export/index format) and
  `Assets/DeliveryBot/Tests/Editor/CityImport/` (generator tests, including the determinism test).

### Core (`delivery_bot_core`, branch base `feat/73-chunked-map` until PR #74 merges)

- `delivery_bot_map_server/delivery_bot_map_server/chunked_map.py`:
  - `load_index` reads the index.
  - `ChunkedMap.window(centre)` builds the 3×3 window from the chunks, with the diagonal corners taken from the upsampled coarse map.
  - `ChunkTracker` adds hysteresis.
  - A zone layer can reuse the same index, active set and window code with another file prefix.
- `delivery_bot_map_server/delivery_bot_map_server/map_server.py`:
  - publishes `/map` and `/map/coarse` (latched)
  - switches windows in a worker thread, with a generation counter
  - `/load_map` resolves a name against `maps_dir`
- `delivery_bot_costmap/include/delivery_bot_costmap/costmap2d.hpp`:
  - `Costmap2D::set_static_map(const Grid &)` computes `static_layer` + inflation once and caches it.
  - `update(observation, tracks)` copies the cache and re-inflates only the region the observation and the tracks can reach.
  - A zone layer fits as a second input to the cached static part: forbidden cells added once per window switch, at no cost per step.
- `delivery_bot_costmap/include/delivery_bot_costmap/layers.hpp`: `static_layer`, `classify`, `apply_observation`, `apply_track_*` and
  `combine_max`.
- `delivery_bot_costmap/src/costmap_node.cpp`: `/map` subscription (l. 187), `on_map` → `set_static_map` (l. 240–251), and since core#73
  a re-apply of the observation and tracks.
- `delivery_bot_planner/src/planner_node.cpp`:
  - Fine search on `/costmap/global` (`map_topic`).
  - Coarse search on `coarse_costs()` from `/map/coarse` (l. 99–104), with `coarse.*` parameters that mirror the costmap's.
  - The coarse search would ignore the zones unless `/map/zones/coarse` is merged into `coarse_costs`.
  - `check_request` (l. 324) refuses the goal with `ERROR_NO_PATH` when there is no planner. A goal inside a lethal cell then has no path.
- `delivery_bot_planner/src/coarse_route.cpp`: `coarse_costs(map, params)`, `nests` and `overlay`. This is the place to merge the coarse
  zones.
- `delivery_bot_executive/delivery_bot_executive/executive.py`: `/goal_pose` → `_on_goal_pose` (l. 234), `/navigate_to_goal`. There is no
  goal snapping today.
- The step controller (`delivery_bot_step_controller`, Rust) and the safety node take no map input. They follow `/plan`, so they keep to
  the zones only to the extent the path does. That is the core#66 part, and it is optional here.
- MCL (`delivery_bot_localization`) must keep using `/map` only. Zones aren't geometry, and marking them occupied in `/map` would corrupt
  the likelihood field. That is why the zones need their own topic.

## Contracts to respect

The index's `layers` key is written today as `layers: []`. The proposal is a list of layer names, each with its files under
`<layer>/chunks/rRR_cCC.{pgm,yaml}` and `<layer>/coarse.{pgm,yaml}`, on the same grid, resolution and origin as the map.

Zone cell values in the PGM. In occupancy terms, `100` is forbidden, `0` is allowed and `-1` is no data (outside the city).

```
Costmap2D::set_static_map(const Grid & map);              // today
Grid coarse_costs(const Grid & map, const CostmapParams&); // planner, coarse_route.hpp
```

The topic names `/map/zones` and `/map/zones/coarse` are marked as proposals in the README (session 103 T15). The README table and the
affected issues (#108, core#65, core#66) change together.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs`: the index YAML test asserts `layers: []`, so it changes.
- `Assets/DeliveryBot/Tests/Editor/CityImport/ImportDeterminismTests.cs`: unaffected unless the importer changes.
- Core:
  - `delivery_bot_map_server/test/test_chunked_map.py` and `test_map_server_node.py` need new zone cases. The existing ones must still
    pass for a map without layers.
  - `delivery_bot_costmap/test/test_costmap2d.cpp`, `test_node.py` and `test_performance.cpp`: the zone layer must not slow down
    `update` (the 50 Hz step budget).
  - `delivery_bot_planner/test/test_coarse_route.cpp` and `test_planner_node.cpp`: the coarse costs gain a zone overlay.
- The stereo timing test fails on Docker for macOS. That failure is pre-existing and unrelated.

## External constraints

- **Export time and size.**
  - The zone raster is 2 bits of information per cell. As PGM it costs as much as the occupancy chunks: about 72 M cells, ~1 MB per chunk.
  - Rasterizing polygons (point-in-polygon per cell, top piece by height) is pure C# and much faster than physics queries.
- **Determinism.** The zone of a cell must come from a fixed rule: highest `TopHeight` wins, and ties go to the larger class priority,
  then the OSM key.
- **Hard zones and street crossings.**
  - Marked crosswalks must connect two sidewalks across the street. If a crosswalk strip stops short of the sidewalk polygon (a curb
    gap), no path exists.
  - The coarse map at 0.25 m must keep a 2 m crosswalk open. Downsampling by "forbidden if any fine cell is forbidden" would close the
    edges of narrow crosswalks. The coarse rule therefore needs "allowed if any fine cell is allowed".
- **Inflation.** If forbidden cells are lethal *and* inflated with the 1 m radius, a 2 m sidewalk keeps a cost > 0 everywhere. That is
  still passable, because inflation never adds lethal cells (inscribed radius 0). It pushes the path to the middle of the sidewalk, which
  is wanted.

## Open questions

Answered by Claude per the user's instruction; the plan uses these answers:

1. **Is background ground allowed?** No. Reading the code changed the brainstorm default: `chunk-ground` is everything OSM doesn't
   describe, including unmapped grass, and the screenshot shows the robot leaving onto exactly that. Allowed = Sidewalk, marked Crosswalk,
   TrafficIsland, and bridge decks carrying a sidewalk. All other classes are forbidden, Ground included. Plazas are already Sidewalk
   (`highway=pedestrian`).
2. **Where does the raster come from?** From the `SurfacePiece`s (SurfaceGenerator rerun from the snapshot inside the export), not from
   the colliders, because the importer groups by material.
3. **Goal snapping?** In the executive: a goal in a forbidden cell moves to the nearest allowed cell within 5 m, else it is refused with a
   clear message. It is a separate task and needs `/map/zones` in the executive.
4. **Step controller arc check (core#66)?** Deferred. The planner already keeps the path on allowed cells. #109 (zone-violation
   measurement) will show whether tracking errors leave the zone.
5. **Hand-built test city:** it has no zones (no `layers`), and everything behaves as today.

## Drive-by observations

- `OsmCityImporter` groups by material, so per-class debugging in the scene isn't possible. A `Zone` overlay mesh for the Scene view
  could come later.
- `MissionController` waypoints were placed by hand on sidewalks. After the zones exist, they should be checked against them (the census
  could assert it).
