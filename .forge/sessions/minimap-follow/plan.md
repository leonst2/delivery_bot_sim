# Plan — minimap-follow

## Summary

In normal size the minimap follows the robot with a window of 3 × 3 chunks (150 m on the shorter side, the panel's aspect), clamped into the map. Maximized shows the whole map. The result panel's trace background uses a new backdrop accessor, which also fixes the #111 issue where it was empty with zones.

## Tasks

### T1: Add a follow-window helper to MinimapView

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`

Add a pure static helper on `MinimapView`. It returns the window of a given shorter-side span and aspect centred on a point, shifted to lie inside a bounding view. In a dimension where the bounding view is smaller than the window, the window becomes the bounding view, centred there. Add a second helper that gives the `uvRect` of an inner view within an outer view. Why: everything that can be tested stays in the pure assembly.

### T2: Test the follow-window helpers

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs`

Cover:
- centred placement
- clamping at each edge
- a bounding view smaller than the window, in one dimension and in both
- aspect preserved
- the uv rect of an inner view, and of the outer view itself (0, 0, 1, 1)

### T3: Follow the robot in normal size and expose the backdrop

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

**Views.**
- Split the full view (zone fit or camera render fit) from the active view.
- Each frame, the active view is the full view when maximized or without a robot pose (true pose first, estimated pose as fallback). Otherwise it is the T1 window around the robot. Its span is a new serialized field, `followSpan`, defaulting to 3 × `ChunkGrid.ChunkSize`.
- The window keeps its position while a goal is being placed.
- When the active view changes, update the markers' view, mark the markers and the overlay layout dirty, and set the camera image's `uvRect` to the window inside the render view.
- The aspect fitter keeps the full view's aspect.

**Public API.**
- `View` stays the active view.
- Add `FullView`.
- Add a backdrop accessor that returns the shown texture (zone texture, or the camera render) and the map rectangle it covers.

Why: this is the user's request; one active view keeps markers, overlays and clicks consistent.

### T4: Use the minimap backdrop for the result trace

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`

Replace the use of `minimap.View` plus `cityImage.texture` with the T3 backdrop accessor. The trace then gets the whole map (zones or camera render) with its exact rectangle, whatever the minimap's size.

### T5: Document the follow view

- **Status**: pending
- **Category**: docs
- **Depends on**: T3
- **Files**: `README.md`

Update the `MinimapSlot` row of the UI table: in normal size the minimap follows the robot with about 3 × 3 chunks (150 m); maximize shows the whole map.

## Execution batches

| Batch | Tasks  | Strategy   | Notes |
| ----- | ------ | ---------- | ----- |
| B1    | T1     | sequential | Pure helpers |
| B2    | T2, T3 | parallel   | Disjoint files; Mode B runs them in order |
| B3    | T4, T5 | parallel   | Disjoint files |

## Critical path

T1 → T3 → T4

## Manual checks

- [ ] CitySim, normal size: the minimap shows about 150 m around the robot and follows it smoothly while it drives. Near the city edge the window stops at the map border.
- [ ] Maximize (N): the whole map is shown. Restore: back to the follow window.
- [ ] A click or drag in normal size sets the goal at the clicked spot. The view doesn't slide during the drag.
- [ ] CityTest (smaller than the window): the minimap looks as before (whole city, camera render).
- [ ] Mission result panel: the trace background shows the zone map (CitySim) or the camera render (CityTest), aligned with the trace.

## Out of scope

- A square HUD slot or a chunk-snapped view (brainstorm options B and C).
- A zoom control.

## Rollback strategy

Revert the session's commits. No prefab, scene or asset changes.
