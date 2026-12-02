# Plan — 70-minimap-maximize

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

The minimap gets a maximize/restore toggle (button in its bar, key `N`). Maximized, the existing panel moves to
the top of the HUD canvas, centred at 90 % of the shorter side, above a dim backdrop that blocks clicks to the HUD
and restores on click. Click-to-goal works unchanged, and `restoreAfterGoal` (default on) shrinks it back after a
goal. The city image is re-rendered when the maximized map needs more pixels than the texture has. The click
mapping and the maximized size become pure, tested helpers.

## Tasks

### T1: Add the click-mapping and maximized-size helpers with tests

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`, `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs`

Two pure helpers in `MinimapGeometry`:
- `LocalToNormalized`: a local point in a rect → normalized position, and whether it is inside.
- `MaximizedSize`: the canvas size and a fraction → the maximized square.

EditMode tests cover a small (~400 px) and a maximized (~970 px) rect: corners, centre, outside, and a map → screen
→ map round trip within one 0.05 m cell. `MaximizedSize` is tested on 16:9, 4:3 and portrait canvases.

### T2: Maximize and restore in MinimapPanel

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

New fields:
- `maximizeButton`, `maximizeBackdrop` (set by the builder)
- `maximizeKey` (`N`)
- `maximizedFraction` (0.9)
- `restoreAfterGoal` (true)

Behaviour:
- **Maximize:** save the RectTransform state; reparent the backdrop and the panel to the root canvas (backdrop just
  below the panel); centre the panel at `MaximizedSize`.
- **Restore:** put the state back and hide the backdrop. Clicking the backdrop restores.
- **Sharpness:** if the maximized map's pixel size exceeds the texture, request a sharper render (capped at 4096).
- **Labels:** the button reads "Maximize (N)" / "Restore (N)" and is highlighted while maximized. The title hints
  at `N`.
- **Click mapping:** `TryScreenToMap` uses `LocalToNormalized`.

### T3: Build the button and backdrop in the prefab builder and rebuild the HUD

- **Status**: done
- **Category**: implementation
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs`, `Assets/DeliveryBot/UI/Panels/MinimapPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`, `Assets/DeliveryBot/Scenes/CitySim.unity`, `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

The builder adds the "MaximizeButton" to the button bar and a stretched, inactive "MaximizeBackdrop" (black,
alpha 0.6, raycast target). It wires both to the panel. The panel's dark background belongs to `MinimapSlot`, so the
builder also adds an inactive "MaximizedBackground" image as the panel's first child, which the panel switches on
only while maximized (a new reference field in `MinimapPanel`; added to this task's files during execution). Run Build Minimap Panel and then Build Sim HUD with CitySim
open; the latter re-saves the scene.

### T4: Document the maximize toggle

- **Status**: done
- **Category**: docs
- **Depends on**: T3
- **Files**: `README.md`

Add to the UI layout table's minimap row: the button, `N`, the backdrop click and restore after a goal.

### T5: Add the follow-camera pose math with tests

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CameraFollow/FollowMath.cs`, `Assets/DeliveryBot/Scripts/CameraFollow/DeliveryBot.CameraFollow.asmdef`, `Assets/DeliveryBot/Tests/Editor/CameraFollow/FollowMathTests.cs`, `Assets/DeliveryBot/Tests/Editor/CameraFollow/DeliveryBot.CameraFollow.Tests.asmdef`
- **Creates directory**: true

Added on request for [delivery_bot_sim#72](https://github.com/leonst2/delivery_bot_sim/issues/72) (third-person
follow camera), in this branch to share one CI run. Pure functions in their own asmdef, so they can be tested:
- the desired camera position behind and above the robot, and the look-at point ahead of it, from the robot's
  position and heading
- the frame-rate independent smoothing factor
- the teleport check

### T6: Follow the robot with the main camera in CitySim

- **Status**: done
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/FollowCamera.cs`, `Assets/DeliveryBot/Scenes/CitySim.unity`

A `FollowCamera` MonoBehaviour on CitySim's `Main Camera`. It finds the robot (`DeliveryBotDrive.Root`) and follows
it in `LateUpdate` with smoothing, snapping after a teleport. A sphere cast against static colliders keeps it out
of buildings. `C` toggles between follow and the original fixed overview. Same camera object, so `CameraPanel`'s
`Camera.main` stand-in keeps working.

### T7: Document the follow camera

- **Status**: done
- **Category**: docs
- **Depends on**: T6
- **Files**: `README.md`

Describe the follow camera and the `C` toggle in the README's UI section.

## Execution batches

| Batch | Tasks | Strategy   | Notes                                       |
| ----- | ----- | ---------- | ------------------------------------------- |
| B1    | T1    | sequential | Pure helpers and tests first                |
| B2    | T2    | sequential | Panel behaviour, uses T1                    |
| B3    | T3    | sequential | Builder and prefab/scene rebuild (Editor)   |
| B4    | T4    | sequential | Docs                                        |
| B5    | T5    | sequential | #72: pose math and tests                    |
| B6    | T6    | sequential | #72: component and scene                    |
| B7    | T7    | sequential | #72: docs                                   |

## Critical path

T1 → T2 → T3 → T4 (4 tasks); T5 → T6 → T7 (3 tasks)

## Manual checks

- [ ] T3 – CitySim, Play – press N, then click the Maximize button – the map is centred and large, the HUD behind
  it is dimmed, and the 3D view keeps rendering
- [ ] T3 – CitySim, Play, maximized – click a goal (and drag) – `/goal_pose` lands at the clicked spot, and the
  panel restores
- [ ] T3 – CitySim, Play, maximized – click the backdrop – the panel restores to `MinimapSlot`
- [ ] T3 – CitySim, Play, maximized – press M, watch the plan – the costmap overlay and plan line are aligned with
  the city; the city image is sharp

- [ ] T6 – CitySim, Play – drive (keyboard or a goal) – the camera follows behind the robot smoothly, also in
  reverse and in turns, without entering buildings
- [ ] T6 – CitySim, Play – press C twice – fixed overview, then follow again

## Out of scope

- Zoom and pan inside the maximized map (follow-up noted in the card).
- Interaction with the mission setup overlay (sim#54); it isn't merged yet.

## Rollback strategy

Revert the PR, rebuild the panel and the HUD with the builders.
