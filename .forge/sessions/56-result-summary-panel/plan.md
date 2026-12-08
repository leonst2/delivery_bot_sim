# Plan — 56-result-summary-panel

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Add a `MissionResultPanel` overlay that shows the result of a finished mission (issue #56). It is a runtime script in `Assets/DeliveryBot/Scripts/` on a generated prefab `UI/Panels/MissionResultPanel.prefab` (new `Editor/MissionResultPanelPrefabBuilder.cs`), nested into `OverlaySlot` by `SimHudPrefabBuilder`. The panel opens on `StateChanged(Finished)` only for `Reached` and `TimedOut`. An abort keeps going straight to `Setup`, so `MissionController`, `MissionRestartCheck` and the Abort docs stay unchanged. It reads `MissionController.LastResult` and `CurrentRequest` and shows outcome, spawn → goal, durations, driven distance, path efficiency, average and max speed, collisions, the optional `has_*` groups, a trace (minimap city image plus straight line, driven line, start and goal; neutral background when no minimap exists) and a history of the last 5 runs with the same spawn → goal pair from `missions.jsonl` (aborts excluded, current run highlighted, a note when there is no data). Buttons are New mission (`ReturnToSetup` from a click, never inside the event handler) and Free drive (hides the panel, state stays `Finished`). `O` toggles the panel in `Finished`, Esc on the visible panel equals New mission, and the panel holds `HudInput` while visible. `MissionSetupPanel` stops showing on `Finished`.

Testable logic (row formatting, JSONL history parsing and filtering, trace geometry) goes into `Assets/DeliveryBot/Scripts/Mission/` (asmdef `DeliveryBot.Mission`) with EditMode tests in `Assets/DeliveryBot/Tests/Editor/Mission/`. `MinimapPanel.cs` is not changed: the trace uses its public `View` and `cityImage`.

Defaults taken for the still-open items (from research):

- **Restart button dropped.** The panel has only New mission and Free drive.
- **Current run highlighted** in the history table (it is already in the file when the panel opens), not hidden.
- **History filter** is the spawn → goal pair only (no scenario or seed filter).

## Tasks

### T1: Add result formatter and JSONL history logic

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionResultFormatter.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionHistory.cs`

Two pure helpers in `DeliveryBot.Mission` (no file access, no scene access). The formatter turns a `MissionResult` into display strings: outcome label, durations, driven distance, path efficiency, speeds, collisions, one block per `has_*` group (clearance, grid steps, localization) that is omitted or noted when its flag is false, and a compact history row. It handles zero or missing statistics with a short "no statistics recorded" text.

The history helper parses `missions.jsonl` content line by line (each line in its own try/catch; blank or corrupt lines are skipped). It filters by spawn id and goal id, drops `Aborted` runs, returns the newest N (default 5) in chronological order, and marks which entry is the current run. The current run is identified by a caller-supplied rule that is documented in the helper (the last matching line when it equals the passed result). Reading the file stays in the panel. Tests are in T3.

### T2: Add trace geometry helper

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionTraceGeometry.cs`

A pure helper in `DeliveryBot.Mission` that maps map-frame trajectory points, the start and goal into a normalised 0..1 rectangle (origin bottom-left, map +x right, +y up, as the minimap). Two modes: with a given map window (min and size, from the minimap's `View`) and a fit-to-content mode with margin and preserved aspect ratio for the neutral background. It also returns the straight line between start and goal and tolerates empty or single-point trajectories and degenerate sizes. It does not reference the Minimap assembly; the view is passed in as plain numbers. Tests are in T4.

### T3: Add tests for formatter and history

- **Status**: done
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionResultFormatterTests.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/MissionHistoryTests.cs`

EditMode tests: formatted strings for a full result and an empty-stats result, optional groups present or absent, JSONL parsing with valid, blank and corrupt lines, filtering by spawn → goal pair, exclusion of aborted runs, newest-5 cap and order, current-run marking, empty input.

### T4: Add tests for trace geometry

- **Status**: done
- **Category**: test
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionTraceGeometryTests.cs`

EditMode tests: mapping with a given window (corners, centre), fit-to-content aspect and margin, empty and single-point trajectories, start equal to goal, zero-size windows, and the straight line endpoints.

### T5: Add trace graphic component

- **Status**: done
- **Category**: implementation
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Scripts/MissionTraceGraphic.cs`

A uGUI `MaskableGraphic` in the style of `MinimapMarkerGraphic` / `LidarPlotGraphic` that draws the straight line, the driven polyline and start and goal markers into its rect, using the geometry from T2. It exposes a setter taking the result, the request and an optional map window, and redraws on change. Tests included only via T4 (the geometry); drawing is checked in Play mode.

### T6: Add MissionResultPanel runtime script

- **Status**: done
- **Category**: implementation
- **Depends on**: T1, T2, T5
- **Files**: `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`

The MonoBehaviour on the prefab root; the shown part is a child `overlayRoot`, as in `MissionSetupPanel`, so `Update` keeps running while hidden. It subscribes to `MissionController.StateChanged`. On `Finished` with outcome `Reached` or `TimedOut` it only marks "show", and fills and shows the content on the next frame, because `Abort`, `Restart` and `ReturnToSetup` are refused inside the event handler. It fills the labels from the T1 formatter, reads `missions.jsonl` from `MissionStatsRecorder.JsonlPath` in a try/catch (missing, empty or unreadable file gives the "no history found" note in the history section, never an error) and passes the text to the history helper. The trace uses `MinimapPanel.View` and `cityImage` when a minimap exists in the scene, otherwise the neutral background.

New mission calls `ReturnToSetup` from the button click. Free drive hides the panel and releases `HudInput` while the state stays `Finished`. `O` in `Finished` toggles the panel (checking `HudInput.KeyboardBlocked` as required); leaving `Finished` (new start, `Setup`) hides it. Esc on the visible panel does the same as New mission. `HudInput.Block` while visible, `Unblock` on hide, `OnDisable` and `OnDestroy`. No result panel for `Aborted` or failed starts. Logic is covered by T3 and T4; the MonoBehaviour is checked manually.

### T7: Add MissionResultPanel prefab builder and generated prefab

- **Status**: done
- **Category**: implementation
- **Depends on**: T6
- **Files**: `Assets/DeliveryBot/Editor/MissionResultPanelPrefabBuilder.cs`, `Assets/DeliveryBot/UI/Panels/MissionResultPanel.prefab`

A builder in `namespace DeliveryBot.Editor` (menu `Tools > Delivery Bot > Build Mission Result Panel`) that follows `MissionSetupPanelPrefabBuilder` and uses `HudBuilderUtil`. It builds the root (stretching the slot, carrying the component), the child `overlayRoot` with dim backdrop and a centred window containing the heading and outcome, spawn → goal, the stats block, the trace area (with the T5 component), the history table with its note label, a footer hint (O to toggle, Esc = New mission) and the two buttons. It wires all serialized references and saves `UI/Panels/MissionResultPanel.prefab`, which is generated output and never hand-edited. The window must stay readable at 16:9, 16:10 and 21:9 (anchors rather than fixed pixels where practical).

### T8: Nest the result panel into the HUD and rebuild HUD assets

- **Status**: done
- **Category**: implementation
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs`, `Assets/DeliveryBot/UI/SimHUD.prefab`, `Assets/DeliveryBot/Scenes/CitySim.unity`

Add a second `NestPanel` call into `OverlaySlot` for the new prefab, then run "Build Sim HUD" so `SimHUD.prefab` and the `CitySim.unity` HUD instance are regenerated. Check the `CitySim.unity` and `SimHUD.prefab` diffs for unrelated RectTransform override noise (see `UI/README.md`) and keep only intended changes. Sequenced after T7 because the builder nests the generated prefab.

### T9: Stop MissionSetupPanel from handling Finished

- **Status**: done
- **Category**: refactor
- **Depends on**: T6
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

Remove the `Finished` branch of `OnStateChanged` and `DescribeResult`. Reduce `InSetupOrFinished` and `EnsureSetup` to `Setup`-only as far as sensible (the `O` key, `CanStartNow`, `ApplyVisibilityFromState`, Start and spawn-preview paths), keeping Free drive and `m_FreeDrive` as they are. In `Finished`, `O` belongs to the result panel, so the setup panel must not react to it there and the two panels never show at once. The generated `MissionSetupPanel.prefab` and its builder stay unchanged (no field or footer text changes; if implementation finds a serialized field becoming unused, it is kept and reported rather than rebuilt). After T6 so there is no moment without any panel after `Finished`. No automated test exists for this MonoBehaviour; checked manually.

### T10: Update documentation

- **Status**: done
- **Category**: docs
- **Depends on**: T8, T9
- **Files**: `README.md`, `Assets/DeliveryBot/UI/README.md`

`README.md`: HUD table (result panel), "Mission controller" section (result overlay after Reached/TimedOut, Abort still goes to Setup, `O` toggles in Finished, Free drive, Esc, history from `missions.jsonl`), project layout (new scripts, `Mission/` helpers, tests, builder). `UI/README.md`: add a "Mission result panel" section, update the `OverlaySlot` text (no longer the setup panel only), the slot table and the builder menu list, and note the `O`/`HudInput` behaviour.

## Execution batches

| Batch | Tasks      | Strategy   | Notes                                                                 |
| ----- | ---------- | ---------- | --------------------------------------------------------------------- |
| B1    | T1, T2     | parallel   | Pure logic, disjoint files                                            |
| B2    | T3, T4, T5 | parallel   | Tests and trace graphic, disjoint files                               |
| B3    | T6         | sequential | Panel script needs T1, T2, T5                                         |
| B4    | T7, T9     | parallel   | Prefab builder and setup-panel trim, disjoint files                   |
| B5    | T8         | sequential | HUD rebuild needs the generated panel prefab (Editor run, one at a time) |
| B6    | T10        | sequential | Docs after behaviour is final                                         |

Mode B: parallel batches run one task after another on `forge/56-result-summary-panel`; they only document independence.

## Critical path

T2 → T5 → T6 → T7 → T8 → T10 (6 tasks)

## Manual checks

- [ ] T6, T8 – CitySim, Play mode – finish a mission with `Reached` – result panel opens with all fields filled, trace over the city image, history rows and the current run highlighted
- [ ] T6, T8 – CitySim, Play mode – let a mission time out – panel shows `TimedOut` with the stats
- [ ] T6, T9 – CitySim, Play mode – abort a running mission (Esc) – goes straight to the setup overlay, no result panel, no history entry for the abort
- [ ] T6, T9 – CitySim, Play mode – press `O` in `Finished` – panel hides and shows again; setup overlay never appears over it
- [ ] T6 – CitySim, Play mode – click Free drive – panel hides, keyboard drives the robot, `O` brings the panel back
- [ ] T6 – CitySim, Play mode – click New mission, and Esc on the visible panel – both open the setup overlay (state `Setup`), keyboard gate released
- [ ] T6 – CitySim, Play mode – first run of a pair, or `missions.jsonl` removed – panel still shows, history section shows the "no history found" note
- [ ] T5, T6 – CitySim without minimap (or minimap disabled) – trace uses the neutral background with line, start and goal
- [ ] T7, T8 – CitySim Game view at 16:9, 16:10 and 21:9 – window and buttons readable, nothing clipped, trace not distorted
- [ ] T9 – CitySim, Play mode – Setup flow (O, spawn preview, Start, Free drive) works as before
- [ ] T1–T4 – Unity Test Runner (`unity command run_tests editor --timeout 400 --format json`) – new Mission tests and existing suite pass

## Out of scope

- Global run overview across all spawn → goal pairs (possible later feature).
- Strava-style neutral trace as a primary variant beyond the fallback when no minimap exists.
- `missions.jsonl` rotation, size cap or trajectory stripping of old lines.
- Restart button on the result panel (dropped by default; can be added later).
- History filter by scenario or seed.
- Any change to `MissionController`, `MissionStateMachine`, `MissionRestartCheck` and the Abort contract.
- Drive-by items from research (the duplicated Abort helper rule in `MissionRestartCheck`, `UI/README.md` text beyond the touched sections, the size of `MissionSetupPanel.cs` beyond the Finished trimming).
- Clickable history rows (show a past run with the same view as the current one): follow-up issue.
- Changes to `MinimapPanel.cs` (existing public `View` and `cityImage` are enough; if that turns out wrong during execution, it becomes a follow-up or a plan amendment).

## Rollback strategy

Revert the session branch or PR. All changes are additive except the trimmed `MissionSetupPanel` and the regenerated `SimHUD.prefab` and `CitySim.unity`, which revert with the same commit. No data format, ROS topic or `missions.jsonl` layout changes, so there is nothing to migrate.
