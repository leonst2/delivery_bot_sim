# Brainstorm — 112-map-spawn-goal

> Divergent options. No commitments. No code.

## Topic

[#112](https://github.com/leonst2/delivery_bot_sim/issues/112) (part of #103): choose the spawn point (with heading) and the goal on the map before a mission starts, so any route in the imported city can be tested.

Acceptance criteria:
- The setup overlay offers the map.
- Points off the allowed zones are refused or snapped to the nearest sidewalk, with a message.
- `SimLocations` stay selectable.
- The goal is published only through `GoalPublisher`.
- Keyboard input respects `HudInput`.

## Context

- **Spawn and goal are ids** in `MissionRequest`, `MissionResult`, the `MissionHistory` filter and `MissionMarkers`. They are resolved through `SimLocations.Current.TryGet`.
- **Teleporting:** `SimControl.ResetAsync` teleports the robot to any pose.
- **Map backdrop:** the minimap holds the zone texture (`TryGetBackdrop`, #111), which `MissionResultPanel` already embeds.
- **Zone data:** no zone grid is kept in C# outside `MissionStatsRecorder`, which keeps the fine window, privately.

## Options

### Option A: Map inside the setup window, map picks as synthetic ids

**Approach.**
- The setup window gets a square map column that shows the minimap backdrop, with spawn and goal markers.
- A Spawn/Goal toggle chooses what a click sets. Click sets the point, and drag sets the heading.
- The pick is snapped to the nearest pose within 5 m whose footprint lies on allowed zones (coarse zone grid). Otherwise it is refused, with a message.
- The pick becomes the id `map:x,y,yaw`, and a `SimLocations.TryResolve` turns it back into a `SimLocation`. The rest of the pipeline stays id-based: controller, markers, result, history.

**Costs.**
- A larger setup window: a builder layout change and a prefab rebuild.
- A pure zone query, snap and id helper, with tests.
- All id lookups switch to the resolver.

**Indicator.** ✅ (chosen by the user)

---

### Option B: Pick on the maximized minimap

**Approach.** Setup buttons hide the overlay and put the maximized minimap into a pick mode.

**Costs.** The UI switches back and forth, and the minimap needs a mode flag.

**Indicator.** ⚠️ The user preferred A.

---

### Option C: Poses in MissionRequest and MissionResult

**Approach.** Add explicit spawn and goal poses to the request and result records, and key history by coordinates.

**Costs.** It touches the state machine, the result schema, `missions.jsonl` and the history matching.

**Indicator.** ⚠️ A larger change than the synthetic ids for the same effect.

## Recommendation

Option A, with snap-else-refuse (user decision).
