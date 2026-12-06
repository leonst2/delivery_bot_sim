# Status — 54-mission-setup-overlay

- **Base branch**: main
- **Session branch**: `forge/54-mission-setup-overlay`

## Log

started: 2026-12-06T18:00:00Z, mode: B, base: main
T1 done: d184f09 (MissionSetupModel; reviewed: approved)
T3 done: 7083dde (HudInput owner-keyed gate + keyboard drive; EditMode 138/138; reviewed: approved)
T5 done: 3df926e (MissionController.PreviewSpawn(spawnId, seed = 42), immediate reset; EditMode 138/138 verified by the orchestrator; reviewed: approved)
T4 done: 09f5ded (hotkeys V L M N C P gated, Esc untouched; EditMode 138/138; reviewed: approved)
T2 done: 622f9b7 (57 test results for MissionSetupModel; EditMode 195/195; reviewed: approved)
T6 done: bac2ea1 + 794e891 (MissionSetupPanel; follow-up applied reviewer nits: resubscribe on controller change, throttled lookup, overlayRoot warning, `O` ignored while starting; EditMode 195/195; reviewed: approved)
T7 done: b42e8bc (MissionSetupPanelPrefabBuilder + CreateDropdown/CreateInputField in HudBuilderUtil; reviewed: approved)
T8 done: 29f1e25 (OverlaySlot: last child, nested Canvas overrideSorting order 30 + GraphicRaycaster, no Image; EditMode 195/195; reviewed: approved)
T9 done: 718ac16 (built MissionSetupPanel.prefab + SimHUD.prefab with OverlaySlot; CitySim.unity only got 444 lines of RectTransform default overrides on the SimHUD instance — left out by the user's decision, Mission object still in the scene; builders logged no errors; EditMode 195/195; reviewed: approved)
T11 done: 3b5f296 + caeb6c6 (window alpha 1, backdrop 0.7; prefab rebuilt, guid unchanged, SimHUD's nested instance still valid; RTs are LDR ARGB32, linear colour space — root cause of the see-through not confirmed, gone with alpha 1; reviewed: approved)
T12 done: 6fca3bf (preview the selected spawn on every hidden→visible transition in Setup; one retry; EditMode 195/195; reviewed: approved)
T13 done: 8369b85 (MissionController blocks HudInput while IsStarting via ApplyGate; unblocks on Running/Fail/OnDisable/OnDestroy; reviewed: approved)
T14 done: af6c733 (dropdown items 28 px, label overflow, toggle colours, footer "O: hide/show before a mission · Esc: abort a running mission"; prefab rebuilt, guid unchanged; Play-mode screenshot by the implementer shows readable entries; reviewed: approved)
T16 done: 1bf69e8 (minimap skips inactive cyclists; reviewed: approved)
T15 done: 22a16ec (overlay also in Finished for Reached/TimedOut with a neutral result line; Start/spawn change ReturnToSetup first; `O` in Setup and Finished; EditMode 195/195; reviewed: approved)
T10 done: be2c0c4 + b03b209 (README, UI/README, CLAUDE.md; review round 1: CHANGES_REQUESTED, preview/Free-drive/`O` wording and wrapping; round 2: approved)
forge-diff (final): every changed file is declared in plan.md; `CitySim.unity` (T9) unchanged by the user's decision (only RectTransform noise); no Co-Authored-By trailers
EditMode 195/195 after a Unity restart (the CLI bridge had stopped answering after a recompile during Play mode; scene noise discarded again).
Unity re-saved CitySim.unity on its own again (+588 lines of noise); discarded as before.
Play check after T11/T12: window opaque over the maximized minimap (`overlay-check-opaque.png`); `[Mission] Preview: robot at Spawn_West` at Play start.
Unity re-saved CitySim.unity on its own again (+588 lines of RectTransform default overrides in the SimHUD instance); discarded with git restore as in #53. T9 saves the scene anyway: check its diff there.

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->

From the reviewers (plan.md's own checks run after T9):

- [x] T3 – hold W while driving, then open the overlay – robot stops once and ignores keys; after the overlay closes W drives again, even if still held
- [x] T6 – overlayRoot must be a child of the panel object (T7/T8): the panel warns once if it is the panel itself or an ancestor
- [x] T6 – `O` during the start sequence does nothing; Esc during the start shows the overlay again with a red "aborted" line
- [x] T7/T9 – overlay window centered, rows don't overlap; each dropdown list shows above the window and is clickable; backdrop clicks don't reach the HUD; typing in the seed field works
- [x] T8/T9 – maximize the minimap, then open the overlay (`O`): the overlay stays on top and clicks don't reach the minimap; with the overlay hidden, minimap click-to-goal and panel hotkeys work unchanged
- [x] T5 – CitySim, Setup – context menu "Preview first spawn" – robot jumps to the spawn and settles, state stays Setup, `/drive_cmd` gate closed; then Start – mission begins normally from that spawn, no spurious preview warning

### Play-mode checks via the Unity CLI (2026-12-06, CitySim, no ROS endpoint)

- [x] Overlay visible at Play start, keyboard gate set (`HudInput.KeyboardBlocked`), state Setup
- [x] Dropdowns: Spawn West/East/South, Goal Bakery/Pharmacy/PostOffice/School/Courtyard, Scenario none + 8 scenarios; defaults first/first/none/42
- [x] Spawn change previews: East → robot at (45.00, 6.75), South → (6.75, −45.00); `[Mission] Preview: robot at Spawn_…`; state stays Setup
- [x] Seed validation: letters are stripped by the Integer field → "Seed is empty." and Start disabled; 4294967296 → "Seed is too large (max 4294967295)."; 7 → Start enabled
- [x] Start (South → Bakery, empty_street, seed 7): overlay hides at once, gate released, `[Mission] Running: Spawn_South → Goal_Bakery, scenario empty_street, seed 7 …`
- [x] Abort while Running: overlay back, gate set, last choice kept (South, Bakery, empty_street, 7)
- [x] Failed start (SimControl disabled): overlay hides, comes back after ~8 s with "reset did not complete" in red
- [x] Minimap maximized while the overlay is open: overlay draws on top; EventSystem raycast at the centre hits `Window`, over the minimap area hits the `Overlay` backdrop (clicks blocked)
- [x] Free drive: overlay hides, gate released, state Setup; a mission started afterwards (context menu) and aborted brings the overlay back
- [x] ROS line without endpoint: "ROS: not connected - the mission still runs, but only the keyboard drives the robot"
- No exceptions in the console; working tree clean after leaving Play mode. Screenshot: `overlay-check.png` (overlay over the maximized minimap).

Findings:
- The window looks clearly translucent over RenderTexture images (camera panel, maximized minimap) although its colour alpha is 0.94; over the 3D view it looks fine. Readability suffers over the minimap.
- At Play start the robot stays at its scene pose; the preselected spawn is only previewed after a change.

User rechecks after T13–T16 (2026-12-06): all OK (keys blocked while open, seed field, `O`, Esc, readable dropdowns, start while holding W, overlay after Reached, no stale cyclist dot). ROS line with a running endpoint not checked (container stopped).

### User tests (2026-12-06, real keys and mouse)

- [x] Overlay, Start, Free drive, `O` in Setup, Esc abort and spawn preview work as intended
- [x] Dropdown lists unreadable when opened (only the closed field shows the choice) → fixed in T14, rechecked by the user: OK
- [x] After driving and Esc, every Start failed with "reset failed: robot not at rest after 5,0 s (|v| ≈ 1,99 m/s)" — keyboard full throttle during the start sequence; the minimap then kept the old goal → fixed in T13, rechecked by the user: OK
- [x] After "Reached" no menu and Esc does nothing (state Finished) → fixed in T15, rechecked by the user: OK
- [x] Minimap keeps an orange cyclist dot after the cyclist finished its route → fixed in T16, rechecked by the user: OK
- Notes: choosing a scenario does nothing until Start (by design; scenario preview not planned); `O` does nothing while a mission runs (by design: Esc aborts) → footer reworded in T14; the selected goal is not on the minimap in Setup → #57

## Drive-by observations

- T1: `TryParseSeed` rejects more than 10 characters, so "00000000042" is refused as "too large" (unlikely edge case).
- T3: an owner destroyed without `HudInput.Unblock` keeps the keyboard blocked until the next Play start; T6 must unblock in `OnDisable`/`OnDestroy`.
- T5: a ROS `/sim/reset` that supersedes a pending preview logs "Preview reset failed: superseded by a newer reset" (harmless).
- T9: every scene save writes ~440–590 lines of RectTransform default overrides (value 0) onto the SimHUD prefab instance in CitySim.unity — probably layout-driven RectTransforms. Worth handling with #79 (HUD redesign), where the builders change anyway.
- T6: Esc during the start sequence shows a red "aborted" line (from `LastError`); the error line stays until the next Start click.

- T16: minimap skips cyclists that are not activeInHierarchy (finished routes) (1bf69e8).

## Completion

- Tasks completed: 16 of 16 (T1–T10 planned, T11–T16 added from the Play-mode checks and the user's tests with the user's approval)
- Files touched (excluding .meta and .forge): 19 — `Scripts/Mission/MissionSetupModel.cs`, `Tests/Editor/Mission/MissionSetupModelTests.cs`,
  `Scripts/HudInput.cs`, `Scripts/DeliveryBotKeyboardDrive.cs`, `Scripts/{CameraPanel,LidarPanel,MinimapPanel,FollowCamera,PlanPathOverlay}.cs`,
  `Scripts/MissionController.cs`, `Scripts/MissionSetupPanel.cs`, `Editor/MissionSetupPanelPrefabBuilder.cs`, `Editor/HudBuilderUtil.cs`,
  `Editor/SimHudPrefabBuilder.cs`, `UI/Panels/MissionSetupPanel.prefab`, `UI/SimHUD.prefab`, `README.md`, `UI/README.md`, `CLAUDE.md`
- Commits on the branch: 33 (19 code/docs commits, the rest FORGE bookkeeping)
- Checks: EditMode 195/195; Play-mode checks via the Unity CLI and the user's key/mouse tests all passed; not checked: the ROS line with a running endpoint
- Follow-ups outside #54: CitySim.unity RectTransform noise on every scene save (→ #79); scenario preview on selection (not planned); selected goal on the minimap before Start (→ #57)
- PR: see below
