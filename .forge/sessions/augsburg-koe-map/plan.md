# Plan — augsburg-koe-map

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Make `augsburg_koe` drivable: commit its generated area and city, add a scene `AugsburgKoeSim` copied from CitySim with the new city and
map name, extend the waypoint census, attribute the snapshot, document it; the map itself goes to the core in its own PR, then the pin is
bumped. Mode B.

## Tasks

### T1: Commit the generated augsburg_koe area and city

- **Status**: pending
- **Category**: chore
- **Depends on**: none
- **Files**: `Assets/City/Osm/augsburg_koe/area.json`, `Assets/City/Osm/augsburg_koe/query.overpassql`, `Assets/City/Osm/augsburg_koe/overrides.json`, `Assets/City/Osm/augsburg_koe/snapshot.osm.json`, `Assets/City/Augsburg_koe/Augsburg_koeCity.prefab`, `Assets/City/Augsburg_koe/import-summary.txt`, `Assets/City/Augsburg_koe/Generated`
- **Creates directory**: true

Output of Tools > City > New Map from GeoJSON, unchanged. Why: the scene references the prefab.

### T2: Add the AugsburgKoeSim scene

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scenes/AugsburgKoeSim.unity`

Copy of CitySim with the city prefab instance replaced by `Augsburg_koeCity` (keeping references) and the map loader's name set to
`augsburg_koe`; the waypoints stay (same origin). CitySim itself is not changed.

### T3: Census the new scene's waypoints

- **Status**: pending
- **Category**: test
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Tests/Editor/ZoneWaypointCensusTests.cs`

Run the existing census for both scene/area pairs (CitySim/augsburg, AugsburgKoeSim/augsburg_koe).

### T4: Attribute the snapshot and document the scene

- **Status**: pending
- **Category**: docs
- **Depends on**: T2
- **Files**: `Assets/City/LICENSES.md`, `README.md`, `CLAUDE.md`

LICENSES row for the augsburg_koe snapshot; README and CLAUDE.md scene lists name the new scene and its map.

### T5: Core map PR and pin bump (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T2
- **Files**: `ros2_ws/src/delivery_bot_core`

In the core clone: `maps/augsburg_koe/` from the export, setup.py data files, the chunked-map tests for both maps, README; colcon test;
PR (ask first). After the merge, bump the submodule pin here and rebuild the container.

## Execution batches

| Batch | Tasks | Strategy | Notes |
| ----- | ----- | -------- | ----- |
| B1 | T1 | sequential | Generated assets |
| B2 | T2 | sequential | Scene |
| B3 | T3, T4 | parallel | Disjoint files |
| B4 | T5 | sequential | Core, then pin |

## Critical path

T1 → T2 → T5

## Manual checks

- [ ] Open AugsburgKoeSim, Play with the stack running: `/load_map augsburg_koe` ok, minimap and zones show, free drive and a mission between waypoints work.

## Out of scope

- Scenarios for the new map; a runtime map switch.

## Rollback strategy

Revert the session commits; revert the pin bump.
