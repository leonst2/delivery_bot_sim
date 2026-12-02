# Status — 70-minimap-maximize

- **Base branch**: main
- **Session branch**: `forge/70-minimap-maximize`

## Log

started: 2026-12-02T13:03:25Z, mode: B, base: main
T1 done: 0af30d2 (reviewed: approved; 10/10 minimap EditMode tests pass. A maximized click is exact to half a pixel, ~0.08 m on 1080p; the card's one-cell (0.05 m) precision is below a pixel)
T2 done: 8305721 (reviewed: approved; compiles, no console errors; Play-mode behaviour checked after T3)
T3 replan: added `Assets/DeliveryBot/Scripts/MinimapPanel.cs` to T3's files (the panel's background belongs to MinimapSlot; a maximized panel needs its own, a new reference field)
T3 done: 002bd20 (reviewed: approved; Play mode via the Unity CLI: maximised panel centred 972×972 canvas units over the dimmed HUD, "Restore (N)" highlighted; simulated click at map (5, 3) hit City and published /goal_pose (5.00, 3.00), then restored to MinimapSlot; backdrop is the top raycast hit outside the panel and restores on click; CitySim.unity unchanged by Build Sim HUD)
T4 done: 326b6c1 (reviewed: approved)
scope extended (user request): delivery_bot_sim#72 follow camera as T5–T7 in this branch, to share one CI run
T5 done: 8a1b17e, 320ca16 (reviewed: approved; 6/6 CameraFollow EditMode tests; 320ca16 adds the yaw that places the robot in the HUD's free strip, found in the Play check)
T6 done: 005bf13 (reviewed: approved; Play mode with the executive driving: camera 4.5 m behind and 2 m above the robot, robot at viewport x 0.393 (target 0.385), fixed overview (0, 30, −30) and back via SetFollow)
T7 done: 500d5aa (reviewed: approved)
manual checks: all confirmed by the user (2026-12-02)

## Manual checks

- [x] T3 – CitySim, Play – press N, then click the Maximize button – the map is centred and large, the HUD behind
  it is dimmed, and the 3D view keeps rendering
- [x] T3 – CitySim, Play, maximized – click a goal (and drag) – `/goal_pose` lands at the clicked spot, and the
  panel restores (simulated pointer events; a real mouse drag for the heading is still to try)
- [x] T3 – CitySim, Play, maximized – click the backdrop – the panel restores to `MinimapSlot`
- [x] T3 – CitySim, Play, maximized – press M, watch the plan – the costmap overlay and plan line are aligned with
  the city; the city image is sharp

- [x] T6 – CitySim, Play – drive (keyboard or a goal) – the camera follows behind the robot smoothly, also in
  reverse and in turns, without entering buildings (driving straight checked via screenshots)
- [x] T6 – CitySim, Play – press C twice – fixed overview, then follow again

## Drive-by observations

- The card asks for ± 1 map cell (0.05 m) when maximized; one screen pixel is still ~0.11 m on a 1080p screen (104 m
  over 972 px), so a click is exact to about half that (~0.08 m). Zoom (the card's optional follow-up) would be
  needed for cell precision.

## Completion

Tasks T1–T7 done on `forge/70-minimap-maximize` (T5–T7 are delivery_bot_sim#72, added on request). Files: `MinimapGeometry.cs`,
`MinimapGeometryTests.cs`, `MinimapPanel.cs`, `MinimapPanelPrefabBuilder.cs`, `MinimapPanel.prefab`,
`SimHUD.prefab`, `README.md`; for #72 `Scripts/CameraFollow/` (FollowMath + asmdef), `FollowCamera.cs`,
`Tests/Editor/CameraFollow/`, `CitySim.unity`. EditMode tests: minimap 10/10, camera follow 6/6.
