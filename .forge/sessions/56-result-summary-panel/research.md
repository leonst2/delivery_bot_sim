# Research — 56-result-summary-panel

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A of the brainstorm (separate `MissionResultPanel` in `OverlaySlot`, setup panel stops handling `Finished`), scoped to the
required criteria plus trajectory trace and last-5 table if the layout stays clear. Decision details (abort also shows the panel,
Esc = New mission, history from `missions.jsonl`) are in `brainstorm.md` → `## Decision`.

## Code map

Mission flow (read-only context, one change point):

- `Assets/DeliveryBot/Scripts/MissionController.cs` — thin MonoBehaviour around the state machine. `Abort()` (l.180-186) calls
  `FinishMission(Aborted)` and then `ReturnToSetup()` itself. `FinishMission` (l.453-490) fills the result, appends the JSONL line,
  ends the recorder. `Restart()` (l.189-195), `ReturnToSetup()` (l.198-203). Esc is read in `Update` only while Running or starting
  (l.119-127) and applied in `FixedUpdate` (l.299-316).
- `Assets/DeliveryBot/Scripts/Mission/MissionStateMachine.cs` — pure. `Finish` raises `MissionFinished` while `State` is still
  `Running`, then `SetState(Finished)` (l.119-123). `Abort` is `Finish(Aborted)`. `ReturnToSetup` and `Restart` only work from
  `Finished`.
- `Assets/DeliveryBot/Scripts/Mission/MissionState.cs` — `MissionState {Setup, Running, Finished}`,
  `MissionOutcome {Reached, TimedOut, Aborted}`, `MissionRequest`.
- `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs` — all data the panel shows (see Contracts).
- `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs` — fills the result, `AppendJsonl` writes `missions.jsonl` at
  `Application.persistentDataPath` (`JsonlPath`, `JsonlFileName`), `writeJsonl` toggle. The controller calls `AppendJsonl` inside
  `FinishMission`, before `StateChanged(Finished)`, so the newest run is already in the file when the panel opens.
- `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs` and `Mission/MissionStats.cs` — `trajectory` is thinned (point every 0.25 m
  driven, plus the last sample); an aborted run still carries its trajectory when the recorder was recording.

Setup overlay (the code that changes hands):

- `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs` (456 lines) — `OnStateChanged` (l.145-166) shows itself on `Setup` and on
  `Finished` (only non-aborted results, with `DescribeResult` text via `ShowInfo`); `InSetupOrFinished()` (l.168-172) is used by
  the `O` key, `CanStartNow`, `ApplyVisibilityFromState`; `EnsureSetup()` (l.183-188) calls `ReturnToSetup()` from `Finished` before
  Start or a spawn preview; `TryPreview` and `SetVisible` do the spawn preview on open. Holds `HudInput` while visible. Free drive
  state `m_FreeDrive` (set by the Free drive button or `O`) suppresses showing.
- `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs` — generates `UI/Panels/MissionSetupPanel.prefab`; the footer text
  mentions "Esc: abort a running mission". Root carries the component, child `Overlay` (dim backdrop + centred 620×520 `Window`)
  is shown/hidden.
- `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab` — generated output (do not hand-edit; rebuild through the builder).

HUD plumbing:

- `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs` — `CreateOverlaySlot` (l.119) and `NestPanel(overlaySlot, MissionSetupPanelPrefabBuilder.PrefabPath)`
  (l.42-43). A new panel needs a second `NestPanel` call here. Rebuilding the HUD ("Build Sim HUD") regenerates `SimHUD.prefab` and
  touches `CitySim.unity` (RectTransform override noise, see `UI/README.md`).
- `Assets/DeliveryBot/UI/SimHUD.prefab` and `Assets/DeliveryBot/Scenes/CitySim.unity` — change via the Editor builder (list as files in
  the plan).
- `Assets/DeliveryBot/Editor/HudBuilderUtil.cs` (`internal`, namespace `DeliveryBot.Editor`) — `CreateButton`, `CreateText`,
  `CreateRect`, `Stretch`, `CreateDropdown`, `CreateInputField`; `Assets/DeliveryBot/Scripts/HudPanelUtil.cs` — `EnsureEventSystem`,
  `SetText`, `HighlightButton`.
- `Assets/DeliveryBot/Scripts/HudInput.cs` — owner-keyed keyboard gate; Esc is deliberately not gated.
- `Assets/DeliveryBot/UI/README.md` — documents each panel and the slot table (add the result panel there). `README.md` l.159
  (HUD table), l.290-355 ("Mission controller"), l.363-364 (project layout) describe the setup overlay behavior that changes.

Trace (optional) building blocks:

- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs` — `MinimapView` struct (`min`, `size`, `MapToNormalized`, `NormalizedToMap`,
  `Fit`), asmdef `DeliveryBot.Minimap` (references ROS-TCP-Connector assemblies).
- `Assets/DeliveryBot/Scripts/MinimapPanel.cs` — `public MinimapView View`, `public RawImage cityImage` (its `RenderTexture` is the
  city image; `m_CityTexture` itself is private), renders only on demand (`RequestCityRender`).
- `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs`, `LidarPlotGraphic.cs` — existing patterns for custom UI mesh drawing.

Tests:

- `Assets/DeliveryBot/Tests/Editor/Mission/` (asmdef `DeliveryBot.Mission.Tests`, references only `DeliveryBot.Mission`):
  `MissionStateMachineTests`, `MissionStatsTests`, `MissionSetupModelTests`, `MissionEvaluatorTests`, `MissionGeometryTests`,
  `SensorGridTests`.
- `Assets/DeliveryBot/Scripts/Mission/DeliveryBot.Mission.asmdef` — no references, `noEngineReferences: false` (it uses `UnityEngine`
  types such as `Vector2`, see `MissionSetupModel`). A pure formatter / history parser placed here is testable in EditMode.

Other callers of `Abort()`:

- `Assets/DeliveryBot/Scripts/MissionRestartCheck.cs` l.260-261, 316-320, 344 — the determinism check calls `mission.Abort()` and
  then expects `State == Setup` ("Abort returns to Setup right away"). Its `EndRun` fails the check with "could not return to Setup"
  otherwise.
- `Assets/DeliveryBot/Scripts/MissionController.cs` l.565-570 — context menu "Abort mission".

## Contracts to respect

`MissionController` public surface (`MissionController.cs` l.85-120, 180-203):

```
public MissionState State; bool IsStarting; string LastError; MissionRequest CurrentRequest; bool HasRequest; MissionResult LastResult;
public event Action<MissionState> StateChanged;
public event Action<MissionResult> MissionFinished;   // fires while State is still Running
public bool Abort();            // today: FinishMission(Aborted) then ReturnToSetup()
public bool Restart();          // Finished -> Setup -> new start sequence, same request
public bool ReturnToSetup();    // Finished -> Setup
```

Re-entrancy: `m_Finishing` guard makes `Abort/Restart/ReturnToSetup` return false when called synchronously from a
`MissionFinished` handler (`MissionController.cs` l.181, 190-191, 199-200, 451-452). The issue text for #56 says the same.
`StateChanged(Finished)` is no safer for synchronous calls: `SetState(Finished)` runs inside `m_Machine.Finish`, which sits inside
`FinishMission`'s `try`, so `m_Finishing` is still true there (`MissionController.cs` l.454-489; `MissionStateMachine.cs` l.121-122).
A handler on `StateChanged(Finished)` may therefore only read state (as the setup panel does today, l.145-166); the calls
(`Restart`, `ReturnToSetup`) must come later, from a button click or the next frame.

`MissionResult` fields available (`Scripts/Mission/MissionResult.cs`): `Outcome, SpawnId, GoalId, Scenario, Seed, SimDuration,
FinalDistanceToGoal, driven_m, straight_m, path_efficiency, avg_speed_mps, max_speed_mps, wall_duration_s, collisions,
collision_events, max_collision_impulse, dynamic_min_m + has_clearance_data, steps/replans/yields + has_grid_data,
localization_count/mean_position_error_m/max_position_error_m/mean_yaw_error_rad/max_yaw_error_rad + has_localization_data,
List<TrajectoryPoint> trajectory` (`TrajectoryPoint {float x, y}`, map frame). All values finite; `has_*` flags say whether a group
has data; `path_efficiency` is 0 below 1 cm driven.

`missions.jsonl` (`MissionStatsRecorder.JsonlPath`): one `JsonUtility.ToJson(result, false)` line per finished mission, aborted
ones included, appended under `Application.persistentDataPath`; lines contain the full trajectory. Not rotated or capped. A line can
be read back with `JsonUtility.FromJson<MissionResult>`. If the recorder is missing or `writeJsonl` is off, no file is written; the
result passed to the machine is then also not guaranteed to carry stats (`FinishMission` l.470-471: without a recording recorder,
a bare `Finish` is used and statistics stay at their defaults, trajectory empty).

State machine events (doc `MissionStateMachine.cs` l.16-17): `MissionFinished` once per mission, before `StateChanged(Finished)`.
`BeginStart` clears `LastResult`. `ReturnToSetup`/`Restart` keep `Request` and `LastResult` readable.

HudInput contract (`HudInput.cs`): `Block(owner)` while visible, `Unblock(owner)` when hidden, in `OnDisable`/`OnDestroy` too (as
`MissionSetupPanel` does). New key readers must check `HudInput.KeyboardBlocked`, Esc excepted (CLAUDE.md).

Panel conventions (`UI/README.md`): panel prefab under `UI/Panels/`, generated by `Editor/<Name>PanelPrefabBuilder.cs`
(`Tools > Delivery Bot > Build ... Panel`), nested into the slot by `SimHudPrefabBuilder.NestPanel`, root stretches the slot, behavior
in a runtime script, rules in a pure class under `Scripts/Mission/` where testable. `OverlaySlot`: nested Canvas, override sorting
order 30, `GraphicRaycaster`; "Panels inside it must hide their own backdrop when closed". The panel's component sits on the root and
the shown/hidden part is a child (`overlayRoot`), because a deactivated object can't run `Update` (`MissionSetupPanel.cs` l.19-23,
l.446-447).

Project specifics:

- Architecture: presentation only; no planning/perception logic (CLAUDE.md). No ROS topic or message is touched; no change in
  `ros2_ws/src/delivery_bot_core` is needed. README topic table unaffected.
- Frames: trajectory points are map frame (ROS FLU, x/y metres); the minimap shows map +x right, +y up (`UI/README.md` Minimap panel),
  `MinimapView.MapToNormalized` maps to 0..1 (origin bottom-left).
- Protected paths not touched: `DeliveryBot.prefab`, `RosMessages/`, submodule, URDF importer output.
- asmdefs: `Scripts/Mission/` is `DeliveryBot.Mission` (no references). `MissionSetupPanel`, `MissionController`,
  `MissionStatsRecorder` live in `Assembly-CSharp` (`Scripts/` root, no asmdef). A runtime MonoBehaviour for the panel goes in
  `Scripts/` root next to `MissionSetupPanel`; logic worth testing goes in `Scripts/Mission/` (and a test file under
  `Tests/Editor/Mission/`). The builder goes in `Editor/` (Assembly-CSharp-Editor, `namespace DeliveryBot.Editor`).
- Assets changed through the Editor: new `Panels/MissionResultPanel.prefab`, `SimHUD.prefab`, and `CitySim.unity` (rebuilt HUD),
  plus a regenerated `MissionSetupPanel.prefab` if its footer text or fields change.

## Tests at risk

- `Tests/Editor/Mission/MissionStateMachineTests.cs` — covers `Abort` → `Finished` with `MissionFinished` then `StateChanged`
  (l.207-217), `Finished`-only `ReturnToSetup`/`Restart`, prepared-result abort (l.412). The state machine itself does not need to
  change for "abort shows the result panel" (it already ends in `Finished`); these tests stay valid.
- No EditMode test covers `MissionController` (MonoBehaviour) or `MissionSetupPanel`. Their change is checked manually in Play mode.
- `MissionStatsTests` covers trajectory and `ApplyTo`; unaffected unless a new reader is added to `Scripts/Mission/`.
- `MissionRestartCheck` (context-menu determinism check, not an automated test): relies on `Abort()` returning to `Setup`
  (l.260-261, 316-320). If `Abort()` stops going to `Setup` it needs to call `ReturnToSetup()` afterwards or the check reports FAIL.
- No known failing or flaky tests were identified by reading; the suite was not run for this research. Unity tests don't run in CI
  (`AGENTS.md`), they must be run locally.

## External constraints

- Unity 6.3, legacy uGUI (`Text`, `Dropdown`, `Button`, built-in `LegacyRuntime.ttf`), no TMP in the HUD (`HudBuilderUtil`).
- Input System package: keys are read with `Keyboard.current[Key.X].wasPressedThisFrame` (`MissionSetupPanel.cs` l.103-106,
  `MissionController.cs` l.124-126).
- `JsonUtility` cannot read a file with arbitrary line-level errors: each line must be parsed separately in a try/catch. Lines with
  long trajectories are large (a 300 s run at 1 m/s is about 1200 points). Reading the whole file into memory is fine for
  a few hundred runs; there is no size cap or rotation.
- `Application.persistentDataPath` is per-machine and outside the repo; `missions.jsonl` can be absent (first run, `writeJsonl` off).
- Physics 50 Hz / sim time: `SimDuration` is sim seconds; `wall_duration_s` is report-only and differs between runs
  (README "Deterministic vs report-only").
- Play mode only advances while Unity is focused (AGENTS.md); manual checks need Unity in front.

## Open questions

1. **Restart button.** Issue #56 lists **Restart** and **New mission**; the brainstorm's flow mentions only New mission. Keep both
   (Restart = `MissionController.Restart()`, which today runs from `Finished` through the full start sequence with the same request)?
   Also for an aborted run?
2. **Abort path.** To show the panel after an abort, `MissionController.Abort()` must stop calling `ReturnToSetup()` itself (the
   panel's New mission button does it). Its docs, the README, the context menu, `MissionRestartCheck` (three call sites) and the
   `Aborted adds "; returning to Setup"` log text depend on it. Is changing the `Abort()` contract acceptable, or should the abort
   stay (as `Abort()`) and Esc get a separate path?
3. **Setup overlay in `Finished`.** After the change `MissionSetupPanel` must not show on `Finished`. Should `O` still work in
   `Finished` (today it shows the setup form over the result)? Today `InSetupOrFinished` also lets Start and spawn changes work from
   `Finished`; with the result panel as the only way out the setup panel only needs `Setup`.
4. **Free drive after a result.** Today "Free drive" in the setup overlay lets you drive with the keyboard in `Setup`/`Finished`
   without a mission. After a result, is New mission the only way forward (result panel blocks the keyboard via `HudInput`), or should
   the panel also offer a close/"Free drive" option?
5. **Esc on the result panel.** Esc is not gated by `HudInput`, and the controller's abort key reads Esc only while Running or
   starting. Confirm that the result panel itself reads Esc (when visible) and that no other consumer needs it (the minimap reads no
   Esc). Confirm that a failed start (Esc during start → back to `Setup`, `LastError = aborted`) still goes straight to the setup
   overlay without a result panel (it has no mission result).
6. **Trace background.** Over what is the trace drawn: the minimap's city image (reuse `MinimapPanel.cityImage` texture and `View`,
   requires the minimap to be present in the scene; coupling the result panel to the minimap) or a plain background with only the
   path, straight line and start/goal markers (no scene dependency)? Which one is wanted for the presentation?
7. **History.** How many lines may be read (whole file once on show, show the newest 5)? Should the table list only the same
   spawn→goal pair or just the 5 newest runs of any kind? Should the current run be part of the 5 (it is already in the file when the
   panel opens)? Should aborted runs appear? Is a missing or corrupt file simply an empty table?
8. **`writeJsonl` off / no recorder.** Then the result carries no stats (see Contracts). Show "no statistics recorded" and still offer
   the buttons, or treat it as unsupported?
9. **Presentation date.** The issue title says "Presentation 04.dec." (already past on 2026-12-08). Is there a new deadline that affects
   the scope?

## Answers to open questions

Given by the human on 2026-12-08. These supersede the abort-related lines of the brainstorm decision (also updated there).

1. **Buttons.** The panel has **New mission** and **Free drive**. New mission leads to the setup overlay. Restart is not asked for
   (see "Still open" below).
2. **Abort.** No result panel after an abort. `MissionController.Abort()` keeps its contract: Aborted result, back to `Setup` right
   away, as today. `MissionRestartCheck`, the context menu, the log text and the README text about Abort stay valid. Aborts are not
   shown in the history.
3. **O key.** In `Setup` it works as today (setup overlay). In `Finished` it shows and hides the result panel, as long as nothing new
   has been started. The setup panel no longer shows itself on `Finished`.
4. **Free drive.** The Free drive button on the result panel hides it; the state stays `Finished` and the keyboard is free, and `O`
   brings the panel back.
5. **Esc and failed start.** The result panel reads Esc itself (while visible: same as New mission). A start that fails or is
   cancelled goes straight to the setup overlay (no result, no panel), as today.
6. **Trace background.** Preferred: the minimap's city image (reuse the minimap's city texture and `MinimapView`) with the straight
   line, the driven line, start and goal, so a deviation can be explained by the city. A neutral background (Strava style) may be
   tried as a variant; without a minimap in the scene the panel falls back to the neutral one.
7. **History.** Only runs with the same spawn → goal pair, read from `missions.jsonl`; aborted runs are left out. A global overview
   over all runs is a possible later feature, not part of this session.
8. **No data.** The panel is always shown, the flow is identical with or without data. Missing statistics or a missing/empty/
   unreadable `missions.jsonl` just shows a short note (for example "no history found") in the affected section.
9. **Deadline.** Irrelevant for the scope.

### Still open (small, can be decided in planning)

- Restart: Issue #56 asks for it, the human only named New mission and Free drive. Assumed dropped; say so if it should be kept.
- History content: does the current run appear in the table (it is already in the file; highlight it) or only earlier runs?
- History filter: same spawn → goal pair only, or also same scenario and seed?

## Drive-by observations

- `MissionSetupPanel.cs` is 456 lines and mixes visibility state (`Setup`/`Finished`/free drive) with the form; once `Finished` goes
  away, `InSetupOrFinished`, `EnsureSetup` and `DescribeResult` become partly dead. Worth trimming in the same task rather than later.
- `MissionController.Abort()` doc and README l.301 ("ends the mission as `Aborted` and returns to `Setup`") and l.354-355 log text
  describe the old behavior; they need to follow whatever the plan decides.
- `UI/README.md` still says the overlay slot's only panel is the setup panel (l.30-33, "Mission setup panel" section).
- The determinism check `MissionRestartCheck` treats `Abort()` as the path back to `Setup`; two private helpers duplicate the same
  rule (l.260-261 and l.316-320).
- `missions.jsonl` has no rotation or size cap; each line includes the whole trajectory.
