# Research: Read the city's existing spawn and goal points (#52)

Chosen approach: option B from `brainstorm.md` (`SimLocations` MonoBehaviour on `City/Waypoints`, decisions D2-D5).

## Existing state

- `Assets/City/City.prefab` (guid `c0e202bc70c0bd74a85b5e3af2bf7ebb`): `City/Waypoints` has 8 direct children (3 `Respawn`,
  5 `Finish`), Transform only, y = 0.15, identity rotation. No script on `Waypoints`. No code reads them
  (`git grep` for `Respawn`/`Finish`/`Waypoints` in `Assets/**/*.cs|unity|prefab` finds only `City.prefab`; the `Finish()`
  hits are unrelated methods). `Respawn` and `Finish` are Unity built-in tags, so no TagManager change is needed.
- `CitySim.unity` instantiates the city as a prefab instance (`m_SourcePrefab` = City guid). Its modifications are only
  the root transform and the root name (`m_AddedComponents: []`, nothing on `Waypoints`). A component added to `Waypoints`
  in the prefab therefore propagates to the scene without touching `CitySim.unity`. `DriveTest.unity` has no city.
- `SimControl.ResetAsync(Vector3 position, Quaternion rotation, uint seed)` (`Assets/DeliveryBot/Scripts/SimControl.cs`,
  namespace `DeliveryBot`, Assembly-CSharp): uses only `rotation.eulerAngles.y`, adds `dropHeight = 0.02` to `position.y`,
  `base_link` origin = ground point under the rear axle. With the markers at y = 0.15 and the sidewalk top at 0.05, the
  robot is dropped from about 0.12 m. That is harmless but not exact; the spec should decide whether the Unity pose
  keeps the marker's y (simple, recommended) or is lowered to the ground.
- `MinimapPanel` (Assembly-CSharp) already publishes `/goal_pose` (field `goalTopic = "/goal_pose"`) and uses
  `MinimapGeometry.QuaternionFromYaw`. #53 will own/share that publisher ("Shares the goal publisher with the minimap
  click-to-goal (#18)"). Nothing for #52 to publish.
- No `OnDrawGizmos` or `Handles` use anywhere in `Assets/DeliveryBot` yet (no existing gizmo pattern).
- Registry pattern to copy: `DynamicObjectSpawners` in `Assets/DeliveryBot/Scripts/SimScenario.cs` (static `Current`,
  `Register`/`Unregister`, `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` reset).

## 1. Spawn headings (evidence)

City geometry from `City.prefab` (all local = world, city root at the origin):

- `Plane` (Ground, 100 x 100 m MeshCollider at y = 0) is the road surface. Four sidewalk slabs `Block_0..3` are
  44.75 x 0.05 x 44.75 m, centred at (+-27.625, 0.025, +-27.625) => each spans 5.25..50 m from the axes. The roads are
  therefore two crossing strips of width 10.5 m (|x| < 5.25 and |z| < 5.25), intersection at the origin, ends at +-50 m.
  Crosswalks sit at +-8.5 on each axis (10.5 x 4 m, y = 0.005).
- Houses start 9 m from the axis (e.g. `House_0_A` z 9..24, `House_2_A` z -24..-9), so each block has a free sidewalk
  strip z (or x) 5.25..9 m. Parked cars are at +-4.25 on the lane lines (1.8 wide: 3.35..5.15 m), i.e. they stand at
  the road edge on both sides.
- All three spawns lie on the **sidewalk strip next to the road**, 1.5 m beyond the road edge, on the same relative
  (right-hand) side:
  - `Spawn_West (-45, -6.75)`: block z < -5.25, south side of the x-road. Driving east (+x), the right side is -z. OK.
  - `Spawn_East (45, 6.75)`: z > 5.25, north side. Driving west (-x), the right side is +z. OK.
  - `Spawn_South (6.75, -45)`: x > 5.25, east side of the z-road. Driving north (+z), the right side is +x. OK.
  All three are consistent with **right-hand traffic** (Unity: right = (cos yaw, 0, -sin yaw)), and with a 90 degree
  rotational symmetry of the layout. All face into the city (towards the origin along their road).

| Spawn | Unity yaw (Y rotation) | Forward (Unity) | Map yaw (FLU) | Note |
| --- | --- | --- | --- | --- |
| `Spawn_West` (-45, 0.15, -6.75) | **90** | +x | -90 deg (-pi/2) | free sidewalk x -45..-5.25 (39 m) ahead |
| `Spawn_East` (45, 0.15, 6.75) | **270** (= -90) | -x | +90 deg (+pi/2) | free sidewalk x 5.25..45 ahead |
| `Spawn_South` (6.75, 0.15, -45) | **0** (already identity) | +z | 0 | 2.25 m to the nearest houses (x >= 9), 1.6 m to parked cars (x <= 5.15) |

Map yaw derivation: Unity heading psi has forward (sin psi, 0, cos psi); FLU x = Unity z, y = -Unity x gives
(cos psi, -sin psi), so map yaw = -psi (Unity clockwise from above, ROS counter-clockwise). Unity east (+x) is map -y.

Remarks: `Spawn_South` needs no change. Traffic-light poles at (+-6, +-6) have colliders from y = 0.925 up (scale
0.1 x 1.75 x 0.1, centre 1.8), above the obstacle band and the robot top (0.52 m), so they don't appear in the map and
don't hit the robot; they pass 0.75 m beside the sidewalk lines. Goals are on the same sidewalks (z or x = +-7, +-36..39)
and keep identity rotation. I could not verify visually in the editor (no Unity access), only from the prefab YAML.

## 2. asmdef layout

- `Assets/DeliveryBot/Scripts/` root has no asmdef (Assembly-CSharp). `SimControl` is therefore in Assembly-CSharp.
  An asmdef assembly cannot reference Assembly-CSharp, but Assembly-CSharp does see every asmdef with
  `"autoReferenced": true` (that is how `MinimapPanel`/`ImuPublisher` already use `DeliveryBot.Minimap`/`DeliveryBot.Imu`).
  Consequence: `SimLocations` (asmdef) must not use `SimControl`, `RosBridgeStatus` etc. It returns plain data
  (positions/quaternions/map pose); #53 (Assembly-CSharp) calls `SimControl.ResetAsync(entry.position, entry.rotation, seed)`.
- Recommended: `Assets/DeliveryBot/Scripts/Locations/DeliveryBot.Locations.asmdef` + `SimLocations.cs`, namespace
  `DeliveryBot.Locations` (same folder layout as `Scripts/Imu` and `Scripts/Minimap`).
  Content (copy of `DeliveryBot.Minimap.asmdef`): `rootNamespace` `DeliveryBot.Locations`, `references`
  `Unity.Robotics.ROSTCPConnector` (+ `Unity.Robotics.ROSTCPConnector.Messages` for pattern consistency, not needed),
  `autoReferenced: true`, no platform restriction.
- `ROSGeometry` (`FLU`, `Vector3<FLU>`, `Quaternion<FLU>`, `To<FLU>()`) lives in `Unity.Robotics.ROSTCPConnector`.
- Map-yaw helper: `DeliveryBot.Minimap.MinimapGeometry` (asmdef `DeliveryBot.Minimap`) already has
  `UnityDirectionToYaw(Vector3)` and `YawFromQuaternion(x,y,z,w)`. Either reference `DeliveryBot.Minimap` from the new
  asmdef (reuse) or write the three-line conversion locally. Recommend referencing it: no duplicated math.
- Test asmdef (new): `Assets/DeliveryBot/Tests/Editor/Locations/DeliveryBot.Locations.Tests.asmdef`, copy of
  `DeliveryBot.Minimap.Tests.asmdef` (Editor-only, `overrideReferences: true`, `nunit.framework.dll`,
  `UNITY_INCLUDE_TESTS`, `autoReferenced: false`) with references: `DeliveryBot.Locations`, `DeliveryBot.Minimap` (if used),
  `DeliveryBot.MapExport.Editor`, `Unity.Robotics.ROSTCPConnector`, `...Messages`, `UnityEngine.TestRunner`,
  `UnityEditor.TestRunner`. Alternative: add the new reference to the existing `DeliveryBot.MapExport.Tests.asmdef`.
  Note the MonoBehaviour must be in an asmdef for the test to see it (test assemblies can't see Assembly-CSharp).

## 3. FLU conversion

Existing code (verified):
- Position: `Vector3<FLU> p = unityPosition.To<FLU>();` -> `p.x, p.y, p.z` (`ProprioceptionPublisher.cs:189`,
  `MinimapGeometry.UnityToMap`). Inverse: `new Vector3<FLU>(x, y, z).toUnity` (`SimControl.cs:90`).
- Rotation: `Quaternion<FLU> q = unityRotation.To<FLU>();` -> `q.x, q.y, q.z, q.w` (`ImuKinematics.cs:89`,
  `ProprioceptionPublisher.cs:190`). Inverse `new Quaternion<FLU>(...).toUnity` (`SimControl.cs:98`).
- Yaw without hand conversion: either `MinimapGeometry.YawFromQuaternion(q.x, q.y, q.z, q.w)` on the converted
  quaternion, or `MinimapGeometry.UnityDirectionToYaw(transform.forward)` (`Atan2(flu.y, flu.x)` on `forward.To<FLU>()`).
  Both give map yaw = -Unity yaw. `QuaternionFromYaw(double yaw)` builds the `/goal_pose` orientation (x=y=0, z=sin(yaw/2), w=cos(yaw/2)).
- Use `Transform.position` / `transform.rotation` (world) to be robust against a moved city root; the project rule says
  the city stays at the origin.

## 4. Test: rasterizer and footprint

- `OccupancyMapRasterizer` (`Assets/DeliveryBot/Editor/MapExport/`, namespace `DeliveryBot.MapExport`, Editor-only,
  public static): `OccupancyGrid Rasterize(RasterSettings settings, MapRect area, Func<float,bool> progress = null)`.
  `RasterSettings` defaults: `Resolution = 0.05` (double), `MinObstacleHeight = 0.08`, `MaxObstacleHeight = 0.6`,
  `GroundProbeDepth = 1.0`, `ExcludedLayers = 0`; `Robot` and `Dynamic` layers and Ignore-Raycast are always excluded.
  `MapRect(minX, minY, maxX, maxY)` is in **map coordinates** (FLU, doubles), so convert Unity corners with
  `OccupancyMapRasterizer.ToMap(Vector3)` (returns `Vector3<FLU>`) or `MinimapGeometry.UnityToMap`.
- Query a cell: `grid.TryGetCell(mapX, mapY, out int col, out int row)` (bool, false = outside the area), then
  `grid[col, row] == OccupancyGrid.Free` (254; `Occupied` = 0, `Unknown` = 205). Cell centres: `CellCenterX(col)`,
  `CellCenterY(row)`. `Rasterize` calls `Physics.SyncTransforms()` itself and uses `Physics.defaultPhysicsScene`
  (all loaded scenes), ignores triggers and disabled colliders.
- Cost: whole city at 0.05 m is 2000 x 2000 = 4 M `OverlapBox` calls, too slow for a unit test. Rasterize a small area
  per point instead (e.g. the point +-1 m and a corridor of the "ahead" length) or use `Resolution = 0.1`. 8 points
  with ~6 x 6 m at 0.05 m = about 115 k cells each, fine.
- Instantiating the city in an EditMode test: `AssetDatabase.LoadAssetAtPath<GameObject>("Assets/City/City.prefab")`
  then `PrefabUtility.InstantiatePrefab(prefab)` (identity transform => world = city local) or `Object.Instantiate`;
  destroy with `Object.DestroyImmediate` in `TearDown`. Existing tests (`OccupancyMapExportTests`) avoid the open scene
  by shifting everything 1000 m away; this test can't shift (the prefab is at the origin). If `CitySim.unity` is open it
  already contains the same static city at the origin; the duplicate is identical geometry and harmless. The robot
  (layer `Robot`) and cyclists (`Dynamic`) are excluded by the rasterizer.
  EditMode caveat: `Awake` does not run for non-`[ExecuteAlways]` MonoBehaviours on an instantiated prefab in edit mode,
  so `SimLocations` must build its list lazily on first access (dirty flag) instead of only in `Awake`, otherwise the test
  sees an empty list. `OnTransformChildrenChanged` marks it dirty; `Refresh()` forces a rebuild.
- "Drivable ground": a cell is free if no non-trigger collider reaches 0.08..0.6 m above Y = 0 and a ground ray from 0.08
  m hits within 1.08 m. The 0.05 m sidewalk slabs (`Block_*`, top at 0.05) and crosswalks (0.01) are below the band, so
  they count as drivable and as ground. The marker y = 0.15 is not used for the check (the band is absolute).
  The spawns/goals are all on a sidewalk slab; the ground probe hits it from above. The markers carry no collider, so
  they never appear in the map (also not in LiDAR or cameras).
- Robot size (README "Geometry and drive", URDF): track 0.485 m (outer wheel width about 0.54 m with the 0.540 m body
  box), wheelbase 0.49 m, chassis body 0.66 x 0.54 m; `base_link` is the rear-axle ground point, the body extends
  about 0.65 m forward and 0.1 m behind it. Half-width about 0.27-0.30 m, so the brainstorm's 0.3 m disc is the
  right size. "Free road ahead": a corridor 0.6 m wide (+-0.3 m) and 2-3 m long along the spawn forward direction
  (3 m covers the robot length 0.9 m plus 4 grid steps of 0.5 m); the real sidewalk strip is free for more than 30 m,
  so a longer corridor (e.g. 5 m) also passes and catches a wrong yaw: a spawn rotated 90 degrees points into
  the road edge/houses only after about 1.5-2 m, so with the corridor sampled along the forward axis from 0 to L it is
  caught by a rotated-by-180 check only if the wrong direction hits something. Suggest the test additionally asserts
  the expected yaw numerically (90 / 270 / 0 with a tolerance) as a second line of defence, because a 180 degree wrong
  heading on a long straight sidewalk would also be free ahead.

## 5. Consumers (#53, #54)

- #52 contract: entry = `id` (object name, e.g. `Goal_Bakery`), `displayName` (name without prefix, e.g. "Bakery"),
  `kind` (spawn | goal), pose as Unity `Vector3` + `Quaternion` and map pose (x, y, yaw) via `To<FLU>()`.
  The Unity pose goes to `SimControl.ResetAsync`, the map pose to `/goal_pose`.
- #53 `MissionController.StartMission(spawn, goal, scenario?, seed)`; #54 dropdowns "Spawn" and "Goal" "from #52", and
  "a new point placed in the city should show up in the menu without a code change". Neither issue names an API, so no
  constraint: suggested shape `SimLocations.Current` (static, null if no city), `IReadOnlyList<SimLocation> Locations`,
  `Spawns`/`Goals` filtered views, `TryGet(string id, out SimLocation)`, `Refresh()`, struct/class `SimLocation`
  {`id`, `displayName`, `kind` (enum `LocationKind { Spawn, Goal }`), `position`, `rotation`, `mapX`, `mapY`, `mapYaw`}.
  Provide a stable order (sibling index = hierarchy order) so the dropdown doesn't reshuffle; `SimControl`-style
  `Current` reset on play with `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`.
- `displayName`: strip up to the first underscore (`Spawn_`/`Goal_`); the issue's example is "Bakery". `Goal_PostOffice`
  becomes "PostOffice" unless camel case is split into "Post Office" (optional, cosmetic, decide in the spec).
- `/goal_pose` publishing is not part of #52: it belongs to #53 (shares the `MinimapPanel` publisher from #18).
  #53 needs the goal yaw only for the `PoseStamped` orientation (goal check uses position), so goals stay at yaw 0.
- Awake order: other components (#53/#54) may run before `SimLocations.Awake`; use lazy build in `Locations`/`Current`
  consumers should read in `Start`, not `Awake`.

## 6. Gizmos and labels

- `OnDrawGizmos` (not `Selected`) on the MonoBehaviour draws in the Scene view (Edit and Play) without extra setup.
  Labels: `UnityEditor.Handles.Label(worldPos, text)` inside `#if UNITY_EDITOR ... #endif` (also fine inside an asmdef
  assembly with no platform restriction; the `UnityEditor` namespace resolves in Editor builds only). Colour via
  `Gizmos.color` (green = spawn, red = goal): `Gizmos.DrawWireSphere`/`DrawSphere` (radius 0.3 m, the robot-disc size)
  plus for spawns a `Gizmos.DrawLine`/arrow along `transform.forward` so the heading is visible. Set `Handles.color`/
  `GUIStyle.normal.textColor` for the label as it ignores `Gizmos.color`.
- Draw from the child list (use the already-built list, or tag check directly, so gizmos also work in Edit mode with
  a dirty cache). No `[ExecuteAlways]` needed for gizmos. Keep `Handles.Label` out of player builds with the `#if`.

## Affected code

| File / symbol | Role | What changes |
| --- | --- | --- |
| `Assets/DeliveryBot/Scripts/Locations/DeliveryBot.Locations.asmdef` (+ `.meta`) | new runtime asmdef | create; refs ROSTCPConnector (+ Minimap if reused) |
| `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs` (+ `.meta`) | MonoBehaviour, entry type, enum | new: list, `Current`, `Refresh()`, `OnTransformChildrenChanged`, gizmos |
| `Assets/City/City.prefab` | the city | add `SimLocations` on `Waypoints`; `Spawn_West` rotation Y 90, `Spawn_East` Y 270 (`Spawn_South` stays 0) |
| `Assets/DeliveryBot/Scenes/CitySim.unity` | main scene | no change expected (prefab instance without added components) |
| `Assets/DeliveryBot/Tests/Editor/Locations/DeliveryBot.Locations.Tests.asmdef` + `SimLocationsTests.cs` | EditMode tests | new: discovery (3 spawns + 5 goals), tag/kind, map pose via FLU, yaw sign, occupancy free + corridor |
| `README.md` | docs | short entry (layout list + where spawn/goal points live); CLAUDE.md only if a new gotcha appears |

Edit the prefab through Unity (`Unity_RunCommand` / `PrefabUtility.LoadPrefabContents`), not by hand in YAML, so
script GUIDs and file IDs stay valid. The setup window only rewrites `DeliveryBot.prefab`, not `City.prefab`.

## Conventions and patterns

- asmdef folders: `Scripts/Imu`, `Scripts/Minimap` with their `Tests/Editor/<Name>` counterparts; namespace
  `DeliveryBot.<Name>`; `autoReferenced: true`.
- Registry with static `Current` + play-mode reset: `DynamicObjectSpawners` (`SimScenario.cs`).
- Frame conversion only through `To<FLU>()` / `.toUnity` (`MinimapGeometry`, `SimControl`).
- Tests: NUnit, hand-computed expectations independent of the code under test (`OccupancyMapExportTests`).
- No `Debug.LogError` spam; log warnings for duplicate ids / an unknown tag ignored (children without tag are skipped).

## Relevant project rules

- Unity only simulates; no mission logic or navigation here (mission flow is #53). `SimLocations` is pure data.
- Frames: Unity RUF, ROS FLU, conversion only via `To<FLU>()`; map frame origin = Unity world origin (city root at the origin).
- `Dynamic` layer for moving things; the markers must be on neither collider nor mesh (issue note) so they stay out of LiDAR,
  cameras and map export. Obstacle band 0.08-0.6 m, curbs 0.05 m remain drivable.
- Do not touch `Editor/DeliveryBotSetupWindow.cs` or `DeliveryBot.prefab` (not needed). Don't hand-edit `RosMessages/`.
- Compile errors via `Unity_GetConsoleLogs`; tests in Test Runner; no command-line build.
- Docs: README updated in the same change; CLAUDE.md only for new gotchas.

## External facts

- ROS-TCP-Connector v0.7.1 `ROSGeometry`: `To<FLU>()` extension on `Vector3`/`Quaternion`, `Vector3<FLU>.toUnity`,
  `Quaternion<FLU>.toUnity` (assembly `Unity.Robotics.ROSTCPConnector`); used as above in this repo.
- Unity: `Handles` (`UnityEditor`) is Editor-only; `OnDrawGizmos` is called in the Editor for enabled components;
  `OnTransformChildrenChanged` fires for direct children added/removed/reordered in Edit and Play mode (not for tag changes).

## Risks

- A 180 degree wrong heading on these long straight sidewalks would pass a pure "free ahead" test: pin the expected
  yaws numerically in the test as well.
- `Awake` doesn't run in an EditMode test on an instantiated prefab: build the list lazily.
- Prefab edit via YAML by hand could break GUIDs: use the Unity API. `City.prefab` is also used by other open scenes
  (only `CitySim`), nothing else overrides the Waypoints.
- Spawn y = 0.15 vs sidewalk top 0.05: robot falls about 0.12 m after the 0.02 m drop; decide whether to lower y (acceptance
  "at rest without collision" must be checked in Play mode, with the Unity window in front).
- Tags `Respawn`/`Finish` are used nowhere else, but are Unity built-ins; any tagged object under `Waypoints` becomes
  a point. Children with another tag (or none) are ignored, nested grandchildren are not seen by
  `OnTransformChildrenChanged` of the parent.
- Whole-city rasterization at 0.05 m is too slow for a test: rasterize small areas.

## Questions

None that need a user decision. Items for the spec (my recommendation): direct children only; stable order by sibling
index; keep marker y = 0.15; "Post Office" camel-case split optional; extra numeric yaw assertion in the test.

## Answers

<filled in by the architect>
