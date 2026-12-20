# Brainstorm — minimap-zoom

## Context

User request (2026-12-20): in maximize mode the map view should be zoomable, and the maximized window should be rectangular, without the
black padding above and below the map. Today maximize shows the square full view (`m_FullView`, minimap-square), so a wide city such as
Augsburg (about 700 × 300 m) is letterboxed in a square window.

## Options

### A. Content-aspect window, wheel zoom about the cursor, right/middle-drag pan (chosen)

The maximized panel is sized so that its map area has the content view's aspect, inside 90 % of the canvas. The maximized view starts at the
content view; the mouse wheel zooms about the point under the cursor, down to a minimum span, and right or middle drag pans. Both are
clamped to the content. Left click and drag keep setting goals. Cost: two pure geometry helpers with tests, panel input, a README row.

### B. Zoom buttons (+ / −) and pan by keys

No pointer changes, but keys conflict with `HudInput` owners and the drive keys, and it is slower to use. Cost: similar, plus key gating.

### C. Separate full-screen map window

A second panel with its own layout. Duplicates the marker, overlay and goal code. Rejected.

## Decision

A. The square full view stays as it is for the render, the setup map and the result panel; only the maximized active view changes.
