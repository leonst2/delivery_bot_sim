# Plan — 121-ui-vertex-limit

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Add a pure, allocation-free polyline thinning helper (minimum screen spacing, first and last point kept, hard point cap) to `DeliveryBot.Minimap`, test it, and use it where uGUI polylines are drawn: the minimap plan line and the mission trace. A long route then can't exceed the 65,000-vertex mesh limit ([#121](https://github.com/leonst2/delivery_bot_sim/issues/121)).

## Tasks

### T1: Add a polyline thinning helper to the minimap geometry assembly

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Minimap/PolylineThinning.cs`

A static, deterministic helper.
- **Input:** a point array with a count, already in local (screen) units.
- **Output:** a caller-owned output buffer, and the number of points written.
- **Rules:**
  - A point is kept only if it lies at least `minSpacing` from the last kept point.
  - The first and last input points are always kept.
  - The output never exceeds `maxPoints`: if the spacing rule would leave more, every n-th candidate is taken with a fixed stride, still keeping the last point.
  - Degenerate inputs (count 0, 1, non-positive spacing, cap below 2) are defined and documented.

Why: a sub-pixel-dense line looks the same thinned, and a hard cap makes the vertex budget provable.

### T2: Test the thinning helper

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Minimap/PolylineThinningTests.cs`

EditMode tests:
- a dense straight line is thinned to the spacing
- first and last points are always kept, also when the last is closer than the spacing
- the output never exceeds the cap, for 100,000 points
- a corner sharper than the spacing survives as a kept point
- degenerate inputs
- same input gives the same output
- the output buffer is reused without allocation where it is large enough

Why: the helper is the only place the behaviour can be tested outside Play mode.

### T3: Draw the minimap plan and the mission trace through the helper

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs`, `Assets/DeliveryBot/Scripts/MissionTraceGraphic.cs`

- **`MinimapMarkerGraphic`:** map the plan points to local units into a reused buffer, thin them (spacing about 1 local unit, cap sized so the plan uses at most about 12,000 segments and leaves room for the markers), then draw as before.
- **`MissionTraceGraphic`:** treat the trajectory the same way.

Keep the drawing order, colours and widths unchanged. No per-frame allocations after warm-up.

Why: these are the two unbounded polylines. The LiDAR plot is bounded by one scan.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                           |
| ----- | ------ | ---------- | ----------------------------------------------- |
| B1    | T1     | sequential | Helper first; T2 and T3 depend on it            |
| B2    | T2, T3 | parallel   | Disjoint files (Mode B: run one after another)  |

## Critical path

T1 → T2 (or T3): 2 tasks.

## Manual checks

- [ ] T3 – CitySim, stack up – mission Spawn_West → Goal_East (longest route) with the minimap open, then maximized – plan line drawn along the whole route, no "Mesh can not have more than 65000 vertices" in the Console
- [ ] T3 – CitySim – after a mission finishes, the result panel trace – trajectory looks unchanged (no visible corner cutting)

## Out of scope

- Throttling `MinimapPanel`'s per-update `SetVerticesDirty()` (a perf topic of its own).
- `LidarPlotGraphic` (bounded by one scan).
- Drawing the route guide separately on the minimap.

## Rollback strategy

Revert the PR. The helper is additive, and the two call sites go back to drawing every point.
