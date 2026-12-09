# Status — 79-hud-redesign

- **Base branch**: main
- **Session branch**: `forge/79-hud-redesign`

## Log

started: 2026-12-09, mode: B, base: main
T1 done: 19db435 (reviewed: approved; EditMode 340/340)
T2 done: bff1325 (reviewed: approved; compile clean)
T3 done: 7656bd4 (reviewed: approved; EditMode 340/340)
T4 done: 9493ba6 (reviewed: approved; EditMode 340/340)
T5 done: 4152cb3 (reviewed: approved; EditMode 340/340)
T6 done: 95873ec (reviewed: approved; EditMode 340/340)
B2 complete
T7 done: 48f7548 (reviewed: approved; EditMode 340/340; B3 complete)
T8 done: 7d65c8f + dcb7467 (round 1 CHANGES_REQUESTED: pre-redesign measurements labelled; round 2 approved; B4 complete)
diff cross-reference: 19 files changed vs main, exactly the files declared in the plan; no scope leaks
follow-up from user review (Play mode, 2026-12-09): rounder corners, mission overlays in the HUD style; plan extended with T9–T11 (B5–B7)
T9 done: 041eb38 (reviewed: approved; EditMode 340/340; corner radius 2 px -> 10 px)
T10 done: 3cdea22 (reviewed: approved; compile clean)
T11 done: f23e37d (reviewed: approved; EditMode 340/340; CitySim.unity unchanged, dangling overrides reverted)

## Manual checks

- [x] T1 – CitySim after rebuild – buttons rounded, idle alpha 0.12; toggling V/L/M turns the button blue and back; runtime colour matches build-time
- [x] T1 – CitySim after rebuild – header bars: upper-case dim title, 1 px border, rounded corners without artefacts

- [x] T2 – CitySim Game view 16:9 after T7 – camera column about 23 % wide at the right edge, LiDAR/minimap slots keep their size
- [x] T2 – CitySim Game view 16:10 and 21:9 – slots don't overlap, status bar texts not clipped
- [x] T2 – CitySim – nested panels hide their SlotPlaceholder; OverlaySlot still draws above the maximized minimap and blocks clicks

- [x] T3 – CitySim after T7 – `V` cycles Stereo, Disparity, Side with >= 2 tiles each (L over R; L over disparity; side L, side R, stereo L); captions and titles update
- [ ] T3 – CitySim Side view with detections – magenta markers appear on the side tiles and line up; Det toggles them
- [ ] T3 – CitySim without stereo cameras – left tile shows the stand-in in all three views; status says "Stand-in view until the robot's stereo cameras exist"
- [ ] T3 – CitySim Profiler – no new per-frame GC allocations, frame time as before
- [ ] T3 – CitySim at ~23 % column width – Stereo/Disp/Side/Det buttons, titles and captions not clipped, tiles keep aspect ratio

- [ ] T4 – CitySim Play 1920×1080 – minimap header shows the full runtime title without running past the panel edge; LiDAR header shows "LiDAR · Raw (…)"
- [ ] T4 – CitySim 16:10 and 21:9 – same headers stay inside their slots; LiDAR row (Raw, Filtered, Mock, Obstacles, Stop zone) and minimap row (Costmap (M), Plan, Refresh, Maximize (N)/Restore (N)) show all labels
- [ ] T4 – CitySim `N` – minimap centred at about 90 % of the shorter side over the dimmed HUD with opaque WindowColor background; click outside or `N` restores; click sets a goal; `M` costmap and plan overlays line up
- [ ] T4 – CitySim `L` – source cycles Raw/Filtered/Mock; active toggle highlight matches other panels; plot square, ring labels readable
- [ ] T4 – after T7 – LidarPanel/MinimapPanel prefabs show the new header; slot background not doubled behind the panel

- [ ] T5 – CitySim after T7 – setup overlay centred over dim backdrop, "NEW MISSION" header clear of the Spawn row, dropdowns and Start/Free drive buttons in shared style, backdrop clicks don't reach the HUD
- [ ] T5 – CitySim – result overlay centred; heading, route text, stats readable; warning text amber; history rows (current row yellow) and trace unchanged; both buttons work
- [ ] T5 – CitySim – trigger a setup error (invalid seed or goal): error text red and readable on the new window colour

- [ ] T6 – CitySim Play with `C` follow on – robot sits in the free centre, not behind the camera column or the left panels (needs T7's scene value 0.51)

- [ ] T7 – CitySim Play with the endpoint up – camera column at the right (x 0.76–0.99), LiDAR top left, minimap bottom left, status bar at the bottom; nothing overlaps or is clipped; Console shows no new red errors apart from the ROS connection error when the endpoint is down
- [ ] T7 – CitySim camera panel – `V` cycles only Stereo, Disparity, Side; no left/right buttons present

- [ ] T9 – CitySim Play 1920×1080 – panels, buttons and slots show about 10 px corners; if too round lower the effect by raising `HudBuilderUtil.CornerPixelsPerUnit` (0.6 ≈ 8 px, 0.7 ≈ 7 px) and rebuild; header bars sit inside the panel corners, rounded bottom corners of the header acceptable
- [ ] T10 – CitySim – setup overlay: header, evenly spaced rows, Start in accent colour, Free drive idle; dropdown lists open inset without items poking over the rounded corners; scrollbar and selection work
- [ ] T10 – CitySim – result overlay (finish or abort a mission): header shows the outcome label, stats/route/trace/history/buttons don't overlap, New mission in accent colour; empty-history note readable; 16:10 and 21:9 stay centred
- [ ] T8 – PR – before/after screenshots at 16:9 attached (captured by the user)
- [ ] T3/T8 – CitySim Profiler, Side view with the camera panel on and off – frame time unchanged; then update the pre-redesign cost figures in `UI/README.md` (camera ~3.6 ms, LiDAR 0.68 ms, minimap 1.10 ms are labelled "measured before the redesign")

## Drive-by observations

- T7: `CitySim.unity` gained 3 dangling SimHUD override groups (9 lines, fileIDs absent from SimHUD.prefab; harmless, the scene already carries ~217 such overrides). Reverting those hunks would be a clean-up
- T7: the 4 console errors seen after the rebuild are not from this branch (ROS endpoint down, bad CLI probes, one transient mid-edit CS0103 in the minimap builder that is gone)

- T5: `MissionSetupPanel.k_ErrorColor` (1, 0.3, 0.3) differs slightly from palette `ErrorColor` and wins at runtime; aligning needs a script change (follow-up)
- T5: result window has no header bar (heading is script-bound at y 16–56); setup has one, so the two windows differ slightly

- T4: runtime `UpdateTexts` in LidarPanel/MinimapPanel overwrite the upper-cased build-time header, so the `L` key hint never shows in Play and headers are mixed case; fixing needs a script change (follow-up)
- T4: `SmallButton` and `BottomBand` are duplicated in the lidar and minimap builders (pre-existing)

- T3: comment at `CameraPanel.cs:425` says the stand-in renders "every frame"; it is rate-limited to `standInRateHz` (10 Hz). `CameraPanel.cs` is not in T8's files, so fix at the next touch
- T3: the T8 UI README table must drop the Stereo L / Stereo R row (`UI/README.md:58`) — done in T8

- Follow-ups worth separate issues: runtime header text of LiDAR/minimap hides the build-time upper-case header and the `L` key hint; `MissionSetupPanel.k_ErrorColor` vs palette `ErrorColor`; per-panel collapse / "clean view" key (deferred, research Answers #5); the `CameraPanel.cs:425` comment fix

- T2: redundant `using DeliveryBot;` in SimHudPrefabBuilder.cs (pre-existing); one console warning seen by the reviewer, not traced

- T1: `CreateHeader` has a redundant `Band` call; magic lerp factors in `CreateDropdown`/`CreateInputField`; `CreateStyledButton` is a thin alias of `CreateButton`

## Completion

Tasks completed: 11 of 11 (T1–T11; T9–T11 added after the user's Play-mode review). Implementation commits on `forge/79-hud-redesign`: 19db435, bff1325, 7656bd4, 9493ba6, 4152cb3, 95873ec, 48f7548, 7d65c8f, dcb7467, 041eb38, 3cdea22, f23e37d, plus session artifact commits. Files touched vs main: 19 (7 builders, 3 scripts, 5 panel prefabs, SimHUD.prefab, CitySim.unity, 2 READMEs). EditMode tests 340/340 after T11. Open: the unticked Manual checks above (Play mode, 16:10 and 21:9, Profiler, screenshots). PR: not opened.
