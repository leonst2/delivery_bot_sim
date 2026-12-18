# Plan — surface-overlap

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Clip lower and tied surface meshes against the pieces that outrank them, add tests, then re-import the city and compare the map export.

## Tasks

### T1: Clip overlapping surface meshes in the generator

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`, `Assets/DeliveryBot/Editor/OsmCityImporter.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`

After the building cut, every collider surface piece except chunk ground and water is cut by the original meshes of pieces that outrank it: strictly higher top, or equal top, later build order and different class or surface. Outlines stay, so zones do not change. The importer skips empty meshes. Tests cover higher-over-lower, equal-height tie, same-surface tie untouched, zone polygon unchanged, determinism.

### T2: Re-import Augsburg and record the checks

- **Status**: pending
- **Category**: chore
- **Depends on**: T1
- **Files**: `Assets/City/Augsburg/AugsburgCity.prefab`, `Assets/City/Augsburg/import-summary.txt`, `Assets/City/Augsburg/Generated`

Re-run Import OSM Map, check a second import changes nothing, compare the chunked map export before and after.

## Execution batches

| Batch | Tasks | Strategy   | Notes      |
| ----- | ----- | ---------- | ---------- |
| B1    | T1    | sequential | generator  |
| B2    | T2    | sequential | re-import  |

## Critical path

T1 → T2 (2 tasks)

## Manual checks

- [ ] T2 – CitySim – Scene view at a sett/asphalt junction – no interleaved or flickering materials
- [ ] T2 – CitySim – Play, drive over footway/street borders – robot stays level

## Out of scope

- Footway lines that sit over a street by design (higher level).

## Rollback strategy

Revert the commits and re-import.
