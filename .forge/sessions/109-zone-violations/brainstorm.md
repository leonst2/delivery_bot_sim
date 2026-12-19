# Brainstorm — 109-zone-violations

> Divergent options. No commitments. No code.

## Topic

Every mission should record how long and how far the robot drove outside the allowed zones (sidewalk, marked crosswalk,
traffic island, sidewalk bridge deck). Unity's ground truth is compared against the zone map. The result shows up in the
mission result panel and in the evaluation output. This is the measurement half of "sidewalk-only navigation": it shows whether
the planner (core#65) and the step tracking actually keep the robot on the allowed zones.

## Context

- Issue: [#109](https://github.com/leonst2/delivery_bot_sim/issues/109) (US8, epic #103). Acceptance criteria:
  - Unity ground truth is compared against the zone map, with sidewalk and crosswalk counted as allowed.
  - Violations are shown in the mission result panel and written to the evaluation output.
- Stacked on session 108-sidewalk-zones (branch `forge/108-sidewalk-zones`, core pin `feat/65-zone-layer` 73b02c9):
  - The export writes `zones/` (5 cm chunks plus a 0.25 m coarse map, codes 0–11 from `ZoneCode`).
  - The map server publishes latched `/map/zones` (the 3 × 3-chunk window, same geometry as `/map`) and
    `/map/zones/coarse` ("allowed wins").
  - The costmap makes every code outside `zones.allowed` (3, 4, 6, 10) lethal, but leaves code 0 (no data) alone. The planner
    checks the robot footprint against lethal cells, so a valid plan keeps the *whole footprint* on allowed cells.
- Mission statistics (#55/#56) already exist. `MissionStatsRecorder` feeds the pure `MissionStats` one ground-truth pose per
  fixed step. `MissionResult` is appended to `missions.jsonl`, which is the sim's evaluation output, and
  `MissionResultPanel` shows it.
- Core's `delivery_bot_evaluation` metrics recorder writes per-run JSON from `/ground_truth/odom`. It is not started by
  `sim.launch.py` or the stack, and it has no zone metric. Its static clearance already handles the moving `/map` window (it
  keeps 16 windows).

## Options

### Option A: Unity measures against `/map/zones`

**Approach.** `MissionStatsRecorder` also subscribes to `/map/zones` and keeps the newest window. On every fixed step it
passes the ground-truth pose and the window to the pure `MissionStats`, which looks up the zone codes under the robot footprint
and adds up the time and distance spent partly or fully outside the allowed set. The new snake_case fields of
`MissionResult` go into `missions.jsonl`. The panel adds one line, and the history row adds a short entry. Unity owns the
metric, just like the collisions and the clearance: it compares ground truth with a published map and never feeds anything back,
so this is evaluation, not navigation.

**Requires.**
- New fields in `MissionResult` and a zone accumulator in `MissionStats`, both pure, in `DeliveryBot.Mission`.
- A `/map/zones` subscription in the recorder.
- Formatter and panel lines, tests, and README updates (the mission statistics section and the topic table's consumer note).
- No core change. No new message type.

**Costs.**
- About one small session.
- A second 9 M-cell (9 MB) message per window switch, which happens about every 50 m. `/map` already costs the same for the
  minimap, and the connector copies the array with `Buffer.BlockCopy`.
- Footprint lookup: about 140 cells per step at 50 Hz, which is negligible.
- It needs the stack's map server. Without it (keyboard free drive, the hand-built `city` map) the zones are "not measured".
- The window follows the *estimated* pose and is published only on a switch or a `/load_map` (the endpoint subscribes
  volatile).

**Enables.** It measures against exactly the raster the stack enforces, so a violation is the stack's fault and not a
mismatch between maps. A core parity metric (Option C) can come later with the same definitions.

**Indicator.** ✅

---

### Option B: Unity looks up zones locally from the OSM snapshot

**Approach.** At the first mission, Unity regenerates the surface pieces from `Assets/City/Osm/<map>/snapshot.osm.json` with the
importer's pure generator, the same way `ZoneSource.Load` does for the export. Each step it rasterizes a tiny window under the
footprint with `ZoneRasterizer`, as `ZoneWaypointCensusTests` does with a 1 × 1 window. That gives the same codes as the
export by construction, with no ROS dependency.

**Requires.**
- `ZoneSource` (now in the Editor-only `DeliveryBot.MapExport.Editor`) moves into the runtime `DeliveryBot.CityImport`, which
  is a refactor of `ChunkedMapExport.cs` and its tests.
- A spatial index over the pieces: `ZoneRasterizer.Rasterize` scans every piece's bounds on each call.
- A mapping from scene to snapshot (`SimMapLoader.MapName` → folder), and a TextAsset or StreamingAssets copy for player
  builds.

**Costs.**
- One to two seconds of surface generation, and the pieces kept in memory.
- More code than A.
- It measures against the *snapshot*, not the map the stack actually loaded, so a stale exported map in core shows up as false
  violations.

**Enables.** Measurement in free drive and without the stack. Independent of localization and of the window logic.

**Indicator.** ⚠️ This is the fallback if `/map/zones` proves unreliable in Unity.

---

### Option C: The core evaluator computes the violations, and Unity shows them

**Approach.** `delivery_bot_evaluation` subscribes to `/map/zones`, as it already does for `/map` (keeping the window
history), and adds a `zones` metric group to its run JSON. Unity reads `/evaluation/live` (a `std_msgs/String` JSON at 1 Hz)
and shows the zone numbers in the panel.

**Requires.**
- A core change: the metric, the schema version and tests. It is a follow-up in delivery_bot_core, because the sim plan can't
  list core files.
- Starting `metrics_recorder` from `sim.launch.py`.
- A JSON parser on the Unity side for `/evaluation/live`.
- Matching core runs (executive states) to Unity missions.

**Costs.**
- Core reports a closed run only `2 × margin` after it ends, so the panel would open before the numbers exist.
- Run boundaries differ: core uses the executive's DONE, Unity uses Reached at rest.
- Two repos and a cross-repo pin bump before #109 can close.

**Enables.** The same metric for bags and later for the physical robot's logs (with a localized "truth"). It also gives parity
with the other core metrics.

**Indicator.** ❌ as the source for the panel. ✅ as a follow-up parity metric, with the same definitions as A.

---

### Option D: Unity reads the exported zone chunks from disk

**Approach.** Unity loads `zones/chunks/rRR_cCC.pgm` lazily, one 50 m chunk when the ground truth enters it, from the export
folder that the map server also reads (core `maps/<name>/zones`). It looks up the codes as in A, but without ROS and without
the window.

**Requires.**
- A small PGM reader (raw mode) in a runtime assembly.
- A configured maps path: the submodule path in the Editor, which has no meaning in a player build.

**Costs.**
- It couples Unity to core's install layout. The format is Unity's own export, but the location is not.
- A synchronous 1 MB read on each chunk entry, which can hitch the main thread.
- It misses a re-export until the core pin bump.

**Enables.** Measurement in free drive, against the same files the stack serves.

**Indicator.** ⚠️

---

## Considered and rejected

- **Coarse `/map/zones/coarse` only:** "allowed wins" opens every 0.25 m cell that touches a sidewalk, so curb overhangs up to
  about 25 cm would be invisible.
- **Counting zone violations from colliders or surface materials:** the importer groups meshes by material, not class
  (session 108 research), so the zones can't be read back from the scene.
- **The stack reporting its own violations (step controller check, core#66):** that is navigation self-checking. It uses the
  estimated pose, not ground truth, which fails the acceptance criterion.

## Recommendation

Option A. The recorder subscribes to `/map/zones`, and `MissionStats` measures the footprint against it every fixed step. It
measures against exactly the raster the stack enforces, it reuses the existing recorder and result pipeline, and it needs no
core change. Option C's evaluator metric becomes a core follow-up with identical definitions, for bag and robot parity.

## Open questions

1. Footprint or centre point? Default: both. The headline uses the footprint, because the planner guarantees the whole
   footprint. The centre point counts as a secondary "gross" violation.
2. Is code 0 (no data) a violation? Default: no. It is counted separately as "unknown", matching the costmap, which ignores
   code 0.
3. Is the allowed set configurable in Unity? Default: no. Use `ZoneCode.DefaultAllowed`, which must equal core's
   `zones.allowed`, and note that in the comment.
4. A per-code breakdown (street vs. unmarked crosswalk)? Default: deferred.
5. The core parity metric? Default: a follow-up issue in delivery_bot_core, not part of this sim plan.

## Decision

Chosen: Option A — 2026-12-18 — picked by Claude on the user's instruction to work on their own (2026-12-18). Defaults:
- Headline: footprint-based time and distance (any footprint cell in a forbidden code). Secondary: centre-based.
- Code 0 and "no window yet" count as unknown, not as violations.
- The allowed set is `ZoneCode.DefaultAllowed`.
- No per-code breakdown.
- Core parity (Option C, metric only) is a follow-up in delivery_bot_core.
