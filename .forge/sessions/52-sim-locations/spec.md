# Spec: Read the city's existing spawn and goal points (#52)

Issue: #52 · Session: `52-sim-locations` · Status: approved on 2026-11-29

## Goal

A `SimLocations` MonoBehaviour on `City/Waypoints` discovers the 3 spawn (`Respawn` tag) and 5 goal (`Finish` tag)
points at runtime and exposes them as a list (id, displayName, kind, Unity pose, map-frame pose via `To<FLU>()`) for the
mission flow (#53) and the setup overlay (#54). Spawn headings follow the roads, an EditMode test checks the points
against the occupancy rasterizer, and labelled gizmos show them in the Scene view. Needed for the presentation on
2026-12-04.

## Approach

Option B (D2): one component on `Waypoints` holds list, refresh and gizmos. Headings are set by hand in `City.prefab`
(D3, D6) and guarded by a test. The test rasterizes small areas of the instantiated `City.prefab` with the existing
`OccupancyMapRasterizer` (D4). The list is rebuilt lazily (dirty flag) because `Awake` does not run in EditMode;
`Awake`, `OnTransformChildrenChanged` and `Refresh()` only mark it dirty or force a rebuild (D5). See `research.md` for
the geometry evidence behind the yaws.

Design rules:

- Only **direct children** of `Waypoints` count. Tag `Respawn` = spawn, `Finish` = goal, other tags are skipped.
- **Stable order** by sibling index, so #54 dropdowns don't reshuffle.
- Unity pose = `transform.position` / `transform.rotation` (world), **y stays 0.15** (no lowering to the ground;
  `SimControl.ResetAsync` adds its 0.02 m drop, harmless).
- Map pose via `To<FLU>()` only; map yaw via `MinimapGeometry.YawFromQuaternion` / `UnityDirectionToYaw` (reuse, no
  duplicate math). Asmdef therefore references `DeliveryBot.Minimap`.
- The asmdef must not use `SimControl` or other Assembly-CSharp types; entries are plain data.
- Duplicate ids: log a warning, keep the first.

## Non-goals

- Publishing `/goal_pose` (#53, shares the `MinimapPanel` publisher) and the setup overlay / dropdowns (#54).
- Calling `SimControl.ResetAsync` or any mission logic.
- Automatic heading detection from road geometry (option C).
- Changes to `DeliveryBotSetupWindow.cs`, `DeliveryBot.prefab`, `CitySim.unity`, `RosMessages/`, or the submodule.
- Camel-case splitting of display names ("PostOffice" stays "PostOffice").
- Rasterizing the whole city (too slow) or a committed map file.

## Interfaces

No ROS topics or README topic-table changes. New C# API (namespace `DeliveryBot.Locations`, asmdef
`DeliveryBot.Locations`):

- `enum LocationKind { Spawn, Goal }`
- `readonly struct SimLocation`: `string id` (GameObject name, e.g. `Goal_Bakery`), `string displayName` (name after the
  first `_`, e.g. `Bakery`; whole name if no underscore), `LocationKind kind`, `Vector3 position`, `Quaternion rotation`
  (Unity), `double mapX`, `double mapY`, `double mapYaw` (FLU, radians).
- `class SimLocations : MonoBehaviour`:
  - `static SimLocations Current` (null if no city; set in `OnEnable`, cleared in `OnDisable`, reset with
    `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`, same pattern as `DynamicObjectSpawners`).
  - `IReadOnlyList<SimLocation> Locations`, `Spawns`, `Goals` (lazy build on access when dirty).
  - `bool TryGet(string id, out SimLocation location)`.
  - `void Refresh()` forces a rebuild (for tag changes).
  - `OnTransformChildrenChanged` marks dirty; `OnDrawGizmos` draws green spawn / red goal spheres (r = 0.3 m), a heading
    line along `forward` for spawns, and a `Handles.Label` (id) behind `#if UNITY_EDITOR`.
- Consumers should read in `Start`, not `Awake` (the list is lazy, so order is safe anyway).

## Steps

| # | File(s) | Change | Done when |
| - | ------- | ------ | --------- |
| S1 | `Assets/DeliveryBot/Scripts/Locations/DeliveryBot.Locations.asmdef` (+ meta) | New runtime asmdef, copy of `DeliveryBot.Minimap.asmdef`: rootNamespace `DeliveryBot.Locations`, references `Unity.Robotics.ROSTCPConnector`, `DeliveryBot.Minimap`, autoReferenced true | Compiles, no console errors |
| S2 | `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs` (+ meta) | `LocationKind`, `SimLocation`, `SimLocations` per Interfaces (lazy list, sibling order, tag to kind, displayName, FLU pose, `Current`, `TryGet`, `Refresh`, `OnTransformChildrenChanged`, warning on duplicate id) | Compiles; API as listed |
| S3 | same file | Gizmos: `OnDrawGizmos` with colours, heading line for spawns, `Handles.Label` in `#if UNITY_EDITOR` | Compiles in Editor; spheres and labels visible in Scene view on `Waypoints` (manual look) |
| S4 | `Assets/City/City.prefab` (through Unity API / MCP, `PrefabUtility.LoadPrefabContents`, not YAML) | Add `SimLocations` to `Waypoints`; set `Spawn_West` rotation Y = 90, `Spawn_East` Y = 270; `Spawn_South` stays 0; all y stay 0.15 | Prefab has the component; spawn rotations as listed; `CitySim.unity` instance shows the component without scene changes |
| S5 | `Assets/DeliveryBot/Tests/Editor/Locations/DeliveryBot.Locations.Tests.asmdef` (+ meta) | Editor-only test asmdef, copy of `DeliveryBot.Minimap.Tests.asmdef`; references `DeliveryBot.Locations`, `DeliveryBot.Minimap`, `DeliveryBot.MapExport.Editor`, ROSTCPConnector (+ Messages), TestRunner assemblies | Compiles |
| S6 | `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs` (+ meta) | Tests per Tests table; `City.prefab` instantiated in `SetUp`, `DestroyImmediate` in `TearDown`; small per-point rasterization area at 0.05 m (point +-1 m plus corridor for spawns), not the whole city | Tests green in Test Runner |
| S7 | `README.md` | Short entry: spawn/goal points under `City/Waypoints`, `SimLocations` and its API, how to add a point (tagged child), heading convention | README matches the implementation; CLAUDE.md only if a new gotcha appeared |
| S8 | Unity, manual | Play mode: spawn via `SimControl.ResetAsync(entry.position, entry.rotation, seed)` for each spawn (for example through a temporary Unity_RunCommand or scratch script, not committed) | See manual check in Acceptance criteria |

## Tests

| Test | Kind | File |
| --- | --- | --- |
| Finds exactly 3 spawns and 5 goals under `Waypoints`, kinds from tags, order = sibling index | EditMode | `SimLocationsTests.cs` |
| `displayName` strips the prefix (`Goal_Bakery` to `Bakery`); `id` equals the object name; `TryGet` hit and miss | EditMode | `SimLocationsTests.cs` |
| Map pose of each point equals hand-computed FLU values (x = Unity z, y = -Unity x); yaw sign: Unity yaw 90 gives map yaw -pi/2 | EditMode | `SimLocationsTests.cs` |
| Spawn yaws numerically: West 90, East 270, South 0 degrees (tolerance 0.5), catches a 180 degree error | EditMode | `SimLocationsTests.cs` |
| `Refresh()` / added tagged child appears; untagged child and nested grandchild are ignored (synthetic `Waypoints` object, no prefab) | EditMode | `SimLocationsTests.cs` |
| Every point: cells within 0.3 m radius are `OccupancyGrid.Free` in the rasterized city | EditMode | `SimLocationsTests.cs` |
| Every spawn: corridor 0.6 m wide (+-0.3 m), 5 m long along `forward` is free | EditMode | `SimLocationsTests.cs` |
| Play mode: each spawn resets the robot, comes to rest, no collision, heading along the road | **Manual** (Unity in the foreground) | n/a |
| Gizmos and labels visible in Scene view | **Manual** | n/a |

Hand-computed expectations are written independently of the code under test. Existing EditMode tests are run as a whole
(`DeliveryBot.MapExport.Tests`, Minimap, Imu, ...).

## Acceptance criteria

Mapped to issue #52's criteria (issue text not re-read here; mapping follows `brainstorm.md` / `status.md`).

- [ ] AC1 (list at runtime) `SimLocations` on `City/Waypoints` returns 3 spawns + 5 goals with id, displayName, kind,
  Unity pose and map pose via `To<FLU>()`; verified by EditMode tests.
- [ ] AC2 (no hard-coded names) a new tagged child of `Waypoints` appears after `Refresh()` / hierarchy change without
  a code change; verified by test with a synthetic hierarchy.
- [ ] AC3 (headings) spawn yaws are West 90, East 270, South 0 (Unity), map yaws -pi/2, +pi/2, 0; verified numerically.
- [ ] AC4 (occupancy map) all 8 points and the spawn corridors (0.6 x 5 m) are free in the rasterized `City.prefab`.
- [ ] AC5 (gizmos) labelled green (spawn) / red (goal) gizmos with heading line show in the Scene view. Manual.
- [ ] AC6 (markers stay out of sensors) markers have no collider or mesh; none added by this change.
- [ ] AC7 (Play mode, manual, Unity in the foreground) `SimControl.ResetAsync` at each spawn: robot at rest without
  collision, facing along the road.
- [ ] Unity console shows no compile errors
- [ ] Existing EditMode tests pass
- [ ] Diff touches only the files in Steps (no submodule, `DeliveryBot.prefab`, `CitySim.unity`, `RosMessages/`)

## Docs

- `README.md`: layout list + short section (see S7). `CLAUDE.md`: none unless a new gotcha appears (for example
  `Awake` not running in EditMode if it bites other code).

## Risks / open questions

- Headings come from prefab YAML analysis, not seen in Unity; S3/S8 visual and Play mode checks confirm them.
- A 180 degree wrong heading would pass the free-corridor check on long sidewalks; hence the numeric yaw test.
- `Spawn_South` has only 1.6 m clearance to parked cars and 2.25 m to houses; the 0.3 m disc and corridor still pass,
  Play-mode check covers it.
- Marker y = 0.15 vs sidewalk top 0.05: robot drops about 0.12 m; checked in S8. If it bounces, lower y in the prefab
  (follow-up, not planned).
- The test instantiates the city at the origin next to an open `CitySim` (identical static geometry, harmless).
- Open questions: none.
