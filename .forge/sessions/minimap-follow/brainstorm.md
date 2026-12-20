# Brainstorm — minimap-follow

> Divergent options. No commitments. No code.

## Topic

User request: in normal size (not maximized), the minimap should show only the robot's 50 m chunk and the chunks around it, and follow the robot. Today it shows the whole city very small. Only the maximized minimap shows the whole map.

## Context

- The minimap shows the full city view: the zone grid since #111 (PR #124), or the camera render as the fallback.
- CitySim covers about 700 × 300 m. In the small HUD slot that is a few pixels per sidewalk.
- Chunks are 50 m (`ChunkGrid.ChunkSize`). "The chunk and the ones around it" is a 3 × 3 window of 150 m.
- The work is stacked on `forge/111-minimap-zones` (needs the zone backdrop).

## Options

### Option A: Moving view window, panel layout unchanged

**Approach.**
- Keep the full view as today, but make it a separate value from the active view.
- In normal size, the active view is a window centred on the robot. Its shorter side spans 3 chunks (150 m), and it keeps the panel's aspect.
- The window is clamped into the full view, so no empty margin shows at the city edges.
- It is recomputed each frame from the true pose.
- Maximized uses the full view.
- Markers, overlays and click mapping already go through the active view.
- The camera fallback image shows the window through its `uvRect`.

**Costs.** Small. Markers already rebuild every frame while the robot moves, so a moving view adds no mesh work. The overlays only move their RectTransforms.

**Enables.** Readable sidewalks and crosswalks in the small panel. Maximize stays the planning view (#112).

**Indicator.** ✅

---

### Option B: Snap the view to the chunk grid

**Approach.** Show exactly the 3 × 3 chunks around the robot's chunk, and jump to the next set when the robot crosses a chunk border.

**Costs.** It has to be square, which changes the HUD slot's aspect. The view jumps by 50 m, and the robot sits off-centre until the next jump.

**Indicator.** ⚠️ It doesn't really "follow".

---

### Option C: Zoom the content with a scaled container

**Approach.** Put all map content into one RectTransform and translate or scale it to follow, without changing the view.

**Costs.** Icon sizes are in canvas units, so they would scale too. Click mapping and the marker graphic would need a second transform. It is a large refactor.

**Indicator.** ❌

## Recommendation

Option A, with the window's shorter side = 3 × `ChunkSize` (configurable), clamped into the full view, and following paused while a goal is being dragged.
