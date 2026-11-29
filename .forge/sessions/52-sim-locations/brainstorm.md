# Brainstorm: Read the city's existing spawn and goal points (#52)

## Problem

The city prefab already has 3 `Respawn` and 5 `Finish` empties under `City/Waypoints` (all at y=0.15 with identity
rotation). The sim needs one runtime API that lists them (id, displayName, kind, Unity pose, map pose) for the
mission flow (#53) and the setup overlay (#54). It also needs correct spawn headings, a check that every point is on
drivable, free ground, and gizmos.

Findings from the code:

- `SimControl.ResetAsync(Vector3, Quaternion, uint seed)` exists. It takes a Unity pose, uses only the yaw, adds a drop
  height of 0.02 m and waits until the robot is at rest. `OnResetRequest` already converts FLU to Unity with
  `Vector3<FLU>.toUnity`. No code reads the waypoints yet (the only `Waypoints` hits are in `City.prefab`).
- `Assets/DeliveryBot/Scripts/` has no asmdef at the root, so it is part of Assembly-CSharp. It already uses
  `Unity.Robotics.ROSTCPConnector.ROSGeometry` (`To<FLU>()`), so the conversion is reachable at runtime. Pure-logic
  code that needs tests goes in its own asmdef, like `DeliveryBot.Imu` and `DeliveryBot.Minimap`. Both reference
  ROSTCPConnector and ROSTCPConnector.Messages, and both have a matching Tests/Editor asmdef.
- `OccupancyMapRasterizer` (asmdef `DeliveryBot.MapExport.Editor`, Editor-only) is a public static class.
  `Rasterize(settings, area)` runs `OverlapBox` and `Raycast` on the loaded scene and needs no UI. The test asmdef
  `DeliveryBot.MapExport.Tests` already references it. Existing tests build synthetic scenes, so a test against the
  real city needs `City.prefab` or `CitySim.unity` loaded (prefab instantiated in the test). The rasterizer ignores
  trigger colliders and disabled colliders, so markers without colliders can never show up in the map.
- Constraints from CLAUDE.md: no logic duplicated from the core submodule (not relevant here). Map frame is FLU and
  conversion goes only through `To<FLU>()`. The yaw convention must be checked with a test (Unity yaw about +Y is
  clockwise seen from above, ROS yaw is counter-clockwise).
- The headings of the points are not yet known. I did not check which road each spawn lies on. Research has to do
  that (the issue's coordinates look like Unity x,z, and Spawn_West at x=-45 would face +x).

## Option A – Static scan class `SimLocations` + pure-data entry struct

**Idea:** A static class `SimLocations` (in a new runtime asmdef `DeliveryBot.Locations`, referencing ROSTCPConnector)
that on `Get()` finds the `Waypoints` root by scanning `FindGameObjectsWithTag("Respawn")` and `"Finish"`, filters to
those under a `Waypoints` parent, and returns an immutable sorted list of `SimLocation` entries. Gizmos come from a
small `[ExecuteAlways]` component or an editor `[DrawGizmo]` class, added to the points through the prefab. The
occupancy test instantiates `City.prefab`, rasterizes the area around the points with the existing
`OccupancyMapRasterizer` and asserts free.

| Criterion | Assessment |
| --- | --- |
| Pros | Smallest API, no scene setup needed (nothing to forget to add), easy to unit-test, no per-point components for the designer to maintain |
| Cons / risks | `FindGameObjectsWithTag` is a scan on every call, so it needs caching and invalidation when a point is added at runtime (the #54 overlay may want a refresh). Tag scan also finds `Respawn`/`Finish` objects outside `Waypoints` unless filtered. Gizmos need a separate hook |
| Feasibility | high – no new scene object, all conversions already used in `SimControl` |
| Effort | S |
| Fits architecture rules | yes – runtime only, FLU via `To<FLU>()` |

## Option B – `SimLocations` MonoBehaviour on `City/Waypoints` (registry + gizmos in one place)

**Idea:** A `SimLocations` MonoBehaviour is added to the `Waypoints` object in `City.prefab`. It enumerates its own
children (tag decides the kind), builds the entry list in `Awake` and re-reads it when children change
(`OnTransformChildrenChanged`), exposes `Locations`, `TryGet(id)` and a static `Current`, and draws all labelled
gizmos itself (`OnDrawGizmos`, green and red, `UnityEditor.Handles` label behind `#if UNITY_EDITOR`). The pure entry and
pose-conversion logic sits in a small asmdef so the EditMode test can use it. The test loads `City.prefab`, rasterizes
and checks each entry.

| Criterion | Assessment |
| --- | --- |
| Pros | Matches the issue wording ("small MonoBehaviour on `Waypoints`"). Children are found by hierarchy, so no name hard-coding and no tag scan over the scene. Gizmos, validation (`OnValidate`) and the list live together. Same pattern as `DynamicObjectSpawners.Current` already used by `SimControl` |
| Cons / risks | Needs a prefab edit (component on `Waypoints`), and a scene that has the city without it would have no list (the same problem as any scene without the city). `OnTransformChildrenChanged` plus tag changes at runtime need care (tags are not observed) |
| Feasibility | high – the same registry pattern exists in the project; prefab edit is small |
| Effort | S–M |
| Fits architecture rules | yes |

## Option C – Per-point `SimLocationMarker` component + registry, headings computed from the road

**Idea:** Every point gets a `SimLocationMarker` component (kind, displayName, optional heading override) that registers
itself in a static registry on enable. The tag is still used for kind, but the component carries the gizmo. Spawn headings
are not set by hand but derived at edit time (an editor menu "Align spawn headings") from the road direction, for example
by a physics ray to the nearest road mesh or from road data of the city generator, and written into the prefab. Validation
is a test plus an editor tool that rasterizes the entire city once and writes a free-space report.

| Criterion | Assessment |
| --- | --- |
| Pros | Self-registering, so a new object shows up immediately in #54, even if added at runtime. Each marker draws its own gizmo. Automatic headings would also help future spawns |
| Cons / risks | The most code. Needs the marker added to every point (and to new ones, or the tag-only requirement of the issue breaks: "new tagged object shows up" would need a fallback scan). Road-direction detection depends on how the city was built; unknown and probably not worth it for 8 points. Risk before the deadline of 2026-12-04 |
| Feasibility | medium – the road-direction logic is the unknown; the registry part is simple |
| Effort | M–L |
| Fits architecture rules | yes (editor tooling is allowed; no navigation logic in Unity). It does mean extra components in the city prefab |

## Comparison

| | A | B | C |
| --- | --- | --- | --- |
| Effort | S | S–M | M–L |
| Feasibility | high | high | medium |
| Risk | Low (stale cache) | Low | Medium (heading detection, deadline) |
| Maintainability | Good (one class), gizmos split | Good (everything in one component) | Weaker (a component per point) |

## Recommendation

Option B: it matches the issue's contract (a component on `Waypoints`, no hard-coded names, tag decides the kind), keeps
gizmos and list in one place, avoids scene-wide scans, and stays small enough for the 2026-12-04 deadline. Set the 3 spawn
headings by hand in the prefab (8 points; check each against the road in the Scene view) instead of building automatic
heading detection, and have the EditMode test verify that each spawn's forward direction has free ground for some metres
ahead, so a wrong heading is caught.

## Questions

1. How are the spawn headings determined? – options: a) set by hand in the prefab and checked by the EditMode test (a few metres of free road straight ahead) b) computed by an editor tool from the road geometry and written into the prefab c) read from a heading field of the spawn object at runtime (no prefab rotation, spawn rotation unused) – recommended: a), because there are only 3 spawns and a test guards them.
2. What does "free in the exported occupancy map" mean for the EditMode test? – options: a) rasterize the loaded `City.prefab` in the test with `OccupancyMapRasterizer` and check the cell (plus a robot-radius neighbourhood, about 0.3 m) of each point b) load the exported map file (PGM/YAML in the repo, if committed) and check the pixel c) both – recommended: a), because it needs no committed artifact and is always in sync with the prefab; add a footprint radius so a point isn't free by a hair.
3. Should the list also include goals/spawns added at runtime (for example by a scenario), or is it enough to read the prefab once at startup and on `OnTransformChildrenChanged`? – options: a) read at Awake and on hierarchy change only b) additionally a public `Refresh()` for tag changes c) fully dynamic (re-scan on every `Get`) – recommended: a) plus b), since the overlay (#54) can call `Refresh()` when it opens.

STATUS: NEEDS_INPUT

## Answers

1. Spawn headings: a) set by hand in `City.prefab`; the EditMode test checks a few metres of free road ahead of each spawn.
2. Occupancy test: a) rasterize the loaded `City.prefab` with `OccupancyMapRasterizer`, check each point plus a ~0.3 m robot-radius neighbourhood.
3. Freshness: read at Awake and on hierarchy change (`OnTransformChildrenChanged`), plus a public `Refresh()`.

## Decision

Option B (`SimLocations` MonoBehaviour on `City/Waypoints`), chosen by the user on 2026-11-29.
