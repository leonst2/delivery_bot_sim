# Test: Read the city's existing spawn and goal points (#52)

Date: 2026-11-29 · Round: 0 (after implement)

## New / changed tests

| Test | File | Covers |
| --- | --- | --- |
| `MarkersHaveNoColliderOrRenderer` (new) | `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs` | AC6 |
| `DuplicateIdKeepsFirstAndWarns` (new) | same | spec design rule "duplicate ids: warning, keep first" |
| `CurrentFollowsEnableAndDisable` (new, weak: only asserts the disable contract if `OnEnable` ran in EditMode) | same | `Current` |
| existing 8 tests (discovery/order, names/TryGet, FLU pose, yaw sign, spawn yaws, Refresh, occupancy disc, corridor) | same | AC1-AC4 |

## Run

| Check | Command / tool | Result |
| --- | --- | --- |
| Compile | Unity CLI `recompile` + `recompile_status` + `console` | pass (failed=false; older CS0012 console entry predates the asmdef fix) |
| Locations EditMode tests | Unity CLI `run_tests` (assembly filter) | 11/11 pass |
| Full EditMode suite | Unity CLI `run_tests` | 34/34 pass |
| URDF sync | not run | no URDF change |
| `git status --short` | after run | no CitySim.unity change; only City.prefab, README, Locations files |

## Acceptance criteria

| AC | Result | Evidence |
| --- | --- | --- |
| AC1 list at runtime | met | FindsThreeSpawnsAndFiveGoals..., IdAndDisplayName..., MapPoseMatchesHandComputedFlu |
| AC2 no hard-coded names | met | RefreshAddsTaggedChild... (synthetic hierarchy) |
| AC3 headings | met | SpawnYawsAlongTheRoads (90/270/0), YawSignUnity90GivesMinusHalfPi |
| AC4 occupancy | met | AllPointsAreFreeInTheOccupancyMap, SpawnCorridorsAreFree |
| AC5 gizmos | not verified | needs Scene view look |
| AC6 no collider/mesh | met | MarkersHaveNoColliderOrRenderer |
| AC7 Play mode / S8 | not verified | Unity not in the foreground; manual |
| No compile errors | met | see Run |
| Existing EditMode tests pass | met | 34/34 |
| Diff only touches Steps files | met | git status above (no submodule, DeliveryBot.prefab, CitySim.unity, RosMessages) |

## Failures

None.

## Not verified

- AC5 gizmo look (Scene view) and AC7 / S8 Play-mode spawn via `SimControl.ResetAsync` (rest, no collision, heading, 0.12 m drop from y 0.15).
- `SimLocations.Current` set/cleared in Play mode (EditMode test is conditional).

STATUS: PARTIAL
