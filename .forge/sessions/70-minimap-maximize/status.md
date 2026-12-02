# Status — 70-minimap-maximize

- **Base branch**: main
- **Session branch**: `forge/70-minimap-maximize`

## Log

started: 2026-12-02T13:03:25Z, mode: B, base: main

## Manual checks

- [ ] T3 – CitySim, Play – press N, then click the Maximize button – the map is centred and large, the HUD behind
  it is dimmed, and the 3D view keeps rendering
- [ ] T3 – CitySim, Play, maximized – click a goal (and drag) – `/goal_pose` lands at the clicked spot, and the
  panel restores
- [ ] T3 – CitySim, Play, maximized – click the backdrop – the panel restores to `MinimapSlot`
- [ ] T3 – CitySim, Play, maximized – press M, watch the plan – the costmap overlay and plan line are aligned with
  the city; the city image is sharp

## Drive-by observations

## Completion
