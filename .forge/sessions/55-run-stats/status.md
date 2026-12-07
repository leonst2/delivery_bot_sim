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

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

- [ ] T10 – CitySim – Start Play with the stack running, run a mission to Reached – Console shows no errors, and one new line appears in `missions.jsonl` with plausible driven distance, efficiency ≤ about 1, speeds, trajectory, and grid-step counters above 0.
- [ ] T10 – CitySim – Run a mission to a timeout, and another one and abort it – Both produce a line with the matching outcome and no NaN or Infinity in the file.
- [ ] T10 – CitySim – Drive the robot into a wall on purpose – The merged collision count rises by 1 per sustained contact with an object (not 2 for two links), the raw count is higher or equal, and the max impulse is above 0.
- [ ] T10 – CitySim – Run `MissionRestartCheck` or restart the same mission twice – The sim-time stats (driven distance, max speed, collision count, trajectory) match between the runs. Wall-clock duration may differ.
- [ ] T10 – CitySim – Run with scenario cyclists enabled and pass one closely – The minimum clearance is finite and plausible (small positive when passing, negative on contact). Run without the stack – the grid-step and localization flags are false and nothing throws.
- [ ] T10 – CitySim – Run with `localization:=ground_truth` (the sim default) – The localization error has data and its mean and max are about 0. Run again with `localization:=mcl` – the error is larger and plausible, and the count matches roughly the `/pose` rate times the mission duration.
- [ ] T10 – CitySim – Optional: start core's `metrics_recorder` next to the stack and run one mission – Its `driven_m`, collision count and steps/replans/yields roughly match the `missions.jsonl` line (success may differ because of the 0.25 m vs 0.5 m goal tolerance).

## Drive-by observations

<!-- Things implementers noticed but deliberately did not change -->

## Completion

<!-- Written after all batches succeed: tasks completed, files touched, total commits, PR link -->
