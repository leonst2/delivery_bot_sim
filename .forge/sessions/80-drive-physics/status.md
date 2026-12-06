# Status — 80-drive-physics

- **Base branch**: main
- **Session branch**: `forge/80-drive-physics`

## Log

started: 2026-12-06T11:58:33Z, mode: B, base: main
T1 done: c29feca + 315b0ba (reviewed: changes requested once, then approved)
T2 done: ed265fe + 3a80c8d (reviewed: changes requested once, then approved; EditMode 127/127)
T3 done: d25821a (reviewed: approved; Play rerun: stop slide gone, steering stall remains -> T3b added)
T3b done: 5c8dd26 (EditMode 130/130; Play rerun: standstill steering fixed, stall when starting to reverse remains -> T3c added; reviewed: approved)
T3c done: 2915b2d (EditMode 134/134; Play: steering reaches targets in every phase; reviewed: approved)
T4 done: 45e6a88 (reviewed: approved)

## Manual checks

- [ ] T3c – CitySim street (−12, 0) + container – `slip_probe.py` – rear-wheel distance within 1 % of ground truth on every profile. **5 of 6 pass** (grid steps instant −0.7 %, ramped −0.6 %, start −0.8 %, reverse −0.8 %, three-point turn −0.8 %, was +8.5 %). **Instant stop from 1.0 m/s: −1.8 %** (was −3.5 %), with no slide or spin. This is a speed-dependent under-read that predates the session (−1.7 % straight at 1 m/s before any change). Split into #81.
- [x] T3c – CitySim street – steering joints during the three-point turn (Unity probe): left −16.3° against −17.1° when reversing, every phase within about 1° (both locks, forward and reverse)
- [ ] T3c – CitySim – `odom_eval.py` over a grid-step navigation – drift ≤ 1.56 % (the #47 result), executive DONE reached
- [ ] T3c – DriveTest – keyboard drive – no sluggish start, a stop from 1 m/s within about 0.17 m (ramp: v²/6)
- [ ] T3c – CitySim – minimap click-to-drive – reaches DONE

## Drive-by observations

- ImuPublisher (and the camera publishers) throw NullReferenceException after a domain reload during Play, because their non-serialized delegates are lost. Pre-existing, not in scope.
- Running Unity work from several agents at once (test runs, Play probes, recompiles) exhausted memory and crashed Unity and VS Code. From T3b on, only the main session drives the Editor, one operation at a time.

## Completion

- Tasks completed: T1, T2, T3, T3b, T3c, T4 (T3b and T3c added after Play measurements)
- Files touched (excluding .forge and metas): 9
- Commits (incl. session artifacts): 15
- EditMode: 134/134
- Open manual checks: odom_eval navigation, keyboard feel, minimap click-to-drive
- Follow-ups: #81 (speed-dependent under-read), core #19 (ramped stops in the step controller)
