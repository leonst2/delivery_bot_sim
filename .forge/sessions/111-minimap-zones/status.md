# Status — 111-minimap-zones

- **Mode**: B (sequential, branch `forge/111-minimap-zones`)
- **State**: reviewing (all tasks done, manual checks open)

## Tasks

| Task | Commit | Review |
| ---- | ------ | ------ |
| T1 zone palette and grid bounds | 0a9c21a | approved |
| T2 zone palette tests (7) | cdb12b3 | approved |
| T3 MinimapPanel zone backdrop | 627708b, fix 6ba7be4 | changes requested (zone path ran without `zonesImage`), then approved after the fix |
| T4 ZonesImage in the builder, prefabs rebuilt | b25ca67 | approved (SimHUD.prefab diff is fileID re-serialization only) |
| T5 README | c22ef77 | approved |

## Checks

- Unity compile is clean (`console_status`: 0 errors, 0 warnings after T4).
- `DeliveryBot.Minimap.Tests`: 24/24 pass (TestRunnerApi, after T2).
- Before T2, the full EditMode suite passed 728/728. The CLI run after T2 timed out, so the whole suite must be rerun before the PR.

## Manual checks

- [ ] Full EditMode suite passes (Test Runner window).
- [ ] T3/T4: CitySim, Play with the stack up, open the minimap. The zones show in distinct colours (streets, sidewalks, crosswalks, buildings, water, meadow), with no camera city render underneath.
- [ ] T3: CitySim, compare an allowed zone (marked crosswalk) with the robot's real path. Colours and positions match the map, and the view is fitted to the zone grid bounds.
- [ ] T3: CitySim, check plan, goal, robot pose, cyclists and the costmap overlay. All draw on top of the zones and align with them.
- [ ] T3: CityTest (no zone layer), open the minimap. The camera city render appears as before, with no empty or black backdrop.
- [ ] T3: CitySim, click and drag on the minimap (set goal, pan). Input works with the zone backdrop.
- [ ] T3: CitySim, stop and restart the endpoint or reload the map. No frame spike, no error in the Console, and the zones come back.
- [ ] T4: inspect `MinimapPanel.prefab` in Unity. `Zones Image` is assigned to `MapArea/ZonesImage`, and the child order is City, ZonesImage, Costmap, markers.

## Follow-ups

- README's zone-metric text says "the `base_link` centre", but `MissionStats` uses the footprint centre (0.245 m ahead). This is a separate doc fix, found during core#78.
