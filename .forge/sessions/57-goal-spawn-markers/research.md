# Research — 57-goal-spawn-markers

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: a standalone `MissionMarkers` MonoBehaviour with runtime-built primitive visuals on a new dedicated `SimOverlay` layer; minimap
icons and the shallow world-space label (name + remaining distance) are in scope; `PlanPathOverlay` moves to the layer later (follow-up).

## Code map

Spawn/goal data
- `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs` — `SimLocations.Current`, `Spawns`, `Goals`, `TryGet(id, out loc)`; `SimLocation` has `id`,
  `displayName`, `kind`, Unity `position`/`rotation`, map pose `mapX/mapY/mapYaw`. The points are tagged empty children of `City/Waypoints`.
  Asmdef `DeliveryBot.Locations` (references the ROS connector and `DeliveryBot.Minimap`).
- `README.md:272-290` — says the points are empty on purpose, "so they stay out of LiDAR, cameras and the map export"; will need a doc update.

Mission state
- `Assets/DeliveryBot/Scripts/MissionController.cs` — `State`, `CurrentRequest` (spawn/goal ids), `GoalTolerance` (serialized `goalTolerance = 0.5f`,
  :53), `DistanceToGoal` (planar, ground truth, +Infinity before the first sample, :99), events `StateChanged` and `MissionFinished` (:104-105),
  `PreviewSpawn`. Assembly-CSharp (no asmdef for `Scripts/` itself).
- `Assets/DeliveryBot/Scripts/Mission/*` — pure logic in asmdef `DeliveryBot.Mission` (no references; testable): `MissionState`, `MissionResult`,
  `MissionSetupModel`, `MissionGeometry`, `MissionEvaluator`.
- Reached is detected in `MissionController` (:440-450); `FinishMission` sets the machine to Finished, which fires `StateChanged` then
  `MissionFinished` in the same call.

Setup overlay
- `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs` — owns a private `MissionSetupModel m_Model`; `OnSpawnChanged` (:331) calls `PreviewSpawn`, `OnGoalChanged`
  (:339) only updates the model. The selection is exposed by nothing: there is no event and `m_Model` is private. `SetVisible(...)` toggles the overlay.
- `Assets/DeliveryBot/Scripts/Mission/MissionSetupModel.cs` — `Spawn`, `Goal`, `HasSpawn`, `HasGoal`, `SelectSpawn/SelectGoal`; `SetupLocation` has `Id`, `Position`.

Result panel
- `Assets/DeliveryBot/Scripts/MissionResultPanel.cs` — `OnStateChanged(Finished)` only sets `m_ShowPending`; `Update` shows the panel in the next frame
  (:100-130). A "short feedback before the summary opens" would need a delay here or an animation that is allowed to overlap the panel.

Minimap
- `Assets/DeliveryBot/Scripts/MinimapPanel.cs` — draws the goal from three sources: `GoalPublisher.GoalPublished` (:227-229), `GridStepState` goal (:480-503;
  cleared on DONE/FAILED) and mouse placement (:774). Spawn is not drawn at all. `m_ViewLayers = ~(Robot | Dynamic | UI | excludedLayers)` (:291) is
  the culling mask of the minimap camera, so a new `SimOverlay` layer would be rendered into the city image unless excluded. `excludedLayers` is set in
  `Scenes/CitySim.unity:467` and `UI/Panels/MinimapPanel.prefab:848` (both empty today).
- `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs` — one `MaskableGraphic` draws plan, goal, cyclists, poses. Has `goalColor = (0.2,1,0.35)`,
  `pendingGoalColor`, `goalIconSize`, `HasGoal/Goal`, `HasPendingGoal`; no spawn icon, no data for one. Colours are public fields.
- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs` (asmdef `DeliveryBot.Minimap`) — map ↔ view math, tested.

Consumers of layers (what must not see the markers)
- LiDAR: `Scripts/LidarScanPublisher.cs:38` `hitMask = ~0`, `:124` `Physics.Raycast(..., hitMask, QueryTriggerInteraction.Ignore)`. A collider-free object
  is invisible to it regardless of layer.
- Robot cameras: `Scripts/SimCameraChannel.cs:55-90` (`Configure` sets no `cullingMask`, so all layers render), `Scripts/StereoCameraPublisher.cs:167` (depth GT
  camera created with `Configure`), `Scripts/CameraPanel.cs:296-310` (side stand-in cameras `CopyFrom` the main camera, so they inherit its mask).
  Mount cameras are also created in the setup window (`Editor/DeliveryBotSetupWindow.cs:408`).
- Map export: `Editor/MapExport/OccupancyMapRasterizer.cs:50-61` queries colliders only; a mesh without a collider is ignored. `QueryMask()` already excludes layer 2 only.
- `FollowCamera.cs:46,59` / `MinimapPanel.cs:69` — `excludedLayers` fields for obstacle-casts and the minimap; unrelated to rendering of the main camera.

Overlay precedent
- `Assets/DeliveryBot/Scripts/PlanPathOverlay.cs` — LineRenderers (`new GameObject("PlanRun…")`, `solidMaterial`/`dashedMaterial` assigned in the scene), no layer set today.
  Reads the plan topic. In `CitySim.unity:1274` it is a scene component.

Layers
- `ProjectSettings/TagManager.asset`: 8 `Robot`, 9 `Dynamic`, layers 10-31 are free. `Editor/DeliveryBotSetupWindow.cs:117-136` has an `EnsureLayer(name)` helper
  (writes `TagManager`, first free index from 8) that the setup window uses for `Robot`.

## Contracts to respect

```
public event Action<MissionState> StateChanged;
public event Action<MissionResult> MissionFinished;
public float GoalTolerance => goalTolerance;
public float DistanceToGoal => m_Evaluator.DistanceToGoal;   // +Infinity before the first sample
public MissionRequest CurrentRequest => m_Machine.Request;    // SpawnId, GoalId, Scenario, Seed
public static event Action<double, double, double, string, bool> GoalPublished;   // GoalPublisher
public static SimLocations Current { get; }                   // SimLocations
```

Project specifics
- Unity-only visuals: nothing here touches ROS topics or the README topic table. The goal in map frame (FLU) vs Unity (RUF) is already resolved in
  `SimLocation.position` (Unity) so markers don't need `To<FLU>()`.
- `DeliveryBot.prefab` is protected (written by the setup window). The robot cameras' culling masks live in the prefab; a prefab change would have to be done
  by `DeliveryBotSetupWindow.ConfigureRobot`, or at runtime in the camera scripts (`SimCameraChannel.Configure`, `StereoCameraPublisher`, `CameraPanel`).
- `MissionMarkers` would live in Assembly-CSharp (needs `MissionController`, `MinimapPanel`); pure data logic (e.g. ring radius, colour per state, label text)
  could go in `DeliveryBot.Mission`. Code under test needs its own asmdef.
- Assets touched through the Editor: `Scenes/CitySim.unity` (new component), `ProjectSettings/TagManager.asset` (layer), maybe `UI/Panels/MinimapPanel.prefab` /
  `UI/SimHUD.prefab` (spawn icon needs no prefab change if drawn through the existing graphic).
- Edit hotspot: the HUD prefabs are generated by `Editor/SimHudPrefabBuilder.cs` and `MinimapPanelPrefabBuilder.cs`; hand edits are overwritten on rebuild.
- Gizmos: `SimLocations` draws spawn (green) and goal (red) gizmos in the Scene view (`GizmoRadius = 0.3`); this stays independent of the runtime markers.
- Frames: Unity RUF. Map Y is Unity −X.
- No dependencies for text: `UnityEngine.UI.Text` is used throughout the HUD (e.g. `MissionSetupPanel`); no TextMeshPro usage was checked in the repo
  (`grep` of `TMPro` still to be confirmed in planning). World-space text without TMP would use `TextMesh` (built-in, needs a font asset, any `Font`).
- URP: minimap camera uses `GetUniversalAdditionalCameraData()` (`MinimapPanel.cs:394`), so the project is URP; "Unlit with emission" in the issue means a URP/Unlit
  shader material (created at runtime with `Shader.Find`, which needs the shader to be included in a build; not an issue in the Editor/Play mode).
- Result panel timing: `Finished` is reported and the panel shows one frame later, so a "pulse before summary" has no gap today.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs` — only geometry; unaffected unless `MinimapGeometry` is extended.
- `Assets/DeliveryBot/Tests/Editor/Mission/*` (`MissionSetupModelTests`, `MissionStateMachineTests`, `MissionEvaluatorTests`) — cover the state/selection logic;
  at risk only if the model or machine gets new events.
- `Assets/DeliveryBot/Tests/Editor/Locations/*` — `SimLocations`; at risk if its data changes.
- `Assets/DeliveryBot/Tests/Editor/OccupancyMapExportTests.cs` — map export; a new layer or object must not change it (no collider). Not run during research.
- No existing test covers `MinimapPanel`, `MinimapMarkerGraphic`, `PlanPathOverlay`, or any camera culling; the "no marker in `/scan` or images" criterion has no automated check.
  Play-mode checks are manual (collected in `## Manual checks`).

## External constraints

- Unity 6.3 / URP; physics at 50 Hz (`DistanceToGoal` updates on the fixed step, so the label's distance changes at 50 Hz at most).
- Layer cap: 32 layers, 10-31 free. A new layer has to be added to `TagManager.asset` (the setup window already does this for `Robot`).
- Domain reload during Play clears the ROS connection; not relevant for this change.
- Play mode only advances while Unity is focused, so visual verification needs a focused Editor.
- Unity MCP / CLI checks require the Editor open on this project.

## Open questions (answered below)

1. Where should the layer be created: by the setup window's `EnsureLayer` (needs changing the protected-path-adjacent `DeliveryBotSetupWindow.cs`, allowed since it is
   not protected) or by a one-time edit of `TagManager.asset` listed in the plan?
2. How should the robot cameras exclude the layer: at runtime in `SimCameraChannel.Configure` / `StereoCameraPublisher` / `CameraPanel` (no prefab change), or
   through the setup window re-saving the prefab? (The prefab itself may not be edited by hand.)
3. Which camera is the "main/overview camera" — `FollowCamera`'s camera (the HUD's 3D view)? Should the markers be visible in the maximised minimap's city image
   (exclude from the minimap camera) or only drawn as icons there? (The issue asks for icons; this implies exclusion of the layer from the minimap camera.)
4. "Visible behind buildings": a beam that is tall enough is visible above buildings, but if it must show through them, the unlit material needs `ZTest Always`
   / a custom shader. Which is wanted? (Any height value depends on the city's tallest building, not looked at.)
5. Arrival feedback vs result panel: should `MissionResultPanel` wait (e.g. 1 s) before showing, or should the pulse run behind/alongside the panel? The first one
   touches `MissionResultPanel.cs` and widens the scope.
6. The spawn marker while Running: fade out or disappear? And while Finished, does the goal marker stay until Setup is entered again?
7. Setup selection source: add a selection-changed event (and a public read of the current selection) on `MissionSetupPanel`, or have `MissionMarkers` read it via
   some other path? Both change `MissionSetupPanel.cs`.
8. Minimap goal icon already exists (green); is the goal icon colour supposed to match the new pillar colour (and what is "the same colours" for spawn: green ring)?
   The goal marker colour in 3D vs the minimap's `goalColor` (green) can clash with the green spawn ring.
9. Should free drive mode (overlay closed, state Setup) show the last selected markers?

## Answers (user, 2026-12-08)

1. Layer `SimOverlay` is added by editing `ProjectSettings/TagManager.asset` (listed in the plan), not through the setup window.
2. Robot cameras (SimCameraChannel, StereoCameraPublisher depth camera, CameraPanel stand-ins) exclude the layer at runtime; no prefab change.
3. The minimap camera excludes `SimOverlay` too; the minimap shows only the icons.
4. Markers are not visible through buildings; they are for the user's orientation only (so a plain depth-tested unlit material, no `ZTest Always`).
5. `MissionResultPanel` is unchanged: it opens as before. The arrival feedback must not delay it (it runs at the same time, if at all visible).
6. Spawn marker is hidden while Running; the goal marker stays (also in Finished).
7. Add a selection-changed event (and a readable selection) on `MissionSetupPanel`.
8. Goal marker orange; the goal-tolerance ring orange and semi-transparent. Spawn ring stays green. Note: the minimap's `cyclistColor` is already orange
   (`MinimapMarkerGraphic.cs`, `(1, 0.55, 0.05)`), and `goalColor` there is green, so the minimap goal icon colour has to change to the same orange; a clash with the
   cyclist icons is possible and has to be resolved in the plan (e.g. different shape or a slightly different cyclist colour).
9. Free drive shows no markers. Visibility rule: markers are shown in Setup only while the setup overlay is open, in Running, and in Finished (including when the
   result panel is minimised/dismissed). After "New mission" (return to Setup) plus "Free drive", no markers. (The panel's free-drive flag is private in
   `MissionSetupPanel.m_FreeDrive`; the new event/state needs to expose it, to be settled in planning.)

10. Correction to 8 (user, later): the goal marker, its tolerance ring and the minimap goal icon are **red** (not orange), which avoids the clash with the orange
   cyclist icons. The tolerance ring is semi-transparent red. Spawn stays green. The free-drive flag exposure is left to the plan.

## Drive-by observations

- `MinimapPanel.excludedLayers` and `FollowCamera.excludedLayers` are empty in the scene/prefab; no one uses them today.
- The README (`:274-276`) claims the waypoint objects stay "out of LiDAR, cameras and the map export" because they are empty; this stays true for the points, but the
  text should mention the markers after this change.
- `MissionResultPanel` shows the panel on the next `Update` after `Finished`; this is by design (comment at `:158`), but leaves no animation window.
