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

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

From the reviewers (plan.md's own manual checks are listed there and run after T11):

- [ ] T5/T6 – CitySim, Docker stack up – click a minimap goal – one `[GoalPublisher] Published /goal_pose (minimap)` log; `ros2 topic echo /goal_pose` shows frame `map`, z 0, expected yaw
- [ ] T5 – CitySim, endpoint stopped – click a goal – "ROS not connected, not published" log, no exception; start the endpoint, click again – goal arrives
- [ ] T5 – enter Play twice in a row (minimap and/or controller) – exactly one `GoalPublisher` object, no duplicate goal logs
- [ ] T7 – CitySim/DriveTest, stack driving via `/drive_cmd` – set `AcceptCommands = false` – robot stops, keyboard works, `/drive_cmd` no longer moves it
- [ ] T7 – reopen the gate – no jump to an old command; moves only after a fresh `/drive_cmd`

## Drive-by observations

- T3: `Abort()` ends in `Finished` (Aborted) and raises `MissionFinished`; T9 calls `ReturnToSetup()` right after. #56 should ignore Aborted results (no result panel for aborts). `MissionFinished` fires while `State` is still `Running`: T9 handlers must not call `Abort`/`Finish` from it.
- T5: `GoalPublisher.GoalPublished` is a static event: subscribers (T6, #57) must unsubscribe in `OnDestroy`/`OnDisable`; don't call `GoalPublisher.Instance` during teardown (it would create a new object).
- T7: `DriveCommandSubscriber.CommandsFresh` now means "ROS commands are being applied" (false while the gate is closed); nothing else reads it.

## Completion
