# Research — 22-brick-flow

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: brick-strip flow editor in the setup overlay, flow executed by the core mission manager (`/mission/start`, `/mission/cancel`,
`/mission/state`), followed and evaluated by Unity.

## Code map

Base paths are under `Assets/DeliveryBot/` (abbreviated `S/` = `Scripts/`).

Controller and recording
- `S/MissionController.cs` (572 lines) — one-leg mission. `StartMission(spawnId, goalId, scenario, seed)` at line 165 (`BeginStart`),
  `BeginSequence` 263 (resolves spawn/goal through `SimLocations.TryResolve`), `FixedUpdate` 296 (phases WaitGrid -> Resetting ->
  SettleReset -> SettleScenario), the publish of the goal and `recorder.Begin(goalX, goalY)` in `case Phase.SettleScenario` (379),
  `RunningStep` 434 (feeds recorder and `MissionEvaluator`), `FinishMission` 453, `ApplyGate` 500 (drive gate open only in Running,
  `HudInput.Block` while starting). Esc is read in `Update` (121) and applied in `FixedUpdate`; `Abort()` returns straight to Setup.
  Public surface used elsewhere: `StartMission`, `Abort`, `Restart`, `ReturnToSetup`, `PreviewSpawn`, `CurrentRequest`, `LastResult`,
  `DistanceToGoal`, `Elapsed`, events `StateChanged`, `MissionFinished`.
- `S/Mission/MissionStateMachine.cs` (165) — pure Setup/Running/Finished machine; `Finish(outcome, duration, finalDistance, prepared)`
  overwrites `Outcome`, `SpawnId`, `GoalId`, `Scenario`, `Seed`, `SimDuration`, `FinalDistanceToGoal` on the prepared result from the
  held `MissionRequest`.
- `S/Mission/MissionState.cs` (38) — `MissionState`, `MissionOutcome { Reached, TimedOut, Aborted }`, `MissionRequest` struct
  (`SpawnId`, `GoalId`, `Scenario`, `Seed`; used by `MissionMarkers.cs` 172-181 and `MissionRestartCheck.cs` 191).
- `S/Mission/MissionEvaluator.cs` (128) — ground-truth reached/timeout/rest decision for one goal; `DefaultGoalTolerance`.
- `S/MissionStatsRecorder.cs` (275) — `Begin(goalX, goalY)` (single goal), `Sample` per fixed step, `FillResult`, `End`,
  `AppendJsonl` (`JsonUtility.ToJson` of `MissionResult` into `missions.jsonl`). `OnGridStepState` counts `/grid_step/state` only for the
  state whose `goal` is within `goalMatchTolerance` (0.05 m) of the single goal and only after the HALT state with detail `new goal`
  (const `k_NewGoalDetail`, equal to core `NEW_GOAL_DETAIL`). It subscribes in `Awake` (topics are volatile at the endpoint, the
  latched sample can be missed; `RequestZonesIfMissing` is the existing workaround).
- `S/Mission/MissionStats.cs` (559) — pure maths; `Reset`, `AddSample` (195), `SetGridCounters` (381), `ApplyTo(MissionResult)` (476).
- `S/Mission/MissionResult.cs` (108) — `[Serializable] class` for `JsonUtility`: PascalCase legacy fields (`Outcome`, `SpawnId`,
  `GoalId`, `Scenario`, `Seed`, `SimDuration`, `FinalDistanceToGoal`), snake_case run statistics, `trajectory` list. New fields must
  follow the snake_case convention where a metric overlaps core.
- `S/Mission/MissionHistory.cs` (106) — `Load(jsonl, spawnId, goalId, current, count)`: drops `Aborted`, matches by spawn and goal id,
  marks the current run by `IsSameRun` (Seed, Scenario, SimDuration, driven_m).
- `S/Mission/MissionResultFormatter.cs` (231) — texts; `OutcomeLabel` (17-30) and `OutcomeShort` (190) switch over the three
  outcomes; `HistoryRow` 170. A new outcome needs entries there.

Setup UI
- `S/MissionSetupPanel.cs` (786) — current overlay: spawn/goal/scenario dropdowns, seed field, Start, Free drive, big map with pick
  buttons (`pickSpawnButton`, `pickGoalButton`), `OnPointerDown/Drag/Up` map picking (`OnPointerUp` ~700 applies `SetMapSpawn` or
  `SetMapGoal`, snaps with `ZoneGrid.TrySnap` within `k_SnapDistance` 5 m, refuses without an allowed zone), `PreviewSpawn` after a
  start pick (`m_Controller.PreviewSpawn`), `OnStartClicked` (499) calls `StartMission`. Binds to the controller and hides on Running.
- `S/Mission/MissionSetupModel.cs` (315) — pure: lists of spawns/goals/scenarios, seed parsing, `MinSeparation = 1 m`, `Hint`.
  Scenario and seed handling stays useful for the flow editor; its spawn/goal rules are replaced by `MissionFlow` validation.
- `Editor/MissionSetupPanelPrefabBuilder.cs` (221) — `Tools > Delivery Bot > Build Mission Setup Panel`, writes
  `UI/Panels/MissionSetupPanel.prefab` through `HudBuilderUtil`; `BuildMapColumn` (117). Wires serialized fields by name (`SetRef`).
  `Editor/SimHudPrefabBuilder.cs` (lines 44-46) nests setup and result panels into `OverlaySlot` of `UI/SimHUD.prefab`.
- `S/MinimapMarkerGraphic.cs` (242) — one `MaskableGraphic` with true/estimated pose, goal, pending goal, spawn and mission goal icons
  and plan polyline; no text, no numbered markers.
- `S/MissionMarkers.cs` (448) — 3D spawn/goal markers from `controller.CurrentRequest` ids; for a flow the request will carry the
  start and the last target.

Goal path and minimap
- `S/GoalPublisher.cs` (131) — only publisher of `/goal_pose`. `Publish` registers the topic, publishes when
  `RosBridgeStatus.IsConnected`, logs otherwise, and always raises the static event `GoalPublished(x, y, yaw, source, published)`
  (the 5th argument is the `published` flag). `MinimapPanel.OnGoalPublished` (1082) shows goals from other sources as "from <source>".
- `S/MinimapPanel.cs` (1140) — click-to-goal: `OnPointerDown` 1011, `OnPointerUp` ~1050-1065 sets the goal and calls `PublishGoal`
  (1075) -> `GoalPublisher.Instance.Publish(..., k_GoalSource)`. There is no existing "disable clicks" switch; maximize, zoom and
  pan share the same pointer handlers.

ROS service pattern
- `S/SimMapLoader.cs` (79) — calls `/load_map`: `RegisterRosService<LoadMapRequest, LoadMapResponse>` once, then
  `SendServiceMessage<LoadMapResponse>(name, request, callback)` once per connection, guarded by `RosBridgeStatus.IsConnected`.
- `S/SimControl.cs` (271) — implements `/sim/reset` and `/sim/load_scenario` (`ImplementService`); `ResetAsync` returns a
  `Task<ResetSimResponse>` that the controller polls with `IsCompleted`.
- `S/HudInput.cs` (35) — owner-keyed keyboard gate (`Block`/`Unblock`, `KeyboardBlocked`). Esc is never gated.

Result UI
- `S/MissionResultPanel.cs` (381) — heading, route text, stats, trace (`FillTrace` 229: resolves `r.GoalId` through `SimLocations`,
  `MissionTraceGeometry.SquareWindow(trajectory, goal, margin, minSide, ...)` 247), history rows (`FillHistory` 270, five `Text`
  rows). Not shown for `Aborted` (lines 119, 172).
- `S/MissionTraceGraphic.cs` (150) — draws the dashed start-goal line, the driven polyline, start square and one goal diamond.
- `S/Mission/MissionTraceGeometry.cs` (165) — `MapToWindow`, `FitToContent`, `SquareWindow` (91), all with a single `goal`.
- `Editor/MissionResultPanelPrefabBuilder.cs` + `UI/Panels/MissionResultPanel.prefab` — rows and trace layout.

Assemblies
- `S/Mission/DeliveryBot.Mission.asmdef` — `noEngineReferences: false`, no references: the home for pure code (`MissionFlow`,
  `MissionStateDoc`). `JsonUtility` is available. Tests: `Tests/Editor/Mission/DeliveryBot.Mission.Tests.asmdef` (references only
  `DeliveryBot.Mission` + test runner). `SimLocations` lives in `DeliveryBot.Locations`, `MinimapGeometry` in `DeliveryBot.Minimap`,
  so a pure model must not reference them: ids are resolved through a delegate. `MapLocationId` is in `DeliveryBot.Mission`.
- `Editor/RosMessageGenerator.cs` — menu `Tools > Delivery Bot > Generate ROS Messages` reads
  `ros2_ws/src/delivery_bot_core/delivery_bot_interfaces`, writes messages and services to `Assets/DeliveryBot/RosMessages`
  (today `DeliveryBotInterfaces/{msg,srv}`: `LoadMap`, `LoadScenario`, `ResetSim`). `StartMission` will appear as
  `StartMissionRequest`/`StartMissionResponse` in namespace `RosMessageTypes.DeliveryBotInterfaces`.
- `README.md` — topic table lines 100-118 (`/goal_pose` 110, `/sim/reset` 116), UI layout 155-168 (minimap row 162, overlay row 166),
  mission controller section 319-413 (API 325, start sequence 327, setup overlay 338, result panel 355, run statistics 363,
  `missions.jsonl` 397-404), file tree 421-426.

## Contracts to respect

Core mission manager (delivery_bot_core#90, `delivery_bot_executive/README.md` "Mission manager", `mission.py`, `srv/StartMission.srv`):

- `StartMission.srv`: request `name`, `mission_json` (inline wins when non-empty); response `accepted`, `message`, `mission_id`
  (`<name>-<n>`, empty when refused). Refused while a mission runs (`mission <id> running, cancel first`) and for invalid missions.
- `/mission/cancel`: `std_srvs/Trigger`, `success: false` (`no mission running`) without a mission. Cancelling halts the robot
  through the executive and ends open steps `cancelled`.
- `/mission/state`: `std_msgs/String`, transient-local, JSON on every change, an `idle` document at startup.
- Mission JSON, strict: top-level `name`, `frame` (must be `map`), `goal_tolerance` (> 0), `on_failure` (`policy` abort|skip|retry,
  `retries` non-negative integer), `steps`. Step types `goto` (`x`, `y`, optional `yaw`, `label`), `wait` (`seconds` > 0, `label`),
  `return_to_start`. Unknown fields rejected, booleans and non-finite numbers rejected, `x`/`y` within +-1e6, empty `steps` rejected,
  mission name only letters, digits, `_`, `-`. `return_to_start` is rejected while `map -> base_link` is unknown.
- State JSON: `mission_id`, `name`, `state` in `idle|running|succeeded|partial|failed|cancelled`, `current` (index, -1 when none),
  `message`, `steps[]` with `type`, `label`, `status` (`pending|active|succeeded|failed|skipped|cancelled`), `attempts`, `message`,
  `steps`, `replans`, `yields`, `start_time`, `end_time` (sim seconds, null until set) and `goal {x, y, yaw}` (null for a wait).
- Pre-emption: any `/goal_pose` (a minimap click or a ROS publish) ends the mission `cancelled` with message `pre-empted by another
  goal (/goal_pose)`. Therefore the minimap must not publish goals while a flow runs.
- No watchdog: if `/navigate_to_goal` dies the mission stays `running`; Unity needs its own overall timeout and then calls cancel.
- `return_to_start` reads the latest `map -> base_link` without an age check, so the start must come after the localization has
  settled following the sim reset (the existing 10 + 5 settle steps after reset and scenario are the only guard).

Existing sim contracts that must not change: topic names and types in the README table (adding rows only), `DriveCommandSubscriber.
AcceptCommands` gate owned by `MissionController`, `/goal_pose` published only by `GoalPublisher`, `HudInput` owner-keyed gate, the
fixed-step start sequence (deterministic), `MissionResult` PascalCase legacy field names and `missions.jsonl` one line per mission.

## Tests at risk

- `Tests/Editor/Mission/MissionStateMachineTests.cs` — `Finish` overwrites ids from the request; a flow request and new outcomes extend this.
- `Tests/Editor/Mission/MissionStatsTests.cs` — `ApplyTo`; per-leg splitting must not change the single-leg numbers.
- `Tests/Editor/Mission/MissionHistoryTests.cs` — spawn/goal matching, `Aborted` dropped, current-run marking; must stay green for one-leg runs.
- `Tests/Editor/Mission/MissionResultFormatterTests.cs` — outcome labels (a switch default for unknown values matters).
- `Tests/Editor/Mission/MissionTraceGeometryTests.cs` — `SquareWindow` with a single goal must stay identical.
- `Tests/Editor/Mission/MissionSetupModelTests.cs` — untouched if `MissionSetupModel` is kept as is (plan keeps it).
- Existing tests use the three-value `MissionOutcome`; new values are appended (ids 3 and 4) because `JsonUtility` serializes enums as
  integers and `missions.jsonl` files already exist.
- The Unity test suite is currently expected green (run before and after; CI does not run Unity tests).

## External constraints

- core#90 must be merged and the pin bumped before the C# messages can be generated. At research time the clone is on
  `feat/22-mission-manager` and the pinned submodule is still at the previous main (`2e4d4f8`). The generated `RosMessages/` and the
  submodule are protected paths: only the lead (via the menu and `git submodule update --remote`) changes them.
- Compatibility of new `MissionResult` fields with core `delivery_bot_evaluation`: it does not read `missions.jsonl` at all. Its README
  (line 85) only says the zone metric leaf names equal the sim's. So the constraint is naming: keep snake_case, reuse existing leaf
  names with the same meaning (`steps`, `replans`, `yields`, `driven_m`, ... become sums over the legs), and put anything new under
  new names (`flow_signature`-style, `legs`). `SpawnId` stays the start and `GoalId` the last target, so old readers still work.
- `JsonUtility` cannot represent JSON null: `end_time: null` and `goal: null` parse as 0 and an empty object. `MissionStateDoc` has to
  derive "set" from `status` and `type`, not from the number. It also has no polymorphism and needs `[Serializable]` classes with public
  fields; the format is flat enough for that. Building the outgoing mission JSON is plain string formatting with invariant culture
  (no `JsonUtility` for variable-length arrays of mixed steps).
- ROS-TCP-Connector: services are called with `RegisterRosService` + `SendServiceMessage` (no response if the endpoint is
  disconnected; use `RosBridgeStatus.IsConnected` first and a response timeout in the controller). Subscribed topics are volatile at
  the endpoint (as noted for `/map/zones` in the recorder), so the latched `/mission/state` sample can be missed; the flow only needs
  updates after its own start, and the controller reads state changes, so a missed idle document does not matter.
- Determinism: the start sequence stays on fixed steps; the flow's `/mission/start` call is issued from `FixedUpdate` at the step where
  the goal publish used to happen.
- Sim speed is slow (an East to West leg of 324 m took 783 s sim time), so the overall flow timeout cannot be one 300 s constant:
  derive it from the legs (plan: `MissionFlow` estimates it).
- Esc is polled in `Update`, applied in `FixedUpdate` (existing). For a flow, Esc must cancel through the service and then finish as
  Aborted; the service callback may arrive after the state doc.

## Open questions

1. Offline behaviour: today a mission without ROS still runs for keyboard driving. Proposed in the plan: a one-brick flow without a ROS
   connection falls back to the legacy local path (goal only logged, ground-truth evaluator); a multi-brick flow is refused with a
   clear message. Confirm at review.
2. New `MissionOutcome` values: the plan appends `Failed` (3) and `Partial` (4) so a failed or partial flow is not reported as
   "Reached". Alternative: map them to `TimedOut`/`Reached` with a message. Confirm.
3. 3D `MissionMarkers` show only the start and the last target for a flow (intermediate targets only on the 2D map overlays). Enough
   for v1? The plan assumes yes.
4. Precondition: core#90 merged before T1. If it is not merged, T1 can pin the PR branch for local testing only, and the lead must
   re-pin to main before the PR here is opened.

## Drive-by observations

- `MissionSetupPanel.cs` (786 lines) is large; the rewrite replaces it rather than extending it.
- `MissionRestartCheck.cs` calls `StartMission(spawn, goal, scenario, seed)`; keeping that signature avoids touching it.
- The `MissionController` XML summary and the README still say "Minimap clicks while Running only reach the stack"; with core#90 a
  click now cancels a mission, so both texts must change.
- No sim issue exists for this feature (core#22 is the card). Issue notes on #22 need `gh issue comment`, which asks for permission:
  the lead does it after the PR.
