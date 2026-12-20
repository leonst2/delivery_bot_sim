# Status — minimap-zoom

- T1 done: zoom, pan and aspect-aware maximize helpers in MinimapGeometry.
- T2 done: tests for the new helpers (Unity Test Runner could not run, the editor is in Play mode; logic checked in a standalone dotnet harness).
- T3 done: maximized minimap uses the content aspect, wheel zoom about the cursor, right/middle drag pan (compile-checked with dotnet build of Assembly-CSharp; Unity editor was unresponsive in Play mode).
- T4 done (613885d): README MinimapSlot row
- Review: T1-T3 approved; nits fixed in ab5a497 (no goal while panning, enterEventCamera for scroll)
- fe904e7: follow window reduced to one chunk (50 m), on request
- Unity: compile clean, DeliveryBot.Minimap.Tests 34/34, full EditMode suite 788/788

## Manual checks

- [ ] CitySim, maximize (N): the window has the map's aspect, with no bands above and below the map.
- [ ] Wheel zooms about the cursor (mouse and trackpad at a usable speed); it stops at the minimum span and at the whole map.
- [ ] Right or middle drag pans, clamped at the map border; the zones, costmap, plan and markers stay aligned while zoomed.
- [ ] Left click sets a goal at the clicked point while zoomed; drag sets the heading. Restore resets the zoom.
- [ ] Normal size still follows the robot in a square window.
- [ ] CityTest (camera render): maximize and zoom work; the image gets softer when zoomed in.

- [x] DeliveryBot.Minimap.Tests and the full EditMode suite pass.
