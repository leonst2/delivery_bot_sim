# Review: <title>

## Round <n> – <YYYY-MM-DD>

**Verdict:** PASS / CHANGES REQUESTED

Reviewed state: `<git rev-parse --short HEAD>` + working tree (short `git status`)

### Acceptance criteria

| AC | Met | Evidence (checked yourself) |
| --- | --- | --- |
| AC1 | yes / no / not verified | |

### Run by the reviewer

| Check | Command / tool | Result |
| --- | --- | --- |

### Architecture rules

- [ ] Unity only simulates (no planning/perception/grid-step logic in C#)
- [ ] Nothing changed in `ros2_ws/src/delivery_bot_core`
- [ ] Topics/types match the README table
- [ ] Frames via `To<FLU>()` / `From<FLU>()`, `use_sim_time`
- [ ] Setup window instead of hand edits to the prefab
- [ ] Command sources don't fight over the drive
- [ ] Moving objects on the `Dynamic` layer
- [ ] No hand-edited `RosMessages/`, no ML-Agents types

### Findings

| # | Severity | File:line | Problem | Suggested fix |
| - | -------- | --------- | ------- | ------------- |
| F1 | blocker / major / minor | | | |

### Not verified

- …
