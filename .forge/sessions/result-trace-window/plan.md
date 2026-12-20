# Plan — result-trace-window

## Summary

The result view shows a square map window around the route (margin, at least one 50 m chunk) instead of the whole map stretched into the
square; the backdrop is placed undistorted by its map bounds and clipped. Runs on `forge/result-trace-window`, stacked on
`forge/minimap-zoom`.

## Tasks

### T1: Add a square route window helper

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionTraceGeometry.cs`

Add a function that returns the square map window (min corner and side) around start, trajectory and goal: content bounds plus a margin
fraction of the larger extent, at least a minimum side, centred on the content, with the existing non-finite guards. Why: the window rule is
pure and testable.

### T2: Test the route window

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionTraceGeometryTests.cs`

Cover a long east-west route (square, centred, margin), a short route (minimum side), a single point, null trajectory and non-finite input.

### T3: Clip the trace backdrop

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Editor/MissionResultPanelPrefabBuilder.cs`

Add a `RectMask2D` to `TraceSquare` so a backdrop larger than the window is clipped. The background keeps its stretch layout in the builder;
the panel positions it at runtime.

### T4: Route window in the result panel

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`

`FillTrace` computes the route window (margin and minimum side of one chunk as serialized fields), passes it to the trace graphic as the
window, and places `traceBackground` inside the square by the backdrop's map bounds relative to the window (anchors in normalised window
coordinates), so the map keeps its aspect. Without a result, fall back as today.

### T5: Rebuild the result panel and HUD prefabs

- **Status**: pending
- **Category**: chore
- **Depends on**: T3, T4
- **Files**: `Assets/DeliveryBot/UI/Panels/MissionResultPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`

Run Build Mission Result Panel, then Build Sim HUD, after a clean compile. The diff adds only the mask (plus fileID re-serialisation).

### T6: Document the route window

- **Status**: pending
- **Category**: docs
- **Depends on**: T4
- **Files**: `README.md`

The result panel line says the trace shows a square window around the route over the minimap backdrop.

## Execution batches

| Batch | Tasks      | Strategy   | Notes |
| ----- | ---------- | ---------- | ----- |
| B1    | T1, T3     | parallel   | Disjoint files; Mode B runs them in order |
| B2    | T2, T4     | parallel   | Disjoint files |
| B3    | T5, T6     | parallel   | Disjoint files |

## Critical path

T1 → T4 → T5

## Manual checks

- [ ] CitySim, finish a mission: the result view shows the route large and the map undistorted (streets and buildings at their real shape).
- [ ] A long route (e.g. East→West) fits with a margin; a short one shows at least one chunk.
- [ ] Near the map border the area outside the map shows the panel background, not smeared pixels.
- [ ] CityTest (camera render backdrop): same, aligned with the route.

## Out of scope

- Zoom or pan in the result view.

## Rollback strategy

Revert the session's commits and rebuild the result panel and HUD prefabs.
