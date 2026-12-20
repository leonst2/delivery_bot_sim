# Brainstorm — result-trace-window

## Context

User report (2026-12-20): the minimap in the mission result view "looks kind of cursed". `MissionResultPanel.FillTrace` stretches the
whole minimap backdrop (`MinimapPanel.TryGetBackdrop`; with zones the 700 × 300 m Augsburg grid) over the square `TraceSquare`, and the
trace is mapped into that same window, so the map is squashed about 2.3× and the route is tiny.

## Options

### A. Square window around the route, backdrop placed by rect and clipped (chosen)

A square map window fitted to start, trajectory and goal with a margin and a minimum size of one chunk (50 m). The trace uses that window;
the backdrop image is positioned and sized in the square by its own map bounds and clipped by a `RectMask2D`. Undistorted at any route size,
outside the map the panel background shows. Cost: a pure helper + tests, panel code, a builder line and a prefab rebuild.

### B. Square window, backdrop through `uvRect`

No prefab change, but outside the backdrop the clamped texture smears its edge pixels (routes near the border or longer than the map is tall).

### C. Whole map with the correct aspect (letterboxed)

Undistorted, but the route stays tiny on a large city. Rejected: the result view is about the route.
