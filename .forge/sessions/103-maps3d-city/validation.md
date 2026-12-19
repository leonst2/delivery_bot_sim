# Validation — 103-maps3d-city

- **Plan**: `.forge/sessions/103-maps3d-city/plan.md`
- **Validated at**: 2026-12-15T15:56:30Z
- **Verdict**: warnings

## Issues

| Severity | Code | Task | File | Message |
| -------- | ---- | ---- | ---- | ------- |
| warning | BOUNDARY_NEW_PATH | T5 | `Assets/DeliveryBot/Scripts/CityImport/{LineBuffer,Triangulator,SurfaceGenerator,ChunkGrid}.cs` | Parent folder doesn't exist yet; it is created by T3, which T5 depends on |
| warning | BOUNDARY_NEW_PATH | T6 | `Assets/DeliveryBot/Tests/Editor/CityImport/{LineBuffer,Triangulator,SurfaceGenerator,ChunkGrid}Tests.cs` | Parent folder is created by T4; T6 runs after T4 in Mode B but doesn't depend on it |
| warning | BOUNDARY_NEW_PATH | T7 | `Assets/DeliveryBot/Scripts/CityImport/ObstacleGenerator.cs` | Parent folder is created by T3 (transitive dependency) |
| warning | BOUNDARY_NEW_PATH | T8 | `Assets/DeliveryBot/Tests/Editor/CityImport/{ObstacleGenerator,ImportDeterminism}Tests.cs` | Parent folder is created by T4; T8 runs after T4 in Mode B |
| warning | BOUNDARY_NEW_PATH | T10 | `Assets/City/Augsburg/Generated/` | A folder of generated mesh assets (one per chunk and class), not single files; the task creates it |

## Checks

- **DAG**: no cycles; every dependency is declared earlier (T12 has none, T14 depends on T10, T11, T12).
- **File conflicts**: the only parallel batch is B1 (T1: `Packages/*`; T2: `scripts/fetch_osm.py`, `Assets/City/Osm/augsburg/*`, `Assets/City/LICENSES.md`), disjoint. In Mode B it runs sequentially anyway.
- **Boundaries**: no protected path is listed (`ros2_ws/src/delivery_bot_core/`, `RosMessages/`, `DeliveryBot.prefab`, URDF importer output). The core work (delivery_bot_core#73) and the submodule pin bump are out of scope. Every other new path has an existing parent or a task with `Creates directory`.
- **Fields/categories**: all 15 tasks have status, category (implementation, test, docs, chore), dependencies and files.
- **External dependency**: T14 needs `/load_map` by name from delivery_bot_core#73 (not checkable statically).

## Summary

- Tasks: 15 · Batches: 7
- Errors: 0 · Warnings: 5

## Amendment 2026-12-15: T16 (building fill)

- DAG: T16 depends on T10, T11 (both earlier, done). No cycle.
- Files: overlap with T7/T8/T10 only, which are done; B5a runs alone. No parallel conflict.
- Boundaries: no protected paths. Verdict: ok.

## Amendment 2026-12-15: T17 (overlapping geometry)

- DAG: T17 depends on T16 (earlier, done). No cycle.
- Files: overlap only with done tasks (T5, T6, T7, T8, T10, T16); B5b runs alone. No parallel conflict.
- Boundaries: no protected paths. The core map update is outside this repo (core branch). Verdict: ok.
