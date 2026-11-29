# Review: Read the city's existing spawn and goal points (#52)

## Round 1 – 2026-11-29

**Verdict:** CHANGES REQUESTED (code-wise clean: no blocker/major findings. The verdict is not PASS only because the
manual criteria AC5 and AC7 are not verified. Once the user confirms them in Unity, this can be PASS without a
code change. The minor findings are optional.)

Reviewed state: `d275800` + working tree (`M Assets/City/City.prefab`, `M README.md`, untracked
`Assets/DeliveryBot/Scripts/Locations{,.meta}`, `Assets/DeliveryBot/Tests/Editor/Locations{,.meta}`, session files)

### Acceptance criteria

| AC | Met | Evidence (checked yourself) |
| --- | --- | --- |
| AC1 list at runtime | yes | `SimLocations.cs:87-124` builds id/displayName/kind/Unity pose/FLU pose from direct children; `City.prefab` diff adds the component on `Waypoints` (script guid `d99bb33e...` = `SimLocations.cs.meta`). Tests `FindsThreeSpawnsAndFiveGoalsInSiblingOrder`, `IdAndDisplayNameAndTryGet`, `MapPoseMatchesHandComputedFlu` pass (run by me). |
| AC2 no hard-coded names | yes | Tag-based discovery only (`SimLocations.cs:99-101`); `RefreshAddsTaggedChildAndIgnoresUntaggedAndNested` passes (synthetic hierarchy, nested and untagged ignored). |
| AC3 headings | yes | Prefab diff: `Spawn_West` (x -45, z -6.75) quat (0, 0.7071, 0, 0.7071) = Y 90; `Spawn_East` (x 45, z 6.75) quat (0, 0.7071, 0, -0.7071) = Y 270; `Spawn_South` unchanged (0). `SpawnYawsAlongTheRoads` and `YawSignUnity90GivesMinusHalfPi` pass. Map yaw -pi/2 / +pi/2 / 0 follows from the FLU test. Whether those are the "correct" road directions is only shown by the free-corridor test plus research; visual check belongs to AC7. |
| AC4 occupancy | yes | `AllPointsAreFreeInTheOccupancyMap`, `SpawnCorridorsAreFree` pass. `OccupancyGrid.Free` requires a ground hit and no obstacle in the band, so the check is not vacuous; the tests also assert `checkedCells > 0`. |
| AC5 gizmos | not verified | Code reviewed (`SimLocations.cs:126-145`, green/red spheres r 0.3, 1.5 m heading line for spawns, coloured `Handles.Label`, inside `#if UNITY_EDITOR`). Scene-view look not seen. |
| AC6 no collider/mesh | yes | `MarkersHaveNoColliderOrRenderer` passes; prefab diff adds no components to the markers. |
| AC7 Play-mode spawn | not verified | Needs Unity in the foreground; not done by implementer, tester or me. |
| No compile errors | yes | `console_status` groundTruth: `compilationFailed: false`, `consoleErrors: 0`. |
| Existing EditMode tests pass | yes | Full EditMode suite 34/34 (Imu, Locations 11, MapExport, Minimap). |
| Diff only touches Steps files | yes | `git status --short` before and after my run identical; no submodule, `DeliveryBot.prefab`, `CitySim.unity` or `RosMessages/` change. `CitySim.unity` has no overrides on `Waypoints` or the spawn markers, and the City instance sits at the origin. |

### Run by the reviewer

| Check | Command / tool | Result |
| --- | --- | --- |
| Editor state | `unity status --format json` | ready (port 7801) |
| Compile / console | `unity command ... console_status --format json` | compilationFailed false, 0 console errors (3 warnings, not from this change as far as visible) |
| EditMode suite | `unity command ... run_tests editor --timeout 400 --format json` | 34/34 passed |
| Working-tree drift | `git status --short` before/after | identical, nothing outside the session changed by the run |
| URDF sync / colcon | not run | no URDF, ROS or submodule change |

### Architecture rules

- [x] Unity only simulates (registry of marker poses only; no planning/mission logic, no `SimControl` use in the asmdef)
- [x] Nothing changed in `ros2_ws/src/delivery_bot_core`
- [x] Topics/types match the README table (no topic changes)
- [x] Frames via `To<FLU>()` (`SimLocations.cs:120-121`), yaw via existing `MinimapGeometry.YawFromQuaternion`; no hand conversion
- [x] Setup window instead of hand edits to the prefab (n/a: `City.prefab` edited via `LoadPrefabContents`, diff minimal; `DeliveryBot.prefab` untouched)
- [x] Command sources don't fight over the drive (n/a)
- [x] Moving objects on the `Dynamic` layer (n/a, markers are static and colliderless)
- [x] No hand-edited `RosMessages/`, no ML-Agents types
- [x] `.meta` files present for both new folders and all 4 new files; code under test has its own asmdef
- [x] Determinism: order by sibling index, duplicate ids keep the first (tested)
- [x] README section + layout line match the implementation; no CLAUDE.md change needed

### Findings

| # | Severity | File:line | Problem | Suggested fix |
| - | -------- | --------- | ------- | ------------- |
| F1 | minor | `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs:113-124` | Poses are snapshotted at rebuild time. Moving a marker (Editor drag, or a script) does not mark the cache dirty, so `Locations` returns the old pose until a hierarchy change or `Refresh()`. README (line ~241) only mentions `Refresh()` for tag changes. | Either mention in the doc comment/README "call `Refresh()` after moving or retagging a point", or compute position/rotation from the cached `Transform` on access. Doc fix is enough for the static city. |
| F2 | minor | `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs:169-184` | `CurrentFollowsEnableAndDisable` passes without asserting anything when `OnEnable` did not run, so a green result says nothing about `Current`. | Use `Assert.Ignore("OnEnable did not run in EditMode")` in the else branch (shows as skipped), or drop the test and leave `Current` to the Play-mode check. |
| F3 | minor | `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs:140` | `new GUIStyle(EditorStyles.boldLabel)` per marker per Scene-view repaint (editor-only GC churn, 8 markers, negligible). | Optional: cache two styles (spawn/goal) in a static field, created lazily. |

### Not verified

- AC5: gizmo spheres, heading lines and labels in the Scene view (needs a look in Unity).
- AC7 / S8: Play-mode spawn via `SimControl.ResetAsync(entry.position, entry.rotation, seed)` at each spawn (robot comes to rest after the ~0.12 m drop from y 0.15, no collision, faces along the road). Needs Unity in the foreground.
- `SimLocations.Current` set/cleared in Play mode (EditMode test is conditional, see F2). Note for #53/#54: if a second
  `City` instance is enabled and then disabled while CitySim runs, `Current` becomes null although the scene instance
  still exists (last-enabled-wins pattern, same as `DynamicObjectSpawners`); acceptable for the single-city scene.
