# Brainstorm — osm-bridges-tunnels

> Divergent options. No commitments. No code.

## Topic

Get bridges (main focus) and tunnels into the OSM-generated sim city. Bridge decks should sit at an **estimated height** with
ramps, instead of lying flat on the street. Navigation and planning are adapted where that is needed. OSM gives topology
(`bridge`, `layer`, `incline`), not heights, so the height has to be estimated or taken from another source.

## Context

- **Today bridges are flat.** `SurfaceRules.IsBridge` (`Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs:139`) marks
  highway ways with `bridge=*`. Their decks lie at `SurfaceHeights.Street` (0.002 m, `SurfaceGenerator.cs:19`), and 1 m railings
  are built only where a deck crosses water (`SurfaceGenerator.cs:1761`, `ObstacleGenerator.cs:68/917`).
  `man_made=bridge` / `building=bridge` outlines become `CityClass.Bridge` and build nothing (`CityClassifier.cs:146`,
  `ObstacleGenerator.cs:647`). Sidewalk decks get zone 10 `BridgeSidewalk`, which is allowed (`ZoneCode.cs:28/40`).
- **Tunnels are dropped.** `CityClassifier.IsUnderground` (`CityClassifier.cs:104`) drops every `tunnel` value except `no` and
  `building_passage`, plus negative `layer` and `location=underground`. Tram beds in tunnels are skipped too
  (`SurfaceGenerator.cs:1353`). This also drops `tunnel=covered` (7 footways, 2 service roads in augsburg_large), which are
  at grade.
- **What bridges there are** (augsburg_large snapshot): 45 bridge ways. 43 are short canal crossings of 2–30 m (footway, path,
  steps, one residential street, one service road). The only large one is the ~93 m Gögginger Straße bridge: six parallel ways
  (tertiary, 2 paths, 2 trams, service), `layer=1`, most likely over the rail tracks. There are 5 `man_made=bridge` outlines,
  44 `maxheight` tags and only 2 `ele` tags. Rails (`railway=rail`) become tram beds (zone 7, not allowed). So **in this map
  nothing allowed lies under a deck**: below every deck is water or track.
- **Tunnels**: 168 tagged, most of them streams/canals (74) and service/foot underpasses (~100). The sim's map is flat, so none
  of them can be built without a second level.
- **Navigation assumes one flat level.** The export (`Assets/DeliveryBot/Editor/MapExport/OccupancyMapRasterizer.cs:140-170`)
  overlaps a box over the 0.08–0.6 m band above Unity Y = 0 for each cell and probes for ground below 0.08 m. A deck at 5 m
  would be free space (or Unknown) in the map, and a ramp would be an obstacle. The core is 2D: map_server, costmap, Hybrid A*
  planner + coarse guide, MCL, executive zone checks. The scan filter's ground stage (`delivery_bot_scan_filter`, core#69)
  removes returns below 0.08 m above the plane under `base_link`, so a ramp that starts ahead of a level robot is an obstacle.
- Unity's LiDAR/stereo already see the real geometry, so whatever is built is what the robot perceives.

## Options

### Option A: Visual-only lift, physics and nav stay flat

**Approach.** Keep the drivable deck collider at street level as it is today. Add only render meshes: a raised deck and girder
look, abutments, railings drawn at the estimated height, maybe a "shadow" opening under it. Map, zones and physics don't change.

**Requires.** A visual-only mesh path in `OsmCityImporter` (no collider, Default layer, ignored by the export).

**Costs.** Small (a day or two). But the robot drives through a bridge it "should" be on, and the stereo cameras see a deck
the LiDAR (which hits colliders) doesn't. Sensor data that disagrees is worse than no bridge for a perception stack.

**Enables.** Nicer screenshots and nothing for navigation. Not a basis for later options either.

**Indicator.** ❌

---

### Option B: Estimated 2.5D decks, "top level wins", height-relative export

**Approach.** Build real deck and ramp colliders at an estimated height and keep navigation single-level. Per bridge (parallel
ways grouped by a shared `man_made=bridge` outline or shared end nodes, so Gögginger Straße gets one height):
- **Clearance from what is underneath:** a `maxheight` on a way below + margin, else a table: water/canal 1.5–2.5 m, path
  2.5–3 m, street 4.5 m, rail/tram 5.0–5.5 m (overhead wire). `layer` > 1 stacks those values. A per-element height in
  `overrides.json` beats everything.
- **Ramps:** the rise is spread over the approach ways from each bridge end, at most ~6 % (the usual wheelchair ramp limit,
  well inside the drive's grip). `incline=up/down` says which way. If the approach is too short, the bridge gets a
  "steps/unreachable" flag rather than a steep ramp. Short canal footbridges (≤ 0.5 m rise) can use a gentle hump or stay flat.
- **Export:** the obstacle band becomes relative to the **top walkable surface** in each cell (raycast from above, then the
  same 0.08–0.6 m band above that hit). Under a deck only the top level exists in the map. That is fine as long as nothing
  allowed lies below. Zone raster: the existing "highest surface wins" rule keeps the deck zone.
- **Core follow-ups (delivery_bot_core):** (1) the scan filter's ground stage has to accept a ramp ahead: a slope tolerance,
  or ground from an exported height layer; (2) optionally `map_server` serves a height layer (e.g. `/map_height`) so scan
  filter and odometry can use it; (3) MCL is unaffected in 2D but should be checked on a ramp (pitched scans). Sim-only tuning
  goes in `sim.yaml`.

**Requires.** Height estimator + ramp builder in `CityImport` (pure, EditMode-testable), deck/ramp meshes in the importer, a
change to the export contract (band relative to local ground, written down in README/CLAUDE.md), and core issues for the scan
filter (and a height layer if wanted). No topic changes unless a height map topic is added (README table + core together).

**Costs.** Medium (one session for import + export, one core card). Risks: estimated heights are wrong in detail; ramps that
interpolate along curved approaches can kink; the export becomes 2× slower (two raycasts per cell); "top level wins" silently
cuts off any allowed path under a deck in other maps (needs an export check that warns when an allowed zone is covered).
Slopes make the drive and payload (#80/#99) see real gravity components, which is a feature but needs a check on the brake
and the 5° steering hold.

**Enables.** Real bridges for perception (LiDAR sees railings, stereo sees the deck), slope driving tests, and a height
layer that Option C could build on later. Works for every bridge in the current maps.

**Indicator.** ✅

---

### Option C: Multi-level maps in core

**Approach.** Export one occupancy + zone layer per level (0 = ground, 1 = decks, −1 = underpasses), plus "portal" cells
where ramps join levels. The core tracks the current level (from ramp crossings or `/odom` z) and map_server, costmap,
planner (a 3D state: x, y, θ, level), coarse guide, MCL and executive become level-aware.

**Requires.** A new map format and loader, level-aware costmap/planner/localization in delivery_bot_core, a level source,
viz changes, and README topic table changes (new map messages or a level field). Everything from Option B for the geometry.

**Costs.** Large: several core cards touching every navigation package, and the physical robot gains nothing from it on
flat routes. Planner state space grows; tie-breaking has to stay deterministic across levels.

**Enables.** Streets under bridges stay usable, tunnels and underpasses become possible, and it scales to any city.

**Indicator.** ⚠️ (only once a map needs a usable level under a deck)

---

### Option D: Heights from open terrain/surface data (DGM/DOM)

**Approach.** Instead of estimating, sample deck and terrain heights from an official elevation model. Bavaria publishes
terrain (DGM) and surface (DOM) models as open data. The exact resolution, coverage and licence (thought to be CC BY 4.0)
must be checked before relying on it. DOM minus DGM along a bridge way gives the deck height, and the same data could give
real terrain.

**Requires.** A downloader/tile cache per area (like `fetch_osm.py`), a GeoTIFF/XYZ reader in C#, licence attribution in
`Assets/City/LICENSES.md`, and the export/core work from Option B. Full terrain would also break "Unity Y = 0 is ground" for the
whole city, not just bridges.

**Costs.** Medium-high plus data handling (large tiles, noisy DOM over trees and tram wires). Areas outside Bavaria need
another source.

**Enables.** Realistic heights and gradients; can be plugged into Option B as a better height source per bridge.

**Indicator.** ⚠️ (as an optional height source for B, not as the first step)

---

## Considered and rejected

- **Tunnels as drivable geometry:** needs a level under the ground map (Option C). The robot doesn't need the underpasses in
  the current maps, and stream/canal culverts are irrelevant to it. Keep dropping them. A visual portal is possible, but it is
  only decoration.
- **Tunnels rendered as sunken trenches in a flat world:** that would cut holes into streets that are really drivable above
  them. Rejected.
- **`tunnel=covered` stays dropped:** not rejected, just separate. It is at grade (arcades), so a one-line rule change in
  `IsUnderground` would fix it. That is a small follow-up, not part of this session.
- **Per-element hand-placed bridges in the scene:** breaks the "never edit Generated by hand" rule and is lost on re-import.
- **Use `layer` alone × a fixed 5 m:** all 33 tagged decks are `layer=1`, so this would put 3 m canal footbridges 5 m high with
  80 m ramps. It is the fallback inside B's table, not an estimator by itself.

## Recommendation

**Option B.** Its estimated decks and ramps are real colliders. A height-relative "top level wins" export keeps navigation 2D.
Core needs only one targeted change (the scan filter's ground stage on slopes), plus an optional height layer. The main reason:
in the maps we have, nothing allowed lies under any deck (only water and track), so single-level navigation loses nothing and
the 2D core contract stays intact. Option C stays the path for the day a map needs a usable street under a bridge.
Option D can later replace B's height table.

## Open questions

- Hump or flat for the short canal footbridges (2–30 m, < 1 m real rise)? A gentle hump tests slopes; flat is safer.
- Is the scan-filter change acceptable as a delivery_bot_core card now, and do we want a height layer topic (README table change)?
- Should the export fail or only warn when an allowed zone lies under a deck (relevant for future maps)?
- Max ramp slope for the robot: 6 %, or measured with `slip_probe.py` on slab/asphalt friction?
- Re-export and core map bump for augsburg / augsburg_koe / augsburg_large in the same session, or only augsburg_large first?

## Decision

Option B (estimated bridge decks, top level wins), chosen by the user on 2026-12-21. The open questions above go to
research; tunnels stay out of scope.
