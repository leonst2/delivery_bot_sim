# Plan — 57-goal-spawn-markers

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Make the spawn and goal of a mission visible to the audience (issue #57). A new runtime `MissionMarkers` MonoBehaviour builds a green spawn ring and a red goal pillar with a semi-transparent red goal-tolerance ring and a billboard label (goal name + remaining distance) from primitive meshes and runtime-created unlit materials. All markers sit on a new layer `SimOverlay` (layer 10, added to `ProjectSettings/TagManager.asset`), have no collider and are excluded at runtime from the robot cameras (stereo, depth ground truth, mono/side, camera-panel stand-ins) and from the minimap camera. Visibility follows the decided rules: markers show in Setup only while the setup overlay is open (selection preview), the spawn marker hides in Running, the goal marker and tolerance ring stay in Running and Finished (also while the result panel is dismissed), and nothing shows in free drive or without a mission context. Reaching the goal gives a short colour/pulse feedback that runs in parallel; `MissionResultPanel` stays unchanged.

`MissionSetupPanel` gets a selection-changed event and read access to the current selection and the free-drive flag. The minimap draws spawn (green) and goal (red) icons from the same data; the goal icon colour changes from green to red. Pure decision logic (visibility rule, label text, pulse curve) lives in `DeliveryBot.Mission` with EditMode tests. `PlanPathOverlay` stays as is (follow-up).

## Tasks

### T1: Add marker visibility and label logic

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionMarkerLogic.cs`

A pure helper in `DeliveryBot.Mission` (no Unity scene access). From the mission state, whether the setup overlay is open, whether free drive is active, and whether a spawn and a goal are known, it returns which of spawn marker, goal marker and tolerance ring are visible, following the rules in the summary (including Finished with a dismissed result panel, and the "New mission then free drive shows nothing" case, which means free drive in Setup hides everything while Finished keeps the markers). It also formats the label text (goal display name plus the remaining planar distance, with a placeholder while the distance is infinite) and provides the arrival-pulse curve (time since arrival to a scale/blend factor). Tests are in T2.

### T2: Add tests for marker logic

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionMarkerLogicTests.cs`

EditMode tests covering the visibility table for every state combination (Setup with overlay open/closed, Setup in free drive, Running, Finished, missing spawn/goal), label text for normal, zero and infinite distance, and the pulse curve at start, middle, end and after the end.

### T3: Expose selection and free-drive state on the setup panel

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

Add a public event raised whenever the chosen spawn, the chosen goal, the overlay visibility or the free-drive flag changes, plus read-only properties for the selected spawn and goal (id and Unity/map pose, or none), whether the overlay is currently open, and whether free drive is active. The event is raised outside the controller's finishing guard (like the existing handlers, it only flags or reads). No behaviour change for the existing flow. Tests included: the panel is a MonoBehaviour without existing tests; the logic stays in `MissionSetupModel`, which is unchanged.

### T4: Add the SimOverlay layer

- **Status**: done
- **Category**: chore
- **Depends on**: none
- **Files**: `ProjectSettings/TagManager.asset`

Name the free user layer 10 `SimOverlay`, edited through the Editor or `SerializedObject` so Unity writes it (not a hand edit of a stale file). No other project settings change; collision matrix entries are not needed because the markers have no colliders.

### T5: Add overlay layer helper and exclude it from robot cameras

- **Status**: pending
- **Category**: implementation
- **Depends on**: T4
- **Files**: `Assets/DeliveryBot/Scripts/SimOverlayLayer.cs`, `Assets/DeliveryBot/Scripts/SimCameraChannel.cs`, `Assets/DeliveryBot/Scripts/CameraPanel.cs`

A small static helper exposes the layer name, index (resolved by name, tolerant of a missing layer) and mask, plus a method that removes the layer from a camera's culling mask. `SimCameraChannel.Configure` applies it, which covers the stereo left/right, the mono/side cameras and the depth ground-truth camera (created through `Configure`). `CameraPanel`'s side stand-in cameras apply it after `CopyFrom` of the main camera, since the copy inherits the main camera's mask (which must keep rendering the markers). No prefab change. If a camera is not created through these paths, the implementer reports it instead of widening the file list. Tests included: pure mask maths is trivial; the "no marker in the images" check is manual.

### T6: Add MissionMarkers behaviour

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1, T3, T5
- **Files**: `Assets/DeliveryBot/Scripts/MissionMarkers.cs`

A MonoBehaviour in Assembly-CSharp that builds the visuals once at runtime on `SimOverlay`, collider-free: a green ground ring for the spawn, a tall red pillar (visibly above the buildings but depth-tested, so not shown through them) and a semi-transparent red ground ring with radius `MissionController.GoalTolerance`, using runtime-created URP unlit materials with emission, no extra assets. It finds `MissionController`, `MissionSetupPanel` and `SimLocations.Current`, subscribes to `StateChanged`, `MissionFinished` and the new setup selection event, and applies the visibility from `MissionMarkerLogic`: positions follow the selection in Setup, the request's spawn and goal in Running and Finished. On `MissionFinished` with a reached outcome the goal marker plays the short colour/pulse feedback (to a lighter or green tone) without delaying anything else. A `TextMesh` label above the goal (built-in font, no new dependency) shows the display name and remaining distance from `MissionController.DistanceToGoal`, turned towards the camera each frame; if the built-in text turns out to need an asset or package, the label is dropped and reported rather than expanded. It also exposes the current visible spawn and goal poses (map frame) and a change event for the minimap (T8). Handlers only read state (no controller calls inside events). Tests included: decisions are in T1/T2; visuals are checked manually.

### T7: Draw spawn and goal icons in the minimap graphic

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs`

Add data and drawing for a mission spawn icon (green) and a mission goal icon (red, same colour as the 3D goal), and change the existing goal colour from green to red (and the faint pending colour accordingly) so it matches; the cyclist icons keep their orange. Sizes use the existing canvas-unit fields. No new dependency.

### T8: Feed the minimap from MissionMarkers and hide the layer from its camera

- **Status**: pending
- **Category**: implementation
- **Depends on**: T5, T6, T7
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`, `Assets/DeliveryBot/UI/Panels/MinimapPanel.prefab`, `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs`

The minimap subscribes to the `MissionMarkers` change event and pushes the visible spawn and goal poses into the graphic, marking the markers dirty. It adds `SimOverlay` to the layers removed from `m_ViewLayers` so the city image never contains the 3D markers. A goal already published to the executive at the same spot as the mission goal is not drawn twice (a small tolerance). If no `MissionMarkers` exists, behaviour is unchanged. Plan extension (user-approved during execution): the generated prefab serializes the old green `goalColor`/`pendingGoalColor`, which override the new code defaults from T7, so the two colour values are changed to the same red in the prefab (textual edit, Unity unreachable) and, if the prefab builder sets them, in `MinimapPanelPrefabBuilder.cs`. Tests included: no testable pure logic here beyond the existing `MinimapGeometry`.

### T9: Add MissionMarkers to the CitySim scene

- **Status**: pending
- **Category**: chore
- **Depends on**: T6, T8
- **Files**: `Assets/DeliveryBot/Scenes/CitySim.unity`

Add one GameObject with `MissionMarkers` to `CitySim` (next to the mission controller and the setup panel) through the Editor, with its references assigned or left to auto-find. The scene already carries `PlanPathOverlay` and the minimap; they stay untouched.

### T10: Update documentation

- **Status**: pending
- **Category**: docs
- **Depends on**: T9
- **Files**: `README.md`, `Assets/DeliveryBot/UI/README.md`

Update the "Spawn and goal points" section (the empty points still stay out of LiDAR, cameras and the map export; the runtime markers are on layer `SimOverlay` and are hidden from robot cameras and the minimap camera), document `MissionMarkers`, the visibility rule, the colours and the minimap icons, and note the new setup-panel event in the UI README. Mention that `PlanPathOverlay` can move to `SimOverlay` later.

## Execution batches

| Batch | Tasks      | Strategy   | Notes                                                                    |
| ----- | ---------- | ---------- | ------------------------------------------------------------------------ |
| B1    | T1, T3, T4, T7 | parallel | Disjoint files; run one after another because of Unity (Mode B)         |
| B2    | T2, T5     | parallel   | T2 needs T1, T5 needs T4; disjoint files                                 |
| B3    | T6         | sequential | Needs the logic, the setup event and the layer helper                    |
| B4    | T8         | sequential | Needs the markers' change event and the graphic                          |
| B5    | T9         | sequential | Scene edit after the components compile                                  |
| B6    | T10        | sequential | Docs last, once names and behaviour are final                            |

## Critical path

T4 → T5 → T6 → T8 → T9 → T10 (6 tasks)

## Manual checks

- [ ] T6 – CitySim, Play, setup overlay open – change spawn and goal in the dropdowns – green spawn ring and red goal pillar jump to the points at once; the goal shows a name and distance label.
- [ ] T6 – CitySim, Play – start a mission – spawn marker disappears, goal pillar stays, a semi-transparent red ring with the goal tolerance radius is visible around the goal.
- [ ] T6 – CitySim, Play – drive into the goal zone – goal marker shows the short arrival feedback and the result panel opens as before, without delay.
- [ ] T6 – CitySim, Play – dismiss the result panel (Free drive / minimise) – markers stay; click New mission then Free drive – no markers visible.
- [ ] T6 – CitySim, Play – move the overview camera behind a building – the pillar is hidden by the building (not drawn through it) but visible above it.
- [ ] T5 – CitySim, Play with the ROS stack – look at the camera panel and the stereo/side images – no marker is visible; `ros2 topic echo /scan` / the LiDAR panel show no hit on the markers.
- [ ] T8 – CitySim, Play – open the minimap (also maximised) – green spawn and red goal icons are drawn, the city image contains no 3D marker, cyclist icons stay orange.
- [ ] T4 – Editor – check `ProjectSettings/TagManager.asset` and the Layers dropdown – `SimOverlay` is layer 10 and the map export result is unchanged.

## Out of scope

- Moving `PlanPathOverlay` onto `SimOverlay` (follow-up).
- Delaying the result panel for the arrival animation (decision: unchanged).
- Showing markers through buildings (decision: depth-tested).
- Editing `DeliveryBot.prefab` or the setup window (cameras are handled at runtime).
- Any change in `ros2_ws/src/delivery_bot_core` or the ROS topic table.
- Automated tests for visuals and culling (manual checks above).

## Rollback strategy

Revert the session's commits. The new layer name in `TagManager.asset` is harmless if it stays. Removing the `MissionMarkers` object from `CitySim` alone disables all markers, because the minimap and the setup panel additions are inert without it.
