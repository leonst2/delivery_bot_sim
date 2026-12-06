# Status — 54-mission-setup-overlay

- **Base branch**: main
- **Session branch**: `forge/54-mission-setup-overlay`

## Log

started: 2026-12-06T18:00:00Z, mode: B, base: main
T1 done: d184f09 (MissionSetupModel; reviewed: approved)
T3 done: 7083dde (HudInput owner-keyed gate + keyboard drive; EditMode 138/138; reviewed: approved)
T5 done: 3df926e (MissionController.PreviewSpawn(spawnId, seed = 42), immediate reset; EditMode 138/138 verified by the orchestrator; reviewed: approved)
Unity re-saved CitySim.unity on its own again (+588 lines of RectTransform default overrides in the SimHUD instance); discarded with git restore as in #53. T9 saves the scene anyway: check its diff there.

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

From the reviewers (plan.md's own checks run after T9):

- [ ] T3 – hold W while driving, then open the overlay – robot stops once and ignores keys; after the overlay closes W drives again, even if still held
- [ ] T5 – CitySim, Setup – context menu "Preview first spawn" – robot jumps to the spawn and settles, state stays Setup, `/drive_cmd` gate closed; then Start – mission begins normally from that spawn, no spurious preview warning

## Drive-by observations

- T1: `TryParseSeed` rejects more than 10 characters, so "00000000042" is refused as "too large" (unlikely edge case).
- T3: an owner destroyed without `HudInput.Unblock` keeps the keyboard blocked until the next Play start; T6 must unblock in `OnDisable`/`OnDestroy`.
- T5: a ROS `/sim/reset` that supersedes a pending preview logs "Preview reset failed: superseded by a newer reset" (harmless).

## Completion
