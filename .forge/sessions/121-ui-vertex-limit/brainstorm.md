# Brainstorm — 121-ui-vertex-limit

> Divergent options. No commitments. No code.

## Topic

uGUI throws `ArgumentException: Mesh can not have more than 65000 vertices` on long CitySim routes ([#121](https://github.com/leonst2/delivery_bot_sim/issues/121), part of #103). A `Graphic` whose `OnPopulateMesh` emits more than 65,000 vertices fails to draw.

## Context

- **Likely culprit:** `MinimapMarkerGraphic` draws the stack's `/plan` as one quad (4 vertices) per pose pair. `/plan` is sampled every 5 cm, plus the route guide part.
  - East→West: about 8,000 poses, so 32,000 vertices.
  - A 757 m route guide (seen in a run): more than 16,250 poses, over the limit.
  - The graphic is marked dirty every update, so the mesh is also rebuilt every frame.
- **The others are bounded:**
  - `MissionTraceGraphic`: driven trajectory, about 0.25 m spacing.
  - `LidarPlotGraphic`: one scan.
- **Shape of the fix:** a line that dense is far below one pixel per segment on the minimap. Fewer points look the same.

## Options

### Option A: Thin the polyline in screen space (distance threshold + cap)

**Approach.** A pure helper in `DeliveryBot.Minimap` takes the points (already in local/screen units) and keeps a point only if it is at least `minSpacing` (≈ 1 px) away from the last kept point. The first and last points are always kept. A hard cap on the output count then raises the spacing (stride) so a line can never exceed the vertex budget. `MinimapMarkerGraphic` (and `MissionTraceGraphic`, for safety) draws the thinned points.

**Requires.** One pure static helper plus EditMode tests, and small call-site changes in two graphics.

**Costs.** Small. O(n) per rebuild, deterministic, no allocations if it writes into a reused buffer. At extreme zoom-out, corners are rounded off by up to `minSpacing`, which is invisible at 1 px.

**Enables.** The same helper for any future polyline (route guide, history traces).

**Indicator.** ✅

---

### Option B: Douglas–Peucker simplification

**Approach.** Simplify the polyline with a pixel tolerance, keeping corners exactly.

**Requires.** A recursive or stack-based implementation plus tests.

**Costs.** O(n log n) on average, O(n²) worst case, more code, and still needs a cap. The visual gain over A is nil at 1 px tolerance.

**Enables.** Better fidelity for coarse tolerances.

**Indicator.** ⚠️

---

### Option C: Split the line over several Graphic children

**Approach.** Keep every segment, spread across child graphics with fewer than 65k vertices each.

**Requires.** Child management and pooling, plus ordering with the other markers.

**Costs.** Keeps drawing about 32k+ invisible sub-pixel quads per frame, so perf stays bad, and the code gets more complex.

**Enables.** Nothing users can see.

**Indicator.** ❌

## Recommendation

Option A. The user asked to proceed without further questions ("do everything you can"), so A is taken as chosen.
