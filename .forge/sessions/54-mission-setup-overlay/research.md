# Research — 54-mission-setup-overlay

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: a UGUI `MissionSetupPanel.prefab` built by its own builder and nested by `SimHudPrefabBuilder` into a new
full-screen overlay slot with a dimmed, click-blocking backdrop; a `MissionSetupPanel` MonoBehaviour that only talks to
`MissionController`; a new `MissionController.PreviewSpawn`; a shared keyboard gate read by the robot keyboard drive and
every hotkey; a "Free drive" button and a key (`O`) to bring the overlay back (decisions 1–6 in `brainstorm.md`).

## Code map

**HUD build pipeline**

- `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs` — Tools > Delivery Bot > Build Sim HUD. Builds the root
  (`Canvas` Screen Space Overlay, `sortingOrder = 20`, `CanvasScaler` 1920 × 1080, match 0.5, `GraphicRaycaster`)
  (`:21-26`, `:72-84`), slots via `CreatePanelSlot(name, placeholder, anchorMin, anchorMax)` (`:86-108`: offsets 10,
  translucent `Image` with `raycastTarget = false`, placeholder `Text`), nests panel prefabs with `NestPanel(slot,
  path)` (`:114-126`, skipped if the prefab doesn't exist), then `CreateStatusBar` (`:128-`). Saves
  `Assets/DeliveryBot/UI/SimHUD.prefab`, instantiates it into the active scene if missing, **and saves the active scene**
  (`:48-61`). Children order = draw order: LidarSlot, MinimapSlot, CameraSlot, StatusBar.
- `Assets/DeliveryBot/Editor/HudBuilderUtil.cs` — `CreateButton` (Image 15 % white + Button + centred Label 16 pt),
  `CreateText` (legacy `Text`, `LegacyRuntime.ttf`, `raycastTarget = false`), `CreateRect`, `Stretch`, `Band`. No
  Dropdown/InputField helpers.
- Panel builders (`LidarPanelPrefabBuilder.cs`, `MinimapPanelPrefabBuilder.cs`, `CameraPanelPrefabBuilder.cs`) — pattern:
  `public const string PrefabPath = CameraPanelPrefabBuilder.PanelFolder + "/<Name>.prefab"`, menu item
  `Tools/Delivery Bot/Build <Name>`, root `RectTransform` stretched, panel MonoBehaviour added, references assigned to
  its public fields, `PrefabUtility.SaveAsPrefabAsset`. Panels live in `Assets/DeliveryBot/UI/Panels/`.
- `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs:101-109` — the existing dimmed backdrop: full-stretch `Image`
  black 60 %, `raycastTarget = true`, a `Button` with `Transition.None`, inactive by default.
- `Assets/DeliveryBot/UI/README.md` — HUD contract: slot names are part of the integration contract, panels are
  separate prefabs nested by the builder; documents each slot.
- `Assets/DeliveryBot/Scripts/HudPanelUtil.cs:21-27` — `EnsureEventSystem()` creates an `EventSystem` with
  `InputSystemUIInputModule` at runtime (CitySim has none of its own); `HighlightButton`, `SetText`,
  `HideSlotPlaceholder`.
- Packages: `com.unity.ugui` 2.0.0 (legacy `Dropdown`/`InputField` available; TMP is part of ugui 2.0 but the TMP
  Essential Resources are not imported), `com.unity.inputsystem` 1.20.0.

**Mission controller (#53)**

- `Assets/DeliveryBot/Scripts/MissionController.cs` — `State` (`:82`), `IsStarting`, `LastError` (`:84`),
  `GoalTolerance` (`:89`), events `StateChanged` / `MissionFinished` (`:100-101`). `StartMission(spawnId, goalId,
  scenario, seed)` (`:152-161`) rejects outside Setup / while starting; `BeginSequence` (`:190-208`) validates ids via
  `SimLocations.Current.TryGet` and kind; failures go through `Fail(reason)` (`:210-219`, warning `[Mission] Start
  failed: …`, state stays `Setup`, `LastError` set). Start sequence in `FixedUpdate` (`:221-`): `WaitGrid`
  (`SensorGrid.StepsUntilGrid`) → `ResetAsync(spawn.position, spawn.rotation, seed)` → settle → `LoadScenario` →
  settle → publish goal → `CompleteStart` → Running. "none"/empty → `empty_street` (`ResolveScenario`, `:178-186`).
  `Update` (`:116-122`) reads `abortKey` (Esc) only while Running or starting. Context menu entries (T14) at the end of
  the file. No API to reset the robot while in `Setup` without starting.
- `Assets/DeliveryBot/Scripts/SimControl.cs` — `ResetAsync` supersedes a pending reset; removes dynamic objects, keeps
  scenario boxes; completes once the robot is at rest.
- `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs` — `Current`, `Spawns`, `Goals` (sibling order),
  `SimLocation.id`, `displayName` ("Bakery"), `position`. City: 3 spawns, 5 goals (`City.prefab`).
- `Assets/DeliveryBot/Scripts/SimScenario.cs:78` — `SimScenario.AvailableNames()` (8 scenarios, alphabetical).
- `Assets/DeliveryBot/Scripts/RosBridgeStatus.cs:10-12` — static `RosBridgeStatus.IsConnected`.
- `Assets/DeliveryBot/Scripts/SimHudStatusBar.cs` — shows "ROS: Connected/Disconnected" in the status bar.

**Keyboard readers (all read `Keyboard.current` directly in `Update`)**

- `Assets/DeliveryBot/Scripts/DeliveryBotKeyboardDrive.cs:27-45` — WASD/arrows → `SetCommand` while held, one stop on
  release. On the protected `DeliveryBot.prefab` (added by the setup window); script edits are fine, prefab edits not.
- `CameraPanel.cs:212-213` (`V`), `LidarPanel.cs:123-124` (`L`), `MinimapPanel.cs:252-254` (`M`, `N`),
  `FollowCamera.cs:80-81` (`C`), `PlanPathOverlay.cs:128-129` (`P`), `MissionController.cs:120-121` (`Esc`).
  `O` is unused.
- `MinimapPanel.cs:686-699` — maximizing reparents the panel and its backdrop to the canvas root and calls
  `SetAsLastSibling()`, so a maximized minimap draws above any slot created earlier in the HUD.

**Tests**

- `Assets/DeliveryBot/Tests/Editor/Mission/` (asmdef `DeliveryBot.Mission.Tests` → `DeliveryBot.Mission`) — pure
  mission logic tests (109 EditMode tests in the project). UI MonoBehaviours have no tests; pure helpers would go into
  `Scripts/Mission/` (asmdef `DeliveryBot.Mission`, no UnityEngine.UI reference).

## Contracts to respect

```
public bool StartMission(string spawnId, string goalId, string scenario, uint seed)   // MissionController
public MissionState State; public bool IsStarting; public string LastError; public float GoalTolerance;
public event Action<MissionState> StateChanged;
public Task<ResetSimResponse> ResetAsync(Vector3 position, Quaternion rotation, uint seed)   // SimControl
```

- Issue #54: overlay talks only to `MissionController` (`StartMission`, `StateChanged`); shown at Play start and on
  every entry to `Setup`; dimmed background, camera keeps rendering; Start disabled while spawn == goal with a hint;
  spawn change previews the robot at the spawn; overlay hides on Start; keyboard doesn't reach the robot while it is
  open; ROS state with a note when not connected.
- HUD contract (`UI/README.md`): built by builders, slot names stable, prefabs rebuilt rather than hand-edited. A new
  slot name must be documented there and in README "UI layout".
- `SimHudPrefabBuilder` saves the active scene: running it with CitySim open writes `CitySim.unity` (and may
  re-serialize unrelated overrides, as seen in #53). The scene/prefab files it touches must be listed in the plan.
- Protected: `DeliveryBot.prefab` (keyboard drive is on it; only its script may change).
- Command sources (CLAUDE.md): `DeliveryBotKeyboardDrive` calls `SetCommand` only while a key is held plus one stop on
  release; a gate must not leave a command latched (block → treat as "no key held", one stop if it was driving).
- Determinism: the preview must not change how a started mission resets (Start still does its own grid-aligned reset
  with the request's seed).

## Tests at risk

- None of the existing EditMode tests cover the HUD, the panels' hotkeys or the keyboard drive; all 109 must still pass.
- Builders have no tests; the rebuilt prefabs (`SimHUD.prefab`, the new panel prefab) are checked by diff and Play mode.
- Manual: minimap click-to-goal and maximize (#70), panel hotkeys, keyboard driving after the overlay closes, Esc
  abort while Running.

## External constraints

- Legacy `Dropdown`/`InputField` built from code need template children (or `DefaultControls.CreateDropdown` /
  `CreateInputField` with `DefaultControls.Resources` sprites from `AssetDatabase.GetBuiltinExtraResource<Sprite>(
  "UI/Skin/…")`), plus an EventSystem (created at runtime by `HudPanelUtil.EnsureEventSystem`).
- Play mode only advances while Unity is focused; Play-mode checks are manual or via the Unity CLI.
- #79 will restyle the whole HUD later; this overlay uses the current plain style.

## Open questions

1. **Drawing order vs. the maximized minimap:** the maximized minimap moves itself to the last sibling of the canvas
   root, so it would draw above an overlay slot. Give the overlay slot its own nested `Canvas` (override sorting, higher
   order, own `GraphicRaycaster`), or restore the minimap when the overlay opens? (Leaning: nested canvas, so the
   overlay is always on top and blocks clicks to everything below.)
2. **Preview alignment:** decision 1 says "grid-aligned like a start". The preview isn't recorded and Start resets
   again on the grid with the request's seed, so an immediate `ResetAsync` would be simpler. Keep the grid alignment
   (reuse the start sequence up to the reset) or reset immediately?
3. **When the overlay hides:** on `StartMission` accepted (`IsStarting`) or on `StateChanged(Running)`? With "accepted",
   a start that fails later (reset/scenario) must bring the overlay back with `LastError`.
4. **Where the keyboard gate lives:** a small static class in `Scripts/` (Assembly-CSharp, e.g. `HudInput`) read by the
   seven readers — or a pure flag in `DeliveryBot.Mission`? (All readers are Assembly-CSharp.) Should `Esc` also be
   blocked by the gate (overlay is only open in Setup, where Esc does nothing anyway)?
5. **Testable logic:** extract the pure parts (defaults, seed parsing/validation, spawn–goal distance rule, "keep last
   choice") into a small class in `DeliveryBot.Mission` with EditMode tests?

### Answers (user, 2026-12-06)

1. The overlay slot gets its own nested `Canvas` (override sorting, higher order than the HUD, own
   `GraphicRaycaster`), so it draws above everything, including the maximized minimap, and its backdrop blocks clicks
   to everything below.
2. `PreviewSpawn` resets immediately (no grid wait): the preview isn't recorded, and Start still does its own
   grid-aligned reset with the request's seed. This replaces "grid-aligned like a start" in brainstorm decision 1.
3. The overlay hides as soon as `StartMission` is accepted; if the start fails later, it shows again with `LastError`
   in red.
4. The keyboard gate is a small static class `HudInput` in `Assets/DeliveryBot/Scripts/` (Assembly-CSharp), read by
   `DeliveryBotKeyboardDrive` and the hotkeys `V`, `L`, `M`, `N`, `C`, `P`. `Esc` is not gated (it does nothing in
   `Setup`).
5. Pure logic (defaults, seed parsing/validation, spawn–goal distance rule, keeping the last choice) goes into a small
   class in `Scripts/Mission/` (asmdef `DeliveryBot.Mission`) with EditMode tests in `Tests/Editor/Mission/`.

## Drive-by observations

- `SimHudPrefabBuilder` saving the active scene is why HUD rebuilds touch `CitySim.unity`; worth keeping in mind for #79.
- `MissionController.Update` reads Esc only while Running/starting, so the overlay (Setup) and Esc don't conflict.
