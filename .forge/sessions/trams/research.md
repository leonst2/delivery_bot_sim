# Research — trams

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A of the brainstorm: tram beds, visual rails and a derived tram network in the OSM import, a zone map where code 7 is populated, braking runtime trams with a seeded schedule, and a trams toggle with an interval in the mission setup window. Paths are relative to `Assets/DeliveryBot/` unless they start with `Assets/City`.

## Code map

### Import pipeline (pure, `Scripts/CityImport/`, asmdef `DeliveryBot.CityImport`, refs ROS-TCP-Connector + Newtonsoft)

- `Scripts/CityImport/CityClassifier.cs:155-156` — rule `"tram"`: `railway` in `tram, tram_crossing, light_rail, rail` gives `CityClass.Tram`. Rule order puts it before streets and platforms. Nodes (`tram_crossing`) get class Tram too.
- `Scripts/CityImport/CityClassifier.cs:231-262` — `ParseOverrides`: a flat object `{"type/id": "ClassName"}`; keys starting with `_` are comments, any other key that is not `node|way|relation/<id>` with a valid class is reported as an override problem. A new top-level `trams` key would therefore be reported as a bad override today and must be skipped here.
- `Assets/City/Osm/augsburg/overrides.json` — currently only the `_comment` key.
- `Scripts/CityImport/SurfaceGenerator.cs`
  - `:14-28` `SurfaceHeights` (Ground 0, Area 0.001, Street 0.002, Crosswalk 0.003, SlabTop 0.004, RailingHeight 1.0); `:31-` `SurfaceRules` (widths, tag rules).
  - `:160-209` `SurfacePiece` (Class, Kind, Surface, Marked, OsmKey, Base/TopHeight, HasCollider, IsBridge, Row/Col, Bounds, `Polygon` outline, `Mesh`, `SideWalls`); `:216-221` `RailingLine`; `:224-255` `SurfaceResult` (Pieces, Railings, Problems, counters).
  - `:258-` `CutSet` (convex-fragment cutting; `FromMesh`, `FromPolygon`, `AddMesh`, `CutMesh`, `CutWalls`).
  - `:625-638` class doc says Tram produces nothing (to be updated). `:704-717` `Builder.Run` order: `CollectCrossingWayNodes, CollectStreets, BuildWater, BuildGround, BuildAreas, BuildSidewalkLines, BuildStreets, BuildStrips, BuildCrosswalks, BuildRailings, CutByBuildings, CutByOutranking`.
  - `:723-760` `Node`/`WayPoints`/`WayLine` (way to map polyline); `:792-896` `AddPolygon` (clip to section, triangulate, fallback fan from the buffered line, sets Row/Col, curb walls only for slabs `>= MinCurbHeight`); `:898-` `AddBuffered(line, width, spec, surface)` (clips the line to the section plus margin, buffers, also records bridge decks).
  - `:1293-1305` `BuildStreets` is the model for a line-based piece (Spec with Class, Kind, Key, Base, Top, Collider, Bridge). `BuildCrosswalks` (`:1441-`) shows crossing ways at 0.003.
  - `:1541-` `CutByBuildings`; `:1616-1676` `CutByOutranking`: every collider piece except chunk ground is cut by the original meshes of pieces with a strictly higher top (or an equal top that comes later and differs in class/surface). Outlines (`Polygon`) and heights stay. So a tram bed at 0.0025 automatically cuts the street mesh (0.002) and is itself cut by crosswalks (0.003), slabs/strips/islands (0.004) and mapped sidewalk lines/areas (0.004).
  - `:1680-1716` `BuildRailings`: bridge railings from recorded decks; meshed later by `ObstacleGenerator` (`Scripts/CityImport/ObstacleGenerator.cs:910-921`) as obstacle pieces.
- `Scripts/CityImport/ZoneRasterizer.cs:41-69` — paints `SurfacePiece.Polygon` outlines in ascending order (TopHeight, class priority, OSM key, kind); last wins; buildings last. So zone 7 lands under the track automatically once pieces of class Tram exist, and pedestrian surfaces (taller, `ZoneCode.ClassPriority` Sidewalk 6 > Tram 5) win without an explicit subtraction. Unmarked crosswalks (0.003) also beat the bed (code 5, forbidden like 7).
- `Scripts/CityImport/ZoneCode.cs:23,61,82` — `Tram = 7`, `FromClass(Tram)`, `ClassPriority(Tram) = 5`; `DefaultAllowed` = 3, 4, 6, 10 (7 stays forbidden). `ZoneCode.All` already lists 7.
- `Scripts/CityImport/ChunkGrid.cs:67` — `Section` (the area of interest; lines are clipped to it).
- `Scripts/CityImport/LineBuffer.cs` — `Offset`, `Buffer`, `ClipPolyline`, `SubLine`, `Sample`, `Length`, `Clean`: enough to offset a centre line by half the gauge and buffer a rail.
- `Scripts/CitySurfaces/SurfaceCatalog.cs` (asmdef `DeliveryBot.CitySurfaces`, no CityImport dependency, keyed by strings): material constants `:49-63`, `s_all` table `:65-83`, `Resolve` `:134-170` (`"Tram"` shares the `Street` branch and gives Asphalt/Sett/... via `Carriageway`, BridgeDeck on bridges), `HasPhysics` false only for Water. `Resolve_always_returns_a_catalog_entry...` test iterates class names, including `"Tram"`.
- `Editor/CitySurfaceBuilder.cs:107-141` — `BuildCatalogAssets` creates `.mat` (plain colour for `SurfaceTextureKind.None`) and `.physicMaterial` for every catalog entry; `LoadMaterial`/`LoadPhysicsMaterial` build on demand. No code change is needed for a new catalog entry; **Tools > City > Build Surfaces** writes `Assets/City/Surfaces/<Name>.mat` and `.physicMaterial`.
- `Editor/OsmCityImporter.cs`
  - `:55-168` `ImportInternal`: reads `overrides.json` (`:89-95`), classify, surfaces, obstacles, `BuildGroups`, writes mesh assets and **deletes every asset in `Generated/` that is not in the `produced` set** (`:134-143`), `SavePrefab`, `FormatSummary`.
  - `:196-242` `BuildGroups`: top mesh per piece at `TopHeight`, curb walls, obstacle groups. `:262` `Group(...)`: group name is `<Material>` or `<Material>_Visual` when the material has physics but the piece has no collider, `<Material>_Collider` for collider-only. So a visual-only rail material yields a `Rail_Visual` group.
  - `:285-368` `SavePrefab`: an existing prefab is opened with `LoadPrefabContents` and synced in place by child name (stable file ids); `RemoveChildrenExcept` removes chunk children not produced. Components on the root are untouched, so a component added to the root once stays.
  - `:373-418` `FormatSummary` (line-based; "Surface railings: N").
- `Editor/MapExport/ChunkedMapExport.cs:47-100` — `ZoneSource.Load` runs `ParseOverrides` + `SurfaceGenerator.Generate` and rasterizes `surfaces.Pieces`; no change needed, but it will show zone 7 after the generator change.
- `Tests/Editor/ZoneWaypointCensusTests.cs` (asmdef `DeliveryBot.MapExport.Tests`) — opens `CitySim.unity` additively, runs `ZoneSource.Load` on `Assets/City/Osm/augsburg`, asserts every `Waypoints` child is in `ZoneCode.IsAllowed`. Unaffected by the bed unless a waypoint lies on a tram bed with no taller pedestrian surface.

### Tests that cover the import (asmdef `DeliveryBot.CityImport.Tests`)

- `Tests/Editor/CityImport/SurfaceGeneratorTests.cs` — private `Fixture` that writes OSM JSON from map metres (`Node`, `Way`, `Line`, `Polygon`); `Section` 0..100; railing test at `:472`.
- `Tests/Editor/CityImport/ZoneRasterizerTests.cs`, `ZoneCodeTests.cs:18` (Tram code), `CityClassifierTests.cs:78-81`, `ImportDeterminismTests.cs` (imports the committed Augsburg snapshot twice and compares meshes, walls and `Railings` at `:69`; must be extended for rails and the network), `ObstacleGeneratorTests.cs:655-680` (railings).
- `Tests/Editor/CitySurfaces/SurfaceCatalogTests.cs:22,85` — `[TestCase("Tram", null, "Asphalt")]` will change; class list used by the determinism test.
- `Tests/Editor/Minimap/ZonePaletteTests.cs` — all defined codes need distinct opaque colours; passes with any new Tram colour that does not collide.

### Zone palette and minimap

- `Scripts/Minimap/ZoneMinimap.cs:23,48` — `ZonePalette.Tram = (150, 90, 60)`; asmdef `DeliveryBot.Minimap`.
- `Scripts/MinimapPanel.cs:141,171,407,909-928,959` — finds `DynamicObjectSpawner` by `FindFirstObjectByType`, copies active cyclists (max 64) into `MinimapMarkerGraphic.Cyclist` structs (position, yaw, radius) each frame and marks markers dirty while any exist; `markers.SetCyclists`. The city image is a height render that excludes the `Dynamic` layer (`:430`), so trams never appear in it; the zone backdrop comes from `/map/zones/coarse` (core), so the amber Tram colour only shows once the core map has zone 7.
- `Scripts/MinimapMarkerGraphic.cs:23-28,44,108-134` — cyclist = disc + heading line, in one UI mesh (65,000 vertex limit, thinned plan). Needs an oriented-box primitive for tram modules.

### Dynamic objects

- `Scripts/CyclistAgent.cs` — kinematic `Rigidbody` + `BoxCollider`, tag `Obstacle`, layer `Dynamic` (`:36-41`), `Create(parent, id, ...)`, `Advance(dt)` called once per physics step by the spawner (`:81-104`), `Crashed` set in `OnCollisionEnter` when the other layer is `Robot` (`:107-110`), `Radius` = half diagonal. Deterministic from step count; does not react to the robot.
- `Scripts/DynamicObjectSpawner.cs` — scene component (one per scene, in CitySim; `DeliveryBotDrive`-style `Register` in `OnEnable`). `FixedUpdate` (`:67-78`): publish ground truth first when due (`SensorCaptureClock`, 20 Hz), then `Advance` each agent, deactivating at end of route. `PublishGroundTruth` (`:81-105`) builds one `TrackedObstacleMsg` per active cyclist (id = 1..n, radius `CyclistAgent.Radius`, `frame_id = map`) and publishes `/ground_truth/dynamic_objects`; skipped while `RosBridgeStatus.IsConnected` is false. `Clear()` destroys agents.
- `Scripts/SimScenario.cs:90-120` — `IDynamicObjectSpawner` (`Spawn(scenario, rng)`, `Clear()`) and the static `DynamicObjectSpawners.Current` registry (reset on subsystem registration).
- `Scripts/SimRandom.cs` — one seed, named streams (`Stream(name)`, FNV-1a), `Reseeded` event; `SimControl` uses stream `"dynamic_objects"` (`k_DynamicStream`). A new stream name does not shift existing ones.
- `Scripts/SimControl.cs:111-135` `ResetAsync` calls `DynamicObjectSpawners.Current?.Clear()` then `SimRandom.SetSeed(seed)`; `:176-214` `LoadScenario` calls `ClearScenario` (also clears the spawner), sets the seed, spawns cyclists with `SimRandom.Stream("dynamic_objects")`; collisions are reported for every robot contact except wheels on ground (`OnCollided`), including tag `Obstacle` objects — tram modules need no extra path.
- `Scripts/MissionStatsRecorder.cs:233-250` — `Sample` builds `PlanarCircle`s from `DynamicObjectSpawners.Current` agents (cyclists only) for `dynamic_min_m`; trams are not included today.
- Physics: layer `Dynamic` (9) exists in `ProjectSettings/TagManager.asset`; tag `Obstacle` exists (used by cyclists and scenario boxes).

### Mission start and free drive

- `Scripts/MissionController.cs`
  - `:173,212-225` `ResolveReferences`: adds `MissionFlowClient` with `gameObject.AddComponent` when absent — the pattern for a runtime-created component without a scene edit.
  - `:263-294` `StartMission` → `StartFlow(flow, scenario, seed)` → `m_Machine.BeginStart(new MissionRequest(flow.Clone(), resolved, seed))` → `BeginSequence`. `:309-316` `Restart` replays `m_Machine.Request` unchanged (so trams must live in the request).
  - `:470-560` fixed-step sequence: `WaitGrid` → `sim.ResetAsync(spawn, seed)` (clears dynamic objects) → `SettleReset` → `sim.LoadScenario(...)` (clears scenario, spawns cyclists) → `SettleScenario` → `BeginRosStart` or the legacy goal publish. Trams spawn right after the successful `LoadScenario` call in `SettleReset`.
  - `:327-360` `PreviewSpawn(spawnId, seed)` resets the robot at the spawn without a scenario (the setup preview; `ResetAsync` clears trams).
- `Scripts/Mission/MissionState.cs:34-66` — `MissionRequest` struct (SpawnId, GoalId, Scenario, Seed, Flow); two constructors; `[Serializable]`.
- `Scripts/Mission/MissionStateMachine.cs:108-125` — `Finish` copies Scenario and Seed into the result.
- `Scripts/Mission/MissionResult.cs` — `[Serializable]` class serialized by `JsonUtility` (history file and JSONL); snake_case for new fields; new fields default to false/0 when reading old files.
- `Scripts/Mission/MissionResultFormatter.cs:37-45` `Route`, `:173-195` `HistoryRow` (outcome, duration, distance, efficiency, collisions, optional zone, then `HistoryRowSuffix` for legs). `Scripts/Mission/MissionHistory.cs:116-125` `IsSameRun` (Seed, Scenario, SimDuration, driven_m).
- `Scripts/MissionResultPanel.cs:208-221` `Fill`: heading, route and one stats text (lines appended per metric); `:484-503` the result panel has its own Free drive button.
- `Scripts/MissionSetupPanel.cs` — `freeDriveButton` handler `OnFreeDriveClicked` (`:644-648`) only hides the overlay (free drive = overlay closed in Setup); Start handler `:626-640` calls `m_Controller.StartFlow(m_Flow, m_Model.Scenario, m_Model.Seed)`; scenario dropdown wiring `:404-437,531,611`; preview `:516,1173`.
- `Scripts/Mission/MissionSetupModel.cs` (asmdef `DeliveryBot.Mission`, no references) — holds spawn, goal, scenario, seed text; strict seed parsing; tests in `Tests/Editor/Mission/MissionSetupModelTests.cs`.
- `Editor/MissionSetupPanelPrefabBuilder.cs:154-205` `BuildSettings`: right column rows at `top += k_RowPitch (48)`: mode text (52), failure policy, scenario, seed, then the brick editor row (location/wait, 36 high) at about `k_MapTop + 232`. `:218-230` `BuildPalette` (shown over the settings above the strip at `k_StripTop - height - 4`, about `k_MapTop + 288`). `HudBuilderUtil` provides `CreateDropdown`, `CreateInputField`, `CreateStyledButton`; no toggle helper was found in the builder, so a toggle may need a small helper (a styled button that flips its label is the existing idiom for on/off).
- The setup panel prefab and the HUD that nests it are rebuilt by the lead via the builder menus; the previous session committed `UI/Panels/MissionSetupPanel.prefab` and `UI/SimHUD.prefab` together (commit `dafe991`).

### Scene wiring without saving the scene

- `CitySim.unity` has `Mission` (MissionController), the `DynamicObjectSpawner`, `SimControl`, the `AugsburgCity` prefab instance and the HUD. A new component on `AugsburgCity.prefab`'s root (written by the importer) reaches the scene through the prefab, with no scene edit. A new runtime component for the spawner is created by `MissionController.ResolveReferences` like `MissionFlowClient`. The runtime network lookup is `FindFirstObjectByType<TramNetworkAsset>()`.

## The Augsburg snapshot (45 `railway=tram` ways, 11 `tram_crossing` nodes, 5718 nodes in the file)

Analysed from `Assets/City/Osm/augsburg/snapshot.osm.json` (coordinates in map metres around the area origin; the section is about ±310 m in x and ±143 m in y, 6 x 14 chunks):

- All ways have `gauge=1000`, `voltage=600`; there are no route relations, no `bridge`/`tunnel` tags, and no `oneway` except one (`way/342462101`, `oneway=yes`). `maxspeed` values: 15, 20, 30, 50 and 70 (km/h); 70 would be capped to 50 by the design. Ways without `maxspeed` get 30.
- **25 ways are `service=yard` or `siding`** (a depot area, x about 180..590, y about -282..-13, mostly outside the section). The other **20 are main-line ways**, each `tracks=1` and `railway:preferred_direction=forward`; the node order of a way is the direction of travel. The two directions are separate ways (for example `342462085` runs north-west out of the area and `342462104` comes back in), so **direction comes from `preferred_direction`/`oneway` plus node order, not from inferring a twin track**. The design's "right-hand running from the parallel twin" is only needed as a fallback for untagged ways. A way without any direction tag (all the `service` ways, plus `342462102`/`605493392`-style connectors that do have `preferred_direction`) is bidirectional.
- Main-line geometry: a junction cluster around (40..95, -112..80): nodes with degree 3 at (95,-40), (95,-43), (54,-64), (57,-70), (58,-10), (40,47). The ways around it form a wye/loop (`342462082`, `342462089`, `342462102`, `342462103`, `34396095`, `342462101`, `1011406497`, `605493392`, `1574037837-9`), so the turn-angle rule (35° at a shared node) must exclude U-turn branches while keeping the straight-through ones.
- Three border exits (leaving the section): the main line to the north-west (`342462085`/`342462104`, about 825-860 m long, only 25/29 of 36/40 nodes inside), the line to the south (`55761991`, `332930569`, `605493393`, exiting near x 40..55, y -143), and the line to the east (`605929888/9`, `1157410341`, `333151704`, exiting near x 310). Some ways (`333151704`: 0 of 58 nodes inside; `1157410341`: 1 of 61) are almost entirely outside, and `AddBuffered` clips lines at the section plus margin, so tram beds and routes must be clipped by segment, not by node.
- 11 shared nodes of degree 3 and 36 of degree 2 over all 45 ways; 20 way ends are dead ends (yard ends and the border).
- `tram_crossing` nodes (11, between x 53..97, y -45..-20) are footway crossings of the track. Today they produce nothing (nodes of class Tram are not surfaces). A footway crossing the track is a sidewalk line at 0.004, above the bed, so it stays zone 3.
- Zone effect: today `maps/augsburg/zones/coarse.pgm` has no 7 (the brainstorm checked it).

## Contracts to respect

- Zone codes are append-only and the core documents the same table; code 7 already exists, only its population changes (core map data PR, outside this plan).
- `Dynamic` layer (9) for everything that moves; `Obstacle` tag; kinematic bodies only; the static map export treats non-trigger colliders outside `Robot`/`Dynamic` as map content (CLAUDE.md "Static map export").
- Obstacle band for the export is 0.08-0.6 m above Y = 0 (`ObstacleRules.ObstacleBandTop` is 0.6, see `SurfaceGenerator.cs:610-623`): beds (0.0025) and rails (below 0.05 m) must stay below 0.08 m so the occupancy map is byte-identical; rails get no collider.
- Determinism: no `UnityEngine.Random`; all randomness from `SimRandom.Stream(<new name>)`; fixed sample points and fixed tie-breaking; the importer output must not change between runs (`ImportDeterminismTests`).
- `/ground_truth/dynamic_objects` has one publisher (`DynamicObjectSpawner`); ids are `uint32`; cyclists use 1..n.
- `TrackedObstacleMsg` fields used today: id, position, velocity, radius, position_covariance (4 floats), predicted_position, prediction_horizon, age.
- Protected paths are not touched: `RosMessages/`, `DeliveryBot.prefab`, `ros2_ws/src/delivery_bot_core/`, `Assets/URDF/{meshes,Materials}`. No robot configuration changes, so `DeliveryBotSetupWindow.cs` stays out.
- JSON for the network is written by the importer next to the meshes; `OsmCityImporter` deletes unknown assets in `Generated/`, so the file must be added to `produced`.

## Tests at risk

- `SurfaceCatalogTests` (`Tram` resolves to Asphalt today) and its "always returns a catalog entry" loop.
- `ImportDeterminismTests` (new pieces/rails/network must be included in the compared dump).
- `ZonePaletteTests` (distinct colours; a new Tram colour must differ from every other code).
- `SurfaceGeneratorTests` (piece counts per class on fixtures that contain tram ways, if any; none found by name search, so likely unaffected).
- `ZoneWaypointCensusTests` (full Augsburg run; must still pass after the generator change).
- `MissionStateMachineTests`, `MissionResultFormatterTests`, `MissionHistoryTests`, `MissionSetupModelTests` if constructors/rows change (planned as additive: optional parameters, appended row text).
- `OccupancyMapExportTests` (exports on fixtures; should be unaffected).
- No known failing or flaky tests.

## External constraints

- Unity compile is the only type check; EditMode tests run locally (`unity command run_tests editor`), not in CI. The re-import, Build Surfaces and prefab rebuilds are editor operations done by the lead, only outside Play mode.
- Physics at 50 Hz; `Physics.OverlapBox` sweeps from `FixedUpdate`. Five modules of 8 m per tram times several trams stay far below the cyclist-scale budget; the LiDAR (`Dynamic` layer is a sensor target, `Robot` is excluded).
- A tram 40 m long needs a mostly straight route; minimum curve radius in the network is not known (shortest segments in the junction cluster are about 50 m of polyline with several vertices); bogie-based module placement bends through them.
- `Shader.Find("Universal Render Pipeline/Lit")` at runtime works in the Editor and in builds that include the shader; the sim runs in the Editor.
- Core map data (zones with code 7) and the pin bump are separate and outside this repo's plan.

## Open questions

1. Direction fallback for untagged ways: use "both directions" (this plan) or infer from a parallel twin (design)? In Augsburg every main-line way is tagged, so the twin inference would never fire. The plan implements tags first, bidirectional otherwise, and leaves twin inference out.
2. Should `service=yard`/`siding` ways be part of routes? This plan excludes them (they are the depot; many are almost entirely outside the section) and still builds their beds and rails. The `trams` overrides can force `include`.
3. Tram speed on `tram_crossing` nodes: the design stores their positions only. This plan stores them in the route JSON and does not slow the tram there.
4. Clearance statistic (`dynamic_min_m`) including trams: the design does not say. The plan includes tram modules (circle samples along each module) so the metric stays meaningful; drop that sub-point if unwanted.
5. Free drive from the result panel: it has its own Free drive button. The plan routes both free-drive buttons through one `MissionController` method that spawns the trams of the last setup choice.

## Drive-by observations

- `SurfaceGenerator` class doc (`:625-632`) lists Tram among classes that produce nothing; update it with the change.
- `MissionSetupPanel.cs` is 1238 lines and `MinimapPanel.cs` 1222; edits there are kept minimal.
- `IsSameRun` ignores tram settings (same seed, scenario, duration and distance with different trams is practically impossible); left as is.
- `ChunkedMapExport.ZoneSource.Load` duplicates the building-footprint assembly from `SurfaceGenerator` (noted in its own comment); not touched.
