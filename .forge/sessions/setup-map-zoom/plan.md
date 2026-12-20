# Plan — setup-map-zoom

## Summary

Clicking the small setup map opens an expanded square map over the setup window, centred on the clicked point at a closer zoom; there the
wheel zooms about the cursor, right/middle drag pans, and left click / drag picks the point and heading for the selected brick, after which
the map collapses. Runs on `forge/22-brick-flow` (same PR as the brick flows).

## Tasks

### T1: Expanded, zoomable setup map

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

Add an expanded state: a left click on the small map (any brick selected) expands the map rect to a square of a serialized fraction of the
overlay canvas's shorter side above a dim backdrop (the minimap's reparent/restore pattern), with the view centred on the clicked point at a
serialized span (clamped to the full view with `MinimapView.Follow`). While expanded: the wheel zooms about the cursor (`ZoomAbout`, minimum
span, bounds = the full view), right or middle drag pans (`Pan`), left click / drag picks for the Start card or a selected Go to (map) brick
with the existing snapping and heading, then collapses (serialized flag); with another brick selected a click only shows the existing note.
Esc (while expanded only; HudInput's Esc exception), a click on the backdrop and a close button collapse it and reset the zoom. The backdrop,
image uvRect/placement, markers and overlay all use the active view. The small map keeps showing the full view. Why: precise picks need
pixels per metre, and the small map has 1.75 m per pixel.

### T2: Builder elements for the expanded map

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`

Add the dim backdrop (full-canvas, raycast on, hidden) and a close/expand button over the map, wired to the new serialized fields; the map
rect keeps its `RectMask2D` so the zoomed backdrop is clipped. A small "click to enlarge" hint near the map. Why: the panel needs the
elements in the prefab.

### T3: Rebuild the setup and HUD prefabs

- **Status**: pending
- **Category**: chore
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`

Lead-run: Build Mission Setup Panel, then Build Sim HUD via the Unity CLI after a clean compile; check that the new references are wired.

### T4: Document the expanded setup map

- **Status**: pending
- **Category**: docs
- **Depends on**: T1
- **Files**: `README.md`

Setup overlay: a click on the map enlarges it around that point; wheel zoom, right/middle drag pan, left click/drag picks and collapses;
Esc, the backdrop or the button closes it.

## Execution batches

| Batch | Tasks  | Strategy   | Notes |
| ----- | ------ | ---------- | ----- |
| B1    | T1     | sequential | Panel |
| B2    | T2, T4 | parallel   | Disjoint files |
| B3    | T3     | sequential | Lead-run rebuild |

## Critical path

T1 → T2 → T3

## Manual checks

- [ ] CitySim setup: a click on the small map enlarges it around that point; the wheel zooms about the cursor, right drag pans, both
  clamped to the map; zones, markers and numbered targets stay aligned.
- [ ] With the Start card or a Go to (map) brick selected, a click in the enlarged map picks there (snap messages as before), a drag sets the
  heading, and the map collapses with the pick shown on the small map and the strip.
- [ ] Esc, the backdrop and the close button collapse it; Esc doesn't close the setup or affect a mission; `O` still toggles the overlay.
- [ ] With a Wait or Go to (location) brick selected, the enlarged map opens but a click only shows the note.

## Out of scope

- Zoom on the small map itself; a sharper zone texture than the 0.25 m coarse grid.

## Rollback strategy

Revert the session's commits and rebuild the setup and HUD prefabs.
