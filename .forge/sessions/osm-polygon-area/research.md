# Research — osm-polygon-area

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A, chunk mask: only 50 m chunks that lie completely inside the drawn polygon are imported and exported (brainstorm `## Decision`).

Paths and line numbers refer to the working tree of `forge/osm-bridges-tunnels` (22 Dec), which contains the newest importer code (bridge
model, cuttings, relative band). `main` lacks those changes; see open question 6.

## Code map

**Area definition and the wizard**

- `Assets/DeliveryBot/Scripts/CityImport/GeoJsonArea.cs` — parses GeoJSON into a bbox: all coordinates of all geometries go into one point
  list (`CollectGeometries`, :136-), giving bbox, origin (centre rounded to 5 decimals, :91-92), size; warns on several geometries
  (:113-117), on a non-rectangular polygon ("its bounding box is used", :118-121) and on a side > 1500 m (:123-128). No polygon is kept.
- `Assets/DeliveryBot/Scripts/CityImport/AreaFolderWriter.cs` — writes `area.json` (`BuildAreaJson`, :39), `overrides.json`
  (`{}`), `query.overpassql` (the bbox template).
- `Assets/DeliveryBot/Scripts/CityImport/OsmData.cs:224-262` — `AreaDefinition`: reads only `city`, `bbox`, `origin` from `area.json`
  (unknown keys are ignored today).
- `Assets/DeliveryBot/Editor/OsmAreaWizardWindow.cs:209-210` — preview chunk count from `ChunkGrid.FromArea(...).Count`; the wizard runs
  fetch → import → export (`ExportWithTempScene`).
- `Assets/City/Osm/<name>/area.json` — e.g. `augsburg_large`: `city`, `description`, `bbox{south,west,north,east}`, `origin{lat,lon}`,
  `query`, `attribution`.

**Chunk grid**

- `Assets/DeliveryBot/Scripts/CityImport/ChunkGrid.cs:62-151` — `ChunkSize = 50`; chunk borders are multiples of 50 m in the map frame
  (aligned to the origin, independent of the section). `Section` = bbox in map coordinates, `MinCol/MinRow` absolute, `Rows/Cols`,
  `ChunkBounds(row, col)` (full 50 m cell), `ClippedBounds` (cell ∩ section), `ChunkOf(x, y)` (clamped to the border chunk), names
  `rRR_cCC` from the grid's south-west chunk. `FromArea` projects the bbox corners (:91-96).

**Generators (all clip to the one axis-aligned `section` rect)**

- `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`
  - class doc :705-720: "Only the area of interest (the section bbox of the grid) is generated: lines are clipped to it (plus the stroke
    margin) and polygons are cut at its border … Ground is the only surface cut at chunk borders".
  - `section = grid.Section` (:814); polygons via `PolygonClip.ClipToRect(polygon.Outer, section)` (:916, :952); holes that cross the
    border are dropped with a problem line (:929-937); curb walls on section-border edges are left out (:1005-1008); lines via
    `LineBuffer.ClipPolyline(line, section.Expand(width * 0.5 + 1.0))` (:1042, :1189); shapes outside the section skipped (:1221).
  - Pieces are not cut per chunk: a piece gets the chunk of its bounds centre (`grid.ChunkOf`, :988-990), so long pieces span chunks.
  - `BuildGround` (:1326-) makes one ground piece per chunk from `grid.ClippedBounds(row, col)`, with water and cutting rings as holes.
- `Assets/DeliveryBot/Scripts/CityImport/ObstacleGenerator.cs` — same pattern: `section = grid.Section` (:270), footprints clipped with
  `ClipToRect` (:380, :415), border-crossing holes dropped (:393-402), walls on border edges omitted (tolerance :46).
- `Assets/DeliveryBot/Scripts/CityImport/Triangulator.cs:373-` — `PolygonClip`: `ClipToRect` (:406), `ClipSegment` (:434),
  `PointInPolygon` (:465), `SubtractFromRect` (:599). Only rectangle clipping exists; no general polygon clipper.
- `Assets/DeliveryBot/Scripts/CityImport/LineBuffer.cs:239` — `ClipPolyline(line, MapRect)`: rectangle only.
- `Assets/DeliveryBot/Scripts/CityImport/TramNetwork.cs` — routes from Tram-class ways (CityClassifier rule "tram" includes `railway=rail`,
  `CityClassifier.cs:156`). Segments clipped to the section by `ClipSegment` (:249); an edge is an entry/exit when clipped or on the section
  border (:275-276); routes run from a border entry to a border exit (doc :17-22); routes < 50 m dropped (:30). Called with
  `grid.Section` (`OsmCityImporter.cs:109`).
- Runtime trams: `TramAgent.Finished` when the tail leaves the route end (`TramAgent.cs:49`), then `TramSpawner` destroys it
  (`TramSpawner.cs:145-149`). So trams already appear and vanish at the section border today.

**Importer**

- `Assets/DeliveryBot/Editor/OsmCityImporter.cs:76-109` — parses `area.json`, builds `ChunkGrid.FromArea`, overrides, classification,
  `SurfaceGenerator.Generate(…, grid, bridgeOverrides)`, `ObstacleGenerator.Generate(…, grid, surfaces)`,
  `TramNetwork.Build(…, grid.Section, tramOverrides)`; `BuildGroups` groups meshes per chunk name (:211-) and writes
  `Generated/Chunk_<name>_<material>.asset` plus `tram_network.json`.

**Export**

- `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs`
  - `ZoneSource.Load` (:51-68) builds the surfaces again from the area folder with `ChunkGrid.FromArea` and the bridge overrides.
  - `Export` (:252-330): iterates every chunk of the grid; with `skipEmpty` skips chunks no collider footprint touches (:292); rasterises
    the full 50 m `ChunkBounds` (not clipped to the section); a chunk that is entirely unknown is not written (:302); the zone chunk is
    written exactly when the occupancy chunk is; the coarse maps cover the whole grid (Rows × Cols) and stay unknown / 0 where no chunk is
    written.
  - The grid for the export comes from the area folder (:223-224).

**Core (read-only, `ros2_ws/src/delivery_bot_core`)**

- `delivery_bot_map_server/delivery_bot_map_server/chunked_map.py:7-14` — "Chunks outside the grid, or without a file (no ground in
  them), are unknown"; zone layer: missing chunks are 0 ("no data"). `:117-119` rejects `chunk_files` outside the rows × cols grid.
  `README.md:16-40`: `map.yaml` lists `rows`, `cols`, `origin`, `chunks`, `chunk_files` (only the chunks that exist).

## Contracts to respect

- `area.json` keys and order as written by `AreaFolderWriter.BuildAreaJson`; `AreaFolderWriterTests.BuildAreaJson_ForAugsburgBbox_EqualsCommittedFile`
  pins the committed Augsburg file byte for byte.
- `ChunkGrid` naming contract (doc :49-61): names counted from the grid's south-west chunk, shared by importer, export and the core. The
  grid is derived from the bbox, so a mask over the same bbox keeps all names.
- `SurfaceGenerator.Generate(OsmData, CityClassification, GeoProjection, ChunkGrid, BridgeOverrides = null)` and
  `ObstacleGenerator.Generate(OsmData, CityClassification, GeoProjection, ChunkGrid, SurfaceResult = null)` are called from the importer,
  `ZoneSource.Load` and tests; `TramNetwork.Build(…, MapRect section, TramOverrides)` takes a rect, not a grid.
- Determinism: fixed piece order (class doc :716-719), sorted groups; maps without the new feature must stay byte-identical (the bridge
  session's convention; `ImportDeterminismTests` compare two runs and dump real maps).
- The export's chunk set rule ("written exactly when the fine chunk is written") and the core's `chunk_files` list.
- CLAUDE.md: the chunk size is shared by importer and export (EditorPrefs default and `ChunkGrid`); the city root stays at the world origin;
  never hand-edit `Generated/`; zone codes are append-only; `zones.allowed` equal in core.
- Scenes load their map by name through `SimMapLoader` (`/load_map`); spawn/goal waypoints must lie in allowed cells
  (`Assets/DeliveryBot/Tests/Editor/ZoneWaypointCensusTests.cs`, in `DeliveryBot.MapExport.Tests`, builds the zone raster in memory from
  the area folder).

## Tests at risk

- `Tests/Editor/CityImport/GeoJsonAreaTests.cs` — `SeveralGeometries_WarnAboutTheMerge`, `NonRectangularPolygon_Warns` assert today's
  bbox-merge behaviour; they change if a polygon is kept or extra features are rejected.
- `Tests/Editor/CityImport/AreaFolderWriterTests.cs` — `BuildAreaJson_ForAugsburgBbox_EqualsCommittedFile` (rect areas must keep the exact
  file), `Write_*`.
- `Tests/Editor/CityImport/ChunkGridTests.cs` — grid geometry and naming.
- `Tests/Editor/CityImport/SurfaceGeneratorTests.cs`, `ObstacleGeneratorTests.cs`, `TramNetworkTests.cs` — section clipping, border walls,
  border entries/exits; all assume a rect section.
- `Tests/Editor/CityImport/ImportDeterminismTests.cs` — two-run identity, real-map dumps and censuses (augsburg); rect maps must not change.
- `Tests/Editor/OccupancyMapExportTests.cs` — chunked export harness (`ExportChunked`), skip-empty, byte stability.
- `Tests/Editor/ZoneWaypointCensusTests.cs` — waypoints per scene.
- Baseline (22 Dec, after the Editor restart): all 1226 EditMode tests green when run per assembly; a single full-suite run times out
  (15 min) and hangs the CLI bridge.

## External constraints

- Overpass fetch: the query template uses `{{bbox}}` (`AreaFolderWriter`, `fetch_osm.py`); the snapshot bytes are pinned to the Python
  script's output (`OsmSnapshotWriter` round-trip test). Ways crossing the bbox come back whole.
- Size of the user's shape (`~/Downloads/untitled.geojson`, 22 Dec 10:38; copy in the session scratchpad): bbox about 1953 × 1776 m,
  40 × 36 = 1440 chunks; polygon 2.23 km²; **828 chunks completely inside** (2.07 km², 93 % of the polygon), about 135 cut by the edge,
  about 477 outside (sampled 10 × 10 per chunk). augsburg_large (720 chunks) took about 70 s to import and 1997 s to export with the
  relative band; 828 chunks scale to roughly 40 min of export.
- The GeoJSON holds a second feature: a 100-vertex polygon about 2 m wide at lon 10.9055, lat 48.3590 (inside the main polygon).
- The Gögginger bridge (about lat 48.36066, lon 10.89041) is inside the bbox and 37 m outside the polygon.
- ODbL attribution in `area.json` and `Assets/City/LICENSES.md` for a new derived map.

## Open questions

1. **Trams at the edge** (brainstorm Q2): routes already start and end at the section border today (trams appear and vanish there). Keep
   that behaviour at the mask edge, or drop routes that leave the mask?
2. **Extra features** (brainstorm Q3): reject a GeoJSON with more than one polygon, or ignore features below a size threshold with a
   warning? (The user's file has one stray 2 m polygon.)
3. **Barrier along the mask edge** (brainstorm Q4): streets and sidewalks end at the edge as open dead ends (the robot can drive off them
   onto nothing, since excluded chunks have no ground); add a collider barrier along the mask border, or rely on the planner (outside =
   unknown)?
4. **New area or replace** (brainstorm Q5): import the shape as a new area and scene (e.g. `augsburg_oldtown`, new `…Sim.unity`, core map
   PR), keeping `augsburg_large` as it is?
5. **Where the mask lives**: store the polygon in `area.json` and derive the chunk mask at import/export time, or also store the derived
   chunk list (makes hand edits per chunk possible)?
6. **Branch base**: `forge/osm-polygon-area` is cut from `main`, which lacks the unmerged bridge work that rewrote large parts of
   `SurfaceGenerator`/`ObstacleGenerator`/`ChunkedMapExport`. Base the polygon work on `forge/osm-bridges-tunnels` (merge that first, or
   rebase later), or keep it on `main` and resolve conflicts at merge?

## Answers

The user took the recommendations (22 Dec 2026):

1. Trams at the edge: keep today's behaviour; routes start and end where a track crosses the mask edge, and trams appear and vanish there.
2. Extra features: ignore tiny ones (below a size threshold) with a warning; reject the file if it has more than one real polygon.
3. Barrier: yes, a low collider barrier along the mask border in the scene, so the robot can't drive off the edge.
4. New area: import the shape as a new area `augsburg_oldtown` with its own scene and core map PR; `augsburg_large` stays as it is.
5. Mask storage: the polygon is stored in `area.json`; the chunk mask is derived from it at import and export (one source of truth).
6. Branch base: the session builds on `forge/osm-bridges-tunnels` (the bridge PR merges first, or this branch is rebased once it has).

## Drive-by observations

- `GeoJsonArea` merges all features into one bbox, so a stray feature far away would silently enlarge the area (the warning text is the only
  hint).
- The export rasterises full 50 m chunks even at the section border, where the outside part is unknown; a mask would make that waste larger
  for odd shapes unless skipped chunks are cheap.
- Runtime trams move at Y = 0 and only check their own track ahead (`TramAgent.FreeDistance`, `TramAgent.cs:163-182`), so tracks crossing
  at grade let trams overlap; with a lowered cutting they drive through the deck (the trigger of this session, see the bridge session).
