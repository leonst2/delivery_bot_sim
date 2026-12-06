# Plan — 54-mission-setup-overlay

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

A centered modal "Mission setup" overlay in the HUD, shown at Play start and on every entry to `MissionController` state `Setup`. The user
picks Spawn, Goal, Scenario ("none" + the JSON scenarios) and Seed, sees the ROS connection state and presses Start, or presses "Free
drive" to hide it without a mission (`O` brings it back while in `Setup`). The overlay lives in a new full-screen HUD slot with its own
nested Canvas (override sorting, own `GraphicRaycaster`) and a dimmed, click-blocking backdrop, so it draws above everything including the
maximized minimap while the 3D view keeps rendering. It talks only to `MissionController`: `StartMission`, `StateChanged`, `LastError` and
a new `PreviewSpawn(spawnId)` that resets the robot immediately (no grid wait, no scenario, no goal) when the spawn changes. A static
`HudInput` gate blocks the robot keyboard drive and the hotkeys `V L M N C P` while the overlay is open (`Esc` stays ungated). The
testable rules (defaults, seed parsing incl. the uint range, spawn-goal distance rule with hint text, keep-last-choice) are a pure class in
`DeliveryBot.Mission` with EditMode tests. No topic or contract changes.

## Tasks

### T1: Add the pure mission-setup model

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionSetupModel.cs`

A plain C# class in the existing `DeliveryBot.Mission` asmdef, free of `UnityEngine.UI` and `SimLocations` (it is fed plain data: lists of
ids/names/positions as simple values, the goal tolerance). It holds the current choice: defaults are the first spawn, the first goal,
scenario "none" and seed 42; it parses and validates the seed text (decimal, non-empty, within the `uint` range, no sign/whitespace
tricks) and exposes the parsed value or a validation message; it decides whether Start is allowed (valid seed, a spawn and a goal chosen,
goal farther than the goal tolerance from the spawn, planar distance) and returns a hint text for the reason Start is disabled
(too close / invalid seed). It keeps the last choice when the lists are refilled (by id; falls back to the defaults when the id vanished).
Why: the rules are the only part of the overlay that can be tested without Play mode.

### T2: Test the mission-setup model

- **Status**: done
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionSetupModelTests.cs`

Uses the existing `DeliveryBot.Mission.Tests` asmdef. Cases: defaults (first spawn/goal, "none", seed 42), seed parsing (valid, 0, `uint.MaxValue`,
`uint.MaxValue + 1`, negative, empty, letters, decimal point), distance rule at its edges (exactly the tolerance disables, just above
enables, hint text names the cause), seed error disables Start with its own hint, keep-last-choice after refilling lists with and without
the id still present, empty spawn or goal lists disable Start.

### T3: Add the HudInput keyboard gate and honour it in the robot keyboard drive

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/HudInput.cs`, `Assets/DeliveryBot/Scripts/DeliveryBotKeyboardDrive.cs`

`HudInput` is a small static class in Assembly-CSharp with one flag for "keyboard blocked by the HUD" (default open, so nothing changes
without an overlay). `DeliveryBotKeyboardDrive` treats a blocked gate exactly like "no key held": if it was driving it sends one stop,
then stays silent, which follows the "command sources must not fight" rule and leaves no command latched. The prefab (protected) is not
touched; only the script changes.

### T4: Honour the gate in the panel and overlay hotkeys

- **Status**: done
- **Category**: refactor
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/CameraPanel.cs`, `Assets/DeliveryBot/Scripts/LidarPanel.cs`, `Assets/DeliveryBot/Scripts/MinimapPanel.cs`, `Assets/DeliveryBot/Scripts/FollowCamera.cs`, `Assets/DeliveryBot/Scripts/PlanPathOverlay.cs`

Each hotkey `Update` (`V`, `L`, `M`/`N`, `C`, `P`) skips its key handling while the gate is closed. Nothing else changes in these files;
behaviour is identical when the gate is open. `MissionController`'s `Esc` stays ungated. Why separate from T3: different files, and the
review is five identical one-line checks.

### T5: Add MissionController.PreviewSpawn

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

A public method `PreviewSpawn(spawnId)` returning a bool. Accepted only while the state is `Setup` and no start is in progress; looks the id
up through `SimLocations.Current` (spawn kind) and calls `SimControl.ResetAsync` immediately with the spawn pose and the current/default
seed, without waiting for the sensor grid, loading a scenario or publishing a goal. A later `StartMission` still does its own grid-aligned
reset with the request's seed, so the start sequence and its determinism are unchanged. On rejection (wrong state, unknown id, no
locations) it logs a warning with the reason and returns false, without touching `LastError`. A superseded or failed preview reset is
logged and ignored. The seed for the preview comes from a parameter or from a default the overlay passes (implementer decides the
signature, keeping `PreviewSpawn(spawnId)` usable with the overlay's seed); the preview is not recorded.

### T6: Add the MissionSetupPanel behaviour

- **Status**: done
- **Category**: implementation
- **Depends on**: T1, T3, T5
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

The MonoBehaviour behind the overlay; it references the dropdowns, seed input, Start and Free-drive buttons, hint line, error line, ROS
line and the root/backdrop (assigned by the builder). It finds `MissionController` and talks only to it. At runtime it fills the dropdowns
from `SimLocations.Current.Spawns` / `Goals` (display names) and `SimScenario.AvailableNames()` with "none" first, feeds them into
`MissionSetupModel` and keeps the last choice across refills. It shows itself at Play start and on `StateChanged(Setup)` unless the user
chose Free drive; `O` toggles it back while in `Setup` (read via `Keyboard.current`, not gated, but ignored while the seed field has focus
and outside `Setup`). A spawn change calls `PreviewSpawn`. Start is disabled with the model's hint; Start calls `StartMission` with the
model's values and hides the overlay once it returns true. If the start later fails (state still `Setup` and `LastError` set) the
overlay shows again with `LastError` in red; a rejected `StartMission` shows the error and stays open. The ROS line shows the connection
state from `RosBridgeStatus.IsConnected` with a note when disconnected (the mission still starts, the stack just doesn't drive). While the
overlay is visible it sets `HudInput` to blocked and releases it on hide/disable/destroy. Subscriptions are removed on disable. Calls
`HudPanelUtil.EnsureEventSystem`. UI behaviour is verified manually; the rules are covered by T2.

### T7: Add the mission-setup panel prefab builder

- **Status**: done
- **Category**: implementation
- **Depends on**: T6
- **Files**: `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`, `Assets/DeliveryBot/Editor/HudBuilderUtil.cs`

New menu item Tools > Delivery Bot > Build Mission Setup Panel following the existing panel builders (`PrefabPath` constant in
`UI/Panels/`, stretched root, references assigned to the panel's fields, `SaveAsPrefabAsset`). Layout: a centered window with title, three
labelled legacy `Dropdown`s (Spawn, Goal, Scenario), a seed `InputField` (content type: standard, numbers only), ROS state line, hint
line, red error line, Start and Free-drive buttons. `HudBuilderUtil` gets Dropdown and InputField helpers (template children or
`DefaultControls` with built-in skin sprites; no TMP, which is not imported). Full-screen dimmed backdrop (black ~60 %,
`raycastTarget = true`) behind the window, as in the maximized minimap. Plain style; #79 restyles later.

### T8: Add the overlay slot to SimHudPrefabBuilder

- **Status**: done
- **Category**: implementation
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs`

Adds a full-screen `OverlaySlot` as the last child of the HUD root with its own `Canvas` (override sorting, sorting order above the HUD's
20), its own `GraphicRaycaster` and no placeholder; the mission-setup panel prefab is nested into it with the existing `NestPanel`
helper. The slot name is part of the integration contract and gets documented in T10. Existing slots, their order and the status bar are
unchanged.

### T9: Build the panel and the HUD, wire the scene

- **Status**: done
- **Category**: chore
- **Depends on**: T4, T8
- **Files**: `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`, `Assets/DeliveryBot/Scenes/CitySim.unity`

Through the Unity Editor (MCP/CLI): run Tools > Delivery Bot > Build Mission Setup Panel, then Build Sim HUD with `CitySim` open (the HUD
builder also saves the active scene, which is why `CitySim.unity` is listed). Check the console for compile errors and inspect the diff
of the three assets: the scene must only gain the HUD changes (revert unrelated re-serialization if any, as seen in #53). Confirm
`MissionController` is present in `CitySim` so the overlay finds it. Run all EditMode tests (109 existing + T2) and report them.

### T10: Document the setup overlay

- **Status**: pending
- **Category**: docs
- **Depends on**: T9
- **Files**: `README.md`, `Assets/DeliveryBot/UI/README.md`, `CLAUDE.md`

README "UI layout": the overlay, its fields, the `O` key (keys table) and Free drive, ROS state line, `Esc` returns to it; "Mission
controller": the overlay as the start path, `PreviewSpawn` (immediate reset, not recorded; Start does its own grid-aligned reset),
start-failure display, the `HudInput` gate (keyboard and hotkeys blocked while it is open). `UI/README.md`: the new `OverlaySlot` (own
nested Canvas, always on top, click-blocking backdrop) and the `MissionSetupPanel` prefab. `CLAUDE.md` gets one short sentence next to
"Command sources must not fight": the keyboard gate `HudInput` is read by the keyboard drive and every hotkey; new keyboard readers must
check it. Nothing else in CLAUDE.md changes.

### T11: Make the setup window opaque over RenderTexture panels

- **Status**: done
- **Category**: implementation
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`, `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`

Found in the Play-mode checks (2026-12-06): the window (colour alpha 0.94) looks clearly translucent over the camera panel
and the maximized minimap, whose RenderTexture images show through; over the 3D view it looks fine. Make the window fully
opaque and the backdrop a bit darker so the form stays readable over any panel, then rebuild only the panel prefab with
Tools > Delivery Bot > Build Mission Setup Panel (the nested instance in `SimHUD.prefab` follows; the HUD builder and the
scene are not run). If the root cause turns out to be something else (e.g. HDR render textures), note it in status.md.

### T12: Preview the selected spawn when the overlay opens

- **Status**: done
- **Category**: implementation
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

Found in the Play-mode checks: at Play start the robot stays at its scene pose and the preselected spawn is only
previewed after a dropdown change. When the overlay opens in `Setup` (Play start and every return to `Setup`), call
`PreviewSpawn` for the selected spawn with the current seed (42 if invalid), so the robot always stands where the
mission would start. No preview while a start is in progress or outside `Setup`.

### T13: Keep the keyboard blocked while a mission is starting

- **Status**: done
- **Category**: implementation
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

Found in the user's tests (2026-12-06): the overlay releases the keyboard as soon as `StartMission` is accepted, so during
the start sequence (grid wait, reset, settle, scenario, goal) a held or stuck W/↑ drives the robot at 2 m/s; the reset
never comes to rest and the start fails with "reset failed: robot not at rest after 5,0 s (|v| = 1,99 m/s)", and the
minimap keeps the old goal because the new one is never published. `MissionController` blocks `HudInput` (as its own
owner) from the moment a start sequence begins until it reaches `Running` or fails, and on disable/destroy; this also
covers context-menu starts and `Restart`.

### T14: Make the dropdown lists readable and clarify the footer

- **Status**: done
- **Category**: implementation
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Editor/HudBuilderUtil.cs`, `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`, `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`

Found in the user's tests: the opened dropdown lists show no text (the item label is ~17 px high with 16 pt text and
vertical overflow "truncate", so the line is cut away); only the closed field shows the choice. Make the list items tall
enough (about 28 px) and their labels not truncate, size the list for the entries, then rebuild only the panel prefab.
Also reword the footer so `O` is clearly a pre-mission key (e.g. "O: hide/show before a mission · Esc: abort a running
mission").

### T15: Show the setup overlay after a finished mission

- **Status**: done
- **Category**: implementation
- **Depends on**: T13
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

Found in the user's tests: after "Reached" (or "TimedOut") the controller stays in `Finished`; the overlay only shows in
`Setup` and Esc only aborts a running mission, so there is no way back until #56's result panel exists. Show the overlay
also when the controller enters `Finished` (unless Free drive was chosen), with one line about the last result (outcome,
sim duration, distance to goal, from `LastResult`); Start (and a spawn preview) first call `ReturnToSetup()` when the
controller is in `Finished`, then proceed as from `Setup`. `O` works in `Finished` like in `Setup`. #56 will later put its
result panel in front; the overlay stays the "New mission" path.

### T16: Hide finished cyclists on the minimap

- **Status**: done
- **Category**: implementation
- **Depends on**: T4
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

Found in the user's tests (pre-existing since #18): the spawner only deactivates a cyclist at the end of a non-looping
route, but the minimap draws every agent in the list, so an orange dot stays where the cyclist ended. Skip inactive
agents (`activeInHierarchy`) when collecting cyclist markers.

## Execution batches

| Batch | Tasks      | Strategy   | Notes                                                                 |
| ----- | ---------- | ---------- | --------------------------------------------------------------------- |
| B1    | T1, T3, T5 | parallel   | Pure model, gate + keyboard drive, PreviewSpawn; disjoint files       |
| B2    | T2, T4, T6 | parallel   | Model tests, hotkey gate checks, panel behaviour; disjoint files      |
| B3    | T7         | sequential | Builder assigns the panel's fields                                    |
| B4    | T8         | sequential | HUD builder nests the panel prefab built by T7                        |
| B5    | T9         | sequential | Run the builders via the Editor, tests, diff check                    |
| B6    | T11, T12   | parallel   | Found in the Play-mode checks; disjoint files                         |
| B7    | T13, T14   | parallel   | Found in the user's tests; disjoint files                             |
| B8    | T15, T16   | parallel   | Found in the user's tests; disjoint files                             |
| B9    | T10        | sequential | Docs after the final shape is known                                   |

## Critical path

T1 -> T6 -> T7 -> T8 -> T9 -> T10 (6 tasks); the follow-ups T11–T16 run after T9 and before T10

## Manual checks

- [x] T9 – CitySim, Play – start Play with the stack up or down – the overlay is centered at Play start, background dimmed but the city, robot and HUD panels still render
- [x] T6 – CitySim, Play – open the dropdowns – Spawn lists the 3 city spawns, Goal the 5 goals (display names), Scenario "none" + the 8 scenarios; defaults first spawn, first goal, "none", seed 42
- [x] T5 – CitySim, Play – change the Spawn dropdown – the robot is moved to that spawn immediately, no scenario boxes, no goal marker
- [x] T1 – CitySim, Play – pick a spawn/goal pair within the goal tolerance – Start disabled with the hint; if the city has no such pair, note it as covered by T2
- [x] T6 – CitySim, Play – type a bad seed (empty, letters, above 4294967295) – Start disabled with a seed hint; robot and panels do not react to the typed keys (`W`, `L`, `M`, `C`, `V`, `P`)
- [x] T6 – CitySim, Play – press Start with a valid choice – overlay hides, mission runs, robot is at the spawn with the chosen scenario and seed
- [x] T6 – CitySim, Play – provoke a failed start (for example stop `SimControl` or have the reset fail) – overlay reappears with `LastError` in red; fix and Start again works
- [x] T3/T4 – CitySim, Play – while the overlay is open hold `WASD` and press `L M N V C P` – robot does not move and nothing toggles; after Start or Free drive they work again, and a key held when the overlay opens leaves no latched command
- [x] T6 – CitySim, Play – press Free drive – overlay hides in `Setup`, keyboard driving works; press `O` – overlay returns with the previous choice; `O` while typing in the seed field does nothing
- [x] T8 – CitySim, Play – maximize the minimap (`N`/button), then bring the overlay back with `O` – overlay draws above the maximized minimap and its backdrop blocks clicks to the minimap and every panel
- [ ] T6 – CitySim, Play – with and without the endpoint running (only without endpoint checked) – ROS line shows Connected / Disconnected with the note; Start still works when disconnected
- [x] T6 – CitySim, Play – mission running, press `Esc` – abort, back in `Setup`, overlay returns with the last choice kept
- [x] T4 – CitySim, Play – minimap click-to-goal, maximize and panel hotkeys after the overlay is closed – unchanged behaviour (#70)

## Out of scope

- Restyling the overlay and TMP/UI Toolkit widgets (#79); legacy `Dropdown`/`InputField` stay until then.
- Result panel (#56), stats recorder (#55) and goal/spawn markers (#57); the overlay slot and the gate are prepared for them only.
- Gating `Esc`, mouse input outside the overlay's backdrop, or an Input System action-map rewrite of the hotkeys.
- EditMode tests for the UGUI MonoBehaviours and builders (verified by diff and Play mode); `DriveTest.unity` gets no overlay.
- A grid-aligned preview (decision replaced by the user's answer 2: immediate reset).
- Cancelling the stack's goal when entering `Setup`; `HudInput` use in `DriveTest`-only tools.

## Rollback strategy

Revert the PR. Everything is additive: the new model, gate, panel script, builder and prefab; the other script changes are one-line gate
checks that default to open and `PreviewSpawn` is a new method. To undo only the UI, rebuild `SimHUD.prefab` from the reverted builder (the
scene instance is regenerated by the builder) and delete the `MissionSetupPanel` prefab.
