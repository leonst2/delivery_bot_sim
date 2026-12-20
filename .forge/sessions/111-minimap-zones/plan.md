# Plan — 111-minimap-zones

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

The minimap draws the static city as a camera render. This plan adds a zone-coloured backdrop built from the latched `/map/zones/coarse` OccupancyGrid (Option A). The colour mapping and the grid-fitted view are pure, tested logic in `DeliveryBot.Minimap`. `MinimapPanel` converts the grid once per message into a reused texture and shows it on a new `zonesImage`. When no zone grid has arrived (CityTest, single-file maps), the existing camera render stays. The costmap overlay and the markers keep drawing on top. The prefab builder gains the new RawImage, and the prefabs are regenerated through the menus.

## Tasks

### T1: Add zone palette and grid-fitted view to the Minimap assembly

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Minimap/ZoneMinimap.cs`, `Assets/DeliveryBot/Scripts/Minimap/DeliveryBot.Minimap.asmdef`

Add a pure `ZonePalette` next to `CostmapPalette`: zone code to colour, a 256-entry lookup table indexed by the data byte (cast from sbyte), unknown and negative codes mapped to transparent or the no-data colour, and a `Fill` that writes a grid's sbyte data into a pixel array without allocating. Add a small helper that derives the minimap view bounds (min/max in map coordinates) from a grid's origin, width, height and resolution; zone grids are assumed to have yaw 0, and the helper documents that. The colour choices must keep every `ZoneCode` (0–11) visually distinct and make the allowed zones (street, crosswalk, sidewalk) stand out from buildings and water.

The asmdef gets a reference to `DeliveryBot.CityImport` for `ZoneCode`. Checked: CityImport references only the ROS-TCP-Connector assemblies, so no cycle arises. Why first: the panel and the tests both depend on it.

### T2: Test zone palette and grid bounds

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Minimap/ZonePaletteTests.cs`, `Assets/DeliveryBot/Tests/Editor/Minimap/DeliveryBot.Minimap.Tests.asmdef`

EditMode tests for: every defined code maps to a distinct, opaque colour; negative and unknown codes follow the documented fallback; the LUT indexes negative sbyte values correctly; `Fill` maps a small grid to the expected pixels in the expected row order and tolerates data shorter than the pixel array; the grid bounds helper returns the expected min/max for a non-zero origin and a non-unit resolution. The test asmdef gets a `DeliveryBot.CityImport` reference if the tests use `ZoneCode`.

### T3: Show the zone backdrop in MinimapPanel

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

Subscribe to the zone topic (serialized topic field defaulting to `/map/zones/coarse`) the same way as the latched `/map`. Keep only the latest pending message and handle it in `Update` at most once per frame, following the `OnGrid`/`ApplyGrid` pattern: check `IsMapFrame`, check `SystemInfo.maxTextureSize`, reuse the Texture2D when the size matches, fill it with `ZonePalette`, apply once. Lay the new `zonesImage` out like the costmap overlay (`UpdateOverlayLayout`).

While a zone grid is present: fit the view to the zone grid bounds (via the T1 helper, still grown by the existing padding), show `zonesImage`, and hide `cityImage`'s render. Don't trigger `RenderCity` while zones exist, so the refresh button and scenario changes cost nothing. With no zone grid, behaviour is exactly today's camera render and collider-bounds fit. A reconnect or `/load_map` that delivers a new grid replaces the texture. Frame changes and view refits must not cause a one-frame spike (view is recomputed before the overlays are laid out in the same `Update`). Click and drag input stays on the panel; pointer handling must not depend on `cityImage` being visible.

### T4: Add ZonesImage to the prefab builder and rebuild prefabs

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs`, `Assets/DeliveryBot/UI/Panels/MinimapPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`

The builder creates a `ZonesImage` RawImage between the city image and the costmap overlay, assigns `panel.zonesImage`, and keeps the draw order city, zones, costmap, markers. `cityImage` is the click target today (raycast on) and may be disabled while zones are shown, so `zonesImage` becomes a raycast target too, and the comment in the builder is updated to say so. The costmap overlay and markers stay non-raycast. Then run Tools > Delivery Bot > Build Minimap Panel and the SimHUD builder menu so both prefabs carry the new image; never hand-edit the prefabs. Confirm `SimHUD.prefab` picks up the new child and the reference, and check the prefab diff for unrelated changes. If the SimHUD builder menu name differs from the research note (`SimHudPrefabBuilder`), use the existing menu entry that re-nests the panel.

### T5: Document the zone minimap in the README

- **Status**: pending
- **Category**: docs
- **Depends on**: T3
- **Files**: `README.md`

In the topic table, add the minimap as a subscriber of `/map/zones/coarse` (the row exists; only the "who" column changes). In the UI/minimap section, describe the zone-coloured backdrop, the colour legend, and the fallback to the camera render on maps without a zone layer. No topic or message changes, so no issue list update.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                                  |
| ----- | ------ | ---------- | ------------------------------------------------------ |
| B1    | T1     | sequential | Pure logic and asmdef; everything depends on it        |
| B2    | T2, T3 | parallel   | Disjoint files (tests vs. panel); Mode B runs them in order |
| B3    | T4, T5 | parallel   | Disjoint files (builder and prefabs vs. README)        |

## Critical path

T1 → T3 → T4 (3 tasks)

## Manual checks

- [ ] T3/T4 – CitySim, Play with the stack up – open the minimap – zones show in distinct colours (streets, sidewalks, crosswalks, buildings, water, meadow), no camera city render underneath.
- [ ] T3 – CitySim – compare an allowed zone (marked crosswalk) with the robot's real path – colours and positions match the map; the view is fitted to the zone grid bounds.
- [ ] T3 – CitySim – check plan, goal, robot pose, cyclists and the costmap overlay – all draw on top of the zones and align with it.
- [ ] T3 – CityTest (no zone layer) – open the minimap – the camera city render appears as before, no empty or black backdrop.
- [ ] T3 – CitySim – click and drag on the minimap (set goal, pan) – input works with the zone backdrop.
- [ ] T3 – CitySim – stop and restart the endpoint, or reload the map – no frame spike, no error in the Console, the zones come back.
- [ ] T4 – inspect `MinimapPanel.prefab` and `SimHUD.prefab` in Unity – `zonesImage` is assigned and in the expected order.

## Out of scope

- A zone legend widget in the UI (the README describes the colours instead).
- Showing the fine `/map/zones` layer or zooming between coarse and fine.
- Changing `ZoneCode`, the zone topics or anything in `delivery_bot_core`.
- Changing `MissionStatsRecorder` or other `/map/zones` users.
- Removing the camera render path; it stays as the fallback.
- Automated coverage for `MinimapPanel` (it sits in Assembly-CSharp); only the pure logic is unit-tested.

## Rollback strategy

Revert the session's PR. There is no data migration. The prefabs are regenerated output, so the revert restores the earlier prefabs. A smaller step back is to clear the zone topic field, which makes the panel use the camera render.
