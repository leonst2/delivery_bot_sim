# Research — osm-area-wizard

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Editor window (Tools > City > New Map from GeoJSON) with a C# Overpass fetch, the existing importer and a reusable chunked export.

## Code map

- `scripts/fetch_osm.py` — reference for the fetch: POST `data=<query>` to `https://overpass-api.de/api/interpreter`,
  User-Agent `delivery-bot-sim-osm-fetch`, 300 s timeout; fails on HTTP error (first 300 chars), invalid JSON, missing `elements`, a `remark`.
  `dedupe`: key (type order node 0/way 1/relation 2, id), keeps the max of richness = (field count, tag count, `json.dumps(e, sort_keys=True)`)
  — note the tie-break string uses Python defaults: separators `", "`/`": "` and `ensure_ascii=True` (non-ASCII as `\uXXXX`), compared by code point.
  `write_snapshot`: head = `version`, `generator`, `osm3s` (only those present) with `indent=2`; elements one per line with
  `ensure_ascii=False`, separators `,`/`:`, original key order, 4-space indent, `",\n"` between; file ends `"\n  ]\n}\n"`, UTF-8, `\n`.
- `Assets/City/Osm/augsburg/{area.json,query.overpassql,overrides.json,snapshot.osm.json}` — the template area. `area.json` keys in order:
  city, description, bbox{south,west,north,east}, origin{lat,lon}, query, attribution; origin is the bbox centre rounded to 5 decimals.
  `overrides.json` is `{}`. The query has a `{{bbox}}` placeholder (south,west,north,east).
- `Assets/DeliveryBot/Scripts/CityImport/OsmData.cs:225` — `AreaDefinition.Parse(json)` (Newtonsoft `JObject`), `CreateProjection()`.
- `Assets/DeliveryBot/Scripts/CityImport/ChunkGrid.cs` — `ChunkGrid.FromArea(area, projection)` gives the chunk count for the preview.
- `Assets/DeliveryBot/Scripts/CityImport/GeoProjection.cs` — lat/lon to map metres (size preview).
- `Assets/DeliveryBot/Editor/OsmCityImporter.cs:34-60` — `DefaultAreaFolder`, `AreaFolderPrefKey = "DeliveryBot.OsmAreaFolder"`,
  `Import(areaFolder)` returns the output folder or null (logs the error). City folder `Assets/City/<Capitalised city>/`, prefab
  `<City>City.prefab`, `import-summary.txt`. Lives in Assembly-CSharp-Editor (no asmdef).
- `Assets/DeliveryBot/Editor/MapExport/OccupancyMapExportWindow.cs:127-160` — private `ExportChunked()`: reads area.json, `ChunkGrid.FromArea`,
  `ZoneSource.Load` when zones on, `ChunkedMapExport.Export(settings, grid, dir, Comment(), progress, true, zones)`, logs counts and a zone
  histogram, reveals the index. `Comment()` (line ~232) lists the loaded scene paths and the obstacle band. Shares the area-folder pref key
  as a private const.
- `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs:162` — `Export(...)` returns `ChunkedExportResult` (null when cancelled);
  `ZoneSource.Exists/Load` (line 44-48). Rasterises colliders of **all loaded scenes** (`FindObjectsByType<Collider>`), so the export must
  run in a scene that holds only the new city. Assembly `DeliveryBot.MapExport.Editor` (autoReferenced, so Assembly-CSharp-Editor sees it).
- `.gitignore:20` — `/[Bb]uild/` is ignored, so `Build/maps/<name>` is a safe default export folder.

## Contracts to respect

- `area.json` format as read by `AreaDefinition.Parse` and `fetch_osm.py` (bbox keys, origin keys, `query` file name, `city`).
- Snapshot format: must stay byte-compatible with `fetch_osm.py`, so either tool can refresh a snapshot without a spurious diff.
- Numbers: Python writes floats with `repr` (shortest round-trip, trailing zeros dropped, e.g. `0.6`, `48.35`) and ints as ints.
  Newtonsoft's double formatting on Unity's runtime must be checked against this; a round-trip test on the committed snapshot catches
  most of it, a `48.3500000` input → `48.35` case covers trailing zeros.
- The Overpass result JSON comes with keys in Overpass order; element lines keep that order.
- Map export bytes: same settings as the export window defaults (0.05 m, 0.08–0.6 m band, zones on), chunk size 50 m.

## Tests at risk

- `Tests/Editor/OccupancyMapExportTests.cs` — exercises the export; the extraction must keep `ChunkedMapExport.Export` unchanged.
- `Tests/Editor/CityImport/*` — unaffected (new files only in that folder).

## External constraints

- Overpass public API: rate limits and up to minutes per query; must not block the editor main thread. No user data in requests
  (generic User-Agent, as in the script).
- Editor: `EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo` shows a dialog (fine for a user-triggered button, not for CLI runs:
  the end-to-end check runs with an unmodified scene). The window must refuse to run in Play mode or while compiling.

## Open questions

None.

## Drive-by observations

- `OccupancyMapExportWindow` and `OsmCityImporter` both define the area-folder pref key and default; the new code can reference
  `OsmCityImporter.AreaFolderPrefKey`.
