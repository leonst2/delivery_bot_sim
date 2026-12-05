# Status — 53-mission-controller

- **Base branch**: main
- **Session branch**: `forge/53-mission-controller`

## Log

started: 2026-12-05T15:58:00Z, mode: B, base: main
T1 done: 480b954 (reviewed: approved; nits: unused `using System;` in MissionEvaluator.cs, StepsUntilGrid scans 100000 steps before returning -1, so call it once and not every FixedUpdate)
T2 done: 5001d14 (Mission tests: 36 cases, all passed; full EditMode run 79/79; reviewed: approved)
T3 done: 29d007b (reviewed: approved, static read; Unity compile NOT yet verified: Editor stuck in 'compiling' while unfocused, recheck with T4)
T3 compile verified 2026-12-05T16:23Z: 0 errors, 0 warnings, EditMode 79/79
T4 done: 2cb1ca5 (26 tests; EditMode 105/105; reviewed: approved)
T5 done: a8ea194 (EditMode 105/105; reviewed: approved)
T7 done: a306568 (EditMode 105/105; reviewed: approved)
T6 done: 2cf3d27 (EditMode 105/105; reviewed: approved; also shows goals from other sources, e.g. mission)
T8 done: 5d2af12 + 02843fa (review round 1: CHANGES_REQUESTED, OnDisable and destroyed SimControl guards plus publish try/catch and reset timeout; round 2: approved; EditMode 105/105)
T9 done: 4e361e6 (EditMode 105/105; reviewed: approved)
T10 done: 38eab19 + a03c3dd (review round 1: CHANGES_REQUESTED, start-to-Running count included the click-phase-dependent grid wait; now compares from the grid-aligned reset, `[DefaultExecutionOrder(1000)]`; round 2: approved; EditMode 105/105)
T11 done: e380a8f (Mission object via Unity CLI; includes `robotViewportX: 0.385` on FollowCamera, approved by the user; EditMode 105/105; reviewed: approved)
T12 done: ac104fc + 9c65723 (review round 1: CHANGES_REQUESTED, quick start/minimap pointer and restart-check wording; round 2: approved)
T13 done: aa73ba7 (SensorGrid waits for the step a 10 Hz sensor tick starts, like SensorCaptureClock; wait 0..5 with the real 0.0199999921 s step; EditMode 109/109; reviewed: approved)
T14 done: ba3a9f1 (Running/Finished log lines; context entries Start test mission from Finished, Restart mission, Return to setup, Abort mission; EditMode 109/109; reviewed: approved)
T15 done: 8ff6978 (README: context entries and console lines; reviewed: approved)
forge-diff (final): every changed file is declared in plan.md, every planned file changed; no Co-Authored-By trailers
forge-diff: every changed file is declared in plan.md, every planned file changed; no Co-Authored-By trailers

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

From the reviewers (plan.md's own manual checks are listed there and run after T11):

- [x] T5/T6 – CitySim, Docker stack up – click a minimap goal – one `[GoalPublisher] Published /goal_pose (minimap)` log; `ros2 topic echo /goal_pose` shows frame `map`, z 0, expected yaw
- [x] T5 – CitySim, endpoint stopped – click a goal – "ROS not connected, not published" log, no exception; start the endpoint, click again – goal arrives
- [x] T5 – enter Play twice in a row (minimap and/or controller) – exactly one `GoalPublisher` object, no duplicate goal logs
- [x] T7 – CitySim/DriveTest, stack driving via `/drive_cmd` – set `AcceptCommands = false` – robot stops, keyboard works, `/drive_cmd` no longer moves it
- [x] T6 – CitySim, stack up – minimap click – marker set, caption "goal (x, y) from minimap", one publish log, one message on `/goal_pose`; restore-after-goal works; marker cleared on DONE/FAILED; CLI goal shows "from executive"; ROS stopped – "ROS offline (log only)", marker still set
- [x] T8 – CitySim, Play – context-menu start – Setup/IsStarting briefly, then Running with gate open, one `[GoalPublisher] ... (mission)` log, mission goal on the minimap "from mission"; with endpoint stopped also reaches Running
- [x] T8 – unknown scenario/goal id – `[Mission] Start failed` warning, `LastError` set, `IsStarting` false, gate closed
- [x] T8 – disable/re-enable `MissionController` during the start – "controller disabled", `IsStarting` false, gate closed, a new start is accepted
- [x] T8 – disable `SimControl` before the reset completes – "reset did not complete" after ~8 s sim time, no stuck `IsStarting`
- [x] T9 – CitySim, ROS down – context-menu start, drive to the goal with the keyboard and stop – Finished/Reached after ~0.5 s at rest within 0.5 m; keyboard works again afterwards
- [x] T9 – Esc while Running – back in Setup with an Aborted result, robot stopped, gate closed (`/drive_cmd` does nothing)
- [x] T9 – Esc during the start sequence (~0.2 s after start) – "Start failed: aborted", state Setup
- [x] T9 – short `timeout` (e.g. 10 s), don't move – TimedOut, SimDuration at or just above 10 s
- [x] T9 – stack running, minimap click during a mission – stack goal changes, mission goal and DistanceToGoal stay
- [x] T10 – CitySim, Play, no stack, Unity focused – "Run restart determinism check" from the context menu at least 5 times at different moments – `PASS: 250 steps identical bit for bit ...` with identical grid-aligned step counts each time; again in the same Play session – PASS
- [x] T10 – with the stack publishing `/drive_cmd` – warning "/drive_cmd is being published" (result may FAIL; the check is documented as no-stack)
- [x] T12 – CitySim, stack up – "Start test mission" – Running, then Finished/Reached; the robot drives only during the mission
- [x] T7 – reopen the gate – no jump to an old command; moves only after a fresh `/drive_cmd`

### Block A results (2026-12-05, CitySim, Play mode via Unity CLI `eval`/`menu`, no ROS endpoint)

- [x] A1 – "Start test mission" (Spawn_West → Goal_Bakery, seed 42): robot at the spawn (0.1 m above it after the drop), `empty_street` loaded, `[GoalPublisher] ROS not connected, not published: /goal_pose (mission) goal #1: map (7.00, -18.00)`, state `Running`, gate open, minimap caption "goal (7.0, -18.0) from mission · ROS offline (log only)"
- [x] `Abort()` while Running: result Aborted (37.74 s, 64.48 m to goal), `MissionFinished` exactly once, state `Setup`
- [x] A2 – unknown scenario: `[Mission] Start failed: scenario load failed: unknown scenario 'no_such_scenario'; known: ...`, state `Setup`, `IsStarting` false, gate closed, never `Running`
- [x] A3 – `timeout` 10 s, robot not moved: TimedOut, SimDuration 10.020 s, scenario empty_street, seed 42
- [x] A6 – `Restart()` from Finished: same request (Spawn_West → Goal_Bakery, empty_street, 42), robot back at the spawn, `Running`; `ReturnToSetup()` from Finished: `Setup`, last result still readable
- [x] A4 – restart determinism check, 3 runs at different moments: PASS each time, "250 steps identical bit for bit, 48 steps from the grid-aligned reset to Running in both runs" (grid waits 4/1, 0/1, 3/1)
- [x] A5 – Tools > Delivery Bot > Check Determinism: PASS (max deviation 0.0000 mm / 0.0000°)
- Console: no exceptions; only the expected "ROS Connection to 127.0.0.1:10000 failed" and Unity CLI pipeline noise. Working tree clean after leaving Play mode.

### Block B results (user, keyboard)

- [x] B1 – drove to Goal_Bakery and stopped: Reached after 99.8 s, 0.18 m from the goal (read via CLI; no console line, see T14)
- [x] B2 – drove a bit, Esc: Aborted after 18.2 s, back in Setup, robot stopped (no console line, see T14)
- [x] B3 – Esc right after the start: "[Mission] Start failed: aborted"
- Found: after ~200 s of Play mode every start fails with "fixed time step never hits the 10 Hz sensor grid" (fixed timestep 0.0199999921 s drifts off the grid) → T13. No feedback on finish and no way back to Setup from the Inspector → T14.

### Block C results (2026-12-05, CitySim, ROS-TCP-Endpoint in Docker, test publisher on `/drive_cmd`)

Setup: the image predates the current core pin (full workspace build fails: `delivery_bot_side_vision` needs OpenCV), so the
endpoint ran alone with the existing build (`SKIP_BUILD=1`, `stack:=false`). On this Windows host `network_mode: host`
does not expose port 10000; `docker/compose.ports.yaml` (published port) works. Commands came from
`ros2 topic pub -r 10 /drive_cmd ... '{speed: 1.0}'` in the container.

- [x] C1 – Setup, `/drive_cmd` at 1 m/s for 7 s: robot did not move, gate closed, `CommandsFresh` false. Running: gate open, `CommandsFresh` true, robot drove at 1.00 m/s (4.5 m in 4.6 s)
- [x] C2 – `Abort()` while `/drive_cmd` kept arriving: robot stopped (≈1.3 m braking) and stayed at the same pose for 5.7 s, gate closed, state Setup, result Aborted
- [x] C3 – mission goal on `/goal_pose`: frame `map`, (7.0, -18.0, 0), identity orientation; minimap click: exactly one message, frame `map`, z 0, heading towards the click; a click while Running leaves the mission goal unchanged (DistanceToGoal 64.48 m before and after)
- [x] C4 – endpoint stopped: click logs "ROS not connected, not published", no exception; endpoint started again: reconnect, the next click arrives on `/goal_pose`
- Console: only the expected ROS connection errors while the endpoint was down; no exceptions. Working tree clean after leaving Play mode.
- Note on T12's check: with only the endpoint (the executive is a stub) the robot drove during the mission from the test publisher and stood still outside it; "Reached" itself was shown with the keyboard in B1.

### Checks after T13/T14 (2026-12-05, CitySim, Play mode via Unity CLI, endpoint in Docker)

- [x] Play twice in a row: exactly one `GoalPublisher` object each time
- [x] `[Mission] Running: Spawn_West → Goal_Bakery, scenario empty_street, seed 42, goal map (7.00, -18.00), timeout 300 s` once per mission; `[Mission] Finished: Aborted in 7.0 s sim time, 64.48 m from Goal_Bakery (...); returning to Setup` and `Finished: TimedOut in 5.0 s ...`
- [x] "Start test mission" from Finished returns to Setup and starts; while Running it warns "A mission is running; use Esc or Abort mission first."; "Restart mission"/"Return to setup" in Setup and "Abort mission" in Finished warn with the state
- [x] `MissionController` disabled in the same step as the start: "Start failed: controller disabled", Setup, gate closed; re-enabled, a new start is accepted. Disabled/re-enabled while Running: gate closes and reopens
- [x] `SimControl` disabled during the start: "Start failed: reset did not complete" after ~8 s, `IsStarting` false; re-enabled, a new start works
- [x] T13: start at t = 282 s Play time reaches Running (before T13 every start failed after ~200 s); restart check at t = 295 s: PASS, 250 steps bit-identical (grid wait 4/0)
- [x] Restart check while `/drive_cmd` is published: FAIL (trajectories differ at step 4), as documented. The "/drive_cmd is being published" warning did NOT appear: it checks `CommandsFresh`, which is false while the gate is closed in Setup (see Drive-by)


## Drive-by observations

- T3: `Abort()` ends in `Finished` (Aborted) and raises `MissionFinished`; T9 calls `ReturnToSetup()` right after. #56 should ignore Aborted results (no result panel for aborts). `MissionFinished` fires while `State` is still `Running`: T9 handlers must not call `Abort`/`Finish` from it.
- T5: `GoalPublisher.GoalPublished` is a static event: subscribers (T6, #57) must unsubscribe in `OnDestroy`/`OnDisable`; don't call `GoalPublisher.Instance` during teardown (it would create a new object).
- T7: `DriveCommandSubscriber.CommandsFresh` now means "ROS commands are being applied" (false while the gate is closed); nothing else reads it.
- T6: `MinimapPanel.goalTopic` is kept (serialized in `MinimapPanel.prefab`) but unused; `using System;` in MinimapPanel.cs is now unused.
- T8 → T9: re-enabling `MissionController` while Running leaves the gate closed; T9 should add `OnEnable` → re-apply the gate. Consider a re-entrancy guard for `MissionFinished` handlers. (Done in T9: `m_Finishing` guard with try/finally.)
- T3/T9 follow-up (not in scope): `MissionStateMachine.Finish` raises `MissionFinished` before switching to `Finished`; a throwing handler would leave the state `Running` and re-finish every step. Synchronous `Restart`/`ReturnToSetup` inside a finish handler are ignored (UI buttons unaffected). Could be hardened when #56 wires the result panel.
- T10: `MissionRestartCheck`'s "/drive_cmd is being published" warning never fires: it checks `DriveCommandSubscriber.CommandsFresh`, which is false while the gate is closed (Setup). Detecting incoming commands needs a separate "last received" signal on the subscriber; the README already says to run the check without a `/drive_cmd` publisher.
- T10: a mission still in its start sequence can't be cancelled through the controller API (`Abort` only works while Running; Esc does cancel a start). The restart check relies on the controller's own 400-step reset timeout in that case.

## Completion

- Tasks completed: 15 of 15 (T1–T12 planned, T13–T15 added from the manual checks with the user's approval)
- Files touched (excluding .meta and .forge): 18 — `Assets/DeliveryBot/Scripts/Mission/*` (asmdef, MissionEvaluator, SensorGrid,
  MissionState, MissionStateMachine, MissionResult), `Tests/Editor/Mission/*` (asmdef, 3 test files), `GoalPublisher.cs`,
  `MissionController.cs`, `MissionRestartCheck.cs`, `MinimapPanel.cs`, `DriveCommandSubscriber.cs`, `Scenes/CitySim.unity`,
  `README.md`, `CLAUDE.md`
- Commits on the branch: 33 (18 code/docs commits, the rest FORGE bookkeeping)
- Checks: EditMode 109/109; Play-mode blocks A, B (user), C and the post-T13/T14 checks all passed; Check Determinism PASS
- Follow-ups outside #53: fixed timestep stored as 2822399/141120000 (ProjectSettings, own issue); Docker image predates the
  core pin (OpenCV for `delivery_bot_side_vision`, rebuild); `network_mode: host` not usable on this Windows host
  (`compose.ports.yaml` works, CLAUDE.md mentions macOS only); the restart check's `/drive_cmd` warning never fires (needs a
  "last received" signal on `DriveCommandSubscriber`)
- PR: not opened yet
