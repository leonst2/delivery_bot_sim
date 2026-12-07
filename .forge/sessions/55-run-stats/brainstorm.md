# Brainstorm — 55-run-stats

> Divergent options. No commitments. No code.

## Topic

Record what happened during a mission (driven distance, path efficiency, sim/wall duration, average/max speed,
collisions, outcome and final distance to goal; optionally grid steps/yields/re-plans, minimum cyclist distance,
localization error, the ground-truth trajectory and a `missions.jsonl` log) so the result panel (#56) can show it and
runs can be compared. Issue contract: a `MissionStats` recorder, enabled by the mission controller while `Running`,
sampled every `FixedUpdate` from ground truth, result as a plain serializable `MissionResult`.

## Context

- Issue: [leonst2/delivery_bot_sim#55](https://github.com/leonst2/delivery_bot_sim/issues/55) ("Presentation 04.dec.:
  Run statistics recorder"). Depends on #53 (mission controller, merged); feeds #56 (result panel / summary minimap).
- `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs` already exists: a minimal `[Serializable]` class (outcome,
  spawn/goal ids, scenario, seed, `SimDuration`, `FinalDistanceToGoal`), explicitly left for #55 to extend.
- `MissionStateMachine.Finish(outcome, simDuration, finalDistance)` builds the result and raises `MissionFinished`
  synchronously. Anything the stats add must be in the result **before** that event fires, or #56 sees an empty one.
- `MissionController.RunningStep()` already reads the ground-truth planar pose (`To<FLU>()`, map frame) once per fixed
  step and feeds `MissionEvaluator.Sample(time, position)`; `FinishMission` re-samples once on abort. The evaluator
  already computes a per-step speed from position deltas (never from reported velocity).
- `SimControl.CollisionReported` fires once per `OnCollisionEnter` **per robot link** (wheels on the ground excluded),
  so one wall hit touching two links counts twice unless debounced.
- `/grid_step/state` (`GridStepStateMsg`) carries `step_index`, `replans`, `yields` as running counters; the minimap
  and path overlay already subscribe. `/pose` is `PoseWithCovarianceStamped` (minimap subscribes). Cyclists are
  reachable via `DynamicObjectSpawner.Agents`.
- `DeliveryBot.Mission` asmdef + `Tests/Editor/Mission` already hold the pure mission logic and its EditMode tests,
  so the "pure stats math in its own asmdef" note fits there with no new asmdef.
- Architecture check: all of this is sim-side evaluation from ground truth (Unity's job, like `MissionEvaluator`), no
  navigation logic, no topic changes, no submodule or prefab edits.

## Options

### Option A: Pure `MissionStats` accumulator, driven by the controller, plus a thin recorder component

**Approach.** Add a plain `MissionStats` class in `DeliveryBot.Mission` with `Begin(spawn, goal)`,
`Sample(simTime, position)`, `AddCollision(...)`, `SetStackCounters(step, replans, yields)` etc., and a method that
copies its numbers into a `MissionResult`. `MissionController.RunningStep()` feeds it the same ground-truth sample it
already gives the evaluator, so both see identical data on the same step. Event-driven inputs (collisions,
`/grid_step/state`, `/pose`, cyclist distance) are collected by a small `MissionStatsRecorder` MonoBehaviour that the
controller enables on `Running` and disables otherwise; it forwards into the same `MissionStats` instance. In
`FinishMission` the controller asks for the filled result fields before calling `m_Machine.Finish`, so
`MissionFinished` carries complete stats. The recorder (or a separate tiny writer) appends the JSON line on
`MissionFinished`. `MissionResult` gains public fields; the trajectory is a decimated `List<Vector2>` (or a parallel
float array) so `JsonUtility` still serializes it.

**Requires.** New `MissionStats` (+ EditMode tests), `MissionStatsRecorder` component, new fields on `MissionResult`,
a change to how `MissionStateMachine.Finish` receives its data (e.g. take a prepared stats object, or let the
controller fill `LastResult` before the event), wiring in `MissionController` and the scene/HUD prefab builder that
places the controller.

**Costs.** ~1–1.5 days. Touches #53's `Finish` signature and its tests (low risk, small API). Per-step cost is a
few vector ops. Two classes to keep in sync, but each is small and single-purpose.

**Enables.** Deterministic, unit-testable math; stats and outcome provably from the same samples; optional metrics
can be added one at a time in the recorder without touching the math; #56 gets everything from `MissionFinished`.

**Indicator.** ✅

---

### Option B: Extend `MissionEvaluator` into the stats collector

**Approach.** Grow `MissionEvaluator` to also accumulate driven distance, max/average speed, start position and a
trajectory buffer, since it already sees every sample and computes speed. The controller copies these into the
result in `FinishMission`. Collisions and stack counters are fed into the evaluator through extra methods, or kept in
the controller as plain counters.

**Requires.** More fields/tests on `MissionEvaluator`, new fields on `MissionResult`, collision/ROS subscriptions in
`MissionController` itself.

**Costs.** Fastest (~0.5–1 day) and no new component. But it mixes "decide outcome" with "measure performance",
bloats a class with careful, already-tested semantics, and pushes ROS subscriptions into an already 530-line
controller. Every optional metric widens both further.

**Enables.** Single sample path, no duplicate speed math. Little else; future metrics keep landing in the two biggest
mission classes.

**Indicator.** ⚠️ (fine if only the MVP is ever done)

---

### Option C: Fully independent `MissionStatsRecorder` that listens to the controller

**Approach.** A standalone MonoBehaviour subscribes to `MissionController.StateChanged`, starts sampling the robot's
ground-truth pose in its own `FixedUpdate` when the state becomes `Running`, and on `MissionFinished` builds its own
`MissionStatsResult` (or mutates the passed `MissionResult` in its handler). No change to `MissionController` or the
state machine beyond what exists. #56 reads both the result and the recorder.

**Requires.** One new component (+ pure math class for tests), possibly a separate result type, script execution
order to align its samples with the controller's.

**Costs.** ~1 day. Zero touch to #53 code, but: its samples are not guaranteed to be the same step as the
evaluator's (execution order, first/last sample on abort), mutating the result inside another handler depends on
subscription order relative to #56, and a second result object complicates #56 and JSONL. Contradicts the issue's
"enabled by the mission controller" contract.

**Enables.** Recorder can be dropped into any scene, even without missions (e.g. manual keyboard drives in
DriveTest).

**Indicator.** ⚠️

---

### Option D: Compute the stats on the ROS side from recorded topics

**Approach.** Record `/ground_truth/odom`, `/sim/collisions`, `/grid_step/state` and `/pose` (rosbag or a sim-only
node in `docker/`), then compute statistics in Python after the run.

**Requires.** A new node or script in this repo's ROS layer, bag storage, a way to get the result back into the
Unity summary (another topic not in the README table).

**Costs.** Most moving parts; the in-sim summary (#56) can't show it without a new topic/contract; outcome lives in
Unity anyway; wall-clock duration and Unity-side collisions are awkward to reconstruct. Nondeterministic timing over
the bridge.

**Enables.** Offline analysis with standard tools, comparing against the real robot's bags.

**Indicator.** ❌ (for this issue; a possible later analysis tool)

---

## Considered and rejected

- **Derive stats from the stack's `/odom`** instead of ground truth — measures the stack's estimate, not what
  happened; the issue requires ground truth.
- **Use `ArticulationBody.velocity` for speed** — the evaluator deliberately uses position deltas; two speed sources
  would disagree.
- **Write JSONL from the pure class** — file I/O would break the asmdef's purity and make tests touch disk; keep I/O
  in the component.

## Recommendation

Option A. The single most important reason: the stats are computed from exactly the samples that decided the outcome
and are already inside the `MissionResult` when `MissionFinished` fires, so #56 and the JSONL log get one complete,
deterministic, unit-tested record, while event-driven extras stay in a small recorder instead of the controller.

## Open questions

1. **Scope for 04.dec.:** MVP only, or which optional items too? Suggestion: MVP + trajectory (needed by #56) + JSONL
   + stack counters; cyclist distance and localization error if time allows.
2. **Collision counting:** count every `CollisionReported` (per link, per enter), or debounce to one per obstacle
   (same `other_object` within e.g. 0.5 s sim time)?
3. **`Finish` API change:** OK to change `MissionStateMachine.Finish` (or add an overload taking a prepared result)
   and its tests from #53?
4. **Average speed:** driven distance / sim duration (includes halts of the grid-step loop), or mean over moving
   samples only? Probably the former, with max speed per step.
5. **Path efficiency when not reached:** straight spawn → goal over driven distance regardless of outcome, or only
   for `Reached` (otherwise null/NaN, which `JsonUtility` can't express)?
6. **Trajectory resolution:** decimate by distance (e.g. every 0.1 m) or time (e.g. 2 Hz)? Affects JSON line size.
7. **Localization error alignment:** compare each `/pose` against the ground truth at its header stamp (needs a short
   history buffer) or against the latest ground truth on arrival (simpler, includes latency)?

## Decision

Chosen: Option A — 2026-12-07 — the suggestions in the open questions are accepted as defaults; research settles the
rest (collision debounce, average-speed definition, efficiency when not reached, trajectory resolution, localization
alignment).
