# Plan — 79-hud-redesign

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Implements issue #79 with Option A (brainstorm.md) and the answers in research.md: the camera views move into a right-edge column of about 24 % of
the screen width, the 3D view gets the centre back (`robotViewportX` 0.51), and every panel and the status bar use one dark-glass style defined once in
`HudBuilderUtil` (legacy `Text`, no TextMeshPro). All layout and style changes go through the builders; the prefabs and `CitySim.unity` are then
regenerated. Panel logic changes only in `CameraPanel` (view set) and `FollowCamera` (default value). Collapse / clean-view is a follow-up.

## Tasks

### T1: Define the shared HUD style in the builder and runtime helpers

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Editor/HudBuilderUtil.cs`, `Assets/DeliveryBot/Scripts/HudPanelUtil.cs`

Add one style definition to `HudBuilderUtil`: palette (glass panel background, header bar, border, text, dimmed text, one accent colour, warning/error),
corner radius, padding, font sizes, and factory helpers for a styled panel (background plus subtle border), a header bar with an upper-case title, a key
badge or label such as "(V)" for buttons, and a styled button with a consistent active-toggle highlight. Existing helpers (`CreateButton`,
`CreateDropdown`, `CreateInputField`, `CreateText`) take their colours from this definition. The panel and button factories add no new runtime component.

`HudPanelUtil.HighlightButton` keeps its signature but its active and idle colours are aligned with the new palette, so builder and runtime highlight the
same way. The style has to work with legacy `Text` only; "small caps" is done by upper-casing in the builder. Tests included: no logic to unit test; the
visual result is covered by the manual checks.

### T2: Restyle the HUD shell and move the slots

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs`

Move `CameraSlot` to the right-edge column (about x 0.76–0.99, same vertical range as the left slots) and keep `LidarSlot` and `MinimapSlot` as they are.
All slot names stay unchanged. Slot backgrounds, the placeholder labels and the status bar use the T1 style; the status bar gets the matching background,
monospace-looking number formatting is not possible with legacy `Text`, so only colour and spacing change. Replace the builder's private copies of
`CreateText`, `Stretch` and `CreateRectObject` with the `HudBuilderUtil` ones. `OverlaySlot` stays full-screen with its own canvas, unchanged.

Tests included: layout is checked manually at three aspect ratios (see Manual checks).

### T3: Lay out the camera panel as a vertical column and adapt the view set

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Editor/CameraPanelPrefabBuilder.cs`, `Assets/DeliveryBot/Scripts/CameraPanel.cs`

Replace the horizontal feed layout with a `VerticalLayoutGroup` so the visible feeds stack in the column, using the T1 style for the panel, header, feed
titles and captions. The six wide buttons become a compact control row (two rows or short labels with key hints) that fits a ~24 % column. Keep the
`FeedView` and button field names used by the builder/panel interface, and keep the detection markers working (they depend on the image rect, not on the
layout direction).

View set: Stereo shows left over right; Disparity shows the left feed and the disparity feed; Side shows left side, right side and the stereo left feed.
Every view therefore has at least two tiles visible. The single-feed Stereo L / Stereo R views are removed from the cycle and their buttons from the
builder, and `V` still cycles the remaining views. Stand-in cameras still render only while their view is shown, and there are no new per-frame
allocations. Tests included: no EditMode test covers `CameraPanel`; the view cycle, markers and cost are checked manually.

### T4: Restyle the LiDAR and minimap panel builders

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Editor/LidarPanelPrefabBuilder.cs`, `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs`

Apply the T1 header, panel background, button style and key hints (`L`, `M`, `N`) to both panels. The minimap's maximized background and backdrop colours use
the shared palette, and the maximized layout (centred, 90 % of the shorter side, dim backdrop) is unchanged. No change to `LidarPanel.cs` or
`MinimapPanel.cs`. Tests included: the maximize, costmap overlay and path overlay are checked manually.

### T5: Restyle the mission overlay builders

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`, `Assets/DeliveryBot/Editor/MissionResultPanelPrefabBuilder.cs`

Give the centred modal windows the shared window style (background, header bar, button and highlight colours, error colour from the palette) so #54, #56
and #57 look like the rest of the HUD. Structure, field names and behaviour stay as they are; the overlays already live in `OverlaySlot`, so no layout
change is needed. Tests included: visual check only.

### T6: Move the follow camera's robot position to the centre

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/FollowCamera.cs`

Change the `robotViewportX` default to 0.51 (the middle of the free region between the 27 % left panels and the 76 % camera column) and rewrite its
tooltip so it no longer hard-codes the old HUD geometry. `FollowMath.YawForViewportX` is untouched, so the existing `FollowMathTests` stay valid. The
serialized value in `CitySim.unity` is updated in T7, because a script default does not change an existing scene instance.

### T7: Rebuild the panel prefabs, the HUD and the scene value

- **Status**: done
- **Category**: chore
- **Depends on**: T2, T3, T4, T5, T6
- **Files**: `Assets/DeliveryBot/UI/Panels/CameraPanel.prefab`, `Assets/DeliveryBot/UI/Panels/LidarPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MinimapPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MissionResultPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`, `Assets/DeliveryBot/Scenes/CitySim.unity`

With `CitySim.unity` open, run the panel builders (Camera, LiDAR, Minimap, Mission Setup, Mission Result) and then Build Sim HUD, in that order, so the
HUD nests the fresh panels. Set `robotViewportX` to 0.51 on the scene's follow camera through the Editor (the HUD builder doesn't touch it) and save the
scene. Check the diffs: discard unrelated RectTransform override noise on the SimHUD instance in `CitySim.unity`, and confirm the compile console is
clean and the EditMode tests pass (`unity command run_tests editor --timeout 400 --format json`).

### T8: Update the UI documentation

- **Status**: done
- **Category**: docs
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/UI/README.md`, `README.md`

Update the slot table and the "Centre-left area" row in `Assets/DeliveryBot/UI/README.md`, the camera panel view table (new view set and column layout),
the panel sections where labels or key hints changed, and a short "Visual style" section pointing at `HudBuilderUtil` as the single place for colours,
fonts and spacing. Update the "UI layout" table in the root `README.md` (`CameraSlot` is no longer the right half) and any other mention of the old
layout, including the stale "preserve panel prefabs" paragraph if it is touched. The before/after screenshots go into the PR, not into the repo.

### T9: Increase the corner radius of all rounded HUD elements

- **Status**: done
- **Category**: implementation
- **Depends on**: T8
- **Files**: `Assets/DeliveryBot/Editor/HudBuilderUtil.cs`

Follow-up after the user's Play-mode review (2026-12-09): the HUD still looks old-school; the corners of buttons and panel slots should be rounder. Raise the corner radius in the shared style: lower `CornerPixelsPerUnit` (a lower value gives a larger radius with the built-in sliced sprite; the current 2.5 gives about 4 px, aim for about 9–10 px on the 1920×1080 canvas) and make sure every rounded element built through `HudBuilderUtil` follows it: `CreatePanel` (slots, windows), `CreateButton`/`CreateStyledButton`, and the legacy dropdown and input field helpers, so the controls in the mission overlays are rounded too. Check that small elements (28 px buttons, the 26 px header bar inside a rounded panel) still look right with the larger radius, for example by rounding the header bar's top corners consistently with the panel or keeping it clear of the corner. Tests included: visual check only.

### T10: Align the mission setup and result overlays with the shared style

- **Status**: done
- **Category**: implementation
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`, `Assets/DeliveryBot/Editor/MissionResultPanelPrefabBuilder.cs`

The user finds the "New mission" and result panels still different from the rest of the HUD. Give both windows the same look as the HUD panels: the same header bar treatment (the result window currently has none; its script-bound heading has to become the header's title or sit in a header band, without renaming or removing the `headingText` field and without editing `MissionResultPanel.cs`), consistent padding and spacing, rounded controls from T9, and a clear primary-action button (accent colour for Start / New mission, idle style for secondary buttons) using the shared button helpers. Keep all field names, wiring, sizes that scripts rely on and the centred modal behaviour. If the result window's heading cannot be integrated without a script change, stop and report instead of editing the script. Tests included: visual check only.

### T11: Rebuild the prefabs and scene again and update the style docs

- **Status**: done
- **Category**: chore
- **Depends on**: T10
- **Files**: `Assets/DeliveryBot/UI/Panels/CameraPanel.prefab`, `Assets/DeliveryBot/UI/Panels/LidarPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MinimapPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MissionResultPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`, `Assets/DeliveryBot/Scenes/CitySim.unity`, `Assets/DeliveryBot/UI/README.md`

Run the five panel builders and then Build Sim HUD from the CLI as in T7, with `CitySim.unity` open, and keep the scene change limited to the SimHUD instance (do not touch `robotViewportX`, which is already 0.51). Update the "Visual style" section of `UI/README.md` so it names the corner radius setting and says the result window now has a header like the setup window. Compile and EditMode checks as in T7.

## Execution batches

| Batch | Tasks            | Strategy   | Notes                                                          |
| ----- | ---------------- | ---------- | -------------------------------------------------------------- |
| B1    | T1               | sequential | Style definition; T2–T5 build on it                            |
| B2    | T2, T3, T4, T5, T6 | parallel | Disjoint files; Mode B runs them one after another             |
| B3    | T7               | sequential | Regenerates prefabs and scene from the final builders          |
| B4    | T8               | sequential | Docs describe the rebuilt layout                               |
| B5    | T9               | sequential | Follow-up: larger corner radius in the shared style            |
| B6    | T10              | sequential | Follow-up: mission overlays match the HUD                      |
| B7    | T11              | sequential | Follow-up: rebuild prefabs and scene, update style docs        |

## Critical path

T1 → T3 → T7 → T8 (4 tasks)

## Manual checks

Unity must be the focused app for Play mode. Compile console and EditMode tests are checked in T7.

- [ ] T7 – `CitySim.unity` – Play at 16:9 (1920×1080) – camera column is at most ~25 % of the width, left panels unchanged in size, centre of the screen free
- [ ] T7 – `CitySim.unity` – Game view at 16:10 and 21:9 – no overlap, text readable, status bar texts not clipped, tiles keep their aspect ratio
- [ ] T3 – `CitySim.unity` – press `V` repeatedly – cycles Stereo, Disparity, Side; every view shows at least two feeds; captions and detections markers still work
- [ ] T3 – `CitySim.unity` – watch the Profiler or frame time with the panel on – no new per-frame allocations, frame time as before
- [ ] T6 – `CitySim.unity` – Play with `C` follow on – the robot sits in the free centre (not behind the camera column or the left panels)
- [ ] T4 – `CitySim.unity` – `N`, `M`, and the plan overlay – maximized minimap is centred over a dimmed HUD, costmap overlay and path line up with the map
- [ ] T4 – `CitySim.unity` – `L` – LiDAR source cycles; highlight style of active toggles matches the other panels
- [ ] T5 – `CitySim.unity` – open the mission setup overlay and finish a mission – overlays are centred, match the style, and panels don't move
- [ ] T8 – PR – before/after screenshots at 16:9 attached (captured by the user)

## Out of scope

- Per-panel collapse and a "clean view" key (follow-up issue).
- TextMeshPro and custom or monospace fonts (the project has no TMP; legacy `Text` only).
- Resizing the LiDAR and minimap panels.
- A unit-tested layout helper (no existing test asmdef covers the HUD; layout is verified manually).
- Research drive-bys: duplicated helpers beyond `SimHudPrefabBuilder`, status-bar truncation at narrow aspect ratios beyond what the 16:10 check shows.

## Rollback strategy

Revert the PR. The prefabs and the scene are generated, so reverting the commits restores the old layout; there is no data migration. If only the
camera column is a problem, restore the old `CameraSlot` anchors and the horizontal layout in the two camera files and rebuild.
