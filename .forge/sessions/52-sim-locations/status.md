# Status: Read the city's existing spawn and goal points

| Field | Value |
| --- | --- |
| Session | `52-sim-locations` |
| Issue | #52 |
| Branch | `feature/52-sim-locations` |
| Mode | full |
| Current phase | wrap-up |
| Next step | User does manual checks AC5 + AC7/S8 in Unity, checks AC5 + AC7 on the open PR. |
| Last updated | 2026-11-29 |

## Goal

A `SimLocations` component/class discovers the spawn (`Respawn` tag) and goal (`Finish` tag) points under
`City/Waypoints` at runtime and exposes them as a list (id, displayName, kind, Unity pose, map-frame pose via
`To<FLU>()`) for the mission flow (#53, #54). Spawn headings are set along the roads, points are validated by an
EditMode test against the occupancy map and drawn as labelled gizmos. Needed for the presentation on 2026-12-04.

## Phases

- [x] Understand
- [x] Brainstorm → `brainstorm.md`
- [x] Research → `research.md`
- [x] Spec approved → `spec.md`
- [x] Implement → `implementation.md`
- [x] Test → `test.md`
- [ ] Review → `review.md` (round 1/2: CHANGES REQUESTED, only manual AC5/AC7 open + 3 minor)
- [ ] Wrap-up (commit / PR)

## Decisions

| # | Date | Decision | Reason | Source |
| - | ---- | -------- | ------ | ------ |
| D1 | 2026-11-29 | Full mode | Multiple acceptance criteria (runtime API, prefab edits, EditMode test, gizmos) | architect |
| D2 | 2026-11-29 | Option B: `SimLocations` MonoBehaviour on `City/Waypoints` | Registry, gizmos and refresh in one place; effort S–M | user |
| D3 | 2026-11-29 | Spawn headings set by hand in `City.prefab`; test checks free road ahead | Only 3 spawns; computing headings from road geometry is uncertain | user |
| D4 | 2026-11-29 | Occupancy test rasterizes `City.prefab` via `OccupancyMapRasterizer` (~0.3 m radius) | Reuses existing Editor rasterizer, no committed map file needed | user |
| D6 | 2026-11-29 | Spawn yaws (Unity Y): West 90°, East 270°, South 0°; new asmdef `DeliveryBot.Locations` in `Assets/DeliveryBot/Scripts/Locations/` | Derived from road/sidewalk geometry (right-hand side, facing into the city); pattern of `DeliveryBot.Minimap` | research |
| D7 | 2026-11-29 | Minor review findings F1–F3 are not fixed in this session | User decision; no functional impact for #53/#54 | user |
| D5 | 2026-11-29 | List rebuilt at Awake + `OnTransformChildrenChanged` + public `Refresh()` | Covers new points and tag changes without rescanning on every access | user |

## Implementation

- [x] S1 asmdef `DeliveryBot.Locations` in `Assets/DeliveryBot/Scripts/Locations/`
- [x] S2 `SimLocations.cs` (LocationKind, SimLocation, lazy list, Current, TryGet, Refresh)
- [x] S3 Gizmos with labels (`#if UNITY_EDITOR`)
- [x] S4 `City.prefab`: component on Waypoints, spawn yaws West 90 / East 270 / South 0 (via Unity API)
- [x] S5 Test asmdef `DeliveryBot.Locations.Tests`
- [x] S6 `SimLocationsTests.cs` (discovery, names, FLU pose, yaws, Refresh, occupancy disc + corridor)
- [x] S7 README entry
- [ ] S8 Manual Play-mode spawn check via `SimControl.ResetAsync`

## Open questions

- Unity MCP tools are not available in this Claude session; the Editor is driven via the Unity CLI (`unity command`, port 7800) instead.
- Manual checks open: AC5 (gizmo look in Scene view) and AC7/S8 (Play-mode spawn via `SimControl.ResetAsync`), need Unity in the foreground.

## Open items / follow-ups

- Review minors left as is (D7): F1 poses cached until `Refresh()` after moving a marker; F2 `CurrentFollowsEnableAndDisable` can pass without assertion; F3 GUIStyle allocated per repaint in `OnDrawGizmos`.

## Log

- 2026-11-29 Session created from issue #52.
- 2026-11-29 Brainstorm done (A static class / B MonoBehaviour / C marker + heading tool); user chose B with recommended answers.
- 2026-11-29 Research done (no questions): headings, asmdef layout, FLU API, rasterizer test approach, prefab propagation. Headings not checked visually in Unity.
- 2026-11-29 Spec approved by user. Branch `52-sim-locations` created from origin/main.
- 2026-11-29 Implement round 1: S1–S3, S5–S7 written (not compiled, no .meta files yet). S4 BLOCKED (no Unity MCP), S8 not done.
- 2026-11-29 Implement round 1 continued via Unity CLI: added `Unity.Robotics.ROSTCPConnector.Messages` ref (CS0012 fix), compile clean, S4 done (City.prefab diff limited to component + 2 rotations). EditMode: Locations 8/8, full suite 31/31. S8 and gizmo look not verified. Unintended CitySim.unity diff.
- 2026-11-29 User reverted the CitySim.unity diff. Test round 0: PARTIAL — 3 tests added, Locations 11/11, full EditMode 34/34, compile clean; AC5 and AC7 not verified.
- 2026-11-29 Review round 1 (subagent): CHANGES REQUESTED — 0 blocker, 0 major, 3 minor (F1 cached poses vs. moved markers, F2 test may pass without assertion, F3 GUIStyle per repaint); reviewer ran 34/34 green. PASS once AC5/AC7 are confirmed manually.
- 2026-11-29 User decided not to fix F1–F3 (D7).
- 2026-11-29 Branch renamed to `feature/52-sim-locations` (repo convention); conventional commits created on user request (no co-author trailer); PR text kept outside the repo.
