# Plan — trams

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Highlight the tram railway and add simulated trams. The OSM import gets a 3 m tram bed (zone 7 under the tracks, below every pedestrian surface), visual-only rails and a derived tram network (`Generated/tram_network.json`, referenced by a component on the generated city prefab). At runtime a `TramSpawner` sends seeded, deterministic trams along that network; each tram is five kinematic box modules on the `Dynamic` layer, tagged `Obstacle`, that brake for anything in a 3 m envelope ahead, and their modules join `/ground_truth/dynamic_objects`. The mission setup window gets a Trams on/off switch and an interval choice (60, 120 or 300 s, default 120 s, off by default); the choice travels in the mission request, is recorded in the result (`trams_enabled`, `tram_headway`) and also applies to free drive. The minimap palette gets a stronger tram colour and draws tram modules. Pure logic (`TramNetwork`, `TramMotion`, placement, schedule, setup model, result fields, surfaces, zones) is covered by EditMode tests. Re-import, Build Surfaces and prefab rebuilds are lead-run tasks. The core map-data PR (re-export with zone 7) and the pin bump are lead follow-ups outside this plan.

Decisions taken from the research (differences to the approved design are marked):

- No explicit "subtract pedestrian surfaces" step: the bed (top 0.0025) already loses to crosswalks (0.003) and slabs, strips, islands and mapped sidewalks (0.004) in `CutByOutranking` (meshes) and in `ZoneRasterizer` (outlines). Tests assert it.
- Direction comes from `railway:preferred_direction` / `oneway` and the way's node order (every Augsburg main-line way is tagged). Untagged ways run both ways. The parallel-twin inference of the design is not built.
- `service=yard|siding` ways get beds and rails but are not part of routes unless the `trams` overrides include them.
- Routes must start and end at the section border; interior dead ends and routes shorter than the tram are dropped and reported.
- Trams advance from `DynamicObjectSpawner.FixedUpdate` (after the ground truth is published), not from their own `FixedUpdate`, so the order is fixed.

## Tasks

### T1: Parse the `trams` section of overrides.json

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/CityClassifier.cs`, `Assets/DeliveryBot/Scripts/CityImport/TramOverrides.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/CityClassifierTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/TramOverridesTests.cs`

`ParseOverrides` must skip the new top-level `trams` key (today it would report it as a bad override). A new pure `TramOverrides` type parses that key: an object from way id (`way/123` or the bare number) to `exclude`, `include` (forces a yard/siding way into the routes), `forward` or `backward` (the direction of travel against the node order), `both`. Bad entries are returned as problem strings like the class overrides. Tests cover the skip in `ParseOverrides`, each value, bad keys/values and an absent section. Rationale: the network task needs the override type, and the class-override parser must keep working on a file that has the section.

### T2: Derive the tram network from the OSM tram ways

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/TramNetwork.cs`, `Assets/DeliveryBot/Scripts/CityImport/TramRoute.cs`

Pure code in `DeliveryBot.CityImport`, no Unity objects. `TramRoute` is the data type (polyline in map metres, cumulative arc length, speed limit per segment in m/s, arc positions of `tram_crossing` nodes, source way ids) with a JSON writer and reader (Newtonsoft is already referenced; invariant culture, millimetre rounding, fixed order, `version` field) so the importer and the runtime share one format. `TramNetwork` builds the track graph from the classified Tram ways (way nodes shared between ways are the switches), clips segments to the section (by segment, not by node: some ways have almost no node inside), and enumerates simple border-to-border routes along the allowed directions.

Rules: a direction comes from `railway:preferred_direction` (`forward`/`backward`), `oneway`, or an override, applied to the node order; otherwise both ways. `service=yard|siding` ways are not routed unless overridden `include`; `exclude` removes a way. Consecutive segments at a shared node may turn by at most 35°. A route starts and ends where a directed track enters or leaves the section; paths that end at an interior dead end, revisit a node or are shorter than 50 m are dropped and reported. Speed per segment is `maxspeed` (km/h) with default 30 and cap 50. Routes are sorted by start node id, then length, then the way-id sequence, and the route count is capped (reported when hit) so an odd network cannot explode. Problems come back as a list for the import summary.

### T3: Test the tram network

- **Status**: pending
- **Category**: test
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/TramNetworkTests.cs`

Fixtures built from map metres like `SurfaceGeneratorTests`: a straight tagged pair of opposite single tracks (two routes, directions from the tags); an untagged way (both directions); a switch where a straight branch is kept and a 90° branch is not; a Y with two smooth branches (both routes, fixed order); a loop (no node revisit); yard/siding excluded and `include` override; `exclude`, `forward` and `backward` overrides; a way that leaves and re-enters the section (clipped by segment); an interior dead end (route dropped, problem reported); a route under 50 m; `maxspeed` default, cap and per-segment values; crossing-node positions; JSON round trip and byte-identical output on a second run; the route cap.

### T4: Generate tram beds and rails in the surface generator

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs`

Add `SurfaceHeights.TramBed` (0.0025 m, between street and crosswalk) and `SurfaceRules.TramBedWidth` (3.0 m; the tagged width is not used), plus rail constants (about 6 cm wide, a few cm high, well below the 0.08 m obstacle band). New build step `BuildTramBeds` runs right after `BuildStreets`: every classified Tram way (not nodes; ways tagged `tunnel` skipped) is buffered through `AddBuffered` into a piece of class Tram, kind `tram`, collider on, bridge flag from the way. No pedestrian subtraction is coded: `CutByOutranking` and the zone rasterizer already rank crosswalks, slabs and islands above the bed.

Rails: for every tram way, two lines at plus and minus half the `gauge` tag (default 1435 mm) from the section-clipped centre line, buffered to a thin strip and returned as a new `SurfaceResult.Rails` list (visual only: top mesh at bed height plus rail height, side walls, row/col chunk, no collider, no zone). Update the class doc comment (Tram no longer "produces nothing") and keep the build order fixed and documented. Output order stays deterministic.

### T5: Test tram beds, rails, zones and determinism

- **Status**: pending
- **Category**: test
- **Depends on**: T2, T4
- **Files**: `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ZoneRasterizerTests.cs`, `Assets/DeliveryBot/Tests/Editor/CityImport/ImportDeterminismTests.cs`

Surface tests: a tram way gives a 3 m `tram` piece at 0.0025 with a collider; it cuts the street mesh under it but keeps the street outline; a sidewalk line, a traffic island and a marked crosswalk over the track cut the bed mesh and keep their own class; a tram node produces nothing; a `tunnel` way produces nothing; the gauge tag sets the rail spacing and the default is 1435 mm; rails have no collider and a top below 0.08 m; pieces are clipped to the section. Zone tests (rasterizer on generated pieces): code 7 under the bed on a street and on ground, 3/6 under pedestrian surfaces, 4 under a marked crosswalk, 5 under an unmarked one. The determinism test also dumps `Rails` and the tram network JSON of the committed snapshot (two runs identical) and prints the route count.

### T6: Add the TramBed and Rail materials to the catalog

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CitySurfaces/SurfaceCatalog.cs`, `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfaceCatalogTests.cs`

New entries `TramBed` (plain colour, a darker, distinct track tone, asphalt-like friction) and `Rail` (steel grey, plain colour, physics entry like the others although it never gets a collider, so the importer names the group `Rail_Visual`). `Resolve` maps class `Tram` to `TramBed`, except on a bridge (BridgeDeck) and grass-tagged surfaces (unchanged order). Update the `Tram` test case, add bridge and Rail cases, and keep the determinism/entry-exists loop green. `CitySurfaceBuilder` needs no change: it builds a material and a physics material for every catalog entry.

### T7: Write the tram network and rails in the importer

- **Status**: pending
- **Category**: implementation
- **Depends on**: T2, T4, T6
- **Files**: `Assets/DeliveryBot/Editor/OsmCityImporter.cs`, `Assets/DeliveryBot/Scripts/TramNetworkAsset.cs`

The importer reads the `trams` overrides, builds the network after the surfaces, meshes `SurfaceResult.Rails` into the `Rail` group (no collider, so `Rail_Visual`) using the existing top and wall builders, and writes `Generated/tram_network.json` only when its text changed. The file is added to the `produced` set so the stale-asset sweep keeps it. After the prefab sync, the city prefab root gets a `TramNetworkAsset` component (added once, reused later) whose serialized `TextAsset` points at the JSON; the component's GUID-stable file ids must not change on a second import. `FormatSummary` gains lines for tram beds, rails, route count, per-route length and entry/exit, and the network and override problems. `TramNetworkAsset` is a small runtime component (namespace `DeliveryBot`) that parses its text once and exposes the routes. Rationale: the runtime finds the network through the prefab, so no scene edit is needed.

### T8: Build Surfaces for the new materials (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T6
- **Files**: `Assets/City/Surfaces/TramBed.mat`, `Assets/City/Surfaces/TramBed.physicMaterial`, `Assets/City/Surfaces/Rail.mat`, `Assets/City/Surfaces/Rail.physicMaterial`

Run Tools > City > Build Surfaces outside Play mode. Check `git diff` afterwards: only the four new assets should appear (existing materials and `City.prefab` unchanged). Chore: no code.

### T9: Re-import the Augsburg map and verify the zone census (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T7, T8
- **Files**: `Assets/City/Augsburg/AugsburgCity.prefab`, `Assets/City/Augsburg/import-summary.txt`, `Assets/City/Augsburg/Generated/`, `Assets/City/Augsburg/Generated/tram_network.json`

Run Tools > City > Import OSM Map for `Assets/City/Osm/augsburg` outside Play mode. Expected diff: new `Chunk_*_TramBed.asset` and `Chunk_*_Rail_Visual.asset` meshes, changed `Chunk_*_Asphalt` (street cut under the bed) meshes, the prefab gains the child groups and the `TramNetworkAsset` component, the summary shows tram pieces, rails and routes, and `tram_network.json` appears. Run the import a second time: no diff. Read the summary: the number of routes is plausible for the headway choices (a handful, not dozens); if not, prune with `trams` overrides in `Assets/City/Osm/augsburg/overrides.json` (then this task also lists that file). Run `ZoneWaypointCensusTests` and the full EditMode suite (`unity command run_tests editor`). Chore: no code.

### T10: Add the pure tram motion, placement and schedule logic

- **Status**: pending
- **Category**: implementation
- **Depends on**: T2
- **Creates directory**: true
- **Files**: `Assets/DeliveryBot/Scripts/Trams/DeliveryBot.Trams.asmdef`, `Assets/DeliveryBot/Scripts/Trams/TramMotion.cs`, `Assets/DeliveryBot/Scripts/Trams/TramPlacement.cs`, `Assets/DeliveryBot/Scripts/Trams/TramSchedule.cs`

New asmdef `DeliveryBot.Trams` (references `DeliveryBot.CityImport` for the route type; auto-referenced like the other modules). `TramMotion`: one step of the speed controller, with named parameters (accelerate 1.0 m/s², service brake 1.3, emergency 2.7, margin 5 m, hold 2 s after clear, envelope width 3.0 m, sample spacing 1 m). Inputs are the speed limit at and ahead of the head, the free distance to the nearest blocker along the track (infinity when clear) and dt; output is the new speed, a held/clear timer and whether it is stopping. Rules: follow the segment limit, anticipate lower limits with the service brake, stop at least the margin before a blocker, use the emergency rate when the service brake cannot make it, and drive on once clear for 2 s. `TramPlacement`: arc position of the head gives each of five 8 m modules a front and a rear bogie arc; module pose = midpoint and heading of the two bogie points on the route polyline, extended straight before the start and after the end; also the arc where the tail has left the route, and the track-envelope sample arcs (every 1 m up to the lookahead). `TramSchedule`: given the route count, headway and one uniform draw per route (supplied by the caller, always one per route in route order), the first departure is draw times headway and then one per headway; query departures in a time window. No Unity types beyond math.

### T11: Test motion, placement and schedule

- **Status**: pending
- **Category**: test
- **Depends on**: T10
- **Creates directory**: true
- **Files**: `Assets/DeliveryBot/Tests/Editor/Trams/DeliveryBot.Trams.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/Trams/TramMotionTests.cs`, `Assets/DeliveryBot/Tests/Editor/Trams/TramPlacementTests.cs`, `Assets/DeliveryBot/Tests/Editor/Trams/TramScheduleTests.cs`

Test asmdef like the other module test assemblies. Motion: acceleration to the limit and no overshoot, anticipated slowdown to a lower limit, stop distance equals margin plus remaining distance, emergency rate when late, hold timer (drives on only after 2 s clear, resets if blocked again), speed never negative, determinism over a fixed sequence. Placement: modules on a straight route, bending around a 90° corner (each module's ends stay on the polyline, spacing preserved within tolerance), extension before the start, tail-off-route arc, envelope samples at 1 m. Schedule: offsets in [0, headway), periodic departures, window queries across a boundary, the same draws give the same list, three headways.

### T12: Add TramSettings and the setup model state

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/TramSettings.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionSetupModel.cs`

`TramSettings` (namespace `DeliveryBot.Mission`): a small serializable value with `Enabled` and `HeadwaySeconds`, the fixed choices 60/120/300 with default 120, an `Off` value, validation of a headway (anything not in the list falls back to 120) and a label for the UI. `MissionSetupModel` holds the current choice (off by default, interval 120), exposes `TramsEnabled`, the interval list and index, setters that ignore out-of-range indices (like `SelectScenario`), and a `Trams` value for the request. Trams settings never block Start.

### T13: Test TramSettings and the setup model

- **Status**: pending
- **Category**: test
- **Depends on**: T12
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionSetupModelTests.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/TramSettingsTests.cs`

Defaults (off, 120 s), toggling, selecting each interval, out-of-range index ignored, invalid headway fallback, `Trams` reflects the state, choices survive refilling the spawn, goal and scenario lists, Start allowed regardless of the trams state.

### T14: Carry the trams choice through the request and into the result

- **Status**: pending
- **Category**: implementation
- **Depends on**: T12
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionState.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionStateMachine.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionResultFormatter.cs`

`MissionRequest` gets a `Trams` value (additive: optional constructor parameter, default Off, so existing callers and tests compile); a restart replays it. `MissionStateMachine.Finish` copies it into the result. `MissionResult` gains `trams_enabled` and `tram_headway` (snake_case, `tram_headway` 0 when off; absent in old files reads as off). The formatter gets a one-line text for the result panel ("Trams: off" or "Trams: every 120 s") and the history row gets a short suffix only when trams were on (classic rows stay unchanged). `IsSameRun` stays as is.

### T15: Test the request and result changes

- **Status**: pending
- **Category**: test
- **Depends on**: T14
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStateMachineTests.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/MissionResultFormatterTests.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/MissionHistoryTests.cs`

Request default is Off; a request with trams reaches `LastResult`; restart keeps it; the result survives a `JsonUtility` round trip and an old JSON without the fields reads as off; the formatter line and the history suffix for on and off, and the unchanged classic row; history tolerates results with and without trams.

### T16: Implement TramAgent and TramSpawner

- **Status**: pending
- **Category**: implementation
- **Depends on**: T7, T10, T12
- **Files**: `Assets/DeliveryBot/Scripts/TramAgent.cs`, `Assets/DeliveryBot/Scripts/TramSpawner.cs`

`TramAgent` (like `CyclistAgent`): five module children, each a kinematic `Rigidbody` with a `BoxCollider` (8 m by 2.4 m by 3.4 m), layer `Dynamic`, tag `Obstacle`, a generic box visual with a runtime-created URP Lit material (no shipped asset, no real vehicle design). Each step it places the modules with `TramPlacement`, sweeps the track envelope ahead (fixed 1 m samples, `Physics.OverlapBox` over the `Robot` and `Dynamic` layers, ignoring its own modules) to get the free distance, asks `TramMotion` for the new speed and advances the head. A touch with the robot stops it, as a cyclist crash does. It reports its modules (pose, velocity, radius for the ground truth and the minimap) and a finished flag when the tail has left the route; the spawner then deactivates it.

`TramSpawner`: one per scene, registered in a static `TramSpawners.Current` (same pattern as `DynamicObjectSpawners`, reset on subsystem registration). `Begin(settings, seed)` clears, finds the network through `FindFirstObjectByType<TramNetworkAsset>()`, draws one value per route in route order from `SimRandom.Stream("trams")` (its own stream) and builds the `TramSchedule`; with trams off or no network it spawns nothing (a missing network logs a warning). `Step(dt)` is called once per physics step by `DynamicObjectSpawner` (no own `FixedUpdate`), spawns due trams and advances them. `Clear()` destroys everything. Module ids come from a range kept apart from the cyclists (from 1000). Rationale: a deterministic schedule from the seed, and one fixed update order.

### T17: Hook trams into reset, ground truth and the clearance statistic

- **Status**: pending
- **Category**: implementation
- **Depends on**: T16
- **Files**: `Assets/DeliveryBot/Scripts/SimControl.cs`, `Assets/DeliveryBot/Scripts/DynamicObjectSpawner.cs`, `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs`

`SimControl.ResetAsync` and the scenario clearing also clear the trams (so `/sim/reset` and a mission start remove them). `DynamicObjectSpawner.FixedUpdate` calls `TramSpawners.Current?.Step(dt)` after the ground truth and the cyclists, and `PublishGroundTruth` appends one obstacle per active tram module (id range from T16, radius from the module size, velocity from the tram speed) to the same message, so there is still one publisher. `MissionStatsRecorder.Sample` adds circles along each active tram module (a few per module) to the clearance input, so `dynamic_min_m` also covers trams. Without a `DynamicObjectSpawner` in a scene, trams do not advance; the spawner warns.

### T18: Start trams from the mission sequence and for free drive

- **Status**: pending
- **Category**: implementation
- **Depends on**: T14, T16, T17
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

`StartFlow` and `StartMission` get an optional trams parameter (default Off) stored in the request. `ResolveReferences` creates the `TramSpawner` on the controller object with `AddComponent` when none exists (the `MissionFlowClient` pattern), so the scene is not edited. In the fixed-step sequence, right after the scenario loads successfully, the controller calls the spawner's `Begin(request.Trams, request.Seed)`; the earlier `ResetAsync` and `LoadScenario` have already cleared old trams. A restart replays the request. A new `StartFreeDrive()` clears and, when the remembered setup choice is on, begins trams with the current `SimRandom` seed; the setup panel pushes its choice through a `SetFreeDriveTrams` setter. Esc and `ReturnToSetup` do not clear trams; the next start, preview reset or free drive does.

### T19: Add the Trams controls to the setup window

- **Status**: pending
- **Category**: implementation
- **Depends on**: T12, T18
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`, `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`

The builder adds a "Trams" row in the right column after the Seed row (a styled on/off button with its label flipped, plus the interval dropdown 60/120/300 s, disabled while off) and moves the brick editor row one pitch down; the brick palette still opens over the settings. The panel gets the two serialized references, wires them to the model, refills the dropdown, passes the model's `Trams` to `StartFlow`, pushes the choice to the controller for free drive, and its Free drive handler calls `StartFreeDrive()` before closing the overlay. The prefab itself is rebuilt in T23.

### T20: Show trams in the result panel and use free drive there

- **Status**: pending
- **Category**: implementation
- **Depends on**: T14, T18
- **Files**: `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`

`Fill` appends the formatter's trams line to the stats text, and the result panel's own Free drive handler calls `StartFreeDrive()` like the setup panel. No prefab change (the stats text is a plain text object); a long text is a manual check.

### T21: Make the tram colour a stronger highlight

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Minimap/ZoneMinimap.cs`, `Assets/DeliveryBot/Tests/Editor/Minimap/ZonePaletteTests.cs`

Change `ZonePalette.Tram` from the brown to a saturated amber that stays distinct from every other code (notably the bridge-sidewalk orange, the sidewalk and the cyclist marker colour; adjust the closest neighbour if needed). The palette test keeps checking distinct opaque colours and gains a check of the tram colour against its nearest neighbours. Rationale: the highlight only shows on the minimap once the core map has zone 7, but the colour is Unity-side.

### T22: Draw trams on the minimap

- **Status**: pending
- **Category**: implementation
- **Depends on**: T16
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`, `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs`

`MinimapPanel` copies the active tram modules from `TramSpawners.Current` (position, heading, length and width) into a bounded array each frame, marks the markers dirty while any are active, and hands them to the graphic. `MinimapMarkerGraphic` draws each module as an oriented box with a minimum on-screen size, in a tram colour (amber, a new serialized colour with a code default so the existing prefab needs no rebuild), under the poses and above the cyclists. Vertex budget: modules are at most 5 times a few trams, so the 65,000-vertex limit is not at risk.

### T23: Rebuild the setup and HUD prefabs (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T19
- **Files**: `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`

Run Tools > Delivery Bot > Build Mission Setup Panel, then Build Sim HUD (the HUD nests the setup panel), outside Play mode, after the scripts compile. Commit both prefabs together as in the earlier setup sessions. Chore: no code.

### T24: Document trams

- **Status**: pending
- **Category**: docs
- **Depends on**: T9, T20, T22, T23
- **Files**: `README.md`, `CLAUDE.md`

README: the OSM import section (tram beds at 2.5 mm, rails, `tram_network.json` and `TramNetworkAsset`, the `trams` overrides with their values, the route rules, the segment-based clipping), the zone table (7 populated, still forbidden) and the zone-layer paragraph, the ground-truth topic row (tram modules, id range), the UI layout row for the setup overlay (Trams toggle and interval), the mission controller section (request field, start sequence step, free drive, result fields `trams_enabled` and `tram_headway`), the simulation control section (trams cleared by reset), and a short Trams section (model, braking rules, schedule and stream, minimap). CLAUDE.md: one gotcha line that tram beds lie below the obstacle band and that pedestrian surfaces rank above the bed, plus the note that trams are driven from `DynamicObjectSpawner.FixedUpdate`. Mention that the core map data and the pin bump are separate. No topic or message changes, so no topic table task.

## Execution batches

| Batch | Tasks                  | Strategy   | Notes                                                                                  |
| ----- | ---------------------- | ---------- | -------------------------------------------------------------------------------------- |
| B1    | T1, T4, T6, T12, T21   | parallel   | Independent foundations, disjoint files                                                |
| B2    | T2, T13, T14           | parallel   | T2 needs T1; T13 and T14 need T12; disjoint files                                      |
| B3    | T3, T5, T7, T10, T15   | parallel   | T3/T5/T7/T10 need T2 (and T4/T6 for T5/T7); T15 needs T14; disjoint files              |
| B4    | T8, T11, T16           | parallel   | T8 is lead (Build Surfaces); T16 needs T7, T10, T12                                    |
| B5    | T9, T17, T22           | parallel   | T9 is lead (re-import + full suite); T17 and T22 need T16                              |
| B6    | T18                    | sequential | Needs T14, T16, T17                                                                    |
| B7    | T19, T20               | parallel   | Both need T18; disjoint files                                                          |
| B8    | T23                    | sequential | Lead prefab rebuild after T19 compiles                                                 |
| B9    | T24                    | sequential | Docs last, after the import and the UI are final                                       |

Mode B executes one task after another on `forge/trams`; after each batch the lead checks the Unity console for compile errors and runs the affected EditMode tests, and runs the full suite after B5 and B8.

## Critical path

T1 → T2 → T10 → T16 → T17 → T18 → T19 → T23 → T24 (9 tasks)

## Manual checks

- [ ] T9 – Scene view / CitySim – look along the tram line near the junction cluster (map about x 40..95, y -70..-10) – dark track bed with two thin rails, street surface continues around it, no z-fighting, no bump when driving over a rail
- [ ] T9 – CitySim, Play – drive the robot across the track at a marked crosswalk and on a sidewalk – no stall, wheels stay level
- [ ] T24 – Tools > City > Export Occupancy Map (lead, Part 2 of the design) – occupancy files byte-identical to the current map, `zones/` shows 7 along the tracks and 4 at crosswalks over them
- [ ] T19/T23 – CitySim, Play, setup window – Trams row visible, toggle and 60/120/300 dropdown work, interval disabled while off, brick palette still usable
- [ ] T18 – CitySim, Play – trams on, 60 s, start a mission: trams enter at the border, follow the tracks through curves with bending modules, leave at the other end
- [ ] T16 – CitySim, Play, free drive – drive the robot onto the track in front of an oncoming tram: it brakes and stops before the robot, drives on about 2 s after the robot leaves
- [ ] T18 – CitySim, Play – same seed twice gives the same departures; trams off gives no trams
- [ ] T17 – CitySim, Play – LiDAR shows the tram modules; `ros2 topic echo /ground_truth/dynamic_objects` lists the modules with ids from 1000
- [ ] T22 – CitySim, Play – minimap shows tram boxes and the amber Tram zone colour (the zone colour needs the core map with zone 7)
- [ ] T20 – result panel – the trams line fits in the stats text; Free drive from the result panel starts trams when they were on
- [ ] T18 – CitySim, Play – robot–tram contact is reported as a collision (`/sim/collisions`, result collision count) and stops the tram

## Out of scope

- The core map-data PR (re-export with zone 7 into `delivery_bot_core/delivery_bot_map_server/maps/augsburg/`, README note, `colcon test`) and the submodule pin bump: lead follow-ups after this plan, each with its own ask-before-push. Until then the minimap's amber tram zone shows only in maps that already carry zone 7.
- Parallel-twin direction inference for untagged ways (Augsburg tags all main-line ways).
- Slowing trams at `tram_crossing` nodes, stops and dwell times, passenger models.
- Making the robot or the stack react to trams beyond zone 7 being forbidden and the existing obstacle handling.
- Trams in `CityTest` and `DriveTest` (no tram network; trams are off there).
- A shipped tram material or prefab (the box model builds its material at runtime).
- Scenario JSON support for trams and `/sim/load_scenario` changes.
- Changing `MissionHistory.IsSameRun` to include tram settings.
- Core scenario runner control of trams over ROS.

## Rollback strategy

Revert the session branch or PR. The import output is regenerated deterministically: reverting `SurfaceGenerator`, the importer and the committed generated assets restores the old map (a second Import OSM Map after the revert gives no diff). Trams are off by default and live in their own components, so disabling them needs no data migration: setting the request default to off (or removing the `TramNetworkAsset` component from the prefab) leaves no trams in the sim. New result fields are optional in the JSON, so old and new history files read either way. The core pin is untouched by this plan, so a revert does not affect the stack.
