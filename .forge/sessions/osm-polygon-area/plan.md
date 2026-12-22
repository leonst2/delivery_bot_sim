# Plan — osm-polygon-area

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option A (chunk mask): a New Map from GeoJSON may keep one drawn polygon. The polygon is stored in `area.json`; the set of 50 m chunks that
lie completely inside it (the mask) is derived from it at import and export time. Surfaces, obstacles and tram routes are clipped to the mask,
excluded chunks get no ground, no geometry and no export file, and a low collider barrier runs along the mask border so the robot cannot
leave it. Areas without a polygon take today's code path and must stay byte-identical (`area.json`, import output, export). The user's
old-town shape becomes the new area `augsburg_oldtown` with its own city, scene `Augsburg_oldtownSim` and a core map PR (lead task, core work
itself is a follow-up in `delivery_bot_core`). `augsburg_large` is unchanged. The session builds on the bridge work of
`forge/osm-bridges-tunnels` (research answer 6). Mode B: tasks run one after another; parallel batches only document independence.

Test runs: always per assembly (`DeliveryBot.CityImport.Tests`, `DeliveryBot.MapExport.Tests`, ...), never the full EditMode suite in one
run (it times out after 15 min and hangs the Unity CLI bridge).

## Tasks

### T1: Add AreaMask (polygon to included chunk set)

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/AreaMask.cs`

A pure class in the CityImport assembly. From a polygon in map coordinates and a chunk grid's bounds it decides per chunk whether the 50 m
cell lies completely inside the polygon (all corners inside and no polygon edge crossing the cell; boundary touching counts as inside only
when the cell is not cut). It exposes: is chunk included, the included chunks in a fixed row-major order, the border edges between included
and excluded cells (for the barrier), and clipping helpers that cut a polygon or polyline to the union of included cells by reusing the
existing rect clippers per cell and `SubtractFromRect`. Deterministic, no randomness. Rationale: one place for the mask logic that
importer, export and tests share.

### T2: Test AreaMask

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/AreaMaskTests.cs`

EditMode tests: full square, L-shape staircase, diagonal edge (cells touched by the edge are out), concave notch, cell exactly on the edge,
border edge listing, clipping of a piece spanning an included and an excluded cell. Run only the `DeliveryBot.CityImport.Tests` assembly.

### T3: Keep one polygon in GeoJsonArea

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/GeoJsonArea.cs`

`GeoJsonArea` keeps the outer ring of a single polygon (in lat/lon) in its result next to the bbox, origin and size. Features whose bbox is
below a size threshold (for example a few metres, the stray 2 m circle) are ignored with a warning. If more than one real polygon remains, the
file is rejected with a clear error. An axis-aligned rectangle yields no polygon, so rectangle input stays exactly as today (including the
bbox, origin and warnings). A polygon with holes keeps its outer ring and warns that holes are ignored. Replaces the "merge everything into
one bbox" and "bounding box is used" behaviour for polygons.

### T4: Test GeoJsonArea polygon handling

- **Status**: pending
- **Category**: test
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/GeoJsonAreaTests.cs`

Update `SeveralGeometries_WarnAboutTheMerge` and `NonRectangularPolygon_Warns` to the new rules; add cases: polygon kept, rectangle gives no
polygon, tiny stray feature ignored with a warning, two real polygons rejected, bbox of the real polygon not enlarged by a stray feature, and a
fixture shaped like the user's file (20-vertex polygon plus 100-vertex 2 m circle). Run `DeliveryBot.CityImport.Tests` only.

### T5: Store and read the polygon in area.json

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/AreaFolderWriter.cs`, `Assets/DeliveryBot/Scripts/CityImport/OsmData.cs`

`AreaFolderWriter.BuildAreaJson` writes a `polygon` key (list of lat/lon points, invariant culture, fixed order and precision) only when the
area has one; without a polygon the output is byte-identical to today (the committed Augsburg file test pins it). `AreaDefinition` in
`OsmData.cs` reads the optional key (absent = none). The chunk mask is not stored (research answer 5). The overpass query template stays the
bbox query.

### T6: Test area.json polygon round trip

- **Status**: pending
- **Category**: test
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/AreaFolderWriterTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/OsmDataTests.cs`

Rectangle area: `BuildAreaJson_ForAugsburgBbox_EqualsCommittedFile` still passes unchanged. Polygon area: write then parse gives the same
points; older `area.json` files without the key parse with no polygon; deterministic text. Run `DeliveryBot.CityImport.Tests` only.

### T7: Give ChunkGrid an optional mask

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1, T5
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ChunkGrid.cs`

`ChunkGrid.FromArea` builds an `AreaMask` from the area's polygon (projected into the map frame) and exposes it, plus `IsIncluded(row, col)`
and the list of included chunks. Names, origin, rows and cols are unchanged (still derived from the bbox), so all chunk names stay stable. With
no polygon the mask is null and every chunk counts as included, so existing callers and all signatures (`SurfaceGenerator.Generate`,
`ObstacleGenerator.Generate`, `ZoneSource.Load`) keep working without a parameter change.

### T8: Test ChunkGrid mask

- **Status**: pending
- **Category**: test
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ChunkGridTests.cs`

Grids without polygon behave as before; with a polygon the included count and names match hand-computed cases, names equal those of the
unmasked grid, `ChunkOf` and `ClippedBounds` unchanged. Run `DeliveryBot.CityImport.Tests` only.

### T9: Clip surfaces to the chunk mask

- **Status**: pending
- **Category**: implementation
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`

When the grid has a mask: `BuildGround` makes no ground for excluded chunks; polygons and lines are clipped to the mask union after the
section clip (stroke margin handled as at the section border); pieces that end up empty are dropped; curb walls are omitted on mask-border
edges like on section-border edges; holes crossing the mask border are dropped with a problem line as today. Piece order stays fixed and
deterministic. Without a mask the code path and output are untouched. Cutting rings and bridge decks that cross the mask border are clipped
like other polygons; a bridge model cut by the border must not produce gaps inside the mask.

### T10: Test masked surfaces

- **Status**: pending
- **Category**: test
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`

Cases: ground only in included chunks, a road crossing the mask edge ends exactly at it, a polygon straddling a staircase corner, a hole
crossing the border, no pieces outside the mask, unmasked output equal to the previous result. Run `DeliveryBot.CityImport.Tests` only.

### T11: Clip obstacles to the mask and add the border barrier

- **Status**: pending
- **Category**: implementation
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/ObstacleGenerator.cs`

Building footprints and other obstacles are clipped to the mask union; walls on mask-border edges are omitted like on section-border edges.
New: a low collider-only barrier along every border edge between included and excluded chunks (from `AreaMask`), placed just inside the mask,
thick enough and high enough to fall into the export's 0.08–0.6 m obstacle band and to stop the robot, with no visible mesh requirement.
Barrier pieces are assigned to chunks by the existing rule and carry a name/class that the export treats as static map content. Only when the
grid has a mask; the barrier lies on included ground, so it never sticks into an excluded chunk.

### T12: Test masked obstacles and barrier

- **Status**: pending
- **Category**: test
- **Depends on**: T11
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ObstacleGeneratorTests.cs`

Cases: footprint cut at a staircase corner, barrier covers exactly the border edges (concave and convex corners closed, no gaps), barrier
inside included chunks only, height inside the obstacle band, no barrier without a mask, unmasked output unchanged. Run
`DeliveryBot.CityImport.Tests` only.

### T13: Cut tram routes at the mask

- **Status**: pending
- **Category**: implementation
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/TramNetwork.cs`

`TramNetwork.Build` additionally takes the optional mask (default null, existing callers keep compiling). Track segments are clipped to the
mask union; an edge counts as entry/exit where the track crosses the mask edge, the same as at the section border today (research answer 1).
Routes shorter than 50 m after the cut are dropped; a track that leaves and re-enters the mask yields separate routes. Without a mask the
output is unchanged.

### T14: Test masked tram routes

- **Status**: pending
- **Category**: test
- **Depends on**: T13
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/TramNetworkTests.cs`

Cases: a track crossing the mask edge gets an entry/exit there, a track leaving and re-entering gives two routes, a short remainder is
dropped, unmasked output unchanged. Run `DeliveryBot.CityImport.Tests` only.

### T15: Wire the mask into the importer

- **Status**: pending
- **Category**: implementation
- **Depends on**: T9, T11, T13
- **Files**: `Assets/DeliveryBot/Editor/OsmCityImporter.cs`

The importer passes the area's mask to the tram network, skips excluded chunks in `BuildGroups` (no `Chunk_*` assets or GameObjects for
them), adds mask statistics (included, excluded and cut chunk counts, polygon area) to `import-summary.txt` only for masked maps, and keeps
the city root at the world origin. A rectangle area produces byte-identical output and summary.

### T16: Skip excluded chunks in the export

- **Status**: pending
- **Category**: implementation
- **Depends on**: T7, T9
- **Files**: `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs`

`Export` skips excluded chunks before rasterising (cheap, no collider query); the zone chunk follows the occupancy chunk as today, so
`chunk_files` lists included chunks only and the coarse maps stay unknown / 0 outside. `ZoneSource.Load` builds its surfaces from the same
masked grid so the zone raster and the occupancy map agree. The rows × cols grid and origin in `map.yaml` stay those of the bbox (core
requirement). Export without a mask is unchanged.

### T17: Test the masked export

- **Status**: pending
- **Category**: test
- **Depends on**: T15, T16
- **Files**: `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs`

Chunked export of a small masked scene: no file for excluded chunks, `chunk_files` equals the included set with data, barrier cells occupied
along the mask border, zone and occupancy chunk sets equal, unmasked export byte-stable. Run `DeliveryBot.MapExport.Tests` only.

### T18: Test masked import determinism

- **Status**: pending
- **Category**: test
- **Depends on**: T15
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/ImportDeterminismTests.cs`

Two runs on a masked synthetic area are identical; the real Augsburg maps (`augsburg`, `augsburg_koe`, `augsburg_large` dumps and censuses)
are unchanged, which proves rectangle areas stay byte-identical. Run `DeliveryBot.CityImport.Tests` only.

### T19: Show the mask in the wizard

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3, T5, T7
- **Files**: `Assets/DeliveryBot/Editor/OsmAreaWizardWindow.cs`

The New Map from GeoJSON window passes the polygon from `GeoJsonArea` to the area writer, shows the number of included chunks next to the bbox
chunk count (and the share of the polygon area they cover), shows the stray-feature and rejection messages, and keeps rectangle input
working as before. Fetch, import and export stay one run.

### T20: Create the augsburg_oldtown area and city

- **Status**: pending
- **Category**: chore
- **Depends on**: T15, T16, T17, T18, T19
- **Files**: `Assets/City/Osm/augsburg_oldtown/area.json`, `Assets/City/Osm/augsburg_oldtown/query.overpassql`, `Assets/City/Osm/augsburg_oldtown/overrides.json`, `Assets/City/Osm/augsburg_oldtown/snapshot.osm.json`, `Assets/City/Augsburg_oldtown/Augsburg_oldtownCity.prefab`, `Assets/City/Augsburg_oldtown/import-summary.txt`, `Assets/City/Augsburg_oldtown/Generated`
- **Creates directory**: true

Run Tools > City > New Map from GeoJSON with the user's old-town file (copy in the session scratchpad: `geo/old-town.geojson`), name
`augsburg_oldtown`. Expect about 828 included chunks, the Gögginger bridge and the rail yard outside, the stray circle ignored with a warning.
Commit the output unchanged (never hand-edit `Generated/`). The wizard's export goes to the git-ignored `Build/maps/augsburg_oldtown/`;
about 40 min. Stray `Assets/City/Osm/augsburg_big*` is not part of this task.

### T21: Add the Augsburg_oldtownSim scene

- **Status**: pending
- **Category**: implementation
- **Depends on**: T20
- **Files**: `Assets/DeliveryBot/Scenes/Augsburg_oldtownSim.unity`

Copy of the Augsburg_largeSim pattern: city instance replaced with the old-town prefab at the origin, `SimMapLoader` map name
`augsburg_oldtown`, spawn/goal waypoints taken from the Augsburg ones that lie inside the mask (re-projected) plus a few new pairs, all on
sidewalk inside included chunks, away from the barrier, oriented along the sidewalk (one-off editor script, not committed); mission timeout
set for the area size. Not added to Build Settings. CitySim and the other scenes are unchanged.

### T22: Census the new scene

- **Status**: pending
- **Category**: test
- **Depends on**: T21
- **Files**: `Assets/DeliveryBot/Tests/Editor/ZoneWaypointCensusTests.cs`

New test case for Augsburg_oldtownSim / `augsburg_oldtown`: every spawn and goal lies in an allowed zone cell inside the mask. Run
`DeliveryBot.MapExport.Tests` only.

### T23: LICENSES and docs

- **Status**: pending
- **Category**: docs
- **Depends on**: T20
- **Files**: `Assets/City/LICENSES.md`, `README.md`, `CLAUDE.md`

LICENSES.md row and attribution for `augsburg_oldtown`; README: the polygon key in `area.json`, the chunk-mask rule (100 % inside, derived),
stray-feature rule, tram behaviour at the mask edge, the border barrier, export chunk skipping, the new scene in the OSM import section;
CLAUDE.md: scene list entry for `Augsburg_oldtownSim` and a one-line OSM city gotcha on the mask and barrier. No topic or message changes, so no
topic table task.

### T24: Core map PR and pin bump (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T21, T22, T23
- **Files**: `.forge/sessions/osm-polygon-area/status.md`

Lead task, like osm-bridges-tunnels/T18. Check the export from T20 in `Build/maps/augsburg_oldtown/` (or re-run Tools > City > Export
Occupancy Map chunked), check its warnings, copy the maps into the core's `delivery_bot_map_server/maps/augsburg_oldtown/` in
`delivery_bot_core` (plus setup.py and the spawn points of the new scene as in earlier map PRs), run its chunked-map tests and
`scripts/check_core_build.sh`, open the core PR. After the merge: bump the pin (committed by the lead, not a file of this task), rebuild the
image, `/load_map augsburg_oldtown`. The submodule is never edited from this repo.

## Execution batches

| Batch | Tasks               | Strategy   | Notes                                                    |
| ----- | ------------------- | ---------- | -------------------------------------------------------- |
| B1    | T1, T3              | parallel   | Mask class, GeoJSON polygon; disjoint files              |
| B2    | T2, T4, T5          | parallel   | Tests for T1/T3; area.json read/write                    |
| B3    | T6, T7              | parallel   | Tests for T5; ChunkGrid mask (needs T1, T5)              |
| B4    | T8, T9, T11, T13    | parallel   | Grid test, surfaces, obstacles + barrier, trams          |
| B5    | T10, T12, T14, T16, T19 | parallel | Their tests; export skip; wizard                       |
| B6    | T15                 | sequential | Importer wiring                                          |
| B7    | T17, T18            | parallel   | Export and determinism tests                             |
| B8    | T20                 | sequential | Generate area and city (long run)                        |
| B9    | T21                 | sequential | Scene                                                    |
| B10   | T22, T23            | parallel   | Census, docs                                             |
| B11   | T24                 | sequential | Core map PR, pin bump (lead)                             |

## Critical path

T1 → T7 → T9 → T15 → T18 → T20 → T21 → T22 → T24 (9 tasks). T3 → T5 → T7 is an equally long entry (T5 needs T3, T7 needs T5): T3 → T5 → T7 →
T9 → T15 → T18 → T20 → T21 → T22 → T24 is 10 tasks and is the longest chain. T20 also holds a roughly 40 min export.

## Manual checks

- [ ] T19 – Tools > City > New Map from GeoJSON – load the old-town file – the window shows the included chunk count (about 828), the stray-feature warning and no rejection; load a file with two real polygons – rejected with a message; load a plain rectangle – behaves as before.
- [ ] T20 – Scene view of the generated city – the outline follows the staircase edge, no ground, buildings or rails outside it, no gaps inside, Gögginger bridge and rail yard absent.
- [ ] T21 – Augsburg_oldtownSim, Scene view at the mask edge – the barrier is a low wall along the whole border, closed at corners; streets end at it.
- [ ] T21 – Augsburg_oldtownSim, Play with the stack – drive a street into the edge: the robot stops at the barrier and cannot leave; trams appear and vanish at the edge without leaving the mask.
- [ ] T21 – Augsburg_oldtownSim, Play – reset to every spawn and goal – robot sits on allowed ground inside the mask.
- [ ] T24 – Augsburg_oldtownSim, Play with the new core pin – `/load_map augsburg_oldtown` ok, minimap shows only the mask area, a mission across the old town is planned and driven.

## Out of scope

- Core work in `delivery_bot_core` beyond the map PR (T24): no core code change is needed, chunks without a file are already unknown.
- Exact polygon clipping (Option B), a percentage threshold for edge chunks, hand editing of the chunk mask per chunk in `area.json`, and the
  export-only mask (Option C).
- Polygon holes (inner rings) and multi-polygon areas (the file is rejected).
- Changing `augsburg`, `augsburg_koe` or `augsburg_large`, and re-exporting them.
- A more efficient export (the rasteriser still uses full 50 m chunks) beyond skipping excluded chunks.
- Overpass `poly:` filter fetch; the snapshot stays the bbox fetch.
- Runtime tram collisions on decks and trams driving through cuttings (the Gögginger case is solved by leaving it out of the area).
- Drive-by findings: `GeoJsonArea` bbox merge for rectangle input with far-away stray features (only polygons get the new rules),
  `TramAgent` overlapping at grade crossings.
- Scenarios for the new map.

## Rollback strategy

Revert the session branch. The mask is inert without a `polygon` key in `area.json`, so rectangle maps stay byte-identical (proved by T6, T18).
The new area, city and scene are separate folders and can be deleted without touching other maps. If the core PR is not merged, the pin is not
bumped and the sim runs unchanged.
