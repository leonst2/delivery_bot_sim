# Brainstorm — 111-minimap-zones

> Divergent options. No commitments. No code.

## Topic

Generate the minimap from the imported city's data ([#111](https://github.com/leonst2/delivery_bot_sim/issues/111), part of #103): show the real streets, sidewalks, crosswalks, water and buildings of the loaded city, for the whole chunked area and still for the hand-built test city. Robot, goal and plan stay on top, within the HUD budget.

## Context

- **Today:**
  - `MinimapPanel` renders the city on demand with an orthographic camera into one RenderTexture, coloured by height (`RenderHeightMap`).
  - `ComputeView` fits the view to the static collider bounds.
- **Problem in CitySim:** over 620 × 290 m, one texture is coarse, and height says nothing about where the robot may drive.
- **Data already there:** the stack publishes `/map/zones/coarse` (latched, the whole area at 0.25 m, about 2800 × 1200, cell value = `ZoneCode`; #108, core#65). The minimap already turns an `OccupancyGrid` into a texture overlay (`ApplyGrid`, `CostmapPalette`, `UpdateOverlayLayout`).

## Options

### Option A: Zone-coloured layer from `/map/zones/coarse`

**Approach.**
- Subscribe the coarse zone grid and convert it once per message into a Texture2D with one colour per `ZoneCode` (sidewalk, marked/unmarked crosswalk, street, island, tram, meadow, water, bridge, building, ground).
- Place it with the same layout transform as the costmap overlay, and fit the view to the grid.
- Maps without a zone layer (CityTest) keep the camera render.

**Requires.**
- a pure palette and fill plus a grid-bounds view fit in `DeliveryBot.Minimap`
- one more RawImage in the panel prefab (built by `MinimapPanelPrefabBuilder`)
- the subscription in `MinimapPanel`

**Costs.** Small. About 3.4 M pixels filled once per latched message (rare), and about 13 MB of texture memory. The picture is flat 2D.

**Enables.** #112 can click and snap on the same zone grid. The colours match what the planner sees.

**Indicator.** ✅

---

### Option B: Higher-resolution camera render, tiled per 50 m chunk

**Approach.** Render each chunk with the top-down camera into its own texture, then lay the tiles out.

**Requires.** Tile management, many render passes, memory for about 70 tiles.

**Costs.** Many render passes at start or refresh, and it is still height-coloured, so the zones remain invisible.

**Enables.** A nicer 3D-ish look.

**Indicator.** ⚠️

---

### Option C: Bake a minimap texture at OSM import time

**Approach.** The editor importer rasterizes `SurfaceGenerator` pieces into a PNG next to the generated city. The minimap loads it.

**Requires.** Importer changes, a new generated asset, re-import of Augsburg, and a second source of truth next to the zone export.

**Costs.** Import-time coupling. The minimap could diverge from the stack's zone layer.

**Enables.** It works without the stack running.

**Indicator.** ⚠️

## Recommendation

Option A. The user approved the plan with A as the expected choice.
