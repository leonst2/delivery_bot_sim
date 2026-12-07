# Plan — 55-run-stats

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Record run statistics for each mission (issue #55, option A), with definitions and JSON field names aligned to the core metrics recorder (core#23, `delivery_bot_evaluation`), so the Unity and ROS-side numbers agree when compared. A pure `MissionStats` accumulator in `DeliveryBot.Mission` gets the same ground-truth sample as `MissionEvaluator` (now including yaw). It computes driven distance (every sample summed, no threshold), straight-line distance, path efficiency, average and max speed, a decimated trajectory, merged collision counts, minimum cyclist clearance and an optional localization error. Pure geometry helpers (footprint-to-circle clearance, pose interpolation) live in their own file in `DeliveryBot.Mission` with tests. A thin `MissionStatsRecorder` MonoBehaviour collects the event-driven inputs: collisions, `/grid_step/state` counters, `/pose` messages, cyclist positions and wall-clock duration. It also appends one JSON line per mission to `missions.jsonl`. `MissionController` enables the recorder while `Running` and passes the finished stats into the state machine, so the `MissionResult` is complete when `MissionFinished` fires and #56 can read it. All numbers are JSON-safe (finite, no NaN).

## Tasks

### T1: Extend MissionResult with the run statistics fields

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs`

Add public serializable fields next to the existing ones, with units and frames in comments. Where core#23 has an equivalent metric, name the field after it (`driven_m`, `goal_error_m`, `steps`, `replans`, `yields`, `collisions`, clearance, localization). The fields are driven distance, straight-line distance, path efficiency, average and max speed, wall-clock duration, collision count (merged), raw collision event count, max collision impulse, and minimum dynamic clearance with a has-data flag (negative = overlap). They also include grid-step counters plus a has-grid-data flag, the localization error (count, mean and max of position error, mean and max of abs yaw error, has-data flag) and the trajectory as a list of map-frame points.

Every value must be JSON-safe: finite numbers only, with flags or sentinel values instead of NaN or null. The existing `FinalDistanceToGoal` can be +Infinity when no sample was taken, and it is sanitised in T3. Existing fields stay untouched so `MissionSetupPanel` and the state machine tests keep compiling.

### T2: Add the pure geometry helpers

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionGeometry.cs`

A static helper class in `DeliveryBot.Mission` with no ROS types and no scene access, so it is testable. It offers two things.

- **Footprint clearance.** The distance from the robot footprint to a circle centre, minus the circle's radius, negative when overlapping. The footprint is a box of 0.66 × 0.54 m whose centre lies 0.245 m ahead of `base_link` along the robot heading (constants match core's defaults and the URDF collision box). Inputs are the planar base_link position, yaw and the circle centre and radius.
- **Pose interpolation.** Linear interpolation of position and shortest-arc interpolation of yaw between two timed samples at a query time. It reports failure when the query lies outside the two samples or they are more than the gap limit (0.1 s) apart, like core's `interpolation_gap`.

Tests are in T5.

### T3: Add the pure MissionStats accumulator

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1, T2
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionStats.cs`

A plain class in `DeliveryBot.Mission` with no ROS types and no file I/O, which handles the following.

- **Lifecycle.** It begins per mission, takes the planar ground-truth sample `(simTime, position, yaw)` once per fixed step, and writes its numbers into a `MissionResult`.
- **Sampling.** The first Running sample is the origin for both driven and straight-line distance. Driven distance sums every per-step delta (no threshold), like core. Max and average speed come from position deltas, and average is driven distance over sim duration. The trajectory appends a point when the robot has moved 0.25 m from the last stored point, plus the first and last points. A short bounded history of recent samples (time, position, yaw) is kept for localization interpolation.
- **Efficiency.** Path efficiency is straight over driven, 0 when driven is under 1 cm, and always computed regardless of outcome.
- **Collisions.** `AddCollision` takes plain values (sim time, object id string, impulse). Contacts with the same object less than 0.5 s after that object's previous contact (sliding window per object, the previous contact time is updated on every contact) are merged into one. It also tracks the raw event count and the max impulse.
- **Grid-step counters.** `SetGridCounters` takes steps, replans and yields. The caller filters for goal and timing, and the max seen is kept.
- **Cyclist clearance.** An update takes the robot position and yaw plus a list of planar cyclist centres with radii, and keeps the minimum footprint clearance via the T2 helper.
- **Localization error.** `AddLocalization` takes a `/pose` stamp, planar position and yaw. It interpolates the ground truth at that stamp from the history via T2 (skipped when out of range or the gap exceeds 0.1 s) and accumulates count, mean and max of the position distance and of the abs yaw difference.
- **Output.** A method copies everything into a `MissionResult`, replacing non-finite values with safe ones. Wall-clock duration is set from outside and is documented as report-only and non-deterministic.

Tests are in T6.

### T4: Let MissionStateMachine finish with a prepared result

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionStateMachine.cs`

Add overloads of `Finish` and `Abort` that take a prepared `MissionResult` carrying the stats. The state machine fills in outcome, spawn/goal ids, scenario, seed, `SimDuration` and `FinalDistanceToGoal` from its own state, assigns `LastResult`, then raises `MissionFinished` and `StateChanged(Finished)` in the existing order. The existing overloads stay and behave as before (they delegate to the new path with an empty result). That avoids changing the roughly 13 existing call sites in the tests, and the event order and exactly-once guarantees stay intact. Tests are in T7.

### T5: Test the geometry helpers

- **Status**: pending
- **Category**: test
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionGeometryTests.cs`

Cover clearance with the circle ahead, beside, behind and overlapping the footprint (negative result), the 0.245 m forward offset with a rotated heading, and a circle centre inside the box. Cover interpolation at the midpoint, at the endpoints, shortest-arc yaw across the ±π wrap, a query outside the samples, and a gap above 0.1 s. Uses the existing `DeliveryBot.Mission.Tests` asmdef.

### T6: Test MissionStats with EditMode tests

- **Status**: pending
- **Category**: test
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStatsTests.cs`

Cover these cases.

- Straight-line and L-shaped paths for driven distance and efficiency, with small jitter included in the driven sum (no threshold).
- Efficiency 0 for a near-zero path, and a not-reached run.
- Average speed as distance over sim duration, and max speed.
- Trajectory decimation: first and last point kept, spacing of at least 0.25 m, bounded point count.
- Collision merge: same object within 0.5 s counts once, a contact chain that slides past 0.5 s in total still merges, a different object or a gap of 0.5 s or more counts again, raw count and max impulse.
- Grid counters: max kept, no-data flag.
- Cyclist clearance minimum, including an empty list and an overlap.
- Localization: exact match gives 0, a constant offset gives that offset as mean and max, a yaw offset, a stamp between two samples is interpolated, a stamp with too large a gap is skipped, no data gives the flag false.
- Non-finite inputs sanitised.
- Determinism: the same sample sequence gives the same result.
- A `JsonUtility` round-trip of a filled `MissionResult`: a single line, no NaN or Infinity.

Uses the existing `DeliveryBot.Mission.Tests` asmdef; no new asmdef is needed.

### T7: Test the state machine overload

- **Status**: pending
- **Category**: test
- **Depends on**: T4
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStateMachineTests.cs`

Add tests that finishing and aborting with a prepared result keeps the stats fields in `LastResult`. They also check that the machine's own fields (outcome, ids, durations) win over the prepared ones. They check that the stats are already present when a `MissionFinished` handler runs, and that the event still fires exactly once and before `StateChanged(Finished)`. Existing tests are not edited.

### T8: Add the MissionStatsRecorder component

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs`

A MonoBehaviour in Assembly-CSharp that owns the `MissionStats` instance, enabled by the controller on `Running` and disabled otherwise. It exposes `Begin(spawn, goal)`, `Sample(...)` (called by the controller with the evaluator's sample plus yaw), and a way to fill a `MissionResult`. It also handles the event-driven inputs.

- **Collisions.** It subscribes to `SimControl.CollisionReported` and unpacks `CollisionEventMsg` into plain values for `MissionStats`.
- **Grid-step counters.** It subscribes to `/grid_step/state` through `ROSConnection.Subscribe`, as `MinimapPanel` does. It accepts only states received after Running began whose goal matches the mission goal within a few cm, which discards the latched sample from the previous goal.
- **Localization.** It subscribes to `/pose` (`PoseWithCovarianceStamped`) the same way, accepts only messages in the `map` frame while recording, converts the pose to the planar map frame and yaw, and hands header stamp, position and yaw to `MissionStats`. Without a publisher nothing arrives and the has-data flag stays false.
- **Cyclists.** Each fixed step it reads active agents from `DynamicObjectSpawner.Agents` (cast from `DynamicObjectSpawners.Current`; none present means skip). Positions go through `To<FLU>()` to the planar map frame, together with `CyclistAgent.Radius`.
- **Wall clock.** It measures the wall-clock duration with `Time.realtimeSinceStartupAsDouble`.
- **JSONL.** Behind a serialized `writeJsonl` toggle (default on), it appends one single-line `JsonUtility` JSON string per finished mission, aborted ones included, to `missions.jsonl` under `Application.persistentDataPath`. The write is on the main thread, and I/O errors are logged and never thrown.

It follows the repo's code style and the connection rule (subscribing is safe while disconnected). Play mode checks are under Manual checks.

### T9: Wire the recorder into MissionController

- **Status**: pending
- **Category**: implementation
- **Depends on**: T4, T8
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

Add an optional serialized reference to the recorder, found at runtime on the same GameObject if unset (the same pattern as `sim` and `driveCommands`). Begin and enable it where the evaluator is started in `SettleScenario`, feed it the same ground-truth sample in `RunningStep` and in the abort re-sample in `FinishMission`, and disable it on finish, restart and return to setup. The sample now carries the robot's planar yaw in the map frame, taken from the robot root rotation through `To<FLU>()` next to the existing position read.

`FinishMission` fills the prepared result from the recorder and passes it to the new state machine overload, so `MissionFinished` carries complete stats. The `m_Finishing` guard stays. Without a recorder the controller behaves exactly as today. `MissionRestartCheck` and `MissionSetupPanel` need no changes.

### T10: Add the recorder to the Mission GameObject in CitySim

- **Status**: pending
- **Category**: chore
- **Depends on**: T8, T9
- **Files**: `Assets/DeliveryBot/Scenes/CitySim.unity`

Through the Unity Editor, add `MissionStatsRecorder` to the existing `Mission` GameObject (the one with `MissionController` and `MissionRestartCheck`), with `writeJsonl` on. The recorder starts disabled and the controller enables it. Check the scene diff for stray changes.

### T11: Document the run statistics, missions.jsonl and /pose in the README

- **Status**: pending
- **Category**: docs
- **Depends on**: T9
- **Files**: `README.md`

In the mission-controller section, describe the recorded metrics and which ones are deterministic (sim-time, ground-truth) and which are report-only (wall-clock). Cover the shared definitions with core#23 (driven distance, collision merge window, cyclist clearance footprint, localization error at the `/pose` stamp), the efficiency definition, the grid-step counters and the localization error (only present when the stack runs), the trajectory decimation, and where `missions.jsonl` lives. Note that the goal tolerance differs (core 0.25 m, Unity 0.5 m). Add a `/pose` row to the topic table: `geometry_msgs/PoseWithCovarianceStamped`, direction ROS → Unity, frame `map`, used by the minimap, the recorder and RViz. Check the other docs that mention `/pose` (minimap, RViz) stay consistent.

## Execution batches

| Batch | Tasks      | Strategy   | Notes                                                                 |
| ----- | ---------- | ---------- | --------------------------------------------------------------------- |
| B1    | T1, T2     | parallel   | Disjoint files (MissionResult.cs, MissionGeometry.cs)                 |
| B2    | T3, T4, T5 | parallel   | Disjoint files: stats, state machine, geometry tests                  |
| B3    | T6, T7, T8 | parallel   | Disjoint files: stats tests, state machine tests, recorder            |
| B4    | T9         | sequential | Controller wiring; needs T4 and T8                                    |
| B5    | T10, T11   | parallel   | Scene edit and README, disjoint (Mode B runs them one by one)         |

## Critical path

T1 → T3 → T8 → T9 → T10 (5 tasks; T2 → T3 is an equally long alternative)

## Manual checks

- [ ] T10 – CitySim – Start Play with the stack running, run a mission to Reached – Console shows no errors, and one new line appears in `missions.jsonl` with plausible driven distance, efficiency ≤ about 1, speeds, trajectory, and grid-step counters above 0.
- [ ] T10 – CitySim – Run a mission to a timeout, and another one and abort it – Both produce a line with the matching outcome and no NaN or Infinity in the file.
- [ ] T10 – CitySim – Drive the robot into a wall on purpose – The merged collision count rises by 1 per sustained contact with an object (not 2 for two links), the raw count is higher or equal, and the max impulse is above 0.
- [ ] T10 – CitySim – Run `MissionRestartCheck` or restart the same mission twice – The sim-time stats (driven distance, max speed, collision count, trajectory) match between the runs. Wall-clock duration may differ.
- [ ] T10 – CitySim – Run with scenario cyclists enabled and pass one closely – The minimum clearance is finite and plausible (small positive when passing, negative on contact). Run without the stack – the grid-step and localization flags are false and nothing throws.
- [ ] T10 – CitySim – Run with `localization:=ground_truth` (the sim default) – The localization error has data and its mean and max are about 0. Run again with `localization:=mcl` – the error is larger and plausible, and the count matches roughly the `/pose` rate times the mission duration.
- [ ] T10 – CitySim – Optional: start core's `metrics_recorder` next to the stack and run one mission – Its `driven_m`, collision count and steps/replans/yields roughly match the `missions.jsonl` line (success may differ because of the 0.25 m vs 0.5 m goal tolerance).

## Out of scope

- Starting `metrics_recorder` in the sim container (`docker/sim.launch.py`) and showing `/evaluation/live` in Unity. Separate follow-up.
- The goal tolerance mismatch (core 0.25 m, Unity `MissionEvaluator` 0.5 m) is noted in the docs but not changed.
- Core metrics without a Unity counterpart here: planned path length and ratio, odometry drift, tracking, cross-track, step length, static clearance, CPU time.
- The result panel and summary minimap UI (#56). This plan only provides the data on `MissionResult`.
- Offline analysis tooling and rosbag-based stats (brainstorm option D).
- Drive-by issues: `MissionSetupPanel.DescribeResult` labels every non-Reached outcome as timed out, and `DynamicObjectSpawners.Current` is typed as an interface without `Agents`.
- No change to the submodule, `RosMessages/`, prefabs or topics (the `/pose` README row only documents an existing topic).

## Rollback strategy

Revert the PR. The state machine overloads are additive and the existing `Finish`/`Abort` still work. The controller falls back to its previous behaviour when no recorder is present, so removing the component from the `Mission` GameObject (or its `writeJsonl` toggle) disables the feature without code changes. `missions.jsonl` is a local append-only file outside the repo and can be deleted.
