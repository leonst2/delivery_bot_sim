# Brainstorm — 57-goal-spawn-markers

> Divergent options. No commitments. No code.

## Topic

Make the spawn and goal points visible to the audience: a spawn marker and a goal marker in the 3D overview camera, a goal-tolerance ring
while running, arrival feedback, and matching icons on the minimap. Purely visual, invisible to LiDAR, robot cameras and map export.

## Context

Issue [#57](https://github.com/leonst2/delivery_bot_sim/issues/57) "Presentation 04.dec.: Goal marker and spawn/goal preview (nice to have)". Spawn/goal points (#52) are
empty GameObjects (`Scripts/Locations/SimLocations.cs`). `MissionController` (#53) exposes `StateChanged`, `MissionFinished`,
`GoalTolerance`, `CurrentRequest`, `PreviewSpawn`. `MissionSetupPanel` (#54) holds the spawn/goal dropdowns. `MinimapPanel` (#18) already
draws goal markers (`MinimapMarkerGraphic`) and builds its view mask from excluded layers. `PlanPathOverlay` (#21) is a precedent for
overlay visuals. Open design points: the setup-selection hook, the layer used to hide markers, and how the minimap gets its icons.

## Options

### Option A: Standalone `MissionMarkers` with primitive meshes on a new `SimOverlay` layer

**Approach.** One MonoBehaviour creates the markers at runtime from Unity primitives/LineRenderers (ring, pillar/beam) with an emissive
URP Unlit material, colliders removed. They live on a new layer `SimOverlay`, which is removed from the robot cameras' culling masks. The
LiDAR raycasts and the map export are excluded through the layer. The script subscribes to `MissionController` events and to the
setup panel's dropdown changes.

**Requires.** New layer in `TagManager`; culling-mask change on robot cameras (via the setup window, since the prefab is protected);
a new selection-changed event on `MissionSetupPanel`; a layer exclusion in `MinimapExport`/LiDAR masks if not already implied.

**Costs.** Moderate. Risk: layer edits touch the robot prefab (setup window) and several raycast masks, and missing one leaks the marker
into `/scan` or the images.

**Enables.** One clean place for all overlay visuals; `PlanPathOverlay` can later move to the same layer.

**Indicator.** ✅

---

### Option B: Reuse the existing `Ignore Raycast` layer plus per-camera masks

**Approach.** Same visuals, but put them on Unity's built-in `Ignore Raycast` layer (2). Raycasts already skip it by default if the
sensors use default masks; only the robot cameras' culling masks need changing.

**Requires.** Same culling change on robot cameras; verify the LiDAR and map export really skip layer 2 (export includes everything
outside Robot/Dynamic, so it needs an explicit exclusion, and colliders are removed anyway).

**Costs.** Cheapest: no TagManager edit. Risk: the layer has other users and implicit semantics, so the intent is less visible.

**Enables.** Quick delivery for the demo; migration to a dedicated layer later is simple.

**Indicator.** ⚠️

---

### Option C: Render markers with a dedicated overlay camera / render feature instead of layers

**Approach.** Draw the markers only through a camera stacked on the main camera (URP camera stacking) with its own culling mask, so
the robot cameras never see them, because they do not render that layer or stack.

**Requires.** Camera-stack setup on the overview camera, a layer still needed for the overlay camera's mask.

**Costs.** Highest: stacking interacts with the HUD, the minimap camera and depth ordering; "visible behind buildings" is easier here
(no depth test) but adds complexity.

**Enables.** Always-on-top rendering without shader tricks.

**Indicator.** ❌ (over-engineered for a nice-to-have; still needs a layer)

---

### Option D: Minimap-only marker, no 3D markers

**Approach.** Skip the 3D visuals and draw only the spawn/goal icons on the minimap.

**Requires.** Small extension of `MinimapPanel`.

**Costs.** Very low, but it misses most acceptance criteria (3D view, tolerance ring, arrival feedback).

**Enables.** Little beyond what exists.

**Indicator.** ⚠️ (fallback if time runs out; can ship as a slice of A)

---

## Considered and rejected

- Placing the marker meshes as scene assets: needs per-location prefabs, and the markers would not follow the selection.
- Making the markers physical objects with triggers: violates "purely visual, no collider".
- Drawing them with Gizmos: Editor-only, invisible in the Game view/build.

## Recommendation

Option A, delivered in slices (3D markers and layer isolation first, minimap icons second). A dedicated `SimOverlay` layer makes the
exclusion from LiDAR, cameras and map export explicit and testable, and also gives `PlanPathOverlay` a home. Option B is an acceptable
shortcut if the time before the demo is tight.

## Open questions

- Dedicated `SimOverlay` layer (A) or the built-in `Ignore Raycast` (B)?
- Is the optional world-space label (name + remaining distance) in scope?
- Should `PlanPathOverlay` move to the new layer now or in a follow-up?
- Do the minimap icons belong in this session or in a follow-up on `MinimapPanel`?
- Should the arrival feedback delay the summary panel (#56), or run in parallel with it?

## Decision

Chosen: Option A (dedicated `SimOverlay` layer) — 2026-12-08.

- `PlanPathOverlay` moves to `SimOverlay` later (follow-up, not in this session).
- Minimap icons are in scope: spawn/goal must show in the 3D view and on the minimap together.
- Optional world-space label (goal name + remaining distance above the goal marker): in scope, provided it stays shallow (simple billboard text fed by `MissionController.DistanceToGoal`); drop it if research shows it needs new dependencies or assets.
