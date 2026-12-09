# Brainstorm — 79-hud-redesign

> Divergent options. No commitments. No code.

## Topic

Redesign the HUD so the 3D view gets the centre of the screen back (camera views at most ~25 % of the width, at least two visible at once) and
all panels share one modern visual style, while keeping every panel's function and key (`L`, `M`, `N`, `V`, `C`, `P`, `Esc`).

## Context

Issue [#79](https://github.com/eric1162/delivery_bot_sim/issues/79) (labels ui, simulation, csharp; no comments). Current state, from the
issue and the code:

- `SimHUD.prefab` is built by `Editor/SimHudPrefabBuilder.cs`; panels by `Editor/*PanelPrefabBuilder.cs`; shared helpers in
  `Editor/HudBuilderUtil.cs` (151 lines: buttons, dropdown, input field, text, rect, stretch, band). All text is legacy uGUI `Text`
  (no TextMeshPro anywhere in `Assets/DeliveryBot`). Colours are hard-coded per builder (e.g. `k_ControlColor` in `HudBuilderUtil`).
- `CameraSlot` covers the right half (x 0.50–0.99); `CameraPanel` shows one view at a time (`V` cycles stereo / L / R / disparity / side).
- `FollowCamera.robotViewportX = 0.385` shifts the robot sideways to avoid that half-screen panel (`FollowCamera.cs:32`, `:114`).
- Mission overlays (#54 setup, #56 result) live in `OverlaySlot` with its own nested Canvas (order 30), so they are already independent of
  the slot layout; #57 markers render in the 3D view.
- Constraints: builders only, never hand-edit prefabs; panel logic changes only where layout needs it; slot names are an integration
  contract; no per-frame allocations; camera textures only rendered when visible; docs (`UI/README.md`, README "UI layout") must be updated.

## Options

### Option A: Right-edge camera column + shared style in `HudBuilderUtil`

**Approach.** Shrink `CameraSlot` to a column on the right edge (about x 0.76–0.99) and stack the camera feeds vertically in it. The
default view is a stereo pair (left over right); `V` still switches the content (pair, single feed, disparity, side cameras stacked as
three small tiles). The free centre goes to the 3D view, and `robotViewportX` moves close to 0.5 (or a value computed from the free region
between the left slots and the column). Styling is one set of constants plus factory helpers (`CreatePanel`, `CreateHeader`, key badge,
toggle highlight) in `HudBuilderUtil`; every builder calls them.

**Requires.** Re-layout in `CameraPanelPrefabBuilder` (vertical stacking instead of horizontal pairs), possibly a small change in
`CameraPanel` so tiles sit in a vertical layout group; anchor changes in `SimHudPrefabBuilder`; style helpers; edits to all five panel
builders and the status bar; `FollowCamera` default; docs.

**Costs.** Medium-large: touches every builder, but each edit is mechanical. Risk: letterboxing in narrow tiles (16:9 feeds at ~25 % width
are fine). Style edits and the layout change land together, so one big PR and one big visual check at three aspect ratios.

**Enables.** Matches the issue's contract directly; the right column also gives the minimap/lidar a symmetric home later; modal overlays
get a clear centre.

**Indicator.** ✅

---

### Option B: Bottom filmstrip for cameras

**Approach.** Put the camera feeds in a horizontal strip along the bottom (above the status bar), left and right stereo plus side cameras
side by side. The centre and both sides stay free vertically above the strip; the 3D view loses a band of height instead of width.

**Requires.** New horizontal strip layout, relocating the minimap and LiDAR (they currently occupy the left edge down to y 0.10), a
different `robotViewportX`/vertical framing question in `FollowCamera` (robot would need to sit above the strip, which needs a new
`robotViewportY` concept), and the same style work as A.

**Costs.** Larger than A: the follow camera only supports a horizontal offset, so it needs a logic change that the issue wants to avoid.
At 21:9 a strip uses the width well, but at 16:9 the height loss hurts a driving view, and it collides with the status bar and the maximized
minimap.

**Enables.** Many side-by-side feeds at once; works nicely on ultra-wide.

**Indicator.** ⚠️

---

### Option C: Collapsible picture-in-picture tiles

**Approach.** Small floating tiles (one per feed) docked in a corner, each with a header click to collapse or enlarge (click-to-enlarge
overlay), plus a "clean view" key that hides everything. The camera area costs close to nothing when collapsed.

**Requires.** New interaction code (collapse state, drag or dock logic, enlarge), a new key binding that must respect `HudInput`, and
state per tile; style helpers as in A.

**Costs.** Highest: new runtime UI logic, more places for per-frame cost and input-blocking bugs, and more to test by hand (Play mode
only). Risks scope creep; the issue itself suggests splitting if it grows.

**Enables.** Best demo experience; room for more feeds later.

**Indicator.** ⚠️ (good as a follow-up on top of A: collapse and clean-view, not the base layout)

---

### Option D: Split into two sessions: layout first, style second

**Approach.** Do A's layout change with minimal styling now (acceptance items for width, centre, `robotViewportX`, aspect ratios), then
a second session for the shared style asset (ScriptableObject or constants class, optional TextMeshPro) across all panels. The issue's
own scope check allows this.

**Requires.** Two plans; the second one touches every builder again. Temporary inconsistency in between.

**Costs.** More total review overhead and two rounds of rebuilding five prefabs, but each PR is smaller and the Play-mode checks are
separable. The mission overlays (#54/#56) wait on both parts only if they want the final look.

**Enables.** Lower risk per PR; style can be tuned from screenshots without touching layout code.

**Indicator.** ⚠️

---

## Considered and rejected

- **Hand-editing `SimHUD.prefab` and panel prefabs in the Editor** — violates the issue's contract; the next builder run overwrites it.
- **Switching to UI Toolkit** — a full rewrite of all panels and their input handling; far outside the issue's scope.
- **Dropping the disparity/side views to save space** — removes functionality the issue says must stay.

## Recommendation

Option A: right-edge camera column plus a single style layer in `HudBuilderUtil`, in one session, with collapse/clean-view (the good part of
C) left as an optional later issue. It satisfies every acceptance criterion with the smallest change to runtime logic (only the layout in
`CameraPanel`/`FollowCamera.robotViewportX`), and a shared helper is the only way to make all panels consistent. If the plan comes out
too big, fall back to D by cutting along "layout" versus "style".

## Open questions

1. Default content of the camera column: stereo L over R (as in the issue's example), or the two side cameras? Should `V` keep the same cycle?
2. Text: stay with legacy `Text` (no new dependency) or move to TextMeshPro for the modern look (needs TMP essentials imported and a font asset in
   the repo; also touches `MissionSetupPanel`/`MissionResultPanel` text)?
3. One session (A) or split into layout and style sessions (D)?
4. Include the optional per-panel collapse / "clean view" key now, or defer?
5. The example screenshot in the issue: is its look (dark glass, accent colour) the target, or just the layout idea?

## Decision

Chosen: Option A — 2026-12-09 — right-edge camera column plus shared style in `HudBuilderUtil`, one session. Open questions 1–5 are left for research/plan to settle.
