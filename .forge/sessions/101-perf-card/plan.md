# Plan — 101-perf-card

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option A from the brainstorm (issue #101). A collapsible performance card in the sim HUD shows FPS, main-thread, render-thread and
physics time, and process CPU %. The pure logic (smoothing, CPU % from processor-time and wall-time deltas, formatting with "n/a" for
missing counters) lives in a new asmdef `DeliveryBot.Performance` with EditMode tests. A runtime `PerformancePanel` samples the data
(`unscaledDeltaTime`, `ProfilerRecorder` for "Main Thread", "Render Thread" and the physics marker, a cached `System.Diagnostics.Process`)
and updates the text at a few Hz through `HudPanelUtil.SetText`. It is expanded by default, collapses to the header bar with a header
button or the `F` key (respecting `HudInput.KeyboardBlocked`). The panel prefab comes from its own builder; `SimHudPrefabBuilder` gets a
new `PerformanceSlot` without a background, anchored at the top of the free centre area, right-aligned against `CameraSlot` (x 0.76) and
clear of `LidarSlot` (x 0.27) at 16:9, 16:10 and 21:9. Display only: no ROS traffic, no physics or `SimRandom` use.

## Tasks

### T1: Add the Performance logic asmdef

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Performance/DeliveryBot.Performance.asmdef`, `Assets/DeliveryBot/Scripts/Performance/PerformanceMetrics.cs`, `Assets/DeliveryBot/Scripts/Performance/PerformanceFormat.cs`
- **Creates directory**: true

A new asmdef `DeliveryBot.Performance` (autoReferenced, no Unity-editor dependency, like `Minimap` and `Drive`) with pure logic: an
exponential smoothing helper (first sample initialises it, invalid or non-finite samples are ignored), a CPU % calculation from
processor-time and wall-time deltas divided by the processor count (clamped to 0-100, a zero or negative wall delta returns "no value"),
and formatters for FPS, milliseconds and percent that return "n/a" for a missing counter. Why: this is the only testable part of the
feature and test assemblies can't reference `Assembly-CSharp`. Tests are in T2.

### T2: Test the Performance logic

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Performance/DeliveryBot.Performance.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/Performance/PerformanceMetricsTests.cs`, `Assets/DeliveryBot/Tests/Editor/Performance/PerformanceFormatTests.cs`
- **Creates directory**: true

EditMode tests with their own test asmdef (Editor only, nunit, references the module): smoothing initialises on the first sample, converges
towards a constant, ignores NaN and negative input; CPU % for known deltas and processor counts, clamping, a zero wall delta; formatters
for normal values, rounding, and "n/a" for missing counters.

### T3: Add the PerformancePanel runtime component

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/PerformancePanel.cs`

A `MonoBehaviour` in the `DeliveryBot` namespace (next to the other panels, uses T1) with serialized references to the value texts, the
collapse button, the body object and the root rect. It samples every frame what is cheap (FPS from `Time.unscaledDeltaTime`, smoothed)
and refreshes the text only a few times per second (about 4 Hz); process CPU % is sampled at about 2 Hz from a cached `Process` object
(`Refresh()` each sample). `ProfilerRecorder` counters for "Main Thread" and "Render Thread" (`ProfilerCategory.Internal`) and the physics
step marker (`ProfilerCategory.Physics`; the implementer confirms the marker name in the Profiler and records it in a comment) are
started in `OnEnable` and disposed in `OnDisable`; an invalid recorder shows "n/a". The panel is expanded by default. The header button
and the `F` key (read through `HudInput.KeyboardBlocked`, as `LidarPanel` does) toggle it; collapsed, the panel shrinks to the header bar
(body hidden, root height set to the header height) and the button label shows the state. Text goes through `HudPanelUtil.SetText`.
No ROS publishers or subscribers, no physics or `SimRandom` use. Process CPU in the Editor is the whole Editor process, noted in a comment.

### T4: Add the PerformancePanel prefab builder

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Editor/PerformancePanelPrefabBuilder.cs`

Menu **Tools > Delivery Bot > Build Performance Panel**, modelled on `LidarPanelPrefabBuilder`. It builds the root (own rounded
background and outline through `HudBuilderUtil.CreatePanel`, so the slot needs none), a header with title "Performance" and a collapse
button with an `F` key hint (`HudBuilderUtil.KeyLabel`), and a body with labelled rows (FPS, Main, Render, Physics, CPU) in the shared
fonts and colours. It wires the `PerformancePanel` references and saves `Assets/DeliveryBot/UI/Panels/PerformancePanel.prefab` through the
shared `PanelFolder`. It exposes a `PrefabPath` constant for T5. The prefab has a fixed width (about 260 px at the 1920x1080 reference) and
the height of header plus body.

### T5: Add the PerformanceSlot to the HUD builder

- **Status**: pending
- **Category**: implementation
- **Depends on**: T4
- **Files**: `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs`

Create `PerformanceSlot` next to the other slots, like `OverlaySlot`: a plain transparent RectTransform with no background and no
placeholder, created before the status bar and the overlay so it sits below `OverlaySlot`, and, as it is created before the minimap
maximize reparenting, dimmed and covered while the minimap is maximized. Anchor it with its top-right pivot at the top of the free centre
area: right edge at x 0.76 minus the 10 px camera-slot inset, top at y 0.96 (the same top as `CameraSlot`), fixed size matching the
panel (card width, header height plus body height). The card width in canvas units must keep its left edge clearly right of x 0.27 at
16:9, 16:10 and 21:9 (the canvas uses match 0.5 over 1920x1080, so the width in anchor units changes with the aspect ratio; the
implementer checks the numbers for all three and records them in a comment). Nest `PerformancePanel.prefab` through `NestPanel` with
the panel keeping its own size; a missing prefab is skipped as before. Existing slot names and anchors stay unchanged.

### T6: Run both builders and commit the generated assets

- **Status**: pending
- **Category**: chore
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/UI/Panels/PerformancePanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`, `Assets/DeliveryBot/Scenes/CitySim.unity`

In the Editor with CitySim open and saved, run Tools > Delivery Bot > Build Performance Panel, then Tools > Delivery Bot > Build Sim HUD
(it needs the panel prefab to exist, and it saves the scene). Check the diffs: `PerformancePanel.prefab` is new; `SimHUD.prefab` gains
only the `PerformanceSlot` and the nested panel; `CitySim.unity` changes only the HUD instance. The other panel prefabs and
`DeliveryBot.prefab` must not appear in the diff. Run the builders a second time to confirm no further diff, check the Console for
errors and run all EditMode tests (the Performance tests included).

### T7: Document the performance card

- **Status**: pending
- **Category**: docs
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/UI/README.md`, `README.md`

`Assets/DeliveryBot/UI/README.md`: a row for `PerformanceSlot` in the slot table (no background of its own, panel draws it, position at
the top of the centre area against `CameraSlot`) and a "Performance panel" section: the five values and where each comes from, the
sampling rates, the collapse button and `F`, "n/a" for missing counters, the Editor-process caveat for CPU %, and the builder menu item.
`README.md`: a row in the "UI layout" table for the card (top centre-right, `PerformanceSlot`) and `F` in the keyboard block and key
lists where `V` `L` `M` `N` `C` are named. It runs in parallel with T6 in terms of files (disjoint) but needs the final slot design.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                                                             |
| ----- | ------ | ---------- | --------------------------------------------------------------------------------- |
| B1    | T1     | sequential | Logic asmdef, everything else depends on it                                       |
| B2    | T2, T3 | parallel   | Disjoint files: logic tests, runtime component                                    |
| B3    | T4     | sequential | Panel prefab builder needs the component                                          |
| B4    | T5     | sequential | HUD slot needs the builder's `PrefabPath`                                         |
| B5    | T6, T7 | parallel   | Disjoint files: Editor chore (generated assets), docs; Mode B runs them one by one |

Execution is Mode B, so parallel batches run one task after another; the file-disjointness is still kept.

## Critical path

T1 → T3 → T4 → T5 → T6 (5 tasks); T2 and T7 hang off the side.

## Manual checks

- [ ] T6 – CitySim – Play: the card is visible and expanded at start, top of the centre area, left of the camera column.
- [ ] T3 – CitySim – the collapse button and the `F` key collapse the card to the header bar and expand it again; `F` does nothing
  while the setup overlay or a starting mission blocks the keyboard.
- [ ] T3 – CitySim – values are plausible: FPS close to the Game view stats, main-thread time about 1/FPS or less, physics time well
  below 20 ms, CPU % between 0 and 100 and moving with load; any missing counter reads "n/a", not 0.
- [ ] T5 – Game view at 16:9, 16:10 and 21:9 – the card does not overlap `LidarSlot` or `CameraSlot`.
- [ ] T5 – CitySim – maximize the minimap (`N`): the card is dimmed and covered with the rest of the HUD, and returns after restoring.
- [ ] T6 – CitySim – the robot stays centred in the middle strip and the other panels look unchanged.

## Out of scope

- GPU frame time (needs `enableFrameTimingStats` in the Player settings, see research.md drive-by notes).
- Per-core CPU, memory and graphs or history plots; ROS-side load (Docker) figures.
- Any change to existing slots, panels, `DeliveryBot.prefab` or the ROS topic table.
- Logging the metrics to files or publishing them over ROS.

## Rollback strategy

Revert the PR. The change is additive: a new asmdef and tests, a new panel and builder, one new slot. To remove only the card, delete
the `PerformanceSlot` creation from `SimHudPrefabBuilder`, delete `PerformancePanel.prefab` and re-run Build Sim HUD.
