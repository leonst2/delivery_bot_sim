# Research — 109-zone-violations

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A, picked by Claude on the user's instruction (2026-12-18). `MissionStatsRecorder` subscribes to `/map/zones`, and the pure
`MissionStats` compares the ground-truth footprint against the newest window on every fixed step. The new `MissionResult` fields go to
`missions.jsonl` and to the result panel. Core parity in `delivery_bot_evaluation` is a follow-up in delivery_bot_core.

## Code map

### Sim: mission evaluation (all in this repo)

- `Assets/DeliveryBot/Scripts/Mission/MissionStats.cs`, the pure accumulator in asmdef `DeliveryBot.Mission`, which has **no
  references**:
  - `Reset` (l. 90–111)
  - `AddSample(simTime, x, y, yaw)` (l. 117–165): the driven distance is the sum of the per-sample deltas, added at the later
    sample; the first sample is the origin
  - `ApplyTo(result)` (l. 289–342): every value is passed through `Safe()`, and `has_*` flags mark the groups
  - Its doc comment says the formulas follow `delivery_bot_evaluation` `metrics.py`.
- `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs` (l. 10–80): a `[Serializable]` class with public fields for `JsonUtility`.
  Statistics fields are snake_case, the `has_*` flag pattern is at l. 61–76, and the trajectory is at l. 79.
- `Assets/DeliveryBot/Scripts/Mission/MissionGeometry.cs` (l. 11–18): the footprint constants (`FootprintLength` 0.66,
  `FootprintWidth` 0.54, `FootprintCenterX` 0.245, all relative to base_link), and `FootprintDistance` (l. 39–50), which shows the
  base_link → footprint-local transform in use.
- `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs` (Assembly-CSharp):
  - `Awake` (l. 68–75) subscribes to `/grid_step/state` and `/pose` once per scene load. ROSConnection has no Unsubscribe, so the
    callbacks guard on `m_Recording`.
  - `Sample` (l. 114–130) receives map-frame x, y and yaw from the controller.
  - `FillResult` (l. 136–140) and `AppendJsonl` (l. 153–167) write one `JsonUtility` line to
    `Application.persistentDataPath/missions.jsonl`.
- `Assets/DeliveryBot/Scripts/MissionController.cs`:
  - `TryGetRobotPlanar` (l. 417–432): ground truth from the robot root, converted with `To<FLU>()`.
  - `RunningStep` (l. 434–449): called from `FixedUpdate` and feeds the recorder and then the evaluator.
  - `FinishMission` (l. 452–488): takes one extra sample on Abort, then `FillResult`, `Finish` and `AppendJsonl`.
  - The controller doesn't need to change: the zone lookup can live entirely behind `recorder.Sample`.
- `Assets/DeliveryBot/Scripts/Mission/MissionResultFormatter.cs`:
  - `HasNoStats` (l. 99–105) lists every `has_*` flag.
  - The block functions (l. 114–143) return "X: not measured" when the flag is false.
  - `HistoryRow` (l. 148–161).
- `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`:
  - `Fill` (l. 190–219): `statsText` has 6 lines; `optionalText` holds the clearance, grid and localization blocks (4 lines).
  - It is hidden for Aborted runs (l. 160–170).
- `Assets/DeliveryBot/Editor/MissionResultPanelPrefabBuilder.cs`:
  - `statsText` is at top 80, 140 px high, `FontSizeBody` 16 (l. 61–64). Six lines use ≈ 110 px, so a 7th line still fits.
  - `optionalText` is at top 226, 96 px high, `FontSizeSmall` 13 (l. 66–70). Four lines use ≈ 60 px, so a 5th line fits.
  - Neither change needs a rebuild of `Assets/DeliveryBot/UI/Panels/MissionResultPanel.prefab`.
- `Assets/DeliveryBot/Scripts/Mission/MissionHistory.cs`: parses `missions.jsonl` with `JsonUtility`. Old lines without the new
  fields read as 0 or false, so `has_zone_data` = false there.
- The recorder sits on the MissionController object in `Assets/DeliveryBot/Scenes/CitySim.unity` and `CityTest.unity`. A new
  `[SerializeField]` field with an initializer (for example the topic name) takes its default on existing instances, so the
  scenes don't need to change.

### Sim: zones

- `Assets/DeliveryBot/Scripts/CityImport/ZoneCode.cs` (asmdef `DeliveryBot.CityImport`, runtime, references the ROS connector and
  Newtonsoft):
  - codes 0–11 (l. 13–40)
  - `DefaultAllowed = { 3, 4, 6, 10 }` and `IsAllowed` (l. 48–53)
- `DeliveryBot.Mission` doesn't reference `DeliveryBot.CityImport`. Assembly-CSharp (the recorder) does, because CityImport is
  `autoReferenced`. So the recorder can hand the allowed set to `MissionStats` as plain data, and the Mission asmdef stays free of
  references.
- `Assets/DeliveryBot/Editor/MapExport/ChunkedMapExport.cs` (`ZoneSource`, l. 28–100) is Editor-only. It isn't needed for
  Option A.
- `Assets/DeliveryBot/Tests/Editor/ZoneWaypointCensusTests.cs`: all 6 CitySim waypoints are in code 3. A mission therefore starts
  in an allowed zone.
- `Assets/DeliveryBot/Scripts/MinimapPanel.cs`:
  - l. 218–226 already subscribes to `/map` (the same 3000 × 3000 window as `/map/zones`).
  - `OnGrid` only keeps a reference, and `ApplyGrid` converts it in `Update`. That is the pattern for handling a large grid.
- `Assets/DeliveryBot/Scripts/SimMapLoader.cs` (l. 38–62): `/load_map` once per connection. This is what makes the map server
  republish its latched topics after Unity connects (see the external constraints).

### Core (read-only, `ros2_ws/src/delivery_bot_core`, pin 73b02c9 on `feat/65-zone-layer`)

- `delivery_bot_map_server/delivery_bot_map_server/map_server.py`:
  - l. 1–11: the docstring. `/map/zones` has the same geometry as `/map` and is published right before it.
  - l. 162–186: on a load, both zone topics are published. Without a zone layer they are empty (width 0), once they had been
    published before.
  - l. 213–260: the window follows `map → base_link` from `/tf` (the **estimated** pose), or `/initialpose`.
- `delivery_bot_map_server/delivery_bot_map_server/chunked_map.py`, `window` (l. 212–231):
  - 3 × 3 chunks, int8, filled with `fill`.
  - The centre chunk and its 4 edge neighbours are fine (5 cm).
  - **The 4 diagonal corners are the coarse map upsampled** ("allowed wins").
  - `ChunkTracker` switches once the robot is `hysteresis` (1 m) past a border.
- `delivery_bot_costmap/include/delivery_bot_costmap/layers.hpp` (l. 52–64): codes that are neither `kZoneNoData` (0) nor in
  `allowed` become lethal, and 0 leaves the costs unchanged.
- `delivery_bot_bringup/params/common.yaml`:
  - l. 6–7: "The planner's footprint check decides about collisions".
  - l. 13 and 17: `zones.allowed: [3, 4, 6, 10]` for the planner and the costmap.
  - So a valid plan keeps the whole footprint on allowed or no-data cells.
- `delivery_bot_evaluation/` (README, `metrics.py` `compute` l. 83–197, `_grid_at` l. 200–207, `evaluator.py` `MAX_GRIDS = 16`):
  - per-run JSON under `output_dir` (`run<index>_<stamp>.json`, schema `run_metrics.schema.json` v1)
  - no zone metric
  - `/map` windows are kept, and each truth sample uses the newest one that contains it
  - not started by `docker/sim.launch.py` or the stack (no reference in `docker/`)
- So "the evaluation output" of #109 is `missions.jsonl` in this repo. The core metric is a follow-up.

## Contracts to respect

The topic is already in the README table (l. 107). Unity becomes a consumer, so the table's note needs an "evaluation in Unity"
mention, and the README mission statistics section (l. 355–380) gets the new fields:

```
| `/map/zones` | `nav_msgs/OccupancyGrid` (latched; cell value = zone code, same window as `/map`; #108, core#65) | ROS | `map` |
```

The message comes from the connector (`OccupancyGridMsg`). `data` is `sbyte[]`, row-major, row 0 = lowest y, and it is deserialized
with `Buffer.BlockCopy`. Cell (col, row) covers `[origin.x + col·res, origin.x + (col+1)·res)`, and the origin yaw is 0 (unrotated, as
core's `events.OccupancyMap` assumes). Codes are 0–11, so the sbyte is never negative.

The existing result contract (JSON keys are the field names; all values are finite; a `has_*` flag says whether a group carries data):

```
public bool has_localization_data;   // MissionResult.cs l. 76, pattern for the new has_zone_data
public void Sample(double simTime, double x, double y, double yaw)   // MissionStatsRecorder l. 114
public void AddSample(double simTime, double x, double y, double yaw) // MissionStats l. 117
```

Frames: positions are map frame (FLU, x/y m) via `To<FLU>()` in `TryGetRobotPlanar`, which is the same frame as `/map/zones`. There's
no manual conversion.

### Measurement definitions (defaults, answered below)

- **Footprint check (headline).** A sample is *outside* when at least one zone cell under the footprint rectangle has a code that is
  neither 0 nor allowed. "Under the footprint" means the cell centre lies inside the oriented 0.66 × 0.54 m rectangle, centred
  0.245 m ahead of base_link. That is about 140 cells at 5 cm. This matches the planner's guarantee (footprint against lethal cells).
- **Centre check (secondary).** The footprint centre's cell has a forbidden code.
- **Unknown.** There's no window yet, the centre lies outside the window, or the centre's code is 0. Unknown samples are neither
  outside nor inside. Under the footprint check, code-0 cells and cells outside the window are ignored.
- **Attribution.** The interval from sample k−1 to sample k (dt in sim seconds, d = planar ground-truth distance) is assigned to the
  state of sample k. That is the same convention `AddSample` uses for `driven_m`. The first sample has no interval.
- **Units.**
  - Time in sim seconds.
  - Distance in metres of the ground-truth base_link arc length, the same measure as `driven_m`, so `zone_outside_m ≤ driven_m`.
- **Excursions.** The number of transitions from not-outside to outside (footprint check). A mission that starts outside counts 1.
- **Proposed fields** (snake_case like #55):
  - `zone_outside_s`, `zone_outside_m`, `zone_excursions` (footprint check)
  - `zone_centre_outside_s`, `zone_centre_outside_m` (centre check)
  - `zone_unknown_s`
  - `has_zone_data`: true when at least one sample's centre had a code other than 0
  - Planned core leaf names for the follow-up: `zones.outside_s`, … (the README "Relation to core#23" note).
- **Allowed set.** `ZoneCode.DefaultAllowed`, passed to `MissionStats` as data. Its comment must say it has to equal core's
  `zones.allowed`.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Mission/MissionStatsTests.cs` (50 tests):
  - `Fill()` (around l. 690–710), `Determinism_SameSamples_SameResult` and `Json_RoundTrip_…` (l. 713–735) pick up the new fields.
    They should keep passing, but they need new zone cases: footprint vs centre, unknown, excursions, attribution, and the window
    swap.
- `Assets/DeliveryBot/Tests/Editor/Mission/MissionResultFormatterTests.cs` (11 tests):
  - `FullResult_OptionalBlocks` (l. 53) and `OptionalBlocks_FlagFalse_ShowNotMeasured` (l. 63) assert the exact block strings.
  - `HistoryRow_FullResult` (l. 86) asserts `"Reached | 1:23 | 12.3 m | 87 % | 2 coll."`. It changes if the history row gets a
    zone entry.
  - The `HasNoStats` cases (l. 75, 144) need `has_zone_data`.
- `Assets/DeliveryBot/Tests/Editor/Mission/MissionHistoryTests.cs` (14 tests) and `MissionStateMachineTests.cs`
  (`MissionResult_RoundTripsThroughJsonUtility`, l. 540): JSON round trips that should still pass with the new fields.
- `Assets/DeliveryBot/Tests/Editor/ZoneWaypointCensusTests.cs`: unaffected.
- No Unity test covers `MissionStatsRecorder` or the panel (MonoBehaviours), so those are Manual checks in Play mode.
- Core tests are untouched: no core change.

## External constraints

- **Latched topic through the endpoint.** ROS-TCP-Endpoint v0.7.0 subscribes with `QoSProfile(depth=queue_size)`, which is
  volatile (checked in the image `delivery_bot_sim_ros:jazzy`: `ros_tcp_endpoint/subscriber.py:46`). Unity therefore gets
  `/map/zones` only when it is published *after* the subscription:
  - on a `/load_map` (`SimMapLoader`, once per connection)
  - on a window switch

  The minimap's `/map` works the same way today. If the subscription isn't registered before `/load_map` is answered, the first
  window is missed until the next switch, and those samples count as unknown. The recorder subscribes in `Awake`, and SimMapLoader
  calls in `Update` after the connection exists, so the order is favourable. A Play check should confirm it.
- **Window coverage.**
  - The robot is always inside the 150 × 150 m window. The window follows the estimated pose, but with MCL errors far below 50 m
    that doesn't matter.
  - Near a chunk corner (less than 1 m past two borders before the switch), the ground truth can lie in a diagonal corner. Those
    cells are coarse "allowed wins", so a small overhang there is under-reported. The message doesn't say which cells are coarse.
  - During a switch the old and new windows have the same codes in the shared fine chunks, so the swap time doesn't change the
    result.
- **Determinism.**
  - The grid arrives in `Update` (connector callbacks) and the sampling runs in `FixedUpdate`.
  - The result depends on ground truth and on which grid is current. That grid is identical across switches near the robot, apart
    from the corner case above.
  - No randomness. Fixed rules decide ties (cell centre on the rectangle edge: use one inclusive/exclusive convention, as
    `ZoneRasterizer` does).
  - Unknown samples before the first window make an early mission depend on connection timing. They are counted in
    `zone_unknown_s`, so this stays visible.
- **50 Hz budget.**
  - A footprint scan of about 18 × 14 candidate cells in the bounding box with a rotated-rectangle test is a few µs per step.
  - No allocation per step: keep a reference to the `sbyte[]` and the metadata.
  - The 9 MB message is allocated by the connector once per switch. That GC cost is already paid for `/map`.
  - Don't copy the array in the callback.
- **Ownership.** Unity owns the mission metric (panel + `missions.jsonl`). It is evaluation from ground truth and never published,
  so "Unity only simulates" holds: the same reasoning as #55's clearance and collisions.
  - Core follow-up (delivery_bot_core, not listable in the sim plan): a `zones` group in `delivery_bot_evaluation` `metrics.py`
    with the same definitions, `/map/zones` added to the recorder topics, a schema version bump, and README.
  - Nothing in the sim waits for it.

## Open questions

Answered by Claude per the user's instruction; the plan uses these answers:

1. **Footprint or centre?** Both. The headline `zone_outside_*` uses the footprint, because the planner guarantees the footprint.
   `zone_centre_outside_*` is the gross violation.
2. **No data (0)?** It is not a violation. Code-0 cells under the footprint are ignored. A sample whose centre is on 0 or outside the
   window, or that has no window yet, adds to `zone_unknown_s`.
3. **Unit of "distance outside"?** Metres of ground-truth base_link arc length, the same as `driven_m`. Each interval is attributed
   to its later sample.
4. **Allowed set configurable?** No. It is `ZoneCode.DefaultAllowed`, and a comment ties it to core's `zones.allowed`.
5. **Coarse fallback (`/map/zones/coarse`)?** No. "Allowed wins" hides overhangs.
6. **Panel placement?**
   - One line in `statsText`: "Outside zones: 1.2 m, 3.4 s (2×)", or "not measured".
   - A detail line in `optionalText` (centre outside, unknown).
   - The history row gets a short "off 1.2 m" only when `has_zone_data` is true.
   - No prefab rebuild: both texts have room.
7. **Per-code breakdown?** Deferred.
8. **Trace highlighting of off-zone segments in the panel?** Deferred (see the drive-by observations).
9. **Core parity?** A follow-up issue in delivery_bot_core, after this session.

## Drive-by observations

- `MissionTraceGraphic` could colour off-zone trajectory points. That would need a per-point flag in `TrajectoryPoint`, which is out
  of scope.
- The README topic table lists `/map` with direction "ROS", although the minimap subscribes to it in Unity. The direction column is
  loose for map topics.
- `MissionEvaluator`'s goal tolerance (0.5 m) differs from core's (0.25 m). That is already documented, and #109 doesn't affect it.
