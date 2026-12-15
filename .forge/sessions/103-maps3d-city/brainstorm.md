# Brainstorm — 103-maps3d-city

> Divergent options. No commitments. No code.

## Topic

How to build the epic [#103](https://github.com/leonst2/delivery_bot_sim/issues/103): a real place imported from
maps3d.io, every surface type modelled with visual and physics materials, and a robot that plans and drives only on
sidewalks, crossing streets only at marked crosswalks. The central choice is **where the city's geometry and its
semantics (street / sidewalk / crosswalk / …) come from**, because that one source decides the shape of all other
stories: import (#104), classification (#105), geometry and colliders (#106), materials (#107), zone map (#108),
evaluation (#109), and the core stories core#65 (sidewalk-only planning) and core#66 (stay in zones while driving).

## Context

- **Today:** `Assets/City/City.prefab` is a hand-built block city made of primitives (Ground, 4 blocks with houses,
  Markings, traffic lights, spawn and goal points). `Tools > City > Build Surfaces` (`CitySurfaceBuilder`) generates
  the Asphalt, ConcreteSlabs and CrosswalkPaint materials and physics materials, and assigns them **by object name**.
  `Tools > City > Export Occupancy Map` (`Editor/MapExport`, own asmdef) rasterizes every static non-trigger collider in
  the 0.08–0.6 m band into `map.pgm` + `map.yaml` (0.05 m, origin −50, −50). The core `map_server` loads that file.
  `LICENSES.md` lists no third-party assets. No glTF importer is installed.
- **maps3d.io:** exports glTF / OBJ / DXF / SKP meshes plus 2D GeoJSON. The data is Overture/OSM (ODbL) with terrain
  (CC BY). It is undocumented whether the glTF is split per object type, and which tags the GeoJSON keeps.
- **OSM reality that matters here:** streets are mostly **lines** with a width hint, not polygons. Sidewalks are either
  separate `footway=sidewalk` lines or only a `sidewalk=both` tag on the street. Crosswalks are `highway=crossing`
  nodes or `footway=crossing` lines. So "sidewalk polygons" and "crosswalk polygons" usually have to be **derived**
  (buffered) by us, whichever option we pick. Buildings, water and parks are polygons.
- **Constraints:** Unity only simulates. Zone logic for planning goes into delivery_bot_core (core#65, core#66). The
  map frame origin stays the Unity world origin. The export must be deterministic. Moving things stay on `Dynamic`.
  The curb stays 0.05 m (below the 0.08 m obstacle band). Topic names come from the README table, so a zone topic is a
  README table change plus a core change.

## Options

### Option A: Mesh-first: import the maps3d.io glTF, classify its meshes

**Approach.** Pin glTFast and import the glTF export as the city. Classify each mesh node (#105) by its node name or
by matching it against GeoJSON features (centroid in polygon), with a manual override list. Add colliders to the
imported meshes (mesh colliders on ground surfaces, boxes or convex hulls on buildings), assign materials by class,
and rasterize the zone map from the classified colliders, the same way the occupancy map is rasterized today.

**Requires.** glTFast pin. An import post-processor that classifies nodes and stores overrides by a stable node key.
A classification component on each object, which the zone rasterizer reads. Mesh colliders on large terrain meshes.

**Costs.** Highest risk: everything depends on an undocumented node structure. If the export merges all streets and
sidewalks into one mesh, classification has to cut meshes, which is a project of its own. Terrain meshes are usually
not flat, so the 0.05 m curbs and drivable decks would be whatever the mesh has, and lidar/physics behaviour becomes
unpredictable. Large mesh colliders are slower in PhysX. Re-import determinism depends on the importer.

**Enables.** The most "real" look, including terrain relief and building shapes, with little modelling work if the
export cooperates.

**Indicator.** ⚠️ (only if a sample export proves per-type meshes with flat ground)

---

### Option B: Data-first: generate the city procedurally from the GeoJSON

**Approach.** Treat the GeoJSON as the only source. A `Tools > City > Import maps3d.io Map` editor step reads it,
projects to metres around a chosen origin, and **generates** the city: street polygons (buffered from the centre
lines by lane count / width), sidewalk strips raised 0.05 m along them (from `footway=sidewalk` lines or from the
street's `sidewalk` tag), crosswalk strips at `highway=crossing`, meadows and water from polygons, bridges as a deck
with railings where a way has `bridge=yes`, buildings as extruded footprints (height from tags, default per level).
Every generated object carries its class from birth (#105 becomes a mapping table plus an override file), gets its
material from `CitySurfaceBuilder` (#107), and has a simple collider (box/flat mesh). The zone map (#108) can be
rasterized directly from the classified polygons, not from colliders. The glTF is not used at all.

**Requires.** A GeoJSON parser (Unity has none built in; a small hand-written one or Newtonsoft, already a package
dependency of many Unity packages, to be checked), polygon buffering and triangulation (hand-written or a small
library), a projection (local equirectangular/UTM is enough at city-block scale). New editor asmdef with EditMode tests.

**Costs.** The most code on our side: buffering, line-to-polygon junctions, triangulation and corner cases at street
intersections. Looks simpler than a photogrammetry-style mesh: flat ground, box buildings. Medium risk, but the risk
is in our own code and testable in EditMode tests. Fully deterministic by construction.

**Enables.** Exact, clean semantics: zones, colliders and materials agree by construction, which is what core#65,
core#66 and #109 depend on. Flat drivable ground with exact 0.05 m curbs. Any area, re-importable, and the same
pipeline later works with plain OSM data if maps3d.io changes its export.

**Indicator.** ✅

---

### Option C: Hybrid: procedural ground from the GeoJSON, glTF for buildings and scenery

**Approach.** Like B for everything the robot touches or plans on (streets, sidewalks, crosswalks, curbs, meadows,
water, bridges), but take buildings, trees and other scenery from the glTF export, aligned by the same origin. Those
imported meshes only need a class (building / vegetation = static obstacle) and simple colliders, which is easy even
if the glTF is merged per type.

**Requires.** Everything from B, plus glTFast and an alignment check between the GeoJSON projection and the glTF's
coordinates (both come from maps3d.io, but whether they share the origin and projection is unknown).

**Costs.** B's cost plus the import package and the alignment risk. Building meshes as obstacles need colliders that
match the visible shape for the lidar; mesh colliders on many buildings cost physics time.

**Enables.** Real-looking buildings without writing an extrusion that matches them, while the navigation-relevant
ground stays clean. B can be built first and C added later as a visual upgrade, because buildings are only
obstacles.

**Indicator.** ✅ (as a later step on top of B)

---

### Option D: Zones as a separate painted layer on top of the existing hand-built city

**Approach.** Skip the real-world import for now: keep the hand-built `City.prefab`, add a classification component
to its objects, generate the zone map from it, and do core#65/#66 against that. maps3d.io comes later.

**Requires.** Classification component, zone rasterizer, core map server and planner changes.

**Costs.** Little, but it doesn't deliver #104 and the city stays a toy. Real-world street layouts (curved sidewalks,
odd crosswalks) only show up later.

**Enables.** The sidewalk-only navigation (the part that affects the robot) can be built and tested in parallel with
the import, on a small map whose answers are known.

**Indicator.** ⚠️ (useful as the first slice, not as the whole epic)

## Considered and rejected

- **Pulling OSM directly via Overpass instead of maps3d.io:** the epic asks for maps3d.io. It stays a fallback if the
  export lacks tags; option B is built so that it would also read OSM-derived GeoJSON.
- **Zone classification at runtime in Unity (raycast against tagged colliders per step):** navigation logic in Unity
  breaks "Unity only simulates". Zones go to core as a map layer.
- **Encoding zones into the occupancy grid's values (e.g. street = 99):** mixes two meanings in one grid, breaks the
  costmap's obstacle semantics and the existing map consumers. A separate layer is cleaner.
- **Commercial Unity map SDKs (e.g. tile streaming services):** licensing, network dependence at import, and not
  maps3d.io.

## Recommendation

**Option B, sliced with D first.** Generate the navigable city from the GeoJSON, because sidewalk-only planning,
zone-safe steps and the violation measurement all depend on zones, colliders and materials that agree exactly, and a
generated city gives that by construction and deterministically, while a classified mesh only gives it if an
undocumented export happens to cooperate. The zone pipeline (classification component → zone raster → core map server
topic → core#65/#66) can be built first on the existing hand-built city (D), so it is independent of the import.
C (glTF buildings) stays an optional visual upgrade afterwards.

## Open questions

1. **Sample export:** can you pick the starting area and download one maps3d.io export (glTF + GeoJSON) into the
   scratch area? Research needs to see which tags the GeoJSON keeps (`highway`, `footway`, `sidewalk`, `crossing`,
   `bridge`, `width`, `building:levels`), and whether the glTF shares the GeoJSON's origin.
2. **Size:** what area should the first city cover? The occupancy map is currently 100 × 100 m at 0.05 m (2000²
   cells); a 500 × 500 m area is 10 000² cells (100 MB as PGM), which needs tiling or a coarser zone raster.
3. **Old city:** does the hand-built `City.prefab` stay (as a test map, like DriveTest) or get replaced in CitySim?
   Spawn/goal points, traffic lights and waypoints for the dynamic actors would have to be regenerated for a new city.
4. **Zone topic contract:** a new latched `/map/zones` (`nav_msgs/OccupancyGrid`, cell values = zone class) next to
   `/map` is the simplest. Is a standard message with class codes acceptable, or do you want a custom message in
   `delivery_bot_interfaces`?
5. **Attribution / share-alike:** is it acceptable that a map derived from ODbL data (the exported `map.pgm` and the
   zone raster, both committed to delivery_bot_core) is ODbL too?

## Decision

Chosen: Option B (city generated from the map data) — 2026-12-14 — the data source is OpenStreetMap via the Overpass
API instead of maps3d.io, whose exports are paid (its GeoJSON is OSM data anyway; issues #103, #104, #105 and #110
were updated). Open question 1 is answered by a sample fetch: first section = the ~620 × 290 m rectangle in
`section.geojson` (central Augsburg), query in `overpass-section.overpassql`, whole area in `area.geojson` /
`overpass-query.overpassql`. Sidewalks are mostly separate `footway=sidewalk` lines, crossings carry
`crossing:markings`. Option D (zone pipeline first, on the hand-built city) is not part of the decision; research
covers B, and slicing is decided in the plan.
