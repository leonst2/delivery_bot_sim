# Status — 81-wheel-underread

- **Base branch**: main
- **Session branch**: `forge/81-wheel-underread`

## Log

started: 2026-12-06T13:40:00Z, mode: B, base: main
note: tasks are implemented by the main session (one Unity operation at a time, after the #80 memory crash); reviews are static, without Unity.

## Manual checks

- [ ] T3 – CitySim street + container – `slip_probe.py` – every profile within 1 % of ground truth
- [ ] T3 – CitySim street – constant-speed probe – r_eff within ±0.5 % at 0.3–1.5 m/s with the prefab's colliders (no runtime variant)
- [ ] T3 – CitySim street – #80 three-point turn probe – steering joints still reach their targets
- [ ] T3 – CitySim – drive onto and along a 0.05 m curb – stays drivable, no snagging on the side
- [ ] T3 – DriveTest – keyboard drive – feels unchanged

## Drive-by observations

## Completion
