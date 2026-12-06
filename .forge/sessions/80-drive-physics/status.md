# Status — 80-drive-physics

- **Base branch**: main
- **Session branch**: `forge/80-drive-physics`

## Log

started: 2026-12-06T11:58:33Z, mode: B, base: main
T1 done: c29feca + 315b0ba (reviewed: changes requested once, then approved)
T2 done: ed265fe + 3a80c8d (reviewed: changes requested once, then approved; EditMode 127/127)
T3 done: d25821a (reviewed: approved; Play rerun: stop slide gone, steering stall remains -> T3b added)
T3b done: 5c8dd26 (EditMode 130/130; Play rerun: standstill steering fixed, stall when starting to reverse remains -> T3c added)

## Manual checks

- [ ] T3c – DriveTest + container – `slip_probe.py` – rear-wheel distance within 1 % of ground truth on every profile, three-point turn included
- [ ] T3c – DriveTest – `/joint_states` during the three-point turn – both steering joints reach their targets (both locks, forward and reverse)
- [ ] T3c – CitySim – `odom_eval.py` over a grid-step navigation – drift ≤ 1.56 % (the #47 result), executive DONE reached
- [ ] T3c – DriveTest – keyboard drive – no sluggish start, a stop from 1 m/s within about 0.15 m
- [ ] T3c – CitySim – minimap click-to-drive – reaches DONE

## Drive-by observations

- ImuPublisher (and the camera publishers) throw NullReferenceException after a domain reload during Play, because their non-serialized delegates are lost. Pre-existing, not in scope.
- Running Unity work from several agents at once (test runs, Play probes, recompiles) exhausted memory and crashed Unity and VS Code. From T3b on, only the main session drives the Editor, one operation at a time.

## Completion
