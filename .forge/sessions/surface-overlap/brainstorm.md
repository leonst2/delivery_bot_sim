# Brainstorm — surface-overlap

> Divergent options. No commitments. No code.

## Topic

In CitySim, generated surface materials overlap each other: sett (checkered) paving shows over asphalt and grass next to concrete-slab sidewalk.

## Context

Session 108 T13 flattened the surfaces (Area 0.001 < Street 0.002 < Crosswalk 0.003 < SlabTop 0.004 m). The generator emits overlapping pieces (street buffers, footway buffers, areas) and relied on the height order to pick the visible one. Measured on the Augsburg snapshot (research.md): pieces of different material overlap at exactly equal height (street sett vs street asphalt, footway lines of different surfaces), and pieces lie fully under higher ones.

## Options

### Option A: Clip lower pieces against higher ones in the generator

**Approach.** After the building cut, cut each surface mesh by the pieces that outrank it (higher top, or equal top and later in build order when class or surface differ). Piece outlines (Polygon) stay, so the zone raster is unchanged.

**Requires.** One pass in SurfaceGenerator, a skip for empty meshes in the importer, tests.

**Costs.** More, smaller triangles (convex fragments); possible T-junction hairlines at cut edges (ground stays uncut as a backing).

**Enables.** Exact visible result independent of depth precision; also removes hidden duplicate colliders.

**Indicator.** ✅

---

### Option B: Render-only depth offset or render priority per class

**Approach.** Offset visuals per class in the material or in separate visual meshes, keep colliders.

**Requires.** Visual/collider mesh split, URP has no per-material depth bias on Lit, so custom shader or raised visuals.

**Costs.** Doubles meshes, wheels float or sink by the offset, equal-height ties between same-class pieces stay unresolved.

**Enables.** No geometry change.

**Indicator.** ⚠️

---

### Option C: Raise the height steps

**Approach.** Make the steps 1 cm or more.

**Requires.** Changing SurfaceHeights.

**Costs.** Reverts the session 108 T13 levelling (robot tilts), changes the map export.

**Enables.** Nothing the others lack.

**Indicator.** ❌

---

## Considered and rejected

- Clip the street against footway buffers (or the reverse): changes the walkable height and the zone raster.
- Cut the chunk ground too: fragments the base and opens void hairlines.

## Recommendation

Option A: it is the only one that also resolves equal-height ties, and it leaves heights, colliders' walkable top, zones and the occupancy map untouched.

## Open questions

none

## Decision

Chosen: Option A — 2026-12-18
