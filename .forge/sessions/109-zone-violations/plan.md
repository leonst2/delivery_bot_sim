# Plan — 109-zone-violations

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option A from the brainstorm (sim issue #109, epic #103), with the defaults in `research.md`. `MissionStatsRecorder` subscribes to
`/map/zones` and keeps the newest window. On every fixed step the pure `MissionStats` compares the ground-truth footprint against it and
adds up the time and distance spent partly or fully on forbidden zone codes. The result goes into new `MissionResult` fields, into
`missions.jsonl` (the sim's evaluation output), the result panel and the history row. No core change, no new message type.

**Definitions (from research.md):** the headline is footprint-based (any cell under the 0.66 x 0.54 m footprint with a code that is
neither 0 nor allowed). Secondary is centre-based. Code 0, a centre outside the window and "no window yet" are *unknown*, not violations.
Each interval is attributed to its later sample, as `driven_m` does. The allowed set is `ZoneCode.DefaultAllowed`, passed to
`MissionStats` as plain data so `DeliveryBot.Mission` stays free of references. Fields: `zone_outside_s`, `zone_outside_m`,
`zone_excursions`, `zone_centre_outside_s`, `zone_centre_outside_m`, `zone_unknown_s`, `has_zone_data`.

**Volatile-subscription risk (decision):** the endpoint subscribes volatile, so Unity only receives `/map/zones` if the subscription is
registered before the map server publishes. Chosen approach: keep the favourable ordering (the recorder subscribes in `Awake`,
`SimMapLoader` calls `/load_map` in `Update` after the connection exists) **and** add a robust fallback. `SimMapLoader` gets a small public
re-request method. When a mission starts (before Running) and the recorder still has no zone window while the bridge is connected, the
recorder asks `SimMapLoader` to call `/load_map` again, which makes the map server republish both grids. The call is idempotent and
happens before the run, so it never disturbs a mission. This touches `SimMapLoader.cs` (T3). Rejected: a fixed delay before `/load_map`
(timing hack, still no guarantee) and changing the endpoint patch (docker side, out of proportion).

## Tasks

### T1: Add the zone accumulator to MissionStats

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionStats.cs`

Extend the pure accumulator with a zone window input (sbyte array reference, origin, resolution, width, height, no copy) and an allowed
code set given as data, both settable between samples. `AddSample` then derives, per sample, the footprint state (outside, inside or
unknown), the centre state and the unknown flag, using the oriented rectangle from `MissionGeometry` constants and one fixed
inclusive/exclusive edge convention (same as `ZoneRasterizer`). Intervals (dt, planar distance) are attributed to the later sample.
Excursions count transitions from not-outside to outside, and a mission that starts outside counts 1. No allocation per step, no
randomness. Reset clears the zone totals but keeps the window.

Why: the core of #109, pure so it runs in EditMode tests. The result fields come in T5, so this task only exposes the totals as
read-only values.

### T2: Test the zone accumulator

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStatsTests.cs`

Hand-made small windows. Cases: footprint on allowed cells only gives zero outside; a footprint overhanging by one cell is outside while
the centre is not; centre on a forbidden cell counts in both; code-0 cells under the footprint are ignored; centre on 0 or outside the
window and no window at all count as unknown; interval attribution to the later sample; `zone_outside_m` never exceeds `driven_m`;
excursion counting, including a start outside; a window swap mid-run with identical codes gives the same totals; identical sample
sequences give identical results (determinism); rotated poses (yaw) test the rectangle edges.

### T3: Let SimMapLoader re-request the map on demand

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/SimMapLoader.cs`

Add a public method that makes the loader send `/load_map` again for the current connection (resets the "sent this connection" guard so
the existing `Update` path does the work), and nothing else. A public read-only property says whether the call for the current
connection has been answered successfully. Behaviour on connect and reconnect stays as today.

Why: it is the fallback for the volatile `/map/zones` subscription. It is a separate task from the recorder because it is a different
file with its own risk.

### T4: Subscribe the recorder to /map/zones

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1, T3
- **Files**: `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs`

In `Awake`, subscribe to `/map/zones` (topic name as a `[SerializeField]` field with an initializer, so the existing scene instances need
no change). The callback only stores the message's array and metadata, following `MinimapPanel.OnGrid`: no copy, no work in the callback.
Before each `AddSample` the recorder hands the newest window and `ZoneCode.DefaultAllowed` to `MissionStats` (a comment ties the set to
core's `zones.allowed`). An empty window (width 0, published by the map server for maps without a zone layer) counts as "no window", so
the run reports "not measured" instead of violations. On the transition into a mission start (before Running), if the bridge is
connected and no window has arrived, call the re-request from T3 once per mission. The callbacks keep the `m_Recording` guard, as the
other subscriptions do (no Unsubscribe in the connector).

Why: `MissionController` needs no change, because the zone lookup lives behind `recorder.Sample`.

### T5: Add the zone fields to MissionResult and ApplyTo

- **Status**: pending
- **Category**: implementation
- **Depends on**: T4
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionStats.cs`

Add the seven snake_case public fields with a comment block, `has_zone_data` last in the `has_*` group (true when at least one sample had
a centre code other than 0). `ApplyTo` writes them through `Safe()`, so the values are always finite and `missions.jsonl` stays valid.
`FillResult` and `AppendJsonl` in the recorder already serialize the whole class, so the JSON line gains the fields without a recorder
change. Old lines read as 0 and false, so history keeps working.

### T6: Test the result fields and JSON round trip

- **Status**: pending
- **Category**: test
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStatsTests.cs`

Check that `ApplyTo` fills the fields and `has_zone_data` (true with data, false with no window or only code 0), that all values are
finite, that a `JsonUtility` round trip keeps them, and that an old JSON line without the fields parses with `has_zone_data` false. Extend
the shared `Fill()` helper only if needed so the determinism and round-trip tests cover the new fields.

### T7: Show zone violations in the panel and the history row

- **Status**: pending
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionResultFormatter.cs`, `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`

Formatter: a stats line "Outside zones: X m, Y s (N x)" or "not measured" when `has_zone_data` is false; a detail line for the
optional block (centre outside, unknown time); `HasNoStats` includes `has_zone_data`; the history row gets a short "off X m" entry only
when the flag is true. The panel fills the extra line in `statsText` (7th line) and the extra line in `optionalText` (5th line). Both
texts have room (research.md), so the panel prefab and `MissionResultPanelPrefabBuilder.cs` stay untouched. Aborted runs stay hidden as
today.

### T8: Update the formatter tests

- **Status**: pending
- **Category**: test
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionResultFormatterTests.cs`

Update `FullResult_OptionalBlocks`, `OptionalBlocks_FlagFalse_ShowNotMeasured`, `HistoryRow_FullResult` and the `HasNoStats` cases for
the new lines. Add cases: zone line with data, "not measured" without, history row without the entry when the flag is false (old
lines), and rounding/format of small and large values.

### T9: Document the zone metric in the README

- **Status**: pending
- **Category**: docs
- **Depends on**: T7
- **Files**: `README.md`

Mission statistics section: the new fields with their definitions (footprint vs centre, unknown, attribution, excursions, allowed set
= `ZoneCode.DefaultAllowed`, must equal core's `zones.allowed`), the panel line, the history entry, and the known limits (needs the map
server, so free drive and the `city` map show "not measured"; diagonal window corners are coarse "allowed wins", so small overhangs
there are under-reported). Topic table: the `/map/zones` row notes that Unity is also a subscriber (mission evaluation, #109), without
changing topic name or type. No issue-table edits are needed beyond naming #109 and #108.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                                              |
| ----- | ------ | ---------- | ------------------------------------------------------------------ |
| B1    | T1     | sequential | Pure accumulator                                                   |
| B2    | T2     | sequential | Tests share `MissionStatsTests.cs` with T6, so no parallel with it |
| B3    | T3     | sequential | SimMapLoader re-request                                            |
| B4    | T4     | sequential | Recorder subscription and fallback                                 |
| B5    | T5     | sequential | Result fields, `MissionStats.cs` again                             |
| B6    | T6     | sequential | Result tests                                                       |
| B7    | T7     | sequential | Formatter and panel                                                |
| B8    | T8, T9 | parallel   | Disjoint files (tests vs README); runs sequentially in Mode B      |

## Critical path

T1 → T4 → T5 → T7 → T8 (5 tasks). T3 feeds T4. Losing T3 leaves the favourable ordering only; losing T9 loses no behaviour.

## Manual checks

- [ ] T4 – CitySim, stack up (`docker compose up -d`) – start Play, then a mission – the Console logs `/load_map` ok once and the result
      shows zone data (not "not measured"), proving the first window arrived.
- [ ] T4 – CitySim – start Play before the stack is up, then start the stack and a mission – a window is available at mission start (the
      re-request fired), or "not measured" appears and no error.
- [ ] T4 – CitySim – drive a mission along the sidewalk to a waypoint – outside zones about 0 m, `zone_unknown_s` small.
- [ ] T7 – CitySim – drive by keyboard or a planned mission with a deliberate excursion onto the street – the panel shows "Outside
      zones: X m, Y s (N x)" with plausible numbers, and the centre-outside value is at most the footprint value.
- [ ] T7 – CitySim – drive across a 50 m chunk border during a mission – no jump in the zone totals, no hitch.
- [ ] T7 – `city` map (CityTest) or without the map server – the panel shows "not measured" and the history row has no zone entry.
- [ ] T7 – open the history with older `missions.jsonl` lines – rows still render, no zone entry.
- [ ] T9 – README renders; the topic table row for `/map/zones` mentions Unity as a consumer.

## Out of scope

- **Core parity metric:** a `zones` group in `delivery_bot_evaluation` (`metrics.py`, `/map/zones` in the recorder topics, schema version
  bump, README) with the same definitions. Follow-up issue in delivery_bot_core, to be filed after this session. Nothing here waits for it.
- Option B/D fallbacks (local OSM lookup, reading exported chunks from disk) and measurement in free drive without the stack.
- Per-code breakdown (street vs. unmarked crosswalk), and a configurable allowed set.
- Colouring off-zone parts of the trace in `MissionTraceGraphic` (needs a per-point flag in `TrajectoryPoint`).
- Using `/map/zones/coarse` (hides overhangs).
- Starting `metrics_recorder` from `sim.launch.py` (docker/bringup side).
- Protected paths: `ros2_ws/src/delivery_bot_core/`, `Assets/DeliveryBot/RosMessages/`, `DeliveryBot.prefab` are not touched.

## Rollback strategy

Revert the session's commits. The new JSON fields are additive: old `missions.jsonl` lines parse without them, and lines written by this
version still parse in older builds (unknown fields are ignored by `JsonUtility`). The `SimMapLoader` change is additive and unused
without the recorder. No scene, prefab or ProjectSettings change.
