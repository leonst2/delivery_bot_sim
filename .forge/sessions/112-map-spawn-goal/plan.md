# Plan — 112-map-spawn-goal

## Summary

Pick the spawn (with heading) and the goal on a square map inside the mission setup window. A pick is snapped to the nearest pose within 5 m whose robot footprint lies on allowed zones (coarse zone grid), otherwise refused, with a message in the setup hint. Picks become synthetic `map:x,y,yaw` ids that `SimLocations.TryResolve` turns into `SimLocation`s, so the controller, markers, results and history stay id-based. Named `SimLocations` stay selectable.

## Tasks

### T1: Add the map location id helper

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MapLocationId.cs`

A pure helper in `DeliveryBot.Mission`. It formats a map pose as `map:<x>,<y>,<yawDeg>`, with 0.1 m and 1° rounding, the invariant culture, and the yaw normalized to [0, 360). It also parses such an id back, rejecting malformed ones, and checks whether an id is a map id. Why: map picks then flow through the existing id-based pipeline.

### T2: Test the map location id helper

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MapLocationIdTests.cs`

Cover:
- format/parse round trip, rounding, negative coordinates, yaw wrap
- culture independence (a comma-decimal culture)
- rejection of malformed ids and of named ids

### T3: Add the zone grid query and snap

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/ZoneGrid.cs`

A pure class in `DeliveryBot.Mission` that holds origin, resolution, width, height, the `sbyte` cells and the allowed codes as bytes. It follows the `MissionStats.TryCode` cell convention. Its queries:
- **Code at a map point.**
- **Footprint check:** whether every cell within a radius (about 0.45 m, covering the 0.66 × 0.54 m footprint) of a point is allowed. Cells outside the grid and no-data cells count as not allowed.
- **Snap:** finds the nearest such point within a maximum distance. The search is deterministic: rings of cells outward, nearest by distance, ties by lower row, then lower column. It returns the snapped point and the distance, or false.

Why: the acceptance criterion's snap-or-refuse rule, testable without Unity.

### T4: Test the zone grid

- **Status**: pending
- **Category**: test
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/ZoneGridTests.cs`

Synthetic grids:
- a point on a sidewalk: no snap
- a street cell next to a sidewalk strip: snaps, with the expected point and distance
- a building block with no sidewalk within the radius: refused
- a sidewalk narrower than the footprint: refused, or snapped to a wide enough part
- grid edges
- determinism under equal-distance ties

### T5: Resolve map ids in SimLocations

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs`, `Assets/DeliveryBot/Scripts/Locations/DeliveryBot.Locations.asmdef`, `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs`, `Assets/DeliveryBot/Tests/Editor/Locations/DeliveryBot.Locations.Tests.asmdef`

Add `TryResolve(id, kind, out SimLocation)`:
- a named id resolves as `TryGet` does, and must match the kind
- a map id builds a `SimLocation` with the parsed map pose, Unity pose from `MinimapGeometry.MapToUnity` (Y = 0) and `QuaternionFromYaw`, the given kind, and the display name "map (x, y)"

Add a reference from Locations to `DeliveryBot.Mission`, which is pure, so there is no cycle. Extend the tests with a map spawn, a map goal, a kind mismatch, and a named id. The tests sit with the code because `SimLocationsTests` already covers this class.

### T6: Resolve request ids through TryResolve and expose the spawn heading

- **Status**: pending
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`, `Assets/DeliveryBot/Scripts/MissionMarkers.cs`, `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`

- Replace `TryGet` plus the kind checks with `TryResolve` in `PreviewSpawn`, `BeginSequence`, the `MissionMarkers` request path and the result panel's goal lookup. The behaviour for named ids is unchanged.
- `MissionMarkers` also exposes the spawn's map yaw, so the minimap can draw the heading.

### T7: Keep the coarse zone grid in the minimap

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

- **Grid:** `ApplyZones` keeps the received grid as a `ZoneGrid` with `ZoneCode.DefaultAllowed`, exposed as `Zones` (null until the grid arrives). It holds a reference to the message data and no copy.
- **Spawn heading:** the mission spawn marker uses the yaw from `MissionMarkers` (T6) instead of 0.

### T8: Map-pick rules in the setup model

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionSetupModel.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/MissionSetupModelTests.cs`

Extend the model, with tests in the same task because they share the existing test file:
- a map-picked spawn or goal can replace the dropdown selection
- choosing a named location again clears the pick
- validation refuses spawn and goal closer than 1 m, with a message

### T9: Map column in the setup panel builder

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`

- **Layout:** widen the window. The existing rows stay in a left column, and a square map area goes on the right.
- **Map area:** contains a masked RawImage backdrop, a `MinimapMarkerGraphic` overlay, and a Spawn/Goal toggle (two buttons) above it.
- Wire the new fields of `MissionSetupPanel` that T10 adds.
- Keep the hint, error and ROS texts visible, and reflow their offsets.

### T10: Pick spawn and goal on the setup map

- **Status**: pending
- **Category**: implementation
- **Depends on**: T6, T7, T8, T9
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

- **Showing the map:** while the panel is open, show the minimap backdrop (`TryGetBackdrop`, fitted square like `FullView`) and the selected spawn and goal markers. The spawn marker has its heading.
- **Pointer input:** down, drag and up pick a pose for the toggled kind. The heading comes from `MinimapGeometry.GoalYaw` (drag, else towards the other point).
- **Snap:** with `MinimapPanel.Zones`, snap with `ZoneGrid` and report "snapped X m to an allowed zone", or refuse with "no sidewalk within 5 m". Without zones, accept and show "no zone data, not checked".
- **Storing the pick:** store it as a map id through the model (T8), select a "Map pick" dropdown entry, and preview the spawn as named spawns are previewed.
- **Rules:** no new key readers. The panel never publishes a goal.

### T11: Rebuild the setup and HUD prefabs

- **Status**: pending
- **Category**: chore
- **Depends on**: T10
- **Files**: `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`

Run Tools > Delivery Bot > the setup panel builder menu, then Build Sim HUD. Check that the diffs contain only the new map column and the reflowed rows, plus fileID re-serialization.

### T12: Document map picks

- **Status**: pending
- **Category**: docs
- **Depends on**: T10
- **Files**: `README.md`

In the mission section, describe:
- picking on the setup map (toggle, click, drag)
- the snap rule (footprint on allowed zones, within 5 m, otherwise refused) and the hint without zone data
- `map:x,y,yaw` ids in `missions.jsonl` and the history

## Execution batches

| Batch | Tasks          | Strategy   | Notes |
| ----- | -------------- | ---------- | ----- |
| B1    | T1, T3, T9     | parallel   | Disjoint new files and the builder |
| B2    | T2, T4, T5, T8 | parallel   | Disjoint files |
| B3    | T6, T7         | parallel   | Disjoint files |
| B4    | T10            | sequential | Needs T6–T9 |
| B5    | T11, T12       | parallel   | Prefabs vs. README |

Mode B runs every batch's tasks one after another.

## Critical path

T1 → T5 → T6 → T10 → T11

## Manual checks

- [ ] Full EditMode suite passes (Test Runner window).
- [ ] CitySim, open setup (O). The map shows the zones.
  - Spawn toggle, click on a sidewalk and drag: the spawn marker appears with that heading, and the robot previews there.
  - Click on a street next to a sidewalk: snapped, with a message.
  - Click inside a building block: refused, with a message.
- [ ] Goal pick, then Start.
  - The robot starts at the picked pose and heading.
  - The goal appears on the minimap once, from "mission".
  - The mission runs to the goal.
- [ ] Result panel.
  - It shows "map (x, y)" for picked points, and the trace background is aligned.
  - Rerunning the same picks lists the history.
- [ ] Named spawns and goals still work. A named spawn with a map goal works.
- [ ] CityTest (no zones): picks are accepted with the "not checked" hint.
- [ ] With setup open, the drive keys and panel hotkeys are blocked. Esc still works.

## Out of scope

- Saving picked points as named locations.
- Picks on the HUD minimap outside the setup (it already sets free-drive goals).

## Rollback strategy

Revert the session's commits, then rebuild the setup and HUD prefabs from the reverted builder.
