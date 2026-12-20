# Plan — minimap-square

## Summary

Make the minimap square: the full view is the square around the map content, and the follow window is `followSpan` × `followSpan`, clamped to the content. It runs on branch `forge/minimap-follow`, after the minimap-follow session.

## Tasks

### T1: Keep the follow window's size when the bounds are smaller

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`

Change `MinimapView.Follow`: in a dimension where the bounds are not larger than the window, centre the window on the bounds and keep its size. Update the doc comment. Why: a square window must stay square near small maps and narrow cities.

### T2: Update the follow-window tests

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs`

Replace the smaller-bounds test with one that expects the window centred on the bounds with unchanged size, in one dimension and in both. Add an aspect-1 case.

### T3: Square full view and follow window in MinimapPanel

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

- Keep the content fit (today's `m_FullView` computation) as the content view.
- Make the full view the square that contains it, and keep the aspect fitter at 1.
- Make the camera render texture square.
- In normal size, the follow window has aspect 1. Its span is the smaller of `followSpan` and the full view's side, and it is clamped to the content view.
- Maximized shows the square full view.

### T4: Document the square minimap

- **Status**: pending
- **Category**: docs
- **Depends on**: T3
- **Files**: `README.md`

State in the `MinimapSlot` row that the map is square, that the follow window is 150 × 150 m (3 × 3 chunks), and that maximize shows the square around the whole map.

## Execution batches

| Batch | Tasks  | Strategy   | Notes |
| ----- | ------ | ---------- | ----- |
| B1    | T1     | sequential | Pure helper |
| B2    | T2, T3 | parallel   | Disjoint files; Mode B runs them in order |
| B3    | T4     | sequential | Docs |

## Critical path

T1 → T3 → T4

## Manual checks

- [ ] CitySim, normal size: the map is square and shows 150 × 150 m around the robot. Near the city edge it doesn't drift into empty margin above or below the city.
- [ ] Maximize (N): a square with the whole city, with background-coloured margins above and below.
- [ ] CityTest: square, whole city, camera render sharp and not stretched.
- [ ] Mission result panel: the trace background is aligned.

## Out of scope

- A square HUD slot (Option C).

## Rollback strategy

Revert the session's commits.
