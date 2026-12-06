# Brainstorm — 54-mission-setup-overlay

> Divergent options. No commitments. No code.

## Topic

A centered modal window over the HUD and the 3D view, shown when Play starts and whenever the mission controller is in
`Setup`. In it the user picks **Spawn**, **Goal**, **Scenario** ("none" + the JSON scenarios) and **Seed**, sees the ROS
connection state, and presses **Start**. It talks only to `MissionController` (`StartMission`, `StateChanged`). While it
is open, the background is dimmed but keeps rendering, keyboard input doesn't reach the robot, and changing the spawn
moves the robot there as a preview.

## Context

- Issue: [leonst2/delivery_bot_sim#54](https://github.com/leonst2/delivery_bot_sim/issues/54). Builds on #53 (merged in
  PR #75): `MissionController` with `StartMission(spawnId, goalId, scenario, seed)`, `State`, `IsStarting`,
  `LastError`, `GoalTolerance`, events `StateChanged` / `MissionFinished`; Abort returns to `Setup`; "none" =
  `empty_street`. Spawn/goal points from #52 (`SimLocations.Current.Spawns` / `Goals`), scenarios from
  `SimScenario.AvailableNames()`.
- HUD (#17): `SimHUD.prefab` (Screen Space Overlay, 1920 × 1080 reference, sorting order 20) is built by
  `Editor/SimHudPrefabBuilder.cs`; panels are separate prefabs built by `*PanelPrefabBuilder` and nested into named
  slots. Widgets are legacy UGUI (`Text`, `Button`, `Image`) via `HudBuilderUtil`; no Dropdown, InputField or TMP is
  used yet (TMP Essentials aren't imported). The maximized minimap (#70) already uses a dimmed full-screen backdrop.
  `HudPanelUtil.EnsureEventSystem` creates the EventSystem (Input System UI module) at runtime.
- Keyboard: `DeliveryBotKeyboardDrive` (WASD/arrows, on the protected `DeliveryBot.prefab`, added by the setup
  window) and panel hotkeys read `Keyboard.current` directly: `L`, `M`, `N`, `V`, `C`, `P`, `Esc` (abort). There is no
  shared input gate, so typing a seed would also drive the robot and toggle panels.
- No preview API: `MissionController` resets the robot only inside `StartMission`. A spawn preview needs a reset while
  in `Setup`.
- Spawn and goal come from separate lists (`Spawn_*`, `Goal_*`), so their ids are never equal; "spawn == goal" can
  only mean "the same place".
- #79 (HUD redesign) will restyle all panels later; #56 (result panel) and #57 (markers) will also listen to the
  controller and the overlay's selection.

## Options

### Option A: UGUI panel prefab from a builder, overlay slot in the HUD, shared input gate

**Approach.** A new `MissionSetupPanel.prefab` built by a `MissionSetupPanelPrefabBuilder` (legacy UGUI: three
`Dropdown`s, an `InputField` for the seed, a Start button, a hint line, a ROS status line), nested by
`SimHudPrefabBuilder` into a new full-screen `OverlaySlot` that sits above the other slots and has a dimmed backdrop
which blocks clicks. A `MissionSetupPanel` MonoBehaviour fills the dropdowns at runtime from `SimLocations` /
`SimScenario`, shows itself on `StateChanged(Setup)` and at Play start, hides on `Running`, disables Start when the
spawn and goal are within `GoalTolerance`, and calls `StartMission`. The spawn preview goes through a new
`MissionController.PreviewSpawn(spawnId)` (only in `Setup`, reset to the spawn with the current seed, no goal). A small
static input gate (e.g. `HudInput.KeyboardBlocked`, set while the overlay is open) is checked by
`DeliveryBotKeyboardDrive` and the panel hotkeys, so neither the robot nor the panels react while the overlay is open
or a text field has focus.

**Requires.** New builder + prefab + MonoBehaviour; `SimHudPrefabBuilder` gets the overlay slot (rebuilds
`SimHUD.prefab`); `MissionController.PreviewSpawn`; input-gate checks in `DeliveryBotKeyboardDrive` (script only; the
prefab stays untouched) and the hotkey `Update`s of the panels and `FollowCamera`/`PlanPathOverlay`.

**Costs.** Medium: touches several existing scripts for the gate (one-line checks each) and the HUD builder. Legacy
`Dropdown` looks plain until #79. Determinism unaffected (UI only; the preview reset uses the same grid-aligned path).

**Enables.** Same build pattern as the other panels, so #79 can restyle it with the rest; the overlay slot can host
#56's result panel; the input gate is reusable for #56 and the maximized minimap.

**Indicator.** ✅

---

### Option B: UI Toolkit overlay (UIDocument + UXML/USS)

**Approach.** The overlay is a `UIDocument` with UXML layout and USS styling (dropdowns, int field, button), rendered
above the UGUI HUD via a panel setting with a higher sort order. Same controller calls, preview API and input gate as A.

**Requires.** UI Toolkit assets (UXML, USS, PanelSettings), a controller script, the same preview/gate changes; a
second UI system next to UGUI, with its own event handling.

**Costs.** Modern look and easy styling, but it breaks the "built by the HUD prefab builder like the other panels"
contract of the issue, mixes two UI systems (focus, click blocking and input between UGUI and UI Toolkit need care),
and #79 would have to restyle two systems or migrate everything.

**Enables.** A path towards a full UI Toolkit HUD if #79 decides to go that way.

**Indicator.** ⚠️

---

### Option C: Quick IMGUI window (`OnGUI`)

**Approach.** `MissionController` (or a small companion script) draws the setup form with `GUILayout` popups, a text
field and a button while in `Setup`, plus a dimmed full-screen box.

**Requires.** One script; preview API and input gate still needed.

**Costs.** Fastest, but looks like a debug tool, doesn't scale with the Canvas Scaler, isn't built by the HUD builder
(contract), and IMGUI's per-frame cost and layout don't match the HUD. Would have to be replaced for the presentation
anyway.

**Enables.** Nothing beyond a stop-gap.

**Indicator.** ❌

## Considered and rejected

- Overlay calling `SimControl.ResetAsync` directly for the preview — violates "calls only `MissionController`" and
  would bypass the controller's grid-aligned reset and its state checks.
- Pausing the simulation (`Time.timeScale = 0`) while the overlay is open — the camera would keep rendering but sensors,
  `/clock` and the preview reset would stop; the issue wants the scene to keep running.
- Disabling `DeliveryBotKeyboardDrive` while the overlay is open — it's on the protected prefab and other command sources
  could re-enable it; a gate it reads itself is safer and also covers the panel hotkeys.
- Input System action maps for everything — would mean rewriting every hotkey to actions; out of scope.

## Recommendation

Option A. It is the only option that fits the issue's contract ("built by the HUD prefab builder like the other
panels") and the existing UGUI HUD, it leaves the restyle to #79 for all panels at once, and the overlay slot and input
gate are reused by #56.

## Open questions

1. **Spawn preview API:** add `MissionController.PreviewSpawn(spawnId)` (reset only, in `Setup`, grid-aligned like a
   start, with the overlay's seed)? Alternative: preview only on Start (would not meet the criterion).
2. **"spawn == goal":** treat as "goal within `GoalTolerance` of the spawn" (Start disabled + hint), since the ids are
   from separate lists?
3. **Input gate scope:** block only the robot keyboard, or also all panel hotkeys (`L M N V C P`) while the overlay is
   open? (Recommended: all, otherwise typing the seed toggles panels.)
4. **Free driving without a mission:** should the overlay have a "Hide" / "Free drive" button (and a key to bring it
   back), so the robot can be driven around without starting a mission? The issue says the overlay is shown whenever
   the controller is in `Setup`, which would block that.
5. **Defaults:** preselect the first spawn, the first goal, scenario "none", seed 42? Remember the last choice after
   Abort/return to `Setup`?
6. **Start failures:** show `LastError` in the overlay (red line) after a failed start? (#53 keeps the overlay in
   `Setup` with `LastError` set.)

## Decision

Chosen: Option A — 2026-12-06 — with these decisions:

1. **Spawn preview:** new `MissionController.PreviewSpawn(spawnId)`: only in `Setup`, resets the robot to the spawn
   (grid-aligned like a start, with the overlay's seed), no scenario load, no goal.
2. **"spawn == goal":** Start is disabled while the goal lies within `GoalTolerance` of the spawn; a hint says why.
3. **Input gate:** while the overlay is open, all keyboard input is blocked: robot driving and every panel hotkey.
4. **Free drive:** a "Free drive" button hides the overlay without starting a mission (keyboard driving works); a key
   (e.g. `O`) brings it back while in `Setup`.
5. **Defaults:** first spawn, first goal, scenario "none", seed 42; the last choice is kept when the controller returns
   to `Setup`.
6. **Start failures:** `LastError` is shown in the overlay (red line) after a failed start.
