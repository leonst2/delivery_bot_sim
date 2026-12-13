# Status — 101-perf-card

- **Base branch**: main
- **Session branch**: `forge/101-perf-card`

## Log

started: 2026-12-13T21:10:30Z, mode: B, base: main
T1 done: b7bd9b2 (reviewed: approved)
T2 done: 5aae6e1 (reviewed: approved; 24 tests, EditMode 395/395)
T3 done: 2f07603, be9cf0a (reviewed: approved; orchestrator applied the two reviewer nits: zero-delta guard, physics per step via marker call count; Render Thread may read n/a in the Editor)
T4 done: b46cc52 (reviewed: approved; card 240 x 148 expanded, 28 collapsed)
T5 done: d8ac2e9, 964c6a3 (reviewed: changes requested once, comment only: gap wording and clearance numbers; applied by the orchestrator)
T7 done: 4cede6c (reviewed: approved)
T6 done: 5dce90b (reviewed: approved; CitySim reloaded from disk first, unsaved editor changes discarded at the user's request; EditMode 395/395; SimHUD.prefab not byte-idempotent, pre-existing builder churn)

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

- [ ] T6 – CitySim – Play: the card is visible and expanded at start, top of the centre area, left of the camera column.
- [ ] T3 – CitySim – the collapse button and the `F` key collapse the card to the header bar and expand it again; `F` does nothing while the setup overlay or a starting mission blocks the keyboard.
- [ ] T3 – CitySim – values are plausible: FPS close to the Game view stats, main-thread time about 1/FPS or less, physics time well below 20 ms, CPU % between 0 and 100 and moving with load; any missing counter reads "n/a", not 0.
- [ ] T5 – Game view at 16:9, 16:10 and 21:9 – the card does not overlap `LidarSlot` or `CameraSlot`.
- [ ] T5 – CitySim – maximize the minimap (`N`): the card is dimmed and covered with the rest of the HUD, and returns after restoring.
- [ ] T6 – CitySim – the robot stays centred in the middle strip and the other panels look unchanged.

## Drive-by observations

- SimHudPrefabBuilder is not byte-idempotent: every rebuild reorders SimHUD.prefab and churns fileIDs (also in 002bd20, 718ac16, b9e2933, 48f7548, f23e37d). Structure stays identical; a deterministic builder would shrink future diffs.
- "Render Thread" does not exist in Unity 6.3 (the card always read "n/a"); fixed to the Render-category counter "CPU Render Thread Frame Time" (FrameTimingManager, active in the Editor). Players would need Player Settings > Frame Timing Stats on.
- Physics time is reported per Physics.Simulate call (frame total / call count), so frames with two steps show one step's time.

## Completion

- Tasks: 7/7 done, all reviewed (T3 and T5 with small follow-ups by the orchestrator).
- Tests: EditMode 395/395 (24 new in Tests/Editor/Performance).
- Diff vs main: only files in plan Files (plus .meta); no protected paths.
- Open: the manual checks above (Play mode), then push and PR with "Closes #101".

