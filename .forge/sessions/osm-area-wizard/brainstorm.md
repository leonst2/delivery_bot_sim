# Brainstorm — osm-area-wizard

> Divergent options. No commitments. No code.

## Topic

Turn a geojson.io export (a drawn rectangle) into a complete city map with one button in Unity: area folder, OSM snapshot,
city import and chunked occupancy map export.

## Context

Today a new area needs a hand-written `area.json` (bbox, origin), the copied Overpass query, an empty `overrides.json`,
`scripts/fetch_osm.py` (Python), Tools > City > Import OSM Map after pointing the area-folder pref at the folder, and the
chunked export in a scene that holds only that city. The user only has the `.geojson`.

## Options

### Option A: Editor window, C# fetch

**Approach.** Tools > City > New Map from GeoJSON: pick the file, name, one button runs all four steps. The fetch is a C# port of
`fetch_osm.py` (same snapshot bytes); the export runs in a temporary empty scene with the new city prefab.

**Requires.** Pure GeoJSON/area/snapshot helpers in `DeliveryBot.CityImport` (tested), an editor HTTP client, a static chunked export entry.

**Costs.** Port of the snapshot formatting (must match Python byte for byte), one window.

**Enables.** Works on Mac and Windows without Python; reusable export entry.

**Indicator.** ✅

---

### Option B: Editor window that runs the Python script

**Approach.** Same window, but step 2 starts `python3 scripts/fetch_osm.py` as a process.

**Requires.** python3 on PATH.

**Costs.** Less code, but Windows machines often lack python3; process handling and error parsing.

**Enables.** One fetch implementation only.

**Indicator.** ⚠️

---

### Option C: Command-line script only

**Approach.** Extend `fetch_osm.py` to read a GeoJSON and write `area.json`; import and export stay manual menus.

**Requires.** Python changes only.

**Costs.** Still three manual Unity steps and the scene juggling for the export.

**Enables.** Scriptable outside Unity.

**Indicator.** ❌

---

## Considered and rejected

- Scene creation and core map PR in the same button: out of scope (user decision), printed as a checklist instead.
- Mounting exported maps into the ROS container: needs a core change for the maps path.

## Recommendation

Option A: one button, no Python dependency, and the pure parts are testable against the committed Augsburg files.

## Open questions

None (scope and fetch decided by the user).

## Decision

Chosen: Option A — 2026-12-21 — scope up to the map export; scene, LICENSES and core PR stay manual (checklist).
