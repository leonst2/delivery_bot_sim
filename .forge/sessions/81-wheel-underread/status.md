# Status — 81-wheel-underread

- **Base branch**: main
- **Session branch**: `forge/81-wheel-underread`

## Log

started: 2026-12-06T13:40:00Z, mode: B, base: main
note: tasks are implemented by the main session (one Unity operation at a time, after the #80 memory crash); reviews are static, without Unity.
T1 done: 64f2ca2 (reviewed: approved)
T2 done: 35427d9 + nit fix (reviewed: approved; EditMode 138/138)
T3 done: d26548d (Configure re-run via the setup window; a second run kept the prefab's drawDebugRays at 0 and the DriveTest override at 1; reviewed: approved)
T4 done: ceaaeea (reviewed: approved)

## Manual checks

- [x] T3 – CitySim street + container – `slip_probe.py` – every profile within 1 %: grid steps instant 0.0 %, ramped +0.1 %, instant stop from 1 m/s −0.0 %, start +0.1 %, reverse 0.0 %, three-point turn +0.1 %
- [x] T3 – CitySim street – constant-speed probe with the prefab's colliders – rear r_eff −0.10…+0.14 % at 0.3–1.5 m/s, wheel centre ride height 0.0 mm
- [x] T3 – CitySim street – #80 three-point turn probe – steering reaches its targets in every phase (left −16.7° against −17.1° when reversing), servo peak 4.9 N·m
- [x] T3 – CitySim – the 0.05 m curb at x = +5.25 – head-on: climbs (min 0.18 m/s at the edge, ends on the curb); at 30°: climbs (min 0.36 m/s)
- [ ] T3 – DriveTest – keyboard drive – feels unchanged

## Drive-by observations

- Configure saves the configured instance as the prefab, so DriveTest scene overrides leak into `DeliveryBot.prefab` (`drawDebugRays` here). Documented in CLAUDE.md; worth a guard in the setup window later.

## Completion

- Tasks completed: T1–T4
- Files touched (excluding .forge and metas): 6 (WheelContact.cs, WheelContactTests.cs, DeliveryBotSetupWindow.cs, DeliveryBot.prefab, README.md, CLAUDE.md)
- EditMode: 138/138
- Open manual check: keyboard drive feel in DriveTest
