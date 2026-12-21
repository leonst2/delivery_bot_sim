# Plan — augsburg-large-map

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Import `augsburg_large` (1482 × 1108 m) with New Map from GeoJSON, add a CitySim copy `Augsburg_largeSim` with the new city, map name,
re-projected Augsburg waypoints plus generated spawn/goal pairs in the new parts, a longer mission timeout; census, LICENSES and docs; the map
goes to the core in its own PR, then the pin is bumped and the container rebuilt. Mode B.

## Tasks

### T1: Commit the generated augsburg_large area and city

- **Status**: pending
- **Category**: chore
- **Depends on**: none
- **Files**: `Assets/City/Osm/augsburg_large/area.json`, `Assets/City/Osm/augsburg_large/query.overpassql`, `Assets/City/Osm/augsburg_large/overrides.json`, `Assets/City/Osm/augsburg_large/snapshot.osm.json`, `Assets/City/Augsburg_large/Augsburg_largeCity.prefab`, `Assets/City/Augsburg_large/import-summary.txt`, `Assets/City/Augsburg_large/Generated`
- **Creates directory**: true

Output of the window, unchanged.

### T2: Add the Augsburg_largeSim scene with waypoints

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scenes/Augsburg_largeSim.unity`

CitySim copy: city instance replaced, map name `augsburg_large`, the six waypoints re-projected from the Augsburg frame into the new one, new
spawn/goal pairs in the north and west parts placed on sidewalk with clearance and oriented along it (one-off editor script, not committed),
mission timeout raised for the longer distances. CitySim unchanged.

### T3: Census the new scene

- **Status**: pending
- **Category**: test
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Tests/Editor/ZoneWaypointCensusTests.cs`

Third test case for Augsburg_largeSim / augsburg_large.

### T4: LICENSES and docs

- **Status**: pending
- **Category**: docs
- **Depends on**: T2
- **Files**: `Assets/City/LICENSES.md`, `README.md`, `CLAUDE.md`

Snapshot row; scene lists.

### T5: Core map PR, pin bump, container (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T2
- **Files**: `ros2_ws/src/delivery_bot_core`

Core: `maps/augsburg_large/`, setup.py, chunked-map tests (grid read per map, spawn points of the new scene), README; colcon test; PR. After the
merge: pin bump, image rebuild, `/load_map augsburg_large`.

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

- [ ] Open Augsburg_largeSim, Play with the stack: `/load_map augsburg_large` ok, minimap and zones, the new waypoints look sensible (on sidewalk, facing along it), a mission across the area works.

## Out of scope

- Scenarios for the new map; moving maps out of git.

## Rollback strategy

Revert the session commits and the pin bump.
