# Brainstorm — 22-brick-flow

> Divergent options. No commitments. No code.

## Topic

Replace the single spawn -> goal mission setup with a brick flow: before the robot starts, the user chains bricks (tasks) left to
right, like the GitHub Actions job graph. Every flow starts with a Start brick set by clicking the start position on the map. The
primary brick is "Go to (map)", which opens the map to pick the target. Bricks in v1: Go to (map pick), Go to (named location), Wait,
Return to start. One failure policy per flow (abort, skip, retry N).

## Context

- Issue: delivery_bot_core#22 "Mission manager: multi-stop delivery routes, goal queue, cancel and abort" (a core card; there is no
  issue 22 in this repo, `gh issue view 22` finds nothing here). The sim side is tracked by this session.
- The core half is implemented and open as leonst2/delivery_bot_core#90 (branch `feat/22-mission-manager`): node `mission_manager` in
  `delivery_bot_executive`, services `/mission/start` (`StartMission`) and `/mission/cancel` (`std_srvs/Trigger`), latched JSON topic
  `/mission/state`. Strict mission format (unknown fields rejected), `yaw` optional, `return_to_start` uses `map -> base_link` at the
  start, a pre-empting `/goal_pose` cancels the mission.
- Today `MissionController` runs exactly one leg: reset at the spawn, load the scenario, publish one goal through `GoalPublisher`,
  decide "reached" from ground truth. #112 added map picking (`ZoneGrid.TrySnap`, `MapLocationId`) to the setup overlay.
- User decisions (coordinator session): executor = core mission manager; bricks v1 as above; per-flow failure policy; the flow editor
  replaces the setup window; brick strip like the GitHub Actions job graph.

## Options

### Option A: Brick strip in the setup overlay, flow executed by the core mission manager

**Approach.** The setup overlay becomes the flow editor: large map on top (start pick first), a horizontal strip of brick cards below
with connector lines, an add palette, failure policy, scenario, seed. Unity builds a pure `MissionFlow`, runs the same fixed-step
start sequence (reset at the start pose, scenario), then sends the flow as inline JSON to `/mission/start` and follows
`/mission/state`. Esc calls `/mission/cancel`. A running strip in the HUD highlights the current brick.

**Requires.** `StartMission` C# messages (pin bump + generator), pure `MissionFlow` and `MissionStateDoc` with EditMode tests, a ROS
service client and state subscriber in Unity, controller flow mode, recorder legs, result legs, a new setup panel and prefabs.

**Costs.** Largest option (about 25 small tasks). Depends on core#90 being merged. Multi-brick flows need ROS (no offline mode).

**Enables.** Same flow format works on the physical robot (core owns execution), YAML missions from core, later bricks (conditions,
loops) without Unity changes to the executor. Navigation logic stays out of Unity.

**Indicator.** ✅

---

### Option B: Same UI, Unity sequences the legs itself

**Approach.** Keep the brick editor, but `MissionController` runs the legs: publish `/goal_pose` per brick via `GoalPublisher`, decide
"reached" from ground truth per leg, own the dwell timer and the failure policy.

**Requires.** Per-leg evaluator, policy logic in C#, no new messages.

**Costs.** Duplicates the mission manager that core#22 asks for, and the physical robot would still need its own copy. A goal that
fails (no path) is only visible through `/grid_step/state`. Breaks the rule that execution logic lives in the shared core.

**Enables.** Works with the old stack and offline, no pin bump.

**Indicator.** ❌

---

### Option C: Waypoint list (dropdown rows) instead of bricks

**Approach.** Setup shows a vertical list of rows (type dropdown, target dropdown, remove button) next to the map, still executed by
the core manager.

**Requires.** Simpler panel, no strip or connector drawing, no HUD strip (a plain text line instead).

**Costs.** Misses the requested brick/graph look and the "click the map to set the target of this brick" interaction is clumsier.

**Enables.** Faster to build, same executor, same model and tests (the model is identical to A).

**Indicator.** ⚠️

---

### Option D: Draw the route on the map only (click sequence, no cards)

**Approach.** Every map click appends a Go-to; wait and return-to-start through a small toolbar.

**Requires.** Map overlay with numbered markers, no card strip.

**Costs.** Wait, named locations and the failure policy have no natural place; reordering is awkward. Not what the user described.

**Enables.** Very fast flow entry for pure go-to routes.

**Indicator.** ⚠️

---

## Considered and rejected

- ROS-side editor (RViz panel or web page): the user asked for the sim's screen, and Unity owns the map picking.
- Unity-side mission files (YAML load in Unity): the core manager already loads named missions; Unity sends inline JSON.
- Behaviour-tree style conditions and loops: not in the v1 brick set, the core format has no such step types.

## Recommendation

Option A. It follows every user decision, keeps execution in the core (shared with the robot), and the pure `MissionFlow` model plus
`MissionStateDoc` parser keep the risky logic testable in EditMode. The UI could be reduced to Option C later without touching the
model if the strip proves too costly.

## Open questions

All answered by the user decisions above. Residual questions for the plan are listed in `research.md`.

## Decision

Chosen: Option A — 2026-12-20 — executor = core manager, bricks v1 = Go to (map), Go to (location), Wait, Return to start; per-flow
failure policy; flow editor replaces the setup window.
