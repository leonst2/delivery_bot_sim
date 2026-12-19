# Brainstorm — 108-sidewalk-zones

> Divergent options. No commitments. No code.

## Topic

The robot should drive like a pedestrian-zone robot: on sidewalks only, and across streets only at marked crosswalks.
That takes three things. The export knows where sidewalks, crosswalks and streets are (sim #108). The stack uses this
when it plans (core#65), and checks each step against it (core#66). Session 103 leaves out #109 (zone-violation
measurement), but it builds on the same layer.

## Context

- Issues: [#108](https://github.com/leonst2/delivery_bot_sim/issues/108) (zone export),
  [core#65](https://github.com/leonst2/delivery_bot_core/issues/65) (sidewalk-only planner),
  [core#66](https://github.com/leonst2/delivery_bot_core/issues/66) (step check, goal snapping), and later
  [#109](https://github.com/leonst2/delivery_bot_sim/issues/109). All four belong to epic #103.
- Session 103-maps3d-city built the OSM city. Every ground surface already carries its class:
  `CityImport/CityClass.cs` has Street, Sidewalk, Crosswalk (with `Marked`), TrafficIsland, Tram, Meadow, Water,
  Bridge and Ground.
- That session also built the chunked map: 50 m chunks, a coarse 0.25 m map, and `/map` as a 3 × 3 window around the
  robot (core PR #74, open). The index's `layers: []` is reserved for exactly this.
- Today the planner searches on `/costmap/global`, where only lethal cells (100) are obstacles. The coarse search
  overlays the fine window. The step controller follows `/plan` and has no map input. The safety node doesn't
  either.
- Streets are not obstacles in `/map`. They must stay that way: MCL's likelihood field and the tracker's static
  filter use `/map`, and a street isn't a wall for the LiDAR.
- Proposed topic names from session 103 (`issue-edits.md`): `/map/zones`, `/map/zones/coarse`. They're not agreed
  yet.

## Options

### Option A: Zones as a second chunked layer, enforced by a costmap zone layer

**Approach.** The export rasterizes each ground surface's class into a zone grid. It is chunked exactly like the
occupancy map, with the same 50 m chunks and a coarse 0.25 m version, and is listed in the index under `layers`. The
map server publishes it like `/map`: `/map/zones` is the window and `/map/zones/coarse` the whole area, both
`nav_msgs/OccupancyGrid` with class codes as cell values. The costmap gets a zone layer: street, tram, water and
off-map cells become lethal, while sidewalk, crosswalk (marked only) and traffic islands stay as they are. Because
the planner runs on `/costmap/global`, it is sidewalk-only without searching differently. The coarse search builds
its costs from both coarse layers. The step controller subscribes to the zone window. It rejects a step whose swept
arc touches a forbidden cell and asks for a replan. A goal on a forbidden cell is snapped to the nearest allowed cell
(planner or executive).

**Requires.**
- Sim: the zone raster in `Editor/MapExport`, which samples the top ground surface's class per cell. Determinism
  tests. Re-export Augsburg.
- Core: map server layer loading (the same window logic, one more grid), a costmap zone layer, the planner's
  coarse cost merge, a step-controller zone check, and goal snapping.
- README topic table: two new topics.

**Costs.**
- About two sessions' worth: one sim session (export) and one core session (map server, costmap, planner, step
  controller).
- One more 9 M-cell window per switch. That's half the work of `/map`, because there's no inflation.
- Memory: 84 more zone chunks, which compress about as well as the PGMs.
- Low risk: MCL and the tracker don't see it at all.

**Enables.**
- #109 measures time and distance off allowed zones against the same raster.
- Sidewalk preference becomes a cost instead of a hard rule just by changing the layer's mapping (see Option D).
- Later zones (no-go areas, slow zones) are new class codes, not new topics.

**Indicator.** ✅

---

### Option B: Bake the zones into a separate "navigation map" only

**Approach.** The export writes a second occupancy map. It is the same as the static map, except that street, tram
and water cells are occupied. The map server publishes it as `/map/nav` (window and coarse), and the costmap uses it
instead of `/map` for its static layer. MCL and the tracker keep reading `/map`, which stays physical. There are no
class codes, just "allowed or not". The step controller checks steps against `/costmap/global`.

**Requires.**
- Sim: a variant of the occupancy export.
- Core: the map server publishes two map pairs, the costmap gets a `static_map_topic` parameter, and the step
  controller gets a costmap check. The planner is unchanged.

**Costs.**
- Less code than A, but inflation now pushes paths away from curbs as if they were walls. It probably needs a
  separate inflation radius for zone borders, which brings the layer split back.
- #109 can't tell crosswalks from sidewalks, and future zone types each need a new map.

**Enables.** A quick path to sidewalk-only driving with almost no new concepts.

**Indicator.** ⚠️

---

### Option C: Zones as vector polygons, rasterized in the stack

**Approach.** The export writes zone polygons (sidewalk, crosswalk, street) in map coordinates. They are already
generated in `SurfaceGenerator` as `SurfacePiece` outlines. A new message in `delivery_bot_interfaces` (for example
`ZoneArray`) carries them, published latched by the map server, which filters them to the window. The costmap and
the step controller rasterize or test against the polygons directly.

**Requires.** A new interface message (regenerating `RosMessages` here), polygon storage and clipping in the map
server, polygon rasterization in the C++ costmap, and point-in-polygon tests in the step controller.

**Costs.**
- The most code, and a new message type that every consumer must handle.
- Exact borders, but rasterizing per window switch costs more than reading a chunk.
- Determinism needs care, because of floating-point polygon clipping.

**Enables.** Exact geometry for corner checks, and tiny files. Zones could even come from the source data on the real
robot, without a raster.

**Indicator.** ⚠️

---

### Option D: Soft zones (cost, not lethal)

**Approach.** Same layer as A, but the costmap maps streets to a high, non-lethal cost, and unmarked crossings to a
medium one. The planner then prefers sidewalks and marked crosswalks, but can still use a street when there is no
other way. That contradicts core#65's "no legal path → report no path". The step controller only warns.

**Requires.** Option A's layer, plus a cost mapping per class (parameters).

**Costs.** It breaks the issue's acceptance criteria as written. Unattended runs could leave the sidewalk, and #109
would then report it.

**Enables.** Robust behaviour where the OSM data has gaps, for example missing crosswalk tags or a sidewalk drawn as
part of the street.

**Indicator.** ❌ as the default. As a parameter of A, for gappy maps, it's worth keeping.

---

## Considered and rejected

- **Marking streets occupied in `/map` itself:** breaks MCL, because the likelihood field would expect LiDAR returns at
  curbs, and it breaks the tracker, which would treat cyclists on the street as static.
- **Deciding zones in Unity at runtime (sensor-style "zone" topic):** this puts navigation logic in Unity C#, which
  breaks "Unity only simulates". The physical robot would have nothing.
- **Planner-only enforcement (core#65 without #66):** the 1.25 m turning radius cuts street corners between path
  samples. The issue explicitly wants the step check.

## Recommendation

Option A: a chunked zone layer next to the occupancy map, enforced through a costmap zone layer plus a step-controller
check. It keeps `/map` physical for localization and tracking. It reuses every part of the chunked-map machinery
built in session 103 (window, coarse map, active chunks). It also gives #109 and later zone types a single source,
without a new message type.

## Open questions

1. **Which classes are allowed?** Sidewalk and marked crosswalk for sure. What about traffic islands (part of a
   crossing), meadow and park, plain ground (squares, plazas), bridges with a footway, and unmarked crosswalks? My
   default would be:
   - allowed: sidewalk, marked crosswalk, traffic island, ground and plaza
   - forbidden: street, tram, water, meadow, and unmarked crosswalks
2. **Hard or soft?** Hard (lethal) as core#65 says, with soft (Option D) as a parameter? Or hard only?
3. **Goals on forbidden cells:** snap to the nearest allowed cell (core#66), or reject the goal? Which node does it,
   the planner or the executive?
4. **Topic names:** `/map/zones` and `/map/zones/coarse` as proposed in session 103's `issue-edits.md`?
5. **Scope of this session:** the sim export only (#108), with the core side (core#65/66) as its own branch and PR in
   the same session like core#73? Or also #109 (violation measurement)?

## Decision

Chosen: Option A — 2026-12-15 — picked by Claude on the user's instruction ("pick the option that you would recommend"), with the
defaults from the open questions: allowed = sidewalk, marked crosswalk, traffic island (research changed
"ground/plaza": background ground is forbidden, plazas are already sidewalk); forbidden = street, tram, water,
meadow/grass, ground, unmarked crosswalk; forbidden zones are lethal (a soft cost stays a parameter); goals in forbidden zones snap to the nearest
allowed cell; topics `/map/zones` and `/map/zones/coarse`; scope covers the sim export and the core consumers.
