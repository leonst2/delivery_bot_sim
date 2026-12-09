# Research — 79-hud-redesign

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: right-edge camera column plus one shared style layer in `HudBuilderUtil`, in one session (brainstorm.md, Decision).

## Code map

HUD shell and builders (`Assets/DeliveryBot/Editor/`):

- `SimHudPrefabBuilder.cs` — builds `UI/SimHUD.prefab`. Slot anchors are hard-coded: `LidarSlot` (0.02,0.56)–(0.27,0.96) (`:32-33`),
  `MinimapSlot` (0.02,0.10)–(0.27,0.50) (`:35-36`), `CameraSlot` (0.50,0.08)–(0.99,0.96) (`:38-39`). `CreatePanelSlot` gives each slot a
  10 px inset, a translucent background `(0.025,0.04,0.07,0.64)` and a "SlotPlaceholder" label (`:89-111`). `CreateStatusBar` (`:152-186`):
  bottom 7.5 % of the screen, background `(0.015,0.025,0.04,0.92)`, four equal text segments at font size 17. `CreateOverlaySlot`
  (`:120-132`): full-screen nested Canvas, sorting order 30 (HUD canvas is 20). Canvas scaler: scale with screen size, 1920×1080,
  match 0.5 (`:76-87`). The builder has its own private copies of `CreateText`, `Stretch` and `CreateRectObject` (`:188-217`), duplicating
  `HudBuilderUtil`.
- `HudBuilderUtil.cs` (151 lines) — `CreateButton` (idle `(1,1,1,0.15)`, size 16, `:10-20`), `CreateDropdown`, `CreateInputField` (dark control
  colour `k_ControlColor`), `CreateText` (legacy `Text`, `LegacyRuntime.ttf`), `CreateRect`, `Stretch`, `Band`. No panel, header, key-badge or
  palette helper exists. Comments say "No TMP".
- `CameraPanelPrefabBuilder.cs` (159 lines) — button row at the top (44 px, six buttons: Stereo, Stereo L, Stereo R, Disparity, Side,
  Detections), status line at the bottom, and a `Feeds` area with a **`HorizontalLayoutGroup`** (`:67-76`). Feeds: `sideLeft`, `left`, `right`,
  `sideRight`, `disparity`. Each feed has a bold title (18), a letterboxed `RawImage` + `AspectRatioFitter` (`FitInParent`) and a caption (14).
  Hierarchy order gives the Side view its left side | stereo | right side order (`:65-66`).
- `LidarPanelPrefabBuilder.cs`, `MinimapPanelPrefabBuilder.cs` — top button bar, title (15), status and caption (13), a plot/map area; colours
  hard-coded (`(0,0,0,0.55)` plot background; minimap maximized background `(0.025,0.04,0.07,0.94)` `:37`, backdrop `(0,0,0,0.6)` `:104`).
- `MissionSetupPanelPrefabBuilder.cs`, `MissionResultPanelPrefabBuilder.cs` — centred modal windows in `OverlaySlot`: full-screen backdrop
  `(0,0,0,0.7)`, window background `(0.025,0.04,0.07,1)`; error red `(1,0.3,0.3,1)`.

Runtime (`Assets/DeliveryBot/Scripts/`):

- `CameraPanel.cs` (559 lines) — `enum View { Stereo, Left, Right, Disparity, Side }` (`:27`); `cycleKey = Key.V` (`:103`); public `FeedView`
  fields `left/right/disparity/sideLeft/sideRight`, buttons and `statusText` are wired by the builder. `UpdateFeeds()` (`:416-456`) shows or hides
  feeds per view and sets textures. `FeedView.Show` toggles `root.SetActive`. Stand-in cameras render at 10 Hz only while the relevant view is shown.
- `LidarPanel.cs` (331), `MinimapPanel.cs` (882), `SimHudStatusBar.cs` (69, four `Text` fields wired by `SetStatusTextReferences`),
  `HudPanelUtil.cs` (66: `HideSlotPlaceholder`, `EnsureEventSystem`, `HighlightButton` with hard-coded active `(0.25,0.55,0.95,0.95)` and idle
  `(1,1,1,0.15)`, `SetText`), `HudInput.cs` (keyboard gate).
- `FollowCamera.cs` — `robotViewportX = 0.385f` (`:32`, tooltip says it is the middle of the strip between 27 % and 50 %); applied through
  `FollowMath.YawForViewportX` (`CameraFollow/FollowMath.cs:52-56`), `:114-116`. The serialized value is also stored in the scene:
  `Assets/DeliveryBot/Scenes/CitySim.unity:514` (`robotViewportX: 0.385`), so changing only the script default will **not** change CitySim.
- Docs: `Assets/DeliveryBot/UI/README.md` (slot table, panel sections, status bar), root `README.md` "UI layout" table (`:153-159`).
- Tests: `Tests/Editor/CameraFollow/FollowMathTests.cs`, `Tests/Editor/Minimap/*` (`MinimapGeometryTests`).

## Contracts to respect

- Slot names `LidarSlot`, `MinimapSlot`, `CameraSlot`, `StatusBar`, `OverlaySlot` are an integration contract (UI README: "keep them unchanged").
  `HudPanelUtil.HideSlotPlaceholder` looks up a sibling named `SlotPlaceholder` under the panel's parent.
- Panels sit in slots as nested prefab instances stretched to the slot (`NestPanel`, `SimHudPrefabBuilder.cs:138-150`). `SimHUD.prefab` needs the panel prefabs
  to exist when it is built, so the order is panel builders first, then Build Sim HUD (README says so for the result panel).
- Keys: `L` (lidar), `M` (costmap), `N` (maximize, `MinimapPanel.maximizeKey`), `V` (`cycleKey`), `C` (`FollowCamera.toggleKey`), `P` (path overlay,
  per the issue), `O` (result panel), `Esc`. Readers must check `HudInput.KeyboardBlocked` (Esc excepted) (`CameraPanel.cs:212`).
- `MinimapPanel.SetMaximized` takes the panel out of its slot layout: it saves anchors/offsets, then centres the panel on the root canvas at a fraction
  of the shorter canvas side (`MinimapPanel.cs:706-732`, `maximizedFraction`), above a dim backdrop. Slot geometry is therefore not coupled to the
  maximized state, but the backdrop and background colours are set in the builder.
- `CameraPanel.FeedView` fields (`root, image, fitter, title, caption, markers`) and the six button fields are the builder/panel interface.
  `Detections` markers are positioned in pixels from the image's bottom-left corner, so they depend on the image's rect, not on the layout group direction.
- Per-frame cost: no per-frame allocations; text updates are guarded (`HudPanelUtil.SetText` only writes on change; the camera panel updates texts only
  every 30 frames).
- Prefabs are generated, never hand-edited. Protected paths are untouched by this work (none of the HUD files is protected). `CitySim.unity` is
  rewritten by Build Sim HUD (instance overrides noise; scene must be listed as a changed asset in the plan).

## Tests at risk

- `FollowMathTests` — covers `YawForViewportX`; changing the default viewport value doesn't touch the maths, so they should keep passing.
- `MinimapGeometryTests` — cover the geometry classes, not the HUD layout; unaffected unless `MinimapPanel` logic changes.
- No test covers `CameraPanel`, `HudBuilderUtil`, the builders or prefab layout. The layout acceptance criteria (aspect ratios 16:9, 16:10, 21:9, no
  overlap, N / costmap / path overlay) can only be checked in Play mode (Unity tests don't run in CI; the Game view needs focus). They go under
  `## Manual checks`.
- A pure helper for the layout (e.g. computing the free-centre region or the robot viewport X from slot anchors) could be unit-tested in an asmdef like
  `FollowMath`; it doesn't exist yet.

## External constraints

- **Text:** `com.unity.ugui 2.0.0` is the only UI package in `Packages/manifest.json`; there is no TextMeshPro essentials folder (no `Assets/TextMesh Pro`)
  and no TMP font asset in the repo. All HUD scripts use `UnityEngine.UI.Text` fields (`CameraPanel`, `LidarPanel`, `MinimapPanel`, `SimHudStatusBar`,
  mission panels). Moving to TMP means changing field types in those runtime scripts (not "only where the layout needs it"), importing TMP
  Essentials resources, and the legacy `Dropdown`/`InputField` helpers (explicitly "No TMP") would need TMP variants. The built-in legacy font is
  `LegacyRuntime.ttf`; there is no monospace or custom font in the repo yet.
- **Canvas:** reference 1920×1080, match 0.5. At 21:9 the canvas is much wider relative to its height, so slots anchored by normalized x get wider in
  pixels. A column at x 0.76–0.99 is ~0.23 of the width at every aspect, but its pixel width is large at 21:9 and small at 16:10. Fonts scale with the
  mixed match, so readability at the narrow end needs a size check.
- **Camera rendering cost:** the stereo and side publishers render at their capture rate for ROS regardless of the HUD (`StereoCameraPublisher`
  is disabled in code only when its own preconditions fail, `:108`). The panel itself renders stand-ins only when shown. "Camera textures only
  rendered when visible" therefore applies to the panel's stand-in cameras; showing two feeds at once means the panel just displays two existing
  `RenderTexture`s.
- **Existing view sizes:** Stereo currently shows two 4:3 feeds; Side shows three feeds (two 16:9 side + one 4:3 stereo). A vertical stack of
  three in a ~25 %-wide column at 1080p gives about 440×~250 px per tile, enough for 16:9 and 4:3 letterboxed.
- **Right edge today:** `CameraSlot` spans y 0.08–0.96 and the status bar occupies y 0–0.075; the lidar and minimap are 25 % wide on the left (x 0.02–0.27).
  A right column of the same ~25 % width would make the layout symmetric and leave x 0.27–0.75 free (centre x 0.51), which is where `robotViewportX`
  would go (and the scene value would need updating).
- **Mission overlays:** `OverlaySlot` is independent of the slots (own Canvas, sorting 30), so #54/#56 already have the centre; the criterion "room for
  centred modal overlays without moving panels" is already met structurally and only needs a visual check.

## Open questions

1. **Default camera content.** Stereo L over R (issue example), or the two side cameras? Keep the existing `V` cycle (Stereo → L → R → Disparity → Side) or
   change what each view shows in the column (e.g. Side = three stacked tiles)? The issue requires at least two feeds visible at once, so "Stereo L / R"
   single-feed views would no longer meet that unless the column always keeps a second tile.
2. **TextMeshPro or legacy `Text`?** TMP needs a package import and changes the field types in all panel scripts plus dropdown/input helpers; legacy `Text`
   keeps runtime scripts untouched but limits fonts (no SDF, no letter-spacing/small caps).
3. **Style definition.** Constants in `HudBuilderUtil` (the issue's first choice) or a small style asset (ScriptableObject)? Runtime code also carries
   colours (`HudPanelUtil.k_ButtonActive/Idle`), so the active-toggle highlight would need to share the value with the builder side.
4. **`robotViewportX`.** Is the value 0.51 fine (centre of x 0.27–0.75), or should the robot sit at screen centre (0.5)? And should the CitySim scene
   value be updated by the builder run, by hand, or via a computed default?
5. **Per-panel collapse and "clean view" key** — in scope or deferred (brainstorm Open question 4)?
6. **Left column.** Keep LiDAR + minimap at 25 % width, or shrink them too to give the centre more room? Acceptance criteria only constrain the camera column.
7. **Screenshots.** The PR needs a before/after image; who captures them (Play mode needs Unity focused)?

## Answers (2026-12-09, "use your defaults")

1. **Camera content:** the column defaults to stereo left stacked over right. `V` keeps cycling the column's content (stereo pair → disparity → side
   cameras stacked); single-feed views (Stereo L / Stereo R) are dropped from the cycle or keep a second tile so that at least two feeds stay visible.
   The plan settles the exact cycle.
2. **Text:** legacy `Text` (no TextMeshPro). Style is limited to what uGUI `Text` supports (colour, size, bold, small caps by upper-casing in the builder).
3. **Style definition:** constants plus factory helpers in `HudBuilderUtil`; runtime `HudPanelUtil` highlight colours are aligned with them.
4. **`robotViewportX`:** 0.51 (centre of the free region x 0.27–0.75), set in the script default and in `CitySim.unity` by the Build Sim HUD run;
   tooltip text updated.
5. **Collapse / clean view:** deferred to a follow-up issue.
6. **Left column:** LiDAR and minimap keep their size; only restyled.
7. **Screenshots:** the user captures before/after images for the PR; the plan lists this under Manual checks.

## Drive-by observations

- `SimHudPrefabBuilder` duplicates `CreateText`, `Stretch`, `CreateRectObject` that already exist in `HudBuilderUtil`; a style pass will have to pick one.
- `FollowCamera` tooltip for `robotViewportX` hard-codes the HUD geometry ("to 27 % … from 50 %") and will go stale.
- `HudPanelUtil` (runtime, namespace `DeliveryBot`) and `HudBuilderUtil` (Editor) both define button colours independently.
- Status bar text is four equal 25 % segments, so long grid-step strings may truncate at 17 px on narrow aspect ratios.
- The UI README "Building and editing the shell" section still says to preserve panel prefabs manually; the builder now nests them automatically.
