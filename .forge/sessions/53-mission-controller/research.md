# Research — 53-mission-controller

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: plain C# mission core (own asmdef, EditMode tests) + thin `MissionController` MonoBehaviour in `CitySim`,
a shared `GoalPublisher` used by the minimap and the controller, and a gate that lets `/drive_cmd` reach the robot only
while `Running` (decisions 1–6 in `brainstorm.md`).

## Code map

**Simulation control (reset, scenario, collisions)**

- `Assets/DeliveryBot/Scripts/SimControl.cs` — one per scene (`CitySim` object `SimControl`). `ResetAsync`
  (`:111-131`) clears dynamic objects (`DynamicObjectSpawners.Current?.Clear()`), sets `SimRandom.SetSeed(seed)`,
  calls `robot.ResetPose(position + up * dropHeight, yaw only)` and completes from `FixedUpdate` (`:133-162`) once the
  pose change per step stays below `restLinearSpeed`/`restAngularSpeed` (1e-3) for `restSteps` (10) steps, or with
  `success = false` after `restTimeout` (5 s). A newer reset supersedes a pending one (`:119`).
  `LoadScenario` (`:184-210`) loads `SimScenario.Load(name)`, fails without change on an unknown name or a missing
  spawner, otherwise `ClearScenario()` (private, `:215-220`) and spawns. `CollisionReported` event (`:47`) fires for
  every robot contact (wheels on the ground excluded), also without ROS. `Robot` (`:50`) finds the first
  `DeliveryBotDrive`.
- `Assets/DeliveryBot/Scripts/SimScenario.cs` — `SimScenario.Load(name)` (`:65`), `SimScenario.AvailableNames()`
  (`:78`), `DynamicObjectSpawners.Current` (`:101-107`).
- `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/*.json` — 8 scenarios. `empty_street.json` has no objects
  ("The static city only").
- `README.md:112-126` — order per run: **reset first, then load_scenario** (loading spawns the cyclists and starts
  their routes). Reset keeps scenario boxes, removes cyclists.

**Locations (#52)**

- `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs` (asmdef `DeliveryBot.Locations`) — `SimLocations.Current`
  (static, set in `OnEnable`), `Spawns`, `Goals`, `TryGet(id, out SimLocation)`. `SimLocation` carries `id`,
  `displayName`, Unity `position`/`rotation` (for `ResetAsync`) and `mapX`, `mapY`, `mapYaw` (FLU, for `/goal_pose`).
  Read in `Start`, not `Awake`. Lives on `City/Waypoints` inside the `City` prefab instance.

**Goal publishing (#18)**

- `Assets/DeliveryBot/Scripts/MinimapPanel.cs` — `goalTopic = "/goal_pose"` (`:42`), registered in `Start`
  (`:226`). Click/drag → `OnPointerUp` (`:765-778`) → `PublishGoal(Pose2D)` (`:788-818`): builds `PoseStampedMsg`
  with stamp from `Time.fixedTimeAsDouble`, `frame_id "map"`, orientation from `MinimapGeometry.QuaternionFromYaw`;
  publishes only if `RosBridgeStatus.IsConnected`, otherwise logs "[Minimap] ROS not connected, not published".
  The minimap shows its own goal (`m_Goal`, `m_HasGoal`, `m_GoalSource = "minimap"`) and the executive's goal from
  `/grid_step/state` (`OnGridStepState`, `:477-500`, source `"executive"`; cleared on `DONE`/`FAILED`).
- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs` (asmdef `DeliveryBot.Minimap`) —
  `QuaternionFromYaw`, `YawFromQuaternion`, `GoalYaw`.

**Command sources**

- `Assets/DeliveryBot/Scripts/DriveCommandSubscriber.cs` — subscribes `/drive_cmd`
  (`AckermannCommandMsg`); in `FixedUpdate` (`:84-110`) calls `drive.SetCommand` while commands are fresh
  (`commandTimeout` 0.5 s sim time), then one `SetCommand(0, 0)` on timeout. Public: `CommandsFresh`. No gate exists.
  The component sits on `Prefabs/DeliveryBot.prefab` (`:3534`) but is **not** added by the setup window
  (`Editor/DeliveryBotSetupWindow.cs:333` only adds `DeliveryBotKeyboardDrive`).
- `Assets/DeliveryBot/Scripts/DeliveryBotKeyboardDrive.cs` — W/S/A/D + arrows, `SetCommand` only while a key is held
  plus one stop on release. No gate; added by the setup window.
- `Assets/DeliveryBot/Scripts/DeliveryBotDrive.cs` — `SetCommand(speed, steeringDeg)` (`:239`), `ResetPose`
  (`:305-334`, zeros commands and joints, raises `PoseReset`), `Root` (base_link `ArticulationBody`), `ForwardSpeed`
  (`:73`, from `Root.linearVelocity`), `IsInitialized`, `Collided` event.

**Ground truth / time / determinism**

- Ground-truth pose = `robot.Root.transform` (the determinism probe records `robot.Root.transform` as base_link,
  `Scripts/SimDeterminismProbe.cs:59`). `/ground_truth/odom` is published by
  `Scripts/ProprioceptionPublisher.cs` (evaluation only).
- Sim time = `Time.fixedTimeAsDouble` (same clock as `/clock`, `RosClockPublisher.cs`). Physics 50 Hz.
- `Scripts/SimDeterminismProbe.cs:84-93` — before resetting, waits until `Time.fixedTimeAsDouble * 10` is on an
  integer (the 10 Hz sensor grid), then calls `ResetAsync`; everything in `FixedUpdate`. `Editor/DeterminismCheck.cs`
  runs it with seeds 42, 42, 43 and compares trajectories bit by bit.
- `Scripts/RosBridgeStatus.cs` — static `RosBridgeStatus.IsConnected`.

**Scene / tests**

- `Assets/DeliveryBot/Scenes/CitySim.unity` — root objects: `Directional Light`, `Main Camera`, `PlanPathOverlay`,
  `SimControl`, `DynamicObjects`, prefab instances `DeliveryBot`, `SimHUD`, `City`. No mission object yet.
- `Assets/DeliveryBot/Tests/Editor/<Topic>/` — one test asmdef per module (`DeliveryBot.<Topic>.Tests`, references
  the module + `UnityEngine.TestRunner`/`UnityEditor.TestRunner`, `nunit.framework.dll`, `UNITY_INCLUDE_TESTS`).
  Module asmdefs (`Scripts/Minimap`, `Scripts/Locations`, `Scripts/Imu`, `Scripts/CameraFollow`) are
  `autoReferenced: true`, so `Assembly-CSharp` scripts can use them.

## Contracts to respect

```
public Task<ResetSimResponse> ResetAsync(Vector3 position, Quaternion rotation, uint seed)   // SimControl
public bool LoadScenario(string scenarioName, uint seed, out string message)                 // SimControl
public event Action<CollisionEventMsg> CollisionReported;                                    // SimControl
```

- Issue #53 API (consumed by #54–#57): `StartMission(spawn, goal, scenario?, seed)`, `Abort()`, states `Setup`,
  `Running`, `Finished`, events `StateChanged`, `MissionFinished(MissionResult)`; `goalTolerance` default 0.5 m,
  `timeout` default 300 s sim time.
- README topic table: `/goal_pose` = `geometry_msgs/PoseStamped`, Unity → ROS, frame `map` (`README.md:99`). No new
  topics. Map pose via `To<FLU>()` (already done in `SimLocation`).
- Publishing only while `RosBridgeStatus.IsConnected` (CLAUDE.md, connector pitfalls).
- Command sources must not fight (CLAUDE.md): only call `SetCommand` while active, plus one stop.
- Determinism: everything that affects the trajectory runs in `FixedUpdate`; no `UnityEngine.Random`.
- Keys in use: `M`, `N` (minimap), `L` (LiDAR), `V` (camera), `C` (follow camera), `P` (plan path test), W/A/S/D +
  arrows (drive). `Esc` is free and reserved for #53 (noted in the 70-minimap-maximize research).
- Protected: `DeliveryBot.prefab` (the `DriveCommandSubscriber` instance there keeps its serialized fields; adding a
  field to the script is fine, editing the prefab is not), `RosMessages/`, the submodule.
- Scene change (`CitySim.unity`, new `Mission` object) must be listed as a file in the plan.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs` — covers `QuaternionFromYaw`/`GoalYaw`; the goal
  message code moving out of `MinimapPanel` doesn't change these helpers.
- `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs` — unaffected (read-only use of `SimLocations`).
- No existing tests for `DriveCommandSubscriber`, `MinimapPanel` input or `SimControl`; the minimap click-to-goal and
  `/drive_cmd` driving need a manual Play-mode check after the change.
- Tools > Delivery Bot > Check Determinism must still pass (it uses `SimControl` directly, not the controller).

## External constraints

- The executive in delivery_bot_core is a stub (`delivery_bot_executive/README.md`): nothing consumes `/goal_pose`
  yet, and there is no topic/service to cancel a goal (cancel only in `NavigateToGoal.action`). Halting is purely
  Unity-side.
- Play mode only advances while Unity is focused; Play-mode checks are manual.

## Open questions

1. **"No scenario"**: scenario boxes survive a reset (`README.md:125`). Should "none" load `empty_street` (clears the
   previous scenario's objects) or leave whatever was loaded before?
2. **Back from `Finished`**: the issue names `Abort()` → `Setup`, but not how `Finished` returns to `Setup` (#56 "New
   mission") or restarts (#56 "Restart"). Add a `ReturnToSetup()` and a `Restart()` (same spawn/goal/scenario/seed)
   to the controller now, or leave them to #56?
3. **`MissionResult` ownership**: #53 needs it for `MissionFinished`, #55 fills it with statistics. Should #53 create
   a minimal `MissionResult` (outcome, spawn/goal ids, scenario, seed, sim duration, final distance) that #55 extends?
4. **Determinism on restart**: Unity can guarantee its side (reset on the 10 Hz grid like the probe, same seed, scenario
   loaded on a fixed step after the reset, goal published on a fixed step). With the stack in the loop, the trajectory
   also depends on the stack. Is "Unity side deterministic + keyboard-free check with a scripted command" enough
   for the acceptance criterion, or should the check include the stack?
5. **Rest detection**: `DeliveryBotDrive.ForwardSpeed` uses `Root.linearVelocity`, which `SimControl` notes has a
   small residual at rest (`SimControl.cs:144-145`); SimControl uses the pose change per step instead. Same approach
   for the goal check (0.05 m/s threshold is far above that residual, so either works)?
6. **Keyboard in `Setup`/`Finished`**: #54 blocks keyboard input while the overlay is open. Should #53 already gate
   the keyboard outside `Running`, or leave that to #54?

### Answers (user, 2026-12-05)

1. "No scenario" loads `empty_street`, so the city is empty of earlier scenario objects.
2. The controller gets `Restart()` (same spawn, goal, scenario, seed) and `ReturnToSetup()` now; #56 only wires
   buttons to them.
3. #53 creates a minimal `MissionResult` (outcome, spawn/goal ids, scenario, seed, sim duration, final distance to
   goal); #55 extends it with statistics.
4. Unity guarantees its own side: reset on the 10 Hz grid (like `SimDeterminismProbe`), scenario load and goal publish
   on fixed physics steps after the reset, same seed. Verified with a fixed scripted command sequence without the
   stack; the stack's own determinism is out of scope.
5. Rest detection uses the ground-truth pose change per physics step (like `SimControl`), not `ForwardSpeed`.
6. #53 gates only `/drive_cmd` (passes while `Running`); the keyboard stays free. Blocking keyboard input while the
   overlay is open is #54's job.

## Drive-by observations

- `DriveCommandSubscriber` is on `DeliveryBot.prefab` but not added by `DeliveryBotSetupWindow.ConfigureRobot`; a
  re-Configure keeps it (GetOrAdd doesn't remove), but a fresh import would lose it. Not in scope.
- `MinimapPanel` hides the goal on `DONE`/`FAILED` from the executive; once the controller publishes goals, the minimap
  goal marker should probably also follow mission state (#57 covers markers).
