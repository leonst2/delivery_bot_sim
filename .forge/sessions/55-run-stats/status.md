# Status — 55-run-stats

- **Base branch**: main
- **Session branch**: `forge/55-run-stats`

## Log

<!-- One line per event, newest last. Examples:
started: 2026-01-01T10:00:00Z, mode: A, base: main
T1 done: <commit-sha> (reviewed: approved)
B1 merged into forge/55-run-stats
-->

started: 2026-12-07T20:05:38Z, mode: B, base: main
T1 done: 78595eb (reviewed: approved; deviation: kept FinalDistanceToGoal instead of adding goal_error_m, it is core's goal_error_m — mention in T11; EditMode tests not run yet)
T2 done: a647f3a (reviewed: approved)
B1 complete on forge/55-run-stats
T3 done: 0cd362d + 8ac712c (reviewed: changes requested once — merge boundary like core, HasSamples doc, history 128, NaN simTime ignored; then approved)
T4 done: f03155d (reviewed: approved; EditMode 195/195 passed; note for T9: create a fresh MissionResult per mission, the prepared instance becomes LastResult)
T5 done: f904022 (reviewed: approved; EditMode 215/215)
B2 complete on forge/55-run-stats
T6 done: 6cdc189 (reviewed: approved; EditMode 265/265, 50 new)
T7 done: f258708 (reviewed: approved; EditMode 275/275)
T8 done: 62742fc + f0f20a8 (reviewed: changes requested once — grid counters armed on the new-goal HALT like core, LogWarning for JSONL I/O; then approved)
B3 complete on forge/55-run-stats
T9 done: 6a06fb6 (reviewed: approved; EditMode pass)
B4 complete on forge/55-run-stats
T11 done: 56d956e + 3e26b6a (reviewed: changes requested once — core key-name exceptions, project layout; then approved)
T10 done: 15702c0 (reviewed: approved; scene diff +19 lines only)
B5 complete on forge/55-run-stats

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

- [~] T10 – CitySim – Start Play with the stack running, run a mission to Reached – Console shows no errors, and one new line appears in `missions.jsonl` with plausible driven distance, efficiency ≤ about 1, speeds, trajectory, and grid-step counters above 0.
- [ ] T10 – CitySim – Run a mission to a timeout, and another one and abort it – Both produce a line with the matching outcome and no NaN or Infinity in the file.
- [x] T10 – CitySim – Drive the robot into a wall on purpose – The merged collision count rises by 1 per sustained contact with an object (not 2 for two links), the raw count is higher or equal, and the max impulse is above 0.
- [ ] T10 – CitySim – Run `MissionRestartCheck` or restart the same mission twice – The sim-time stats (driven distance, max speed, collision count, trajectory) match between the runs. Wall-clock duration may differ.
- [ ] T10 – CitySim – Run with scenario cyclists enabled and pass one closely – The minimum clearance is finite and plausible (small positive when passing, negative on contact). Run without the stack – the grid-step and localization flags are false and nothing throws.
- [ ] T10 – CitySim – Run with `localization:=ground_truth` (the sim default) – The localization error has data and its mean and max are about 0. Run again with `localization:=mcl` – the error is larger and plausible, and the count matches roughly the `/pose` rate times the mission duration.
- [ ] T10 – CitySim – Optional: start core's `metrics_recorder` next to the stack and run one mission – Its `driven_m`, collision count and steps/replans/yields roughly match the `missions.jsonl` line (success may differ because of the 0.25 m vs 0.5 m goal tolerance).
- [ ] T8 – CitySim – Restart the same mission (also after a Reached that ended before the stack's DONE), and abort mid-run then start the same goal – each line's steps/replans/yields are that run's own (start from 0), not the max of both runs; they match the stack's last `/grid_step/state`.
- [x] T8 – CitySim – Play without Docker – nothing throws; a line is written with has_grid_data and has_localization_data false.
- [ ] T8 – CitySim – Make `missions.jsonl` read-only and finish a mission – only a warning, the sim does not pause.
- [ ] T9 – CitySim – Remove (or disable) the recorder on the Mission object and run a mission – missions run and finish exactly as before, no `missions.jsonl` line.
- [ ] T9 – CitySim – Run `MissionRestartCheck` from its context menu – still reports the same determinism result as before.

Results 2026-12-07 (user, CitySim, without the stack because Docker was not running): one Reached mission Spawn_West → Goal_Bakery wrote a valid single line to `%USERPROFILE%/AppData/LocalLow/DefaultCompany/delivery_bot_sim/missions.jsonl` (driven 66.4 m, straight 64.8 m, efficiency 0.98, avg 1.75 m/s, max 2.06 m/s, 240 trajectory points, collisions 1 from 3 raw events, impulse 9.46, no NaN/Infinity, has_grid_data/has_localization_data false). Collision counting confirmed by the user. `[~]` = passed except the stack-dependent part. Stack-dependent checks pending: the local ROS image predates the core pin (OpenCV missing for delivery_bot_side_vision), `docker compose build` needed.

## Drive-by observations

<!-- Things implementers noticed but deliberately did not change -->

- CitySim.unity: after the T4 EditMode run Unity re-serialized the scene (+588 lines of zeroed RectTransform overrides on HUD prefab instances). Not written by any task, left unstaged; the user chose to discard it before T10 (git checkout).
- MissionStatsRecorder.cs:71 comment says "ROSConnection has no Unsubscribe"; it exists but removes all subscribers of a topic, so the m_Recording guard stays right. Comment wording only.
- MissionSetupPanel.DescribeResult labels every non-Reached outcome "timed out" (pre-existing).

## Completion

<!-- Written after all batches succeed: tasks completed, files touched, total commits, PR link -->
