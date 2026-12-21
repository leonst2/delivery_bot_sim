# Brainstorm — augsburg-koe-map

> Divergent options. No commitments. No code.

## Topic

Make the map `augsburg_koe`, created with Tools > City > New Map from GeoJSON, drivable in the sim and loadable by the stack.

## Context

The window produced `Assets/City/Osm/augsburg_koe/`, `Assets/City/Augsburg_koe/` (prefab) and `Build/maps/augsburg_koe/`. Still missing:
a scene with that city and map name, spawn and goal points, the LICENSES entry, and the map in the core (`/load_map augsburg_koe`).
The area has the same bbox and origin as `augsburg` (the GeoJSON held the old rectangle too), with a newer snapshot.

## Options

### Option A: New scene copied from CitySim

**Approach.** Copy CitySim to `Scenes/AugsburgKoeSim.unity`, swap the city prefab instance, set the map name; keep the waypoints (same origin).

**Requires.** One scene asset, census test case, LICENSES, docs; core: map folder, setup.py, tests.

**Costs.** A second scene to maintain (UI prefabs are shared, so little drift).

**Enables.** Both maps side by side.

**Indicator.** ✅

---

### Option B: Switch CitySim to augsburg_koe

**Approach.** Replace the city in CitySim and change the map name.

**Requires.** Editing the main scene.

**Costs.** Loses the Augsburg setup; the main scene and its census test change meaning.

**Enables.** No extra scene.

**Indicator.** ⚠️

---

### Option C: Runtime map switch

**Approach.** One scene that loads a chosen city prefab and map name at Play.

**Requires.** New runtime loading of city prefabs, setup UI.

**Costs.** Far larger than needed now.

**Enables.** Any number of maps.

**Indicator.** ❌

## Considered and rejected

- Loading the map in ROS without the core (mounting Build/maps): needs a core change for the maps path.

## Recommendation

Option A.

## Open questions

None.

## Decision

Chosen: Option A — 2026-12-21 — user asked for the remaining steps to drive in augsburg_koe.
