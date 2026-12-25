# Brainstorm — osm-polygon-area

> Divergent options. No commitments. No code.

## Topic

Import an OSM city from a non-rectangular GeoJSON polygon drawn on geojson.io, so that only the area inside the shape becomes part of the
sim and of the exported map. The user's preference: **only chunks that lie completely inside the polygon are imported**.

## Context

- Today `GeoJsonArea` (New Map from GeoJSON) reduces any input to its bounding box, warns when the shape isn't an axis-aligned rectangle, and
  merges several features into one bbox. Importer, generators and export all work on one axis-aligned `section` rect
  (`ChunkGrid.Section`, `PolygonClip.ClipToRect`, `LineBuffer.ClipPolyline`); pieces are assigned to a chunk by their centre, not cut per
  chunk, so long pieces span several chunks.
- Trigger: in `augsburg_large` the Gögginger cutting makes the runtime trams (always at Y = 0) drive through the bridge deck and into each
  other. The user wants a map of the old town without the rail yard.
- The drawn shape (`~/Downloads/untitled.geojson`, 22 Dec 10:38) has 20 vertices: bbox about 1953 × 1776 m (40 × 36 = 1440 chunks, larger
  than augsburg_large's 720), polygon 2.23 km² (64 % of the bbox). **828 chunks lie completely inside** (2.07 km², 93 % of the polygon),
  about 135 are cut by the edge, about 477 are outside. The Gögginger bridge is inside the bbox but 37 m outside the polygon. The file also
  holds a second, stray feature: a 100-vertex polygon about 2 m wide (an accidental circle).
- The core map server already treats chunks without a file as unknown (`chunked_map.py`), so a map with holes in its chunk grid needs no core
  change.

## Options

### Option A: Chunk mask (only fully included chunks)

**Approach.** The area becomes the set of 50 m chunks that lie completely inside the polygon: a rectilinear "staircase" region. The importer
generates as today on the bbox, then clips every piece (surfaces, obstacles, railings, tram beds and rails) to that region. Excluded chunks
get no ground, no city geometry and no chunk file in the export; the export writes only included chunks, so everything else is unknown in
the core. Tram routes are cut where they leave the region.

**Requires.** The polygon (and the derived chunk mask) in `area.json`; `GeoJsonArea` accepting one polygon and rejecting or warning about
extra tiny features; a clip of pieces against a union of axis-aligned squares (rect clipping per chunk, or a rectilinear outline polygon);
chunk skipping in import and export; tram routes cut at the mask; spawn/goal checks inside the mask. No core change.

**Costs.** Medium: about as large as the wizard session. Clipping against axis-aligned edges is the simplest robust case and reuses the
existing rect clippers. Up to 50 m along the edge is lost (7 % of this shape). Every cut piece gets new seams at chunk borders, so import
output for masked maps is new; rectangle maps must stay byte-identical (no mask = today's path).

**Enables.** Chunk-aligned boundaries match the core's chunk loading and the export exactly (no half-filled chunks, no partly-unknown
chunks at the edge). Fewer files for odd shapes. Masks could later be edited per chunk (add or remove a chunk by hand in `area.json`).

**Indicator.** ✅

---

### Option B: Exact polygon clip

**Approach.** Clip everything to the drawn polygon itself. Chunks cut by the edge are imported and exported partly: the part outside the
polygon is unknown in the occupancy map and "no data" in the zone layer.

**Requires.** A general polygon clipper for areas and polylines against an arbitrary simple polygon (today only rect clipping exists); a
polygon mask in the rasterizer and zone raster; edge handling for buffered lines whose stroke crosses a diagonal edge.

**Costs.** Higher: general clipping is where robustness bugs live (slivers, degenerate edges, holes touching the edge). Diagonal borders cut
buildings and streets at odd angles, visible in the scene. Partly unknown edge chunks are fine for the core but cost export time for little
area.

**Enables.** Uses 100 % of the drawn area; any shape the user draws is honoured exactly.

**Indicator.** ⚠️

---

### Option C: Full bbox import, mask only in the export

**Approach.** Import the bbox as today. The export marks everything outside the polygon (or outside the full-chunk mask) as unknown and skips
those chunks, so the robot never plans there. The scene keeps the whole bbox.

**Requires.** A mask in `ChunkedMapExport` only, plus the polygon in `area.json`.

**Costs.** Small. But the scene still contains the area outside the shape, including the Gögginger bridge and the rail yard, so the tram
problem that triggered this stays, and import time and scene size don't shrink.

**Enables.** A quick way to keep the robot inside an area of interest without touching the importer.

**Indicator.** ❌ for this goal (doesn't remove the bridge or the trams outside the shape); possibly useful later as a "work area" setting.

---

## Considered and rejected

- **Several rectangles instead of a polygon** (the user draws boxes): same import work as Option A with worse input ergonomics.
- **Dropping whole chunk GameObjects after a full import:** pieces are assigned to chunks by their centre, so long pieces would stick out of
  or vanish at the border; ragged and not equal to the exported map.
- **Overpass `poly:` filter for the fetch:** shrinks the snapshot, but ways crossing the edge come back whole anyway and the snapshot would no
  longer match `fetch_osm.py`; clipping is still needed. Keep the bbox fetch.

## Recommendation

Option A, the chunk mask. It is what the user asked for, and its main property is that the imported scene, the exported map and the core's
chunk loading all share one boundary made of whole 50 m chunks, while the only geometry it needs is clipping against axis-aligned edges,
which the importer already does robustly. For this shape it keeps 93 % of the drawn area and leaves the Gögginger bridge and the rail yard
out.

## Open questions

1. Edge rule: should a chunk count as included only when it is 100 % inside, or above a threshold (for example 90 %)? (User preference:
   completely inside.)
2. Trams leaving the region: cut routes at the edge (trams appear and vanish there), or drop routes that leave the region altogether?
3. The stray 2 m feature: reject any GeoJSON with more than one polygon, or ignore features below a size threshold with a warning?
4. Streets that end at the edge: keep them as dead ends (the robot just can't drive on), or add a barrier along the region border in the
   scene so the robot can't leave it physically?
5. Should the new old-town map be a new area (e.g. `augsburg_oldtown`, new scene) and keep `augsburg_large` as it is?

## Decision

Chosen: Option A (chunk mask) — 2026-12-22 — only chunks that lie completely inside the polygon are included (open question 1 answered: 100 %, no threshold). Open questions 2–5 are still open; research proposes answers.
