# Plan — 53-mission-controller

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

A `MissionController` in `CitySim` owns the mission flow `Setup` -> `Running` -> `Finished`. `StartMission` resets the robot to a spawn
(aligned to the 10 Hz sensor grid), loads the scenario (none = `empty_street`) on a fixed physics step, publishes the goal on `/goal_pose`
and then judges from ground truth: goal reached (within `goalTolerance` and at rest, rest detected from the pose change per physics step),
timeout (sim seconds) or abort (`Abort()` / `Esc`). `Restart()` and `ReturnToSetup()` are part of the API now; `MissionFinished` carries a
minimal `MissionResult`. The state machine, goal check, timeout and grid scheduling are plain C# in their own asmdef with EditMode tests.
A shared `GoalPublisher` is extracted from `MinimapPanel`, and `DriveCommandSubscriber` gets a gate so `/drive_cmd` only reaches the
robot while `Running`. No topic or contract changes.

## Tasks

### T1: Add the mission evaluation core (goal reached, rest, timeout, grid step)

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/DeliveryBot.Mission.asmdef`, `Assets/DeliveryBot/Scripts/Mission/MissionEvaluator.cs`, `Assets/DeliveryBot/Scripts/Mission/SensorGrid.cs`
- **Creates directory**: true

A new asmdef `DeliveryBot.Mission` (autoReferenced, no Unity-engine-dependent logic beyond plain value types). `MissionEvaluator` is fed one
ground-truth sample per physics step (sim time, planar position) and decides reached / timed out / still running. Reached means distance
to the goal <= `goalTolerance` (0.5 m) and the pose change per step has stayed below the rest speed (~0.05 m/s) for the rest time (~0.5 s);
speed comes from the pose change per step, not from `ForwardSpeed`. The timeout counts sim seconds from the first sample after entering
`Running` (default 300 s). `SensorGrid` holds the pure "is this fixed time on the 10 Hz grid / how many steps until the next grid
point" logic that `SimDeterminismProbe` currently does inline. Why first: everything else builds on these types, and they are testable
without Play mode.

### T2: Test the mission evaluation core

- **Status**: done
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/DeliveryBot.Mission.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/Mission/MissionEvaluatorTests.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/SensorGridTests.cs`
- **Creates directory**: true

Test asmdef mirroring the existing per-topic pattern. Cases: goal reached only when near and at rest (passing through the goal at speed
does not count; resting outside the tolerance does not count), rest timer restarts when the robot moves again, timeout fires at the
configured sim duration and not before, timeout clock starts at the first sample, tolerance and rest thresholds are honoured at their
edges, and `SensorGrid` on exact grid points, just before and just after, with the 50 Hz step.

### T3: Add the mission state machine and MissionResult

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionState.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionStateMachine.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs`

Pure types: `MissionState` (`Setup`, `Running`, `Finished`), outcome (`Reached`, `TimedOut`, `Aborted`), a minimal `MissionResult` (outcome, spawn id, goal id, scenario, seed, sim duration, final distance to goal; #55 extends it) and
a `MissionStateMachine` that validates transitions (start only from `Setup`, abort only while `Running`, `ReturnToSetup` only from
`Finished`, restart from `Finished`), raises `StateChanged` and `MissionFinished`, and builds the result. The state machine holds the
mission request (spawn, goal, scenario, seed) so `Restart()` can replay it unchanged. A failed start (reset failed, unknown scenario)
stays in or returns to `Setup` without `MissionFinished` and exposes the reason as `LastError` (cleared on the next start), so #54 can
show it. Its design keeps the clock and the evaluator
outside, so the MonoBehaviour only feeds it samples.

### T4: Test the state machine

- **Status**: done
- **Category**: test
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStateMachineTests.cs`

Covers legal and illegal transitions, event order and payload (`StateChanged` for each transition, `MissionFinished` exactly once with
the right outcome, ids, seed, duration and final distance), abort from `Running`, restart replaying the same request, `ReturnToSetup`
returning to `Setup` while the last request and result stay readable (for #54/#56), and a failed start ending in `Setup` with `LastError` set and no `MissionFinished`.

### T5: Add the shared GoalPublisher

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/GoalPublisher.cs`

A MonoBehaviour that owns the single `/goal_pose` registration and builds the `PoseStamped` (stamp from `Time.fixedTimeAsDouble`, frame
`map`, orientation via `MinimapGeometry.QuaternionFromYaw`), moved from `MinimapPanel.PublishGoal`. It publishes only while
`RosBridgeStatus.IsConnected`; otherwise it logs the goal (no-ROS fallback) and reports that nothing was published. It exposes a static
accessor that finds or lazily creates the one instance, so neither the minimap prefab nor the HUD prefab needs editing. Registration
happens on first use, once.

### T6: Refactor MinimapPanel to use GoalPublisher

- **Status**: done
- **Category**: refactor
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

Replace the panel's own registration and message code with calls to `GoalPublisher`. The minimap's own goal marker, `m_GoalSource`
handling, executive-goal display, restore-after-goal and the "not connected" log text keep their behaviour. Behaviour must be identical
for the user; verified manually (click-to-goal).

### T7: Add a command gate to DriveCommandSubscriber

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/DriveCommandSubscriber.cs`

A script-level gate (a public property, default open so nothing changes without a controller; the prefab is protected and not edited).
While closed, fresh `/drive_cmd` messages are not passed to `SetCommand`. Closing the gate while commands were being applied produces
exactly one `SetCommand(0, 0)`, following the "command sources must not fight" rule; opening it resumes normal freshness handling.
Consumers set it at runtime.

### T8: Add MissionController start flow and state wiring

- **Status**: done
- **Category**: implementation
- **Depends on**: T3, T5, T7
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

The thin MonoBehaviour around `MissionStateMachine`. Inspector: `goalTolerance` (0.5), `timeout` (300 s), rest speed/time, default
scenario. API: `StartMission(spawn, goal, scenario, seed)`, `Abort()`, `Restart()`, `ReturnToSetup()`, a `State` property, events
`StateChanged` and `MissionFinished(MissionResult)`. Start sequence, all on fixed steps in `FixedUpdate`: wait for the next 10 Hz grid
point (`SensorGrid`), `SimControl.ResetAsync(spawn pose, seed)`, then `LoadScenario` (a null or "none" scenario loads `empty_street`) on
a fixed step after the reset, then publish the goal through `GoalPublisher`, then enter `Running` and open the drive gate. A failed
reset or unknown scenario ends the start in `Setup` with a logged reason and `LastError` (see T3). Locations come from `SimLocations.Current` (read in `Start`, not
`Awake`). Includes a `[ContextMenu]` start entry (first spawn to first goal, empty scenario) as the test entry point instead of a hotkey.

### T9: Add running checks, abort, Esc, restart and ground-truth sampling

- **Status**: done
- **Category**: implementation
- **Depends on**: T8, T4, T2
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

While `Running`, each `FixedUpdate` samples the robot's true pose (`robot.Root.transform`, planar) and sim time into `MissionEvaluator`;
Reached or TimedOut finish the mission with a `MissionResult`. `Abort()` (also bound to `Esc`, read in `Update`, applied on the next fixed
step) closes the `DriveCommandSubscriber` gate, sends one `SetCommand(0, 0)` and finishes as Aborted. The gate is open only in
`Running` and closed in `Setup`/`Finished`; the keyboard stays untouched (#54's job). A minimap click while `Running` only changes the
stack's goal; the mission keeps its own goal. `Restart()` replays the last request (same spawn, goal, scenario, seed) and
`ReturnToSetup()` goes back to `Setup`. Same file as T8, hence sequential.

### T10: Add a scripted restart determinism check

- **Status**: done
- **Category**: implementation
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Scripts/MissionRestartCheck.cs`

A small MonoBehaviour with a `[ContextMenu]` entry that runs two missions with the same request and a fixed scripted command sequence
(no stack, no keyboard), records the base_link trajectory per physics step (reusing the approach of `SimDeterminismProbe`), compares the
two runs bit by bit and logs pass/fail. It proves Unity's own side of the restart is deterministic (grid-aligned reset, scenario load
and goal publish on fixed steps, same seed). The stack's determinism is not part of it.

### T11: Add the Mission object to CitySim

- **Status**: done
- **Category**: chore
- **Depends on**: T10, T6
- **Files**: `Assets/DeliveryBot/Scenes/CitySim.unity`

Through the Unity Editor (MCP): add a root object `Mission` to `CitySim` with `MissionController` and `MissionRestartCheck`, wire the
references that are not found automatically (`SimControl`, robot drive, `DriveCommandSubscriber`) and save the scene. `DriveTest` stays
untouched. Check the console for compile errors afterwards.

### T12: Document the mission controller

- **Status**: done
- **Category**: docs
- **Depends on**: T11
- **Files**: `README.md`, `CLAUDE.md`

README: a mission controller section (states, API, start sequence, goal-reached rule, timeout, abort behaviour incl. the `/drive_cmd`
gate and that the stack is not cancelled, that with the controller in the scene `/drive_cmd` is ignored outside `Running` (a minimap
goal then publishes but the robot only drives during a mission), the context-menu test entry, `empty_street` for "no scenario"), the `Esc` key in the keys
table, and a note on the shared `GoalPublisher`. CLAUDE.md only gets a short rule: a command source's gate and "mission controller owns
`/goal_pose` together with the minimap via `GoalPublisher`", if it fits the existing "Command sources" rule; otherwise it stays unchanged.

### T13: Align the start to the step a sensor tick begins, not an exact grid hit

- **Status**: done
- **Category**: implementation
- **Depends on**: T10
- **Files**: `Assets/DeliveryBot/Scripts/Mission/SensorGrid.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/SensorGridTests.cs`

Found in manual check B (2026-12-05): Unity 6 stores the 0.02 s fixed timestep as the rational 2822399/141120000
(0.0199999921 s), so `Time.fixedTimeAsDouble` drifts off the 10 Hz grid by about 8 ns per step and, after roughly
200 s of Play mode, never lands within the 1e-3 tick tolerance again. `StepsUntilGrid` then returns -1 and every
start fails with "fixed time step never hits the 10 Hz sensor grid". The sensors are not affected: `SensorCaptureClock`
fires on the first step after a tick boundary is crossed. `SensorGrid` gets the same rule (the step on which a new
10 Hz tick begins, with the same epsilon), so the reset lands on the step the sensors capture on, at any Play-mode
time. Tests included: long run times with the real 0.0199999921 s step and with 0.02 s, the 0..4 pattern, steps that
never cross a tick boundary only for dt <= 0. `MissionController` and `MissionRestartCheck` keep their calls.

### T14: Log mission transitions and make the test entries usable from any state

- **Status**: done
- **Category**: implementation
- **Depends on**: T13
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

Found in manual check B: nothing in the console tells that a mission reached its goal or was aborted, and
"Start test mission" is rejected after a finished mission because `ReturnToSetup` has no entry point until #56. Log one
line when the mission enters `Running` and one when it ends (outcome, sim duration, final distance, request). The
"Start test mission" context entry returns to `Setup` first when the mission is `Finished` (`StartMission` itself stays
strict). Add context entries "Restart mission" and "Return to setup". Keeps all existing behaviour otherwise.

### T15: Document the T14 context entries and log lines in the README

- **Status**: pending
- **Category**: docs
- **Depends on**: T14
- **Files**: `README.md`

The "Mission controller" section names only "Start test mission". Add the context entries "Restart mission", "Return
to setup" and "Abort mission", that "Start test mission" also works from `Finished`, and the `[Mission] Running` /
`[Mission] Finished` console lines, so testers know where to look before the result panel (#56) exists.

## Execution batches

| Batch | Tasks      | Strategy   | Notes                                                        |
| ----- | ---------- | ---------- | ------------------------------------------------------------ |
| B1    | T1         | sequential | New asmdef and evaluation core                               |
| B2    | T2, T3     | parallel   | Tests for T1 and state machine; disjoint files               |
| B3    | T4, T5, T7 | parallel   | State machine tests, GoalPublisher, drive gate; disjoint     |
| B4    | T6, T8     | parallel   | Minimap refactor and controller start flow; disjoint         |
| B5    | T9         | sequential | Same file as T8                                              |
| B6    | T10        | sequential | Determinism check uses the finished controller               |
| B7    | T11        | sequential | Scene edit via the Editor                                    |
| B8    | T12        | sequential | Docs                                                         |
| B9    | T13        | sequential | Found in manual checks: grid drift                           |
| B10   | T14        | sequential | Found in manual checks: logging, test entries                |
| B11   | T15        | sequential | README for T14                                               |

## Critical path

T1 -> T3 -> T8 -> T9 -> T10 -> T11 -> T12 (7 tasks); with the follow-ups T10 -> T13 -> T14

## Manual checks

- [x] T11 – CitySim, Play – run the controller's start entry from the context menu – robot is placed at the spawn, `empty_street` loaded, goal published (log without ROS, `/goal_pose` with the stack), state `Running`
- [x] T8 – CitySim, Play – start with an unknown scenario name – the state never reaches `Running` and ends in `Setup`, `LastError` names the scenario, no `MissionFinished`
- [x] T9 – CitySim, Play, mission running – drive to the goal with the keyboard and stop – `MissionFinished` with Reached, state `Finished`, final distance <= 0.5 m
- [x] T9 – CitySim, Play – set a short `timeout`, start, do not move – `MissionFinished` with TimedOut after that many sim seconds
- [x] T9 – CitySim, Play, with the stack or a test publisher on `/drive_cmd` – press `Esc` while running – robot halts and stays halted while `/drive_cmd` keeps arriving; result Aborted, state back in `Setup` (decided in T3/T9)
- [x] T6 – CitySim, Play – click a goal in the minimap (also while a mission runs) – `/goal_pose` is published at the clicked spot; the mission keeps its own goal
- [x] T7 – CitySim, Play, no mission – send `/drive_cmd` – robot ignores it in `Setup`/`Finished`, follows it while `Running`
- [x] T10 – CitySim, Play – run the restart determinism check from the context menu – two runs identical, log says pass
- [x] T10 – Editor – Tools > Delivery Bot > Check Determinism – still passes
- [x] T9 – CitySim, Play – `Restart()` and `ReturnToSetup()` from a finished mission (via `Unity_RunCommand` or Inspector) – same spawn/goal/scenario/seed again; back in `Setup`

## Out of scope

- The project's fixed timestep is stored as 2822399/141120000 (0.0199999921 s) instead of exactly 0.02 s, so `/clock`
  runs at 50.00002 Hz; fixing ProjectSettings is a project-wide change and goes into its own issue.

- Setup overlay, result panel, stats recorder, goal/spawn markers (#54, #55, #56, #57).
- Blocking keyboard input while an overlay is open (#54); the keyboard stays usable in all states.
- Cancelling the stack's goal (no interface exists; cancel is only in the `NavigateToGoal` action) and the stack's own determinism.
- Showing the executive's status next to the Unity verdict, and having the minimap hide its goal marker on mission end (#57).
- `DriveCommandSubscriber` missing from a freshly imported robot in `DeliveryBotSetupWindow` (drive-by observation).
- A temporary start hotkey; `DriveTest.unity` gets no mission object.

## Rollback strategy

Revert the PR. The new asmdef and files are additive; `MinimapPanel` and `DriveCommandSubscriber` changes are small and the gate defaults
to open. Delete the `Mission` object from `CitySim` if only the scene needs undoing.
