# Status — 99-realistic-physics

- **Base branch**: main
- **Session branch**: `forge/99-realistic-physics`

## Log

started: 2026-12-13T17:42:00Z, mode: B, base: main
T1 done: 9872532 (reviewed: approved)
T3 done: a93457c (reviewed: approved)
T6 done: 7c261e4, 063fc16 (reviewed: changes requested once — albedo alpha < 255; approved)
B1 complete
T2 done: 20f39e3 (reviewed: approved; Drive tests 37/37)
T4 done: a5ab11d (reviewed: approved)
T7 done: f8dac32 (reviewed: approved; CitySurfaces tests 20/20)
T8 done: 6447e8a, da0209a (reviewed: changes requested once — URP shader null check; approved)
B2 complete
user ran Tools > City > Build Surfaces (uncommitted output): look rejected — sidewalk should be large concrete slabs, street a uniform
  asphalt (screenshot as reference); user chose to amend this plan (2026-12-13)

plan amended and re-validated (ok): 43f38b0; issue #99 updated to concrete slabs + asphalt
T11 done: 3441474 (reviewed: approved)
B3 complete
T12 done: 769eba4 (reviewed: approved; CitySurfaces tests 23/23, run by the orchestrator — implementer returned no report)
T13 done: 9f8f3bd, cb8a812 (reviewed: changes requested once — obsolete assets were deleted even after a failed assignment; approved)
B4 complete
T14 done: 9c7537b (reviewed: approved; full EditMode suite 371/371)
B5 complete
T5 done: e64d08c (reviewed: approved; prefab diff = 4 wheel Rubber refs + float noise; drawDebugRays leak caught and reverted; DriveTest.unity unchanged; EditMode 371/371)
T9 done: 6f25255 (reviewed: approved; prefab diff 14 lines, material/physicMaterial GUIDs only; .mat files re-serialized once by URP on first import (AssetVersion), stable from run 2; EditMode 371/371)
B6 complete
T10 done: 0faa2a9, c865d2b, eb14db9 (reviewed: changes requested once, wording on collider shapes and visual-only crosswalk paint; applied by the orchestrator)
B7 complete

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

- [ ] T4 – DriveTest – Setup window: payload 5 kg, Configure twice – log shows base_link 20.497 kg and total 34.531 kg both times; payload 0 → total 29.531 kg; typing 25 clamps to 10
- [ ] T4 – DriveTest – Play with 5 kg – base_link COM and inertiaTensorRotation stay as configured (not reset by UrdfInertial.Start); drives and steers normally
- [x] T5 – DriveTest – after Configure, all four wheel SphereColliders show Material = Rubber, radius/centre unchanged; prefab diff only the wheel material refs (verified from the e64d08c diff by implementer and reviewer)

- [x] T9 – Build Surfaces – second run: no git changes, no warnings, nothing deleted; City.prefab diff vs HEAD only m_Materials/m_Material, no PavingBricks/Cobblestone GUIDs (verified: runs 2 and 3 byte-identical, prefab diff 14 material lines)
- [ ] T9 – CitySim – Play: drive across asphalt, curbs and slabs; grip and braking look normal, no bouncing on the 0.05 m curbs; ROS stack still runs a mission
- [ ] T9 – CitySim – Scene view: ~1.5 m concrete slabs with thin joints, no seams between 3 m tiles; asphalt uniform and dark, no obvious 3 m repetition; compare with the user's reference (slab joints may be darker than the reference)

## Drive-by observations

- PayloadMass: Ixz/Iyz product signs are not pinned by a test (only Ixy); cheap to add later.
- FindLink logs "sensor skipped" when base_link is missing, which is misleading for the payload path.
- Session 80's traction estimate (μ 0.9) ignored the wheels' default material; the real value was 0.8/0.75.
- Surface seam test: for asphalt the 3x-interior-step criterion can't detect a seam in the low-frequency ValueNoise layers (hash grain dominates the interior step); a low-pass/block-averaged seam check would be stricter.
- SurfacePatterns.cs:9 SurfaceTexture.Height doc still says "joints low, stone faces high" (stale wording after T14).

## Completion

- Tasks: 14/14 done (T1–T14), every task reviewed and approved (T6, T8, T13, T10 after one round of changes).
- Tests: EditMode 371/371 after T9 (Drive 37, CitySurfaces 23, SimLocations and map export included).
- Diff vs main: 53 files, all within plan Files; DeliveryBot.prefab changed only through Configure (T5); DriveTest.unity unchanged.
- Open: the unticked manual checks above (Play mode and visuals), then push and PR with "Closes #99".
