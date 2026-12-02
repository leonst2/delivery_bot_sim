# Status — 70-minimap-maximize

- **Base branch**: main
- **Session branch**: `forge/70-minimap-maximize`

## Log

started: 2026-12-02T13:03:25Z, mode: B, base: main
T1 done: 0af30d2 (reviewed: approved; 10/10 minimap EditMode tests pass. A maximized click is exact to half a pixel, ~0.08 m on 1080p; the card's one-cell (0.05 m) precision is below a pixel)
T2 done: 8305721 (reviewed: approved; compiles, no console errors; Play-mode behaviour checked after T3)
T3 replan: added `Assets/DeliveryBot/Scripts/MinimapPanel.cs` to T3's files (the panel's background belongs to MinimapSlot; a maximized panel needs its own, a new reference field)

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
