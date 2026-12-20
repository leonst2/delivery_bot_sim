# Status — minimap-follow

- **Mode**: B (sequential, branch `forge/minimap-follow`, stacked on `forge/111-minimap-zones`)
- **State**: reviewing (all tasks done, manual checks open)

## Tasks

| Task | Commit | Review |
| ---- | ------ | ------ |
| T1 Follow and UvRectIn helpers | 0530d1e | approved |
| T2 tests (4) | 40a7a94 | approved |
| T3 follow the robot in normal size, FullView, TryGetBackdrop | bc51e11, fix (see log) | changes requested, then fixed: texts were refreshed every frame while following, and `SetMaximized` now switches the view immediately |
| T4 result trace uses the minimap backdrop | c3b6c27 | approved (orchestrator, a 1-line call swap) |
| T5 README | 98cfd5a, 9a05414 | approved after a wording fix |

## Checks

- The Unity compile is clean (0 errors after the T3 fix).
- `DeliveryBot.Minimap.Tests` passes 28/28 (after T2).

## Manual checks

- [ ] Full EditMode suite passes (Test Runner window).
- [ ] CitySim, normal size: about 150 m around the robot, following it smoothly while it drives. Near the city edge the window stops at the map border. The caption doesn't flicker and the frame time stays flat.
- [ ] Maximize (N): the whole map shows. Restore: back to the follow window, with markers and costmap aligned.
- [ ] Click or drag in normal size: the goal lands at the clicked spot, and the view doesn't slide during the drag.
- [ ] CityTest (smaller than the window): looks as before (whole city, camera render).
- [ ] Mission result panel: the trace background shows the zone map (CitySim) or the camera render (CityTest), aligned with the trace.
