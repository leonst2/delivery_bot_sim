# Implementation: Read the city's existing spawn and goal points (#52)

Based on: `spec.md` · Branch: `52-sim-locations`

## Steps

### S1 – asmdef DeliveryBot.Locations

- Status: done (files written, not compiled)
- Files: `Assets/DeliveryBot/Scripts/Locations/DeliveryBot.Locations.asmdef`
- What was done: copy of the Minimap asmdef, references `Unity.Robotics.ROSTCPConnector` and `DeliveryBot.Minimap`.
- Deviation from the plan: none. No `.meta` (Unity not reachable, see S4); Unity creates it on refresh.

### S2 – SimLocations.cs

- Status: done (not compiled)
- Files: `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs`
- What was done: `LocationKind`, `SimLocation`, `SimLocations` (lazy list, sibling order, direct children only,
  `Current`, `TryGet`, `Refresh`, `OnTransformChildrenChanged`, duplicate-id warning). Map yaw via
  `MinimapGeometry.YawFromQuaternion` on the `To<FLU>()` quaternion.
- Deviation from the plan: none.

### S3 – Gizmos

- Status: done (not compiled, not looked at in Scene view)
- Files: same file
- What was done: `OnDrawGizmos` under `#if UNITY_EDITOR`, green spawn / red goal spheres r 0.3, heading line 1.5 m for
  spawns, coloured `Handles.Label` with the id.
- Deviation from the plan: none.

### S4 – City.prefab

- Status: blocked
- Files: `Assets/City/City.prefab` (untouched)
- What was done: nothing. No Unity MCP tools (`Unity_RunCommand`, `Unity_GetConsoleLogs`) are available in this
  session, so the component cannot be added to `Waypoints` and the spawn rotations cannot be set through the Unity API.
  Hand-editing the YAML was ruled out by the task.
- Deviation from the plan: blocked. Needs: add `SimLocations` to `City/Waypoints`, `Spawn_West` rotation Y = 90,
  `Spawn_East` rotation Y = 270 (via `PrefabUtility.LoadPrefabContents` / `SaveAsPrefabAsset`).

### S5 – Test asmdef

- Status: done (not compiled)
- Files: `Assets/DeliveryBot/Tests/Editor/Locations/DeliveryBot.Locations.Tests.asmdef`
- Deviation from the plan: none.

### S6 – SimLocationsTests.cs

- Status: done (not compiled, not run)
- Files: `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs`
- What was done: 9 tests (discovery and order, names and TryGet, FLU pose, yaw sign, spawn yaws, Refresh with
  synthetic hierarchy, occupancy disc, spawn corridor 0.6 x 5 m). The prefab-based tests fail until S4 is done.
- Deviation from the plan: none.

### S7 – README

- Status: done
- Files: `README.md` (new section "Spawn and goal points" under Simulation control, layout line)
- Deviation from the plan: none.

### S8 – Play-mode check

- Status: not done (Unity not reachable). Not verified.

## Fix rounds

(none)

## Changed files (total)

- `Assets/DeliveryBot/Scripts/Locations/DeliveryBot.Locations.asmdef`
- `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs`
- `Assets/DeliveryBot/Tests/Editor/Locations/DeliveryBot.Locations.Tests.asmdef`
- `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs`
- `README.md`

## Notes for test and review

- Open Unity so it creates the `.meta` files (new folders `Scripts/Locations`, `Tests/Editor/Locations` and the four
  files), then check the console for compile errors (nothing was compiled).
- Do S4 through Unity, then run the EditMode tests and the Play-mode check S8.

## Continuation (round 1, Unity reachable via Unity CLI)

- Compile: first refresh showed CS0012 (`TransformMsg`): `DeliveryBot.Locations.asmdef` was missing the reference
  `Unity.Robotics.ROSTCPConnector.Messages`. Added it (deviation from S1 text, same as the Minimap asmdef). Recompile now
  clean (`recompile_status`: failed=false, no errors). `.meta` files were created by Unity for all new files.
- S4 done via `eval_file` (`LoadPrefabContents` / `SaveAsPrefabAsset` / `UnloadPrefabContents`): `SimLocations` on
  `Waypoints`, Spawn_West yaw 90, Spawn_East yaw 270, Spawn_South 0, y 0.15 unchanged. Read back OK. Git diff of
  `Assets/City/City.prefab` is limited to the component (+ `m_Component` entry) and the two rotations.
- Tests: `DeliveryBot.Locations.Tests` 8/8 passed. Whole EditMode suite 31/31 passed.
- `Assets/DeliveryBot/Scenes/CitySim.unity` shows a diff after the test run (UI RectTransform `m_Modifications` for a
  prefab instance with layout groups, guid 82b69e6d...). Not from this change; most likely the open scene was saved by
  the Editor (SaveAssets / test run). Reverting with `git checkout` was denied by the permission classifier; left for the
  architect/user to decide (`git checkout -- Assets/DeliveryBot/Scenes/CitySim.unity`, then reload the scene in Unity).
- S8 (Play mode): not done, not verified (Unity not in the foreground, Play mode would not advance).

## Changed files (additions)

- `Assets/DeliveryBot/Scripts/Locations/DeliveryBot.Locations.asmdef` (Messages reference)
- `Assets/City/City.prefab`
- new `.meta` files for `Scripts/Locations`, `Tests/Editor/Locations` and their contents
