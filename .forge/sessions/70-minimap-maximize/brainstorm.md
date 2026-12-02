# Brainstorm — 70-minimap-maximize

> Divergent options. No commitments. No code.

## Topic

A maximize/restore button (plus a key) for the HUD minimap, so goals can be picked precisely on a large map.

## Context

[delivery_bot_sim#70](https://github.com/leonst2/delivery_bot_sim/issues/70). `MinimapPanel` (#18) sits in
`MinimapSlot` (bottom left, ~25 % × 40 % of the screen). The whole city fits into it, so one screen pixel is roughly
0.25 m and clicks land several cells off. Click-to-goal (`/goal_pose`), markers and the costmap overlay must keep
working; no new ROS topics.

## Options

### Option A: Move the existing panel into a full-screen overlay

**Approach.** On maximize, the panel reparents its own RectTransform to the root canvas (last sibling), centred at
~90 % of the shorter side, above a dim backdrop. Restore puts parent, sibling index, anchors and offsets back.

**Requires.** State handling in `MinimapPanel`, a button and a backdrop from the prefab builder.

**Costs.** Small. Reparenting UI at runtime needs care (layout rebuild, the backdrop under the panel).

**Enables.** One implementation of drawing and input; markers (canvas units) and click mapping (`mapArea` rect)
already work at any size.

**Indicator.** ✅

---

### Option B: A second, large minimap panel

**Approach.** A separate full-screen minimap instance, shown instead of the small one.

**Requires.** A second panel in the HUD, shared state (goal, plan, costmap) or double subscriptions, a second camera
render.

**Costs.** Duplicate subscriptions and textures, state to keep in sync, more prefab work.

**Enables.** Independent layouts for the two sizes.

**Indicator.** ⚠️

---

### Option C: Resize MinimapSlot itself

**Approach.** Change the slot's anchors to cover the screen while maximized.

**Requires.** The panel reaching into the HUD's slot layout.

**Costs.** The slot is a sibling of the LiDAR and camera slots: draw order and raycasts would need adjusting, and
the panel would have to know about the HUD's structure.

**Enables.** Nothing beyond A.

**Indicator.** ⚠️

---

## Considered and rejected

- A separate window or scene for picking goals: leaves the HUD, and the 3D view and status are no longer visible.
- Zoom and pan inside the small panel: more precise but slower to use; noted as a follow-up in the card.

## Recommendation

Option A: one implementation of drawing and input, and the existing markers and click mapping already work at any
size.

## Open questions

None. The card fixes the key (`N`), and the defaults are taken from it.

## Decision

Chosen: Option A — 2026-12-02 — approved with the plan (`restoreAfterGoal` on by default).
