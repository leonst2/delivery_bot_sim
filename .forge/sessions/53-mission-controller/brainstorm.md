# Brainstorm — 53-mission-controller

> Divergent options. No commitments. No code.

## Topic

A `MissionController` that owns the mission flow in `CitySim` (states `Setup` → `Running` → `Finished`): reset to a spawn,
optionally load a scenario, publish the goal on `/goal_pose`, then decide from ground truth whether the goal was reached
(within `goalTolerance` and at rest), the mission timed out, or it was aborted (`Abort()` / `Esc`). The UI panels of #54,
#56 and #57 only talk to this component (`StartMission`, `Abort`, events `StateChanged`, `MissionFinished(MissionResult)`).

## Context

- Issue: [leonst2/delivery_bot_sim#53](https://github.com/leonst2/delivery_bot_sim/issues/53). Consumers: #54 (setup
  overlay), #55 (stats recorder), #56 (result panel), #57 (markers).
- Existing building blocks: `SimControl.ResetAsync(position, rotation, seed)` (completes once the robot is at rest),
  `SimControl.LoadScenario(name, seed, out message)`, `SimLocations.Current` (spawn/goal points with Unity and map pose, #52),
  `MinimapPanel` registers and builds the `/goal_pose` `PoseStamped` itself (`MinimapPanel.cs` `PublishGoal`, #18),
  determinism after reset (#27, `SimRandom`, Check Determinism).
- Command sources: `DeliveryBotKeyboardDrive` and `DriveCommandSubscriber` (`/drive_cmd`); both only call
  `SetCommand` while their input is fresh.
- The executive in delivery_bot_core is still a stub. There is no topic-level cancel for the stack (cancel only exists in
  the `NavigateToGoal` action, which Unity doesn't use). So Unity can't tell the stack to stop; it can only stop obeying it.
- Goal detection is evaluation, not navigation, so it may live in Unity (issue note). `/ground_truth/odom` is
  evaluation-only and the stack must not use it; the controller reads the robot's true pose directly.

## Options

### Option A: Plain C# mission core + thin MonoBehaviour, shared goal publisher, drive gate

**Approach.** The state machine, goal-reached check (distance ≤ `goalTolerance` and speed below a rest threshold for a
rest time) and timeout (sim seconds since entering `Running`) live in plain C# classes in their own asmdef, fed with
ground-truth samples each `FixedUpdate`. A thin `MissionController` MonoBehaviour in `CitySim` wires them to
`SimControl`, `SimLocations`, the keyboard (`Esc`) and ROS. Building and sending `/goal_pose` moves out of `MinimapPanel`
into a small shared `GoalPublisher` component that both the minimap and the controller use (one registration). Halting
on abort: `/drive_cmd` is only passed to the robot while the mission is `Running` (a gate on `DriveCommandSubscriber`),
plus one `SetCommand(0, 0)`, so the robot stops even if the stack keeps sending. The keyboard stays usable while
`Running` (demo fallback without ROS).

**Requires.** New asmdef + EditMode tests for the core; `MissionController`, `GoalPublisher`, `MissionResult`; a gate
hook in `DriveCommandSubscriber`; `MinimapPanel` refactored to use `GoalPublisher`; a `Mission` object in
`CitySim.unity`. No topic or contract changes.

**Costs.** Medium: touches two existing components (minimap, drive subscriber) besides the new code. Small risk of
regressing minimap click-to-goal; covered by a manual check.

**Enables.** #54–#57 bind to one stable API; #55 can reuse the ground-truth sampling; the core logic is testable without
Play mode; a later executive goal status can be shown next to the Unity verdict.

**Indicator.** ✅

---

### Option B: Single MonoBehaviour, everything inline

**Approach.** One `MissionController` MonoBehaviour does all of it: its own `/goal_pose` registration and message
building, state machine and checks in `FixedUpdate`, abort sets `SetCommand(0, 0)` only.

**Requires.** One new script plus the scene object. No changes to existing components.

**Costs.** Fastest to write, but: a second registration on `/goal_pose` duplicates the minimap's message code (issue asks
to share it); no EditMode tests for the checks; abort doesn't hold the robot, since the next `/drive_cmd` from the stack
moves it again.

**Enables.** A quick demo; everything has to be pulled apart later for tests and the shared publisher.

**Indicator.** ⚠️

---

### Option C: Mission state from the stack

**Approach.** Unity only forwards spawn/goal; the executive's mission manager (delivery_bot_core#21/#22) reports
reached/failed on `/grid_step/state`, and the controller mirrors it. Timeout and abort are handled by the stack.

**Requires.** The real executive with goal status and a cancel interface, plus a cancel path reachable from Unity (topic
or service) — a contract change in the README table and in delivery_bot_core.

**Costs.** Blocked: the executive is a stub. Contradicts the acceptance criterion "measured from ground truth,
independent of what the stack believes" and the keyboard demo fallback without ROS.

**Enables.** Single source of truth for navigation state; still useful later as a *second* status shown next to the
Unity verdict.

**Indicator.** ❌

## Considered and rejected

- A separate command arbiter component that owns the drive exclusively — cleaner in theory, but rewires both command
  sources and the setup window's `ConfigureRobot`; a gate on `DriveCommandSubscriber` is enough.
- Disabling the `DriveCommandSubscriber` component on abort — `enabled = false` also stops its stop-timing and freshness
  bookkeeping and is easy to forget to re-enable; an explicit gate is clearer.
- Using `/ground_truth/odom` messages for the check — the controller runs in Unity and can read the true pose directly;
  going through ROS would break the no-ROS fallback.
- A temporary start hotkey for testing — #54 brings the real UI; testing goes through a context menu or `Unity_RunCommand`.

## Recommendation

Option A. It is the only option that meets every acceptance criterion (ground-truth verdict, hold on abort, no-ROS
fallback, shared goal publisher) while giving #54–#57 a stable, testable API, and it changes no contract.

## Open questions

All answered by the user on 2026-12-05 (see Decision). For research: how exactly the gate is wired into
`DriveCommandSubscriber` (field vs. delegate), how `Esc` coexists with existing key bindings (minimap uses `M`/`N`), and
whether the deterministic replay (#27) needs the goal published at a fixed phase after reset.

## Decision

Chosen: Option A — 2026-12-05 — with these decisions:

1. **Abort/halt:** `/drive_cmd` only reaches the robot while `Running`; abort sends one `SetCommand(0, 0)`. The stack is
   not cancelled (no interface yet).
2. **Shared goal publisher:** extract a `GoalPublisher` component used by `MinimapPanel` and `MissionController`.
3. **Minimap click while `Running`:** changes only the stack's goal; the mission keeps checking its own goal.
4. **At rest:** ground-truth speed below ~0.05 m/s for ~0.5 s (both Inspector-tunable), together with distance ≤
   `goalTolerance` (0.5 m).
5. **Timeout:** sim seconds, starting when the state switches to `Running` (after the reset has settled and the goal was
   sent); default 300 s.
6. **Structure/tests:** pure logic in its own asmdef with EditMode tests; thin `MissionController` MonoBehaviour as an
   object in `CitySim.unity` (not in `DriveTest`); no temporary start hotkey (testing via context menu /
   `Unity_RunCommand` until #54).
