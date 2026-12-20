# Status — 121-ui-vertex-limit

- **Base branch**: main
- **Session branch**: `forge/121-ui-vertex-limit`

## Log

- started: 2026-12-19T23:45+01:00, mode: B, base: main (f04a2fe)
- T1 done: 95344b8 (reviewed: approved)
- T2 done: d01b601 (reviewed: approved)
- T3 done: 7943ebe (reviewed: approved)
- EditMode suite: 728 total, 728 passed, 0 failed (implementer and reviewer runs)

## Manual checks

- [ ] T3 – CitySim, stack up – mission Spawn_West → Goal_East (longest route) with the minimap open, then maximized – plan line drawn along the whole route, no "Mesh can not have more than 65000 vertices" in the Console
- [ ] T3 – CitySim – after a mission finishes, the result panel trace – trajectory looks unchanged (no visible corner cutting)

## Drive-by observations

- Reviewer nits, not changed:
  - `PolylineThinning` grows its output to exactly `count`. The graphics' own buffers round up to a power of two, so a slowly growing plan reallocates once per replan, never per frame.
  - No test combines the spacing rule with the cap, or covers an `(n-2)` that is an exact multiple of `(M-1)`. The cap arithmetic covers both.
  - Thinning also applies to short traces: points under 1 canvas unit apart are dropped. That is invisible at the 3-unit line width, and the second manual check covers it.
- A test run left a one-line re-serialization of `CitySim.unity` (`zonesTopic: /map/zones`). It is outside this session's files, so I discarded it.

## Completion

- Tasks completed: T1, T2, T3 (3 of 3)
- Files:
  - `Assets/DeliveryBot/Scripts/Minimap/PolylineThinning.cs` (new)
  - `Assets/DeliveryBot/Tests/Editor/Minimap/PolylineThinningTests.cs` (new)
  - `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs`
  - `Assets/DeliveryBot/Scripts/MissionTraceGraphic.cs`
- Commits: 3 task commits + session docs
- PR: see below
