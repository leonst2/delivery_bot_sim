# Plan — 76-fixed-timestep

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Make the physics step exactly 0.02 s (issue #76) by re-saving the Fixed Timestep in Project Settings > Time so Unity serializes it as the exact rational (`m_Count` 2822400), then update the two places that still describe the old truncated value. Option A from the brainstorm; hand-editing the asset (Option B) is the fallback inside T1 if the UI truncates again.

## Tasks

### T1: Serialize the fixed timestep as an exact rational

- **Status**: done
- **Category**: chore
- **Depends on**: none
- **Files**: `ProjectSettings/TimeManager.asset`

Set Fixed Timestep to 0.02 in Project Settings > Time in the Editor and call `AssetDatabase.SaveAssets()`, then inspect the `TimeManager.asset` diff for the rational fields with `m_Count` 2822400. If the UI round-trip still yields 2822399, write the rational fields into the asset by hand (brainstorm Option B) and re-check after a reimport and save that Unity keeps them.

Tests included: the check is the asset diff plus the manual checks below (Check Determinism, 1000 s grid check). The change is project configuration, so no EditMode test applies.

### T2: Update the docs and comment that name the truncated timestep

- **Status**: done
- **Category**: docs
- **Depends on**: T1
- **Files**: `CLAUDE.md`, `Assets/DeliveryBot/Scripts/Mission/SensorGrid.cs`

In the CLAUDE.md "Project settings" gotcha, note that the timestep is stored as the exact rational (`m_Count` 2822400), that Unity truncates the legacy float form to 2822399, and that a re-save must keep the rational. In the `SensorGrid.IsTickStart` doc comment, drop the statement that `Time.fixedDeltaTime` is the float 0.0199999921 with ~8e-9 s drift per step. Keep a short note that the logic stays drift-tolerant. Comment only: no logic change, so the existing `SensorGridTests` stay valid.

## Execution batches

| Batch | Tasks | Strategy   | Notes                                    |
| ----- | ----- | ---------- | ---------------------------------------- |
| B1    | T1    | sequential | Setting must be confirmed before docs    |
| B2    | T2    | sequential | Docs describe what T1 actually produced  |

## Critical path

T1 → T2 (2 tasks)

## Manual checks

- [ ] T1 – `TimeManager.asset` diff – compare after save – `m_Count` is 2822400 and the file stays that way after reimport
- [ ] T1 – `DriveTest.unity` or `CitySim.unity` – Play for 1000 s sim time (Unity focused), read `Time.fixedTimeAsDouble * 10` on grid steps – within 1e-6 of an integer
- [ ] T1 – `CitySim.unity` with the ROS stack up – `ros2 topic echo /clock` – each step advances exactly 20 ms
- [ ] T1 – Tools > Delivery Bot > Check Determinism – passes
- [ ] T1 – Tools > Delivery Bot > Check IMU – still passes (regression)
- [ ] T2 – Unity console – no compile errors after the `SensorGrid.cs` comment edit; EditMode tests (`unity command run_tests editor`) green

## Out of scope

- Automating the 1000 s grid check (decided manual).
- Changing the drift-tolerant logic in `SensorGrid` / `SensorCaptureClock`; it stays as a safety net.
- Verifying a standalone build (no build workflow in the repo; builds read the same ProjectSettings).
- `README.md:446` and `ProprioceptionPublisher.cs:20`: they say 0.02 s, which stays correct.
- Unrelated modified `.forge/sessions/5x` files in `git status`.

## Rollback strategy

Revert the commit(s). `TimeManager.asset` returns to the legacy `Fixed Timestep: 0.02` form; the docs revert with it. Nothing else depends on the new value.
