# Plan — minimap-zoom

## Summary

Maximize sizes the panel to the map content's aspect (no letterbox bands) and makes the maximized view zoomable with the mouse wheel about
the cursor and pannable with right or middle drag, clamped to the content. Normal size, the setup map and the result panel are unchanged.
Runs on `forge/minimap-zoom`, stacked on `forge/112-map-spawn-goal`.

## Tasks

### T1: Add zoom, pan and aspect-aware maximize helpers

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`

Add to `MinimapView` a zoom about a normalized anchor point (the anchor's map point keeps its normalized position; the shorter side is not
smaller than a minimum span and the view not larger than the bounds; the result is clamped inside the bounds) and a pan by a map-frame
delta clamped to the bounds, sharing `Follow`'s clamp rule. Add a `MaximizedSize` overload that returns the largest panel within the given
fraction of each canvas dimension whose inner area (panel minus a chrome size) has a given aspect. Why: pure, testable geometry keeps the
panel's input code thin.

### T2: Test the new helpers

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs`

Cover zoom in and out about the centre and a corner (anchor point fixed), the minimum-span and bounds limits, clamping at the border, pan
clamping, and the aspect-aware maximize size for wide and tall content (width- and height-limited) including the chrome.

### T3: Rectangular, zoomable maximized minimap

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

When maximized, the aspect fitter uses the content view's aspect and the panel is sized with the new `MaximizedSize`, with the chrome measured
from the current layout; in normal size the aspect stays 1. The maximized active view is a zoom view that starts at the content view and resets
on maximize, restore and content changes. The mouse wheel (only while maximized and not placing a goal) zooms about the cursor with a
per-scroll-unit factor and a per-event clamp, down to a minimum span (new serialized fields); right or middle drag pans. Left click and drag
still set goals. The title hint mentions wheel zoom and right-drag pan while maximized.

### T4: Document zoom and the rectangular maximize

- **Status**: pending
- **Category**: docs
- **Depends on**: T3
- **Files**: `README.md`

Update the `MinimapSlot` row: maximize shows the whole map content at its own aspect, the wheel zooms about the cursor, right or middle drag
pans, and restore resets the zoom.

## Execution batches

| Batch | Tasks  | Strategy   | Notes |
| ----- | ------ | ---------- | ----- |
| B1    | T1     | sequential | Pure helpers |
| B2    | T2, T3 | parallel   | Disjoint files; Mode B runs them in order |
| B3    | T4     | sequential | Docs |

## Critical path

T1 → T3 → T4

## Manual checks

- [ ] CitySim, maximize (N): the window has the map's aspect, with no bands above and below the map.
- [ ] Wheel zooms about the cursor (mouse and trackpad at a usable speed); it stops at the minimum span and at the whole map.
- [ ] Right or middle drag pans, clamped at the map border; the zones, costmap, plan and markers stay aligned while zoomed.
- [ ] Left click sets a goal at the clicked point while zoomed; drag sets the heading. Restore resets the zoom.
- [ ] Normal size still follows the robot in a square window.
- [ ] CityTest (camera render): maximize and zoom work; the image gets softer when zoomed in.

## Out of scope

- A sharper camera render when zoomed in (CityTest only; CitySim uses the zone grid).
- Zoom in normal size, in the setup map or in the result panel.

## Rollback strategy

Revert the session's commits; no prefab or scene changes.
