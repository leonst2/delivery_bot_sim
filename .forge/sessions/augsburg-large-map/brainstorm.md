# Brainstorm — augsburg-large-map

> Divergent options. No commitments. No code.

## Topic

Import the user's new geojson.io area (1482 × 1108 m, ~9× the Augsburg section) as `augsburg_large` and set up a complete, drivable scene.

## Context

The New Map from GeoJSON window does area, fetch, import and export. As for augsburg_koe, a scene, waypoints, LICENSES and the core map are
still needed. Unlike augsburg_koe the origin moves (bbox centre 48.3627 / 10.89751), so the Augsburg waypoints change coordinates, and most of
the area has no waypoints. The user chose the full pipeline including the core PR despite the map size.

## Options

### Option A: CitySim copy, shifted waypoints plus generated ones

**Approach.** Copy CitySim, swap city and map name, re-project the 6 Augsburg waypoints into the new frame, add spawn/goal pairs in the new
parts of the area, placed on sidewalk with clearance by a one-off editor script (zone raster), oriented along the sidewalk; longer timeout.

**Requires.** Scene, census case, LICENSES/docs; core map, setup.py, tests.

**Costs.** Generated waypoints need a visual check; large core map.

**Enables.** Missions across the whole area.

**Indicator.** ✅

---

### Option B: Only the shifted Augsburg waypoints

**Approach.** As A without new waypoints.

**Costs.** Most of the map unreachable as a goal except by minimap clicks.

**Indicator.** ⚠️

---

### Option C: Hand-placed waypoints by the user

**Approach.** Scene without new waypoints; the user places them in the editor.

**Costs.** Not "complete"; manual work.

**Indicator.** ⚠️

## Considered and rejected

- Storing the map outside git (LFS): core repo decision, not part of this session.

## Recommendation

Option A.

## Open questions

None.

## Decision

Chosen: Option A — 2026-12-21 — name augsburg_large, full pipeline (user).
