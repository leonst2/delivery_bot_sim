# Brainstorm — setup-map-zoom

## Context

User request (2026-12-21): the map in the flow editor (setup overlay) should be expandable and zoomable by clicking into it, because
picking a position on the small 400 px map (the whole city, about 1.75 m per pixel) is hard and imprecise.

## Options

### A. Click the small map to open an expanded, zoomable picker (chosen)

A click on the small map opens a large square map over the setup window (dimmed backdrop), centred on the clicked point at a closer
zoom. In the expanded map the wheel zooms about the cursor, right or middle drag pans, and left click / drag picks the point and heading
for the selected Start or Go to (map) brick, then the map collapses. Esc, the backdrop or a button closes it. Reuses `MinimapView`
zoom/pan/follow from minimap-zoom. Cost: panel input and view state, builder elements, a prefab rebuild, README.

### B. Zoom in place (wheel on the small map), no expansion

Simple, but the map stays 400 px; precision improves only by zooming, context is lost. Rejected as the only mode.

### C. Pick on the HUD minimap (maximized) instead

Reuses the minimap maximize, but the minimap publishes goals and is locked during flows; mixing setup picks into it couples two panels.
Rejected.
