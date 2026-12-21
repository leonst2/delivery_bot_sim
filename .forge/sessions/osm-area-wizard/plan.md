# Plan — osm-area-wizard

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

A new editor window Tools > City > New Map from GeoJSON turns a geojson.io export into a complete map with one button: it writes the
area folder, fetches the OSM snapshot in C# (byte-compatible with `fetch_osm.py`), runs the existing city importer and exports the
chunked occupancy map from a temporary scene that holds only the new city. Pure parts live in `DeliveryBot.CityImport` with EditMode tests.
Scene setup, LICENSES and the core map PR stay manual and are printed as a checklist. Mode B: tasks run sequentially on the session branch.

## Tasks

### T1: Add the GeoJSON area reader and the area folder writer

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/GeoJsonArea.cs`, `Assets/DeliveryBot/Scripts/CityImport/AreaFolderWriter.cs`

`GeoJsonArea` parses a GeoJSON text (FeatureCollection, Feature or bare geometry; Polygon, MultiPolygon, LineString, Point, coordinates
`[lon, lat]`) into the bbox, the origin (bbox centre rounded to 5 decimals) and the size in metres via `GeoProjection`. Errors: no coordinates,
lat/lon out of range, zero width or height. Warnings: several features merged, a polygon that is not an axis-aligned rectangle, a side longer than
1.5 km (the caller asks for confirmation). `AreaFolderWriter` validates the map name (lowercase `[a-z0-9_]`, starting with a letter) and builds the
area files as text: `area.json` with the Augsburg key order and invariant culture, the query copied from a given template text, and `overrides.json`
`{}`; on overwrite an existing overrides file is kept. Writing to disk is a thin static method that takes the folder path, so the logic stays testable.
Why: these are the parts that decide the map's geometry and must be deterministic.

### T2: Port the snapshot writer of fetch_osm.py

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/OsmSnapshotWriter.cs`

Takes the Overpass response text and returns the snapshot text exactly as `fetch_osm.py` writes it (research.md lists the rules: dedupe key and
richness tie-break with Python's default `json.dumps(sort_keys=True)` form, head with indent 2, one compact element per line, number formatting like
Python `repr`, `\n` endings). Rejects a response without `elements` or with a `remark`, with the same messages as the script. Also returns the element
count and the OSM base timestamp for the summary. Why: either tool can then refresh a snapshot without a spurious diff.

### T3: Tests for the GeoJSON reader and the area writer

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/GeoJsonAreaTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/AreaFolderWriterTests.cs`

A geojson.io rectangle (FeatureCollection with one Polygon) with the Augsburg corners gives the committed bbox and origin; each accepted input type;
lon/lat order; every error and warning. The generated `area.json` for the Augsburg bbox equals the committed one except `description`; name validation;
overrides kept on overwrite (temp folder).

### T4: Tests for the snapshot writer

- **Status**: pending
- **Category**: test
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/OsmSnapshotWriterTests.cs`

Round trip: feeding the committed `Assets/City/Osm/augsburg/snapshot.osm.json` back in gives identical bytes. Duplicate merging independent of input
order, the richness tie-break (including a non-ASCII tag), trailing-zero and integer number formatting, rejection of `remark` and missing `elements`.

### T5: Extract a reusable chunked area export

- **Status**: pending
- **Category**: refactor
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs`, `Assets/DeliveryBot/Editor/MapExport/OccupancyMapExportWindow.cs`

Move the body of the window's private `ExportChunked` (area.json, chunk grid, zones, export, log lines) into a public static entry in the MapExport
assembly that takes the raster settings, the area folder, the output folder, the zones flag, a comment and a progress callback, and returns the result
(null when cancelled). The window keeps its behaviour (same logs, reveal, error dialog) by calling it. `ChunkedMapExport.Export` stays unchanged.
Why: the wizard needs the export without the window.

### T6: Add the Overpass client and the New Map from GeoJSON window

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1, T2, T5
- **Files**: `Assets/DeliveryBot/Editor/OverpassClient.cs`, `Assets/DeliveryBot/Editor/OsmAreaWizardWindow.cs`

`OverpassClient`: async POST like `fetch_osm.py` (URL, generic User-Agent, 300 s timeout, cancellable, HTTP errors with the first 300 characters),
off the main thread. The window (Tools > City > New Map from GeoJSON): file picker, name prefilled from the file name, overwrite toggle, export folder
(default `Build/maps/<name>`), a live preview (bbox, size, chunk count, warnings, errors). "Create map" runs: write the area folder and refresh; fetch
(polled from `EditorApplication.update` with a cancellable progress bar) and write the snapshot; set the area-folder pref and run
`OsmCityImporter.Import`; ask to save modified scenes (abort on cancel), open an empty scene with the new prefab at the origin, run the export with
zones, reopen the previous scenes without saving. Disabled in Play mode and while compiling. A failed step stops the run and names the step; earlier
output stays. At the end a summary (elements, OSM base, import result, chunks, export path), the manual checklist (scene with prefab and `SimMapLoader`
name, spawn/goal locations, `Assets/City/LICENSES.md`, copy to the core's `maps/<name>/`, core PR, pin bump) and a reveal button.

### T7: End-to-end run (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T6
- **Files**: `.forge/sessions/osm-area-wizard/status.md`

Run the pipeline through the Unity CLI with Play stopped and an unmodified scene on a geojson.io-style rectangle of the Augsburg bbox, name
`augsburg_check`: area.json bbox equals Augsburg's, snapshot fetched, `Assets/City/Augsburg_check/` imported, export in `Build/maps/augsburg_check/`,
previous scene reopened; compare the export with the core's `maps/augsburg`. Delete all test output (nothing committed) and log the result.

### T8: Document the window

- **Status**: pending
- **Category**: docs
- **Depends on**: T7
- **Files**: `README.md`, `CLAUDE.md`

README OSM import section: the window as the default path, the manual steps after it, the command line as the alternative. CLAUDE.md OSM gotcha:
one line naming the menu.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                            |
| ----- | ------ | ---------- | ------------------------------------------------ |
| B1    | T1, T2, T5 | parallel   | Disjoint files (executes sequentially in Mode B) |
| B2    | T3, T4 | parallel   | Disjoint test files                              |
| B3    | T6     | sequential | Window on top of the helpers and the export      |
| B4    | T7     | sequential | Lead: end-to-end run                             |
| B5    | T8     | sequential | Docs after behaviour is verified                 |

## Critical path

T1 → T6 → T7 → T8

## Manual checks

- [ ] Pick a real geojson.io file in Tools > City > New Map from GeoJSON, press Create map: progress bars, summary, checklist, export folder revealed.
- [ ] Cancel during the fetch: the run stops cleanly, no snapshot written.
- [ ] With a modified scene: the save prompt appears; Cancel aborts before the export; the scene is reopened afterwards.

## Out of scope

- Creating a scene for the new map, spawn/goal locations, LICENSES.md, the core map PR (printed checklist).
- Loading exported maps in ROS without a core PR.

## Rollback strategy

Revert the session commits; the generated area folders are only created by running the window and are not committed by this session.
