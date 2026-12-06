# Status — 80-drive-physics

- **Base branch**: main
- **Session branch**: `forge/80-drive-physics`

## Log

started: 2026-12-06T11:58:33Z, mode: B, base: main

## Manual checks

- [ ] T3 – DriveTest + container – `slip_probe.py` – rear-wheel distance within 1 % of ground truth on every profile, three-point turn included
- [ ] T3 – DriveTest – `/joint_states` during the three-point turn – both steering joints reach their targets (both locks, forward and reverse)
- [ ] T3 – CitySim – `odom_eval.py` over a grid-step navigation – drift ≤ 1.56 % (the #47 result), executive DONE reached
- [ ] T3 – DriveTest – keyboard drive – no sluggish start, a stop from 1 m/s within about 0.15 m
- [ ] T3 – CitySim – minimap click-to-drive – reaches DONE

## Drive-by observations

## Completion
