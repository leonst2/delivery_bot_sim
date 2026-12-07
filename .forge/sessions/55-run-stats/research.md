# Research — 55-run-stats

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A from the brainstorm: a pure `MissionStats` accumulator in `DeliveryBot.Mission`, fed by `MissionController`
with the same ground-truth sample as `MissionEvaluator`, plus a thin `MissionStatsRecorder` MonoBehaviour for the
event-driven inputs; the stats must be in the `MissionResult` before `MissionFinished` fires. Scope defaults accepted
by the user: MVP + trajectory + `missions.jsonl` + grid-step counters; cyclist distance and localization error if time
allows; `MissionStateMachine.Finish` may change; average speed = driven distance / sim duration.

## Code map

**Mission core (pure, asmdef `DeliveryBot.Mission`, no references, `noEngineReferences: false`)**

- `Assets/DeliveryBot/Scripts/Mission/DeliveryBot.Mission.asmdef` — the pure mission assembly; may use `UnityEngine`
  types (`Vector2`, `Mathf`) but no other project assembly.
- `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs:9-23` — `[Serializable]` class, public fields only, comment
  says "#55 can extend it with more metrics".
- `Assets/DeliveryBot/Scripts/Mission/MissionStateMachine.cs:94-117` — `Finish`/`Abort` build `LastResult` and raise
  `MissionFinished` synchronously, then `StateChanged(Finished)`.
- `Assets/DeliveryBot/Scripts/Mission/MissionEvaluator.cs:22-136` — per-sample outcome logic; already computes
  `Speed` from position deltas (`:106-108`), `Elapsed` from the first sample after `Start` (`:94-99`, `:124`),
  `DistanceToGoal` (`:91`). Ignores samples unless `Running` (`:89`).
- `Assets/DeliveryBot/Scripts/Mission/MissionState.cs` — `MissionState`, `MissionOutcome { Reached, TimedOut,
  Aborted }`, `MissionRequest` (`SpawnId`, `GoalId`, `Scenario`, `Seed`).

**Controller (Assembly-CSharp)**

- `Assets/DeliveryBot/Scripts/MissionController.cs` — owns `m_Machine` and `m_Evaluator` (`:70`, `:79`).
  - Start sequence ends in `Phase.SettleScenario` (`:363-394`): publishes the goal, configures and starts the
    evaluator with `(m_Goal.mapX, m_Goal.mapY)`, `m_Machine.CompleteStart()` → `Running`.
  - `RunningStep()` (`:414-427`) samples `TryGetRobotPlanar` (`:400-412`: `robot.Root.transform.position.To<FLU>()`,
    x/y, map frame) once per `FixedUpdate` and feeds `m_Evaluator.Sample(Time.fixedTimeAsDouble, position)`.
  - `FinishMission(outcome)` (`:431-452`): on Aborted re-samples once (`:437-438`), reads `DistanceToGoal`/`Elapsed`,
    closes the gate, `SetCommand(0,0)`, logs, then `m_Machine.Finish(outcome, elapsed, distance)`. `m_Finishing`
    guards re-entrancy because `MissionFinished` fires while `State` is still `Running` (`:81`, `:428-430`).
  - `Abort()` (`:170-176`) = `FinishMission(Aborted)` then immediately `ReturnToSetup()`.
  - `Restart()`/`ReturnToSetup()` (`:179-192`) call `m_Evaluator.Cancel()`.
  - `m_Spawn`/`m_Goal` are `SimLocation`s (`:77-78`) resolved in `BeginSequence()` (`:251-270`).
  - Public events `StateChanged`, `MissionFinished` (`:101-102`); `LastResult` (`:88`).
- `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs:11-33` — `SimLocation` readonly struct: `position`/`rotation`
  (Unity) and `mapX`, `mapY`, `mapYaw` (map frame, doubles).

**Event sources for the recorder**

- `Assets/DeliveryBot/Scripts/SimControl.cs:47` — `public event Action<CollisionEventMsg> CollisionReported;`
  raised from `OnCollided` (`:240-259`) for every non-driving contact; message carries `robot_link`, `other_object`,
  `other_tag`, `impulse`, header stamp `Time.fixedTimeAsDouble`. `SimControl.Robot` (`:50`, `:76-82`) is the
  `DeliveryBotDrive`, found lazily.
- `Assets/DeliveryBot/Scripts/LinkCollisionReporter.cs:11-14` — only `OnCollisionEnter`, one component **per
  ArticulationBody link**: one obstacle touched by two links gives two events; a long scrape gives one event per link
  until contact is lost and re-made.
- `Assets/DeliveryBot/Scripts/DynamicObjectSpawner.cs:34` — `IReadOnlyList<CyclistAgent> Agents` (includes inactive
  agents that finished their route). Reached through `DynamicObjectSpawners.Current` (`SimControl.cs:120,192,217`),
  which is typed as the `IDynamicObjectSpawner` interface (`SimScenario.cs:92-99`, no `Agents`).
- `Assets/DeliveryBot/Scripts/CyclistAgent.cs:20-34` — `Position` (rigidbody position, Unity frame), `Radius`
  (`0.5·√(1.8²+0.6²)` ≈ 0.95 m), `Crashed`. Bodies move with `MovePosition` in `Advance` (`:101-120`), called from the
  spawner's `FixedUpdate`.
- `Assets/DeliveryBot/Scripts/MinimapPanel.cs:216-225, 451-463, 479-500` and `PlanPathOverlay.cs:68-73` — existing
  `ROSConnection.Subscribe` usage for `/pose` (`PoseWithCovarianceStampedMsg`, map-frame check) and
  `/grid_step/state` (`GridStepStateMsg`); two components already subscribe to the same topic, and nobody
  unsubscribes.

**Scene / consumers**

- `Assets/DeliveryBot/Scenes/CitySim.unity:817-886` — hand-placed GameObject `Mission` with `MissionController`
  (`sim`/`driveCommands` null → found at runtime) and `MissionRestartCheck`. Not created by a prefab builder, so a new
  component there is a scene edit.
- `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs:145-181` — reads `LastResult` on `StateChanged(Finished)` and
  shows outcome, `SimDuration`, `FinalDistanceToGoal` (only for non-aborted results).
- `Assets/DeliveryBot/Scripts/MissionRestartCheck.cs:19, 102-108` — `[DefaultExecutionOrder(1000)]`, subscribes to
  `MissionFinished`, reads only `result.Outcome`. The only `DefaultExecutionOrder` in `Scripts/`.

**Stack side (read-only submodule)**

- `ros2_ws/src/delivery_bot_core/delivery_bot_interfaces/msg/GridStepState.msg` — `step_index`, `replans`, `yields`
  (uint32), `goal` (PoseStamped), `state` constants incl. `YIELD=5`, `DONE=7`, `FAILED=8`.
- `ros2_ws/src/delivery_bot_core/delivery_bot_executive/delivery_bot_executive/loop.py:166-169, 390-392` —
  counters reset per goal (`_reset_goal_state` in `_begin`); `steps += 1` per executed step (`:327`),
  `replans += 1` (`:420`), `yields += 1` (`:469`). Values in each published state are cumulative for the current goal.
- ~~`delivery_bot_localization/src/main.rs:21` — heartbeat stub, nothing publishes `/pose`~~ **Wrong: read from a
  stale submodule checkout (7a6f63b instead of the pin 810867f). See "Correction after the submodule sync" below.**

**Correction after the submodule sync (2026-12-07, pin 810867f)**

- `ros2_ws/src/delivery_bot_core/delivery_bot_localization/src/main.rs:5-6, 334` — localization is implemented and
  publishes `/pose` (`PoseWithCovarianceStamped`, reliable, keep_last 10) in **both** modes: `mcl` and
  `ground_truth` (the latter derives it from `/ground_truth/odom`, so its error is ≈ 0 by construction).
  `docker/sim.launch.py:7,46` still defaults to `localization:=ground_truth`.
- `ros2_ws/src/delivery_bot_core/delivery_bot_evaluation/` (core#23, merged) — a ROS-side **metrics recorder**
  (`metrics_recorder`, Python, not started by `stack.launch.py` nor by `docker/sim.launch.py`). It segments runs from
  `/grid_step/state` (start = HALT with `detail` "new goal"; end = DONE/FAILED/IDLE/next goal/clock reset/timeout,
  `README.md` "Runs"), computes metrics from ground truth and writes one JSON per run
  (`<output_dir>/run<index>_<stamp>.json`, schema `schema/run_metrics.schema.json`, `schema_version` 1) plus a 1 Hz
  JSON summary on `/evaluation/live` (`std_msgs/String`, not in this repo's README table). Definitions that overlap #55
  (`delivery_bot_evaluation/README.md` "Metrics", `metrics.py`):
  - `path.driven_m` — arc length of all truth samples in the run (no jitter threshold).
  - `time_to_goal_s` — run end − run start; `goal_error_m` — truth at run end to goal; `success` — DONE and within
    `goal_tolerance` **0.25 m** (Unity's `MissionEvaluator` uses 0.5 m, `MissionController.cs:50`).
  - `steps`, `replans`, `yields` — from the run's last state; `yield_time_s` — total time in YIELD.
  - `clearance.dynamic_min_m` — footprint at the true pose (box 0.66 × 0.54 m, centre 0.245 m ahead of `base_link`)
    to each cyclist centre **minus its radius**; negative = overlap.
  - `collisions` — `/sim/collisions` events; contacts with the **same object** less than `collision_merge` = **0.5 s**
    after that object's previous contact count as one (sliding window per object, `metrics.py:166-176`), plus counts
    per (object, tag).
  - `localization` — per `/pose` message: distance and abs yaw difference to the truth **interpolated at its stamp**
    (only between samples ≤ `interpolation_gap` 0.1 s apart). Count, mean, max.
  - Not in core: straight-line distance / path efficiency, average/max speed, wall-clock duration, trajectory.
    Core has `path.planned_m`/`path.ratio` (driven / first `/plan` length) instead.
- Run boundaries differ: core runs are per goal of the executive; a Unity mission is Running from the goal publish to
  Reached/TimedOut/Aborted (`MissionController.cs:363-452`). A mission therefore normally maps onto one core run.

## Contracts to respect

```
public bool Finish(MissionOutcome outcome, double simDuration, float finalDistanceToGoal)   // MissionStateMachine.cs:94
public bool Abort(double simDuration, float finalDistanceToGoal)                            // MissionStateMachine.cs:116
public MissionStatus Sample(double time, Vector2 position)                                  // MissionEvaluator.cs:87
```

- **Event order** (`MissionStateMachine.cs:16-17`, `:110-111`): `MissionFinished` exactly once per mission, before
  `StateChanged(Finished)`; handlers run while `State == Running`. Stats must be in the result object at that point.
- **Abort path**: `Abort()` returns to Setup in the same call; the result stays readable via `LastResult` but
  `MissionSetupPanel` does not display aborted results. A JSONL writer listening on `MissionFinished` still sees
  aborted runs.
- **`LastResult` lifetime**: cleared by `BeginStart` (`MissionStateMachine.cs:61`), i.e. also by `Restart()`.
- **Determinism** (CLAUDE.md, grid-step loop / `MissionEvaluator` docs `:20-21`): sim-time stats from ground truth
  must be reproducible for the same request; wall-clock duration is inherently not and is report-only.
- **Frames**: planar map frame via `To<FLU>()` only (CLAUDE.md "Frames"); `SimLocation.mapX/mapY` already map frame;
  `CyclistAgent.Position` is Unity RUF and needs the same conversion.
- **Topics** fixed by the README table (`README.md:84-112`): `/sim/collisions`, `/grid_step/state` (transient-local),
  `/ground_truth/dynamic_objects` are listed; **`/pose` is not in the table** (only mentioned for the minimap,
  `README.md:155`, and RViz, `:236`). Reading it on the Unity side would mean the recorder depends on an unlisted
  topic, as the minimap already does.
- **Latched `/grid_step/state`**: a new subscriber receives the last sample of the previous goal (transient-local).
  Counters are per goal; the mission publishes its goal in `SettleScenario` (`MissionController.cs:375`), the stack
  resets them on `_begin`.
- **Unity only simulates** (CLAUDE.md): stats from ground truth are evaluation, same category as
  `MissionEvaluator`; no navigation logic involved.
- **asmdef rule**: code under test needs its own asmdef; `DeliveryBot.Mission` + `DeliveryBot.Mission.Tests`
  already exist (`Tests/Editor/Mission/DeliveryBot.Mission.Tests.asmdef`, references only `DeliveryBot.Mission`).
  ROS message types (`RosMessageTypes.*`) are not referenceable from `DeliveryBot.Mission` (it has no references), so
  `CollisionEventMsg`/`GridStepStateMsg` must be unpacked to plain values before entering pure code.
- **Serialization**: `MissionResult` is consumed through `JsonUtility` (comment `MissionResult.cs:6-7`).
  `JsonUtility` serializes public fields of `[Serializable]` classes, `List<T>`/arrays and Unity structs like
  `Vector2`; it does not serialize properties, dictionaries or nullable types. How it writes `NaN`/`Infinity` is
  not verified here (`FinalDistanceToGoal` can be `+Infinity` if no sample was taken, `MissionEvaluator.cs:45`).
- **Protected paths**: nothing in `RosMessages/`, `DeliveryBot.prefab`, submodule is needed.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Mission/MissionStateMachineTests.cs` — ~13 call sites of
  `Finish(outcome, double, float)` / `Abort(double, float)` (`:39, 90, 168-172, 184, 202, 210, 224-225, 307, 310`)
  and assertions on `LastResult` fields. A signature change touches all of them; an added overload touches none.
- `Assets/DeliveryBot/Tests/Editor/Mission/MissionEvaluatorTests.cs` — 35 `Sample(` calls; unaffected unless the
  evaluator itself changes (Option A leaves it alone).
- `Assets/DeliveryBot/Scripts/MissionRestartCheck.cs` — Play-mode determinism check that restarts the same mission
  and compares; reads only `Outcome`. Would keep working; it is also the natural manual check that sim-time stats are
  identical across restarts.
- No existing tests fail or are flaky as far as the repo shows (no CI for Unity tests; AGENTS.md).

## External constraints

- **Rate**: physics 50 Hz (`ProjectSettings/TimeManager.asset`, CLAUDE.md). A 300 s timeout (`MissionController.cs:52`)
  is 15 000 samples; storing every sample as `Vector2` in JSON would be a ~0.5 MB line.
- **Wall clock**: no existing wall-clock use in `Scripts/`; `Time.realtimeSinceStartupAsDouble` is the Unity source.
  Play mode stalls while Unity is unfocused (CLAUDE.md), which inflates wall time.
- **File output**: `Application.persistentDataPath` (on Windows `%USERPROFILE%/AppData/LocalLow/<company>/<product>`);
  append from the main thread on `MissionFinished`; JSON line must be single-line (`JsonUtility.ToJson` without
  pretty print).
- **ROS-TCP-Connector**: subscriptions work while disconnected (no publishing involved), multiple subscribers per
  topic are fine (`MinimapPanel` + `PlanPathOverlay`).
- **Stack availability**: grid-step counters and `/pose` only exist when the stack runs. Stats must
  tolerate "no data" (0 or a has-data flag).

## Open questions

Each has a suggestion so planning can continue; confirm or override.

1. **Collision counting.** Raw `CollisionReported` count double-counts multi-link hits and scrapes. Suggestion:
   count a new collision only when `other_object` differs from the last one or more than 1.0 s sim time passed since
   the last event with that object; also record the raw event count and max impulse.
2. **Straight-line distance reference.** From the spawn location (`m_Spawn.mapX/mapY`) or from the first Running
   ground-truth sample (robot has settled after the drop)? Suggestion: first Running sample, so driven and
   straight-line distance share the same origin.
3. **Path efficiency when not reached.** Suggestion: always computed as straight / driven (0 when driven < 1 cm),
   plus the outcome field so readers can filter; no NaN (JSON safety).
4. **Driven distance noise.** Summing 50 Hz position deltas includes suspension/settling jitter at standstill.
   Suggestion: ignore per-step deltas below ~1 mm, or accumulate only when the step speed exceeds the evaluator's
   rest speed (0.05 m/s).
5. **Trajectory resolution.** Suggestion: append a point when the robot moved ≥ 0.25 m from the last stored point
   (plus first and last), stored as `List<Vector2>` in map frame; a 300 s mission stays at a few hundred points.
6. **Grid-step counters with the latched sample.** Suggestion: take counters only from states received after the
   mission entered Running and whose `goal` matches the mission goal (within a few cm); keep the max seen;
   `-1`/flag when no state arrived.
7. **Minimum cyclist distance.** Centre-to-centre (base_link ↔ cyclist centre) or minus `CyclistAgent.Radius` and a
   robot radius? Suggestion: planar base_link ↔ cyclist centre, documented as such; skip inactive agents.
8. **Localization error.** No `/pose` publisher exists yet (localization stub). Suggestion: drop it from this session
   and leave it for when core#8 lands; it would also need `/pose` in the README table.
9. **Where JSONL writing lives.** In the recorder component or a separate tiny `MissionLog` component? Suggestion:
   in the recorder, behind a serialized `writeJsonl` toggle (on by default).

**Answers (2026-12-07):** the user accepted all nine suggestions as written above. Localization error (8) is out of
scope for this session.

**Reopened after the submodule sync** (answers 1, 4, 7 and 8 rested on a stale checkout or now conflict with core#23;
the others stand):

10. **Overlap with core#23.** Keep the Unity recorder as planned (the issue's contract, in-sim summary for #56, works
    without the stack) but align shared definitions with `delivery_bot_evaluation`, so both numbers agree when
    compared? Suggestion: yes; use core's field meanings where they overlap and name the JSONL fields after them
    (`driven_m`, `goal_error_m`, `steps`/`replans`/`yields`, `collisions`). Starting `metrics_recorder` in the sim
    container or showing `/evaluation/live` in Unity is a separate follow-up.
11. **Collisions (replaces 1).** Suggestion: core's rule — per object, a contact less than 0.5 s after that object's
    previous contact is merged (sliding); plus raw event count and max impulse.
12. **Driven distance (replaces 4).** Core sums every truth sample without a threshold. Suggestion: sum every sample
    like core (identical numbers); drop the 1 mm threshold.
13. **Cyclist distance (replaces 7).** Suggestion: core's `clearance.dynamic_min_m` — footprint box (0.66 × 0.54 m,
    centre 0.245 m ahead of `base_link`, URDF collision box) to cyclist centre minus `CyclistAgent.Radius`; negative =
    overlap. Pure geometry, testable in `DeliveryBot.Mission`.
14. **Localization error (replaces 8).** `/pose` exists. Suggestion: back in scope as optional — per `/pose` message,
    distance and abs yaw difference to ground truth at its header stamp (a short history buffer of the controller's
    samples, linear interpolation, gap ≤ 0.1 s like core); count/mean/max. With `localization:=ground_truth` it is ≈ 0,
    meaningful with `mcl`. Reading `/pose` in the recorder adds no topic, but the README table still lacks `/pose`
    (add the row in the docs task).

**Answers to 10–14 (2026-12-07):** the user accepted all five suggestions. Answers 1, 4, 7 and 8 are superseded by
11, 12, 13 and 14; answers 2, 3, 5, 6 and 9 stand.

## Drive-by observations

- `MissionSetupPanel.DescribeResult` (`MissionSetupPanel.cs:175-181`) labels every non-Reached outcome "timed out";
  harmless today since aborted results aren't shown, but brittle if more outcomes appear.
- `README.md` topic table lacks `/pose` although the minimap subscribes to it and RViz shows it.
- `DynamicObjectSpawners.Current` is typed as `IDynamicObjectSpawner`, so any consumer of the agents list has to cast
  to `DynamicObjectSpawner`.
