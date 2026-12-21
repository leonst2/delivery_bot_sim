# Status — osm-area-wizard

- **Base branch**: main
- **Session branch**: `forge/osm-area-wizard`

## Log

- started: 2026-12-21, mode: B, base: main (3cf10b6)
- T1 review: name pattern accepted a trailing newline; fixed with \z (lead), approved. T3 tests a trailing newline and the area.json number text.
- T2 review: approved (notes: T4 tests through Build; T6 writes the snapshot as UTF-8 without BOM and without newline translation).
- T5 review: approved (note for T6: ExportArea needs an absolute output folder; the caller owns the dialog and ClearProgressBar).
- T3 found that AreaFolderWriter wrote 17 digits for some coordinates ("R" on Mono); fixed with OsmSnapshotWriter.PythonRepr (lead). CityImport tests 323/323.
- T3/T4 review: approved (including the lead's number fix 64e5ddf).
- T6 review: changes requested (bbox placeholder check, full scene setup restore) and minors; fixed in e3113d4, re-review approved.
- T7 (lead): RunFromCli on a geojson.io-style rectangle of the Augsburg bbox, name augsburg_check. Two runs failed at "Fetch from Overpass" with HTTP 502 (server at capacity; error path and message correct); the third run: 6801 elements, import, 84/84 chunks to Build/maps/augsburg_check, CitySim reopened unmodified. area.json (except name/description) and query identical to Augsburg's; occupancy chunks and coarse map byte-identical to the core's maps/augsburg; zone layer differs in 5 chunks + coarse, explained by OSM edits since 2026-12-15 (Eserwallstraße split, lane tags, one node moved). Test output deleted, area-folder pref reset to augsburg.
- T8 (lead): README OSM import section (window as the default path, checklist, Overpass busy hint, CLI entry) and the CLAUDE.md OSM gotcha.
- Full EditMode suite: 1115/1115 passed.
- T6 follow-up (lead, after the user's run hit HTTP 502): OverpassClient retries busy answers (429/502/503/504, HTML error page with HTTP 200, network errors, timeouts) with 5–60 s backoff for up to 15 min, rotating overpass-api.de / overpass.private.coffee / overpass.kumi.systems (both mirrors answered with a database error page during the test); shorter error text; progress bar shows the server and attempt. Re-run of augsburg_check: done, 84/84 chunks; output deleted.

## Manual checks

- [ ] Pick a real geojson.io file in Tools > City > New Map from GeoJSON, press Create map: progress bars, summary, checklist, export folder revealed.
- [ ] Cancel during the fetch: the run stops cleanly, no snapshot written.
- [ ] With a modified scene: the save prompt appears; Cancel aborts before the export; the scene is reopened afterwards.

## Drive-by observations

## Completion

All 8 tasks done and reviewed (T7/T8 by the lead). PR pending.
- T1 done: GeoJsonArea + AreaFolderWriter (42417b1)
- T2 done: OsmSnapshotWriter ported, round trip of the augsburg snapshot is byte-identical (6799 elements).
- T5 done: ChunkedMapExport.ExportArea + BuildComment extracted, window delegates (4fa8293); 15/15 MapExport tests pass.
- T3 done: GeoJsonAreaTests (9) + AreaFolderWriterTests (24); 2 fail: BuildAreaJson "R" formatting gives 10.897304557712459 where the committed area.json has 10.89730455771246 (T1 issue, not fixed here).
- T4 done: OsmSnapshotWriterTests (13), all pass; round trip of the augsburg snapshot is byte-equal.
- T6 done: OverpassClient + OsmAreaWizardWindow (Tools > City > New Map from GeoJSON, CLI: OsmAreaWizardWindow.RunFromCli/CliStatus); compiles, not run.
