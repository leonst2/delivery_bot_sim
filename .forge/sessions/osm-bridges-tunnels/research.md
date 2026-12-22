# Research — osm-bridges-tunnels

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option B: estimated 2.5D bridge decks with ramps as real colliders, "top level wins" in a single-level export, navigation stays
2D (chosen 2026-12-21). Tunnels are out of scope.

## Code map

### Import: classification and data model (`Assets/DeliveryBot/Scripts/CityImport/`, asmdef `DeliveryBot.CityImport`, pure, no Editor refs)

- `CityClassifier.cs:104-116`: `IsUnderground` drops any `tunnel` except `no`/`building_passage`, any negative `layer`, and
  `location=underground`. It runs before the rule table (`:214-219`). `layer` is read only here, as a sign check. No other code
  reads `layer`, `incline`, `maxheight`, `ele` or `bridge:structure` (grep over `Assets/DeliveryBot`).
- `CityClassifier.cs:146`: `man_made=bridge` or `building=bridge` becomes `CityClass.Bridge` (before buildings). `:156`: `railway=rail`
  is `CityClass.Tram`, the same as tram tracks, so main-line rails become tram beds (zone 7).
- `CityClassifier.cs:235-264` `ParseOverrides`: `overrides.json` is a flat `{"type/id": "ClassName"}` map. Keys that start with
  `_` are comments. The `trams` key belongs to `TramOverrides` (`TramOverrides.cs:25-28`: way id → exclude/include/forward/backward/both).
  Values must parse as a `CityClass` name. There is no slot for numbers (heights) today. Overrides win over the rules
  (`:309-323`), and unknown keys are reported (`:281-292`). All current `overrides.json` files hold only `_comment` (augsburg) or `{}`
  (augsburg_large).
- `OsmData.cs:68-89` `OsmWay.NodeIds` (ordered, closed ways repeat the first id); `:133-175` nodes/ways/relations in id order
  with `TryGetNode/Way/Relation`. **There is no node → ways index.** `SurfaceGenerator` builds its own, for streets only
  (`streetsByNode`, `SurfaceGenerator.cs:701-703, 948-973`), and uses it for strip trimming at junctions (`:1484-1494`). All tags are
  kept as strings (`OsmData.cs:38-50`).
- `CityClass.cs:40-41`: `Bridge = 10` is "outlines, highway ways on a bridge keep their own class".

### Import: surfaces (`SurfaceGenerator.cs`)

- `SurfaceHeights` (`:14-31`): fixed levels: Ground 0, Water −0.05, Area 0.001, Street 0.002, TramBed 0.0025, Crosswalk 0.003,
  SlabTop 0.004. `MinCurbHeight` 0.02 (`:27`), `RailingHeight` 1.0 (`:30`).
- `SurfaceRules.IsBridge` (`:139-144`): `bridge` present and not `no`. Every value counts (`yes`, `covered`, `aqueduct`, ...).
- `SurfacePiece` (`:173-223`): one **scalar** `TopHeight`/`BaseHeight` per piece. `Mesh` is a 2D `TriangleMesh` (`Triangulator.cs:34-45`,
  `List<MapPoint>` with x/y only, `GeoProjection.cs:8-13`). `IsBridge` (`:196-197`) says "lies at street level like any street".
  The data model has no per-vertex height, so a ramp can't be expressed as a `SurfacePiece` today.
- The pipeline order (`:722-738`): crossing nodes, streets, water, ground, areas, sidewalk lines, streets, tram beds, strips, crosswalks,
  railings, building cut, outranking cut.
- The bridge flag is set on area sidewalks (`:1269`), sidewalk lines (`:1306`), streets (`:1320`), tram beds (`:1367`) and generated
  sidewalk strips of a bridge street (`:1500`). Every bridge piece keeps its class's fixed height.
- `AddBuffered` (`:917-933`) clips the line to the section (+ margin), buffers it, adds the polygon, and for a bridge spec records
  `(key, clipped centre line, width)` in `bridgeDecks` (`:709-711`).
- `BuildRailings` (`:1760-1798`): samples both deck edges every 2 m (`RailingSampleStep`, `:63`), keeps the stretches over water
  (`InWater` against every water shape, `:1751-1758`) plus one sample on each side, and sets `DeckHeight = SurfaceHeights.Street` (`:1788`).
  No water in the section means no railings at all (`:1766-1769`). Bridges over rails or streets get none.
- `CutByOutranking` (`:1689-1747`): every collider piece except chunk ground and water loses the mesh area that a **higher** `TopHeight`
  (or a tie won later in build order with another class/surface) covers in 2D. Outline (`Polygon`) and heights stay. A deck with a
  higher `TopHeight` would therefore cut the mesh and collider of every street, path or tram bed under it. Chunk ground is never cut.
- Tram beds skip any way with `tunnel` ≠ `no` (`:1353-1357`).
- `Steps` and `Bridge` outlines build no surface (class comment `:641-655`).

### Import: obstacles (`ObstacleGenerator.cs`)

- `ObstacleRules` (`:10-69`): `ColliderMinTop` 0.08, `ObstacleBandTop` 0.6, `StepsHeight` 0.3, `RailingThickness` 0.05.
- `building=bridge` is skipped ("the deck comes from the streets", `:647-651`). `BuildingFootprintRule.IsSolid` excludes it too
  (`SurfaceGenerator.cs:620-638`).
- Steps: the buffered line from 0 to 0.3 m (`:901-910`), always at ground.
- Railings: one 0.05 m buffered prism per `RailingLine` from `DeckHeight` to `DeckHeight + 1.0` (`:912-920`), class Barrier, kind
  `bridge-railing`, with collider.

### Import: Editor writer (`Assets/DeliveryBot/Editor/OsmCityImporter.cs`)

- `ImportInternal` (`:64-185`): parse → overrides → classify → `SurfaceGenerator.Generate` → `ObstacleGenerator.Generate(…, surfaces)` →
  `TramNetwork.Build` → mesh groups → assets → prefab → `import-summary.txt`.
- `BuildGroups` (`:209-272`): pieces are merged per chunk (`Row/Col` = chunk of the bounds centre) and material. The material comes from
  `SurfaceCatalog.Resolve(cls, kind, surface, marked, isBridge)`: a bridge piece gets `BridgeDeck` (`SurfaceCatalog.cs:86,111,145-149`,
  friction 0.7/0.65). The group name is `<material>[_Visual|_Collider]`.
- `MeshBuilder.AddTop` (`:504-523`) writes every vertex at one height `z` with normal `up`. `AddWalls` (`:526-560`) writes vertical quads.
  There is no sloped-face path.
- GUID stability: mesh assets `Generated/Chunk_rRR_cCC_<group>.asset` are refilled in place (`:134-149`). Assets that are no longer produced
  are deleted (`:150-157`). The prefab is opened and synced by child name (`:302-395`); colliders are `MeshCollider` with the group mesh
  and the physics material (`:359-369`). Root and children stay on layer 0 (`:325, 405`). A new group name (for example a new deck
  material) creates a new asset and a new child.
- `FormatSummary` (`:427-476`): class counts, surface pieces per kind, `Surface railings: N`, tram beds/rails, problems, obstacle kinds,
  skipped reasons. Bridges have no own section.

### Overpass query and snapshot

- `Assets/City/Osm/augsburg_large/query.overpassql`: `way.area["highway"]`, `way.area["railway"]`, `nwr.area["man_made"]` (comment:
  "Bridges and tunnels that aren't tagged on a highway"), `nwr.area["building"]`, waterways/natural, then `out body; >; out skel qt;`.
  So **all tags** of matching ways are fetched (including `layer`, `incline`, `maxheight`, `bridge:structure`). Recursed member nodes
  have no tags (`skel`). Nodes with `ele` are only present if they also match a node filter.
- `OsmSnapshotWriter.cs:11-14` mirrors `scripts/fetch_osm.py` byte for byte (merge, sort, one element per line). It doesn't filter tags.

### Map export (`Assets/DeliveryBot/Editor/MapExport/`, asmdef `DeliveryBot.MapExport.Editor`)

- `OccupancyMapRasterizer.cs:22-62` `RasterSettings`: `MinObstacleHeight` 0.08, `MaxObstacleHeight` 0.6 (**absolute Unity Y**),
  `GroundProbeDepth` 1.0. The query mask leaves out Robot, Dynamic and Ignore Raycast.
- `Rasterize` (`:136-174`), per 5 cm cell: one `PhysicsScene.OverlapBox` centred at band mid-height (Y 0.34) with half extents
  (cell/2 − 1 mm, 0.26, cell/2 − 1 mm). A hit means Occupied. Otherwise one `Raycast` down from Y 0.08 over 1.08 m: a hit means Free,
  no hit means Unknown (`:161-169`). Against today's geometry this means:
  - a deck collider at Y > 0.6 is invisible; the cell is Free if anything lies within 1.0 m below Y = 0, i.e. the ground under the deck;
  - a ramp collider is Occupied wherever its surface lies between Y 0.08 and 0.6 (a strip of 0.52 / slope, 8.7 m at 6 %), and Free
    elsewhere (below the band: probed; above it: the ground below is probed);
  - water has no collider (`SurfaceGenerator.cs:1056-1057`), so open water is Unknown unless a deck lies at Y < 0.08 over it.
- `OccupancyMapExportWindow.cs:43-44, 72-75`: the band is stored in EditorPrefs (`DeliveryBot.MapExport.MinHeight/MaxHeight`).
- `ChunkedMapExport.cs:150-300`: 50 m chunks are rasterised one at a time (`:241-284`). A chunk is skipped if no collider bounds
  touch it (`:219-221, 248`) or if it is all Unknown (`:260-261`). Coarse = `Downsample(5)` (occupied > unknown > free,
  `OccupancyGrid.cs:98-124`). The index format is in `:117-149` and `IndexYaml` (`:303-330`).
- **The zone layer doesn't come from the scene:** `ZoneSource.Load` (`ChunkedMapExport.cs:47-91`) re-runs `CityClassifier` + `SurfaceGenerator`
  on the area folder (snapshot + overrides; tram overrides are not applied) and rasterises `SurfacePiece.Polygon` with
  `ZoneRasterizer` (`:94-101`). Zones and occupancy therefore agree only as long as the scene was imported from the same snapshot and code.
- `ZoneRasterizer.cs:31-77`: per cell, the piece with the highest `TopHeight` wins, then class priority (`ZoneCode.ClassPriority`,
  `ZoneCode.cs:73-91`), OSM key and kind. Solid building footprints are applied last and win. With a raised deck at a scalar `TopHeight`,
  "top level wins" already holds for zones. There is no height output: the raster is codes only.
- `ZoneCode.cs:27-28,40,53-66`: only a **sidewalk** on a bridge gets code 10 (`BridgeSidewalk`, allowed). A street on a bridge stays 2,
  a tram bed on a bridge 7, a crosswalk 4/5. `DownsamplePriority` (`:97-107`) ranks 10 below crosswalk and island.

### Robot side in Unity (`Assets/DeliveryBot/Scripts/`)

- `DeliveryBotDrive.cs:44-60`: 4 hub motors, `wheelDamping` 10, `wheelForceLimit` 10 N·m, `parkingBrakeStiffness` 10 (rear only),
  `maxAcceleration` 1.5, `maxDeceleration` 3.0, `steeringStartTolerance` 5°, `steeringStartTimeout` 0.5 s.
  `FixedUpdate` (`:272-316`): the speed ramp works on the commanded speed (`SpeedRamp.Step`, `:297`) and knows nothing about slopes.
  During steer-before-drive (`HoldStart`, `:295-296`) the wheel target is 0 with the command non-zero, so the parking brake is **off**
  (`:307`, it needs command == 0 and ramped speed == 0). Only the velocity drives (damping, target 0) hold the robot then.
  `SetParkingBrake` (`:319-330`) holds the rear wheels' current angle.
- `SimControl.cs:105-125` `ResetAsync`: teleports base_link to the location's Unity position + `dropHeight` 0.02 m (`:29`), **yaw only**
  (roll and pitch dropped). `SimLocations.cs:89-118`: named waypoints use their Transform (scene Y; the Augsburg_large waypoints sit at
  Y 0.004). Map-id locations ("map (x, y)", minimap clicks) are built at **Unity Y = 0** (`BuildFromMap`, `:112-118`).
- `ProprioceptionPublisher.cs:177-215`: `/ground_truth/odom` publishes the full 3D pose (z and the full quaternion) and the twist in
  base_link. It doesn't flatten to 2D. `MissionController.cs:754-769` evaluates progress on the planar x/y and yaw only.
- `LidarScanPublisher.cs:115-129`: rays come from the mount transform (`TransformDirection`), so the scan plane tilts with the base.
  The plane is at 0.515 m (`OccupancyMapRasterizer.cs:41-44` comment, README).
- `ImuKinematics.cs:42-73`: the specific force includes gravity rotated into the body. A slope shows up correctly as a gravity component.
- `MinimapGeometry.cs:136-145`: the top-down camera sits at `topY + 10` with far clip down to `bottomY`. Raised decks only need the
  bounds the caller passes.
- Dynamic objects are 2D at Y = 0: `TramAgent.cs:191-210` (`ToUnity(x, y)` with z 0, kinematic `MovePosition`), the tram clearance
  probe at Y 0.8 (`:163-180`), `CyclistAgent.cs:90` (route at z 0). `DynamicObjectSpawner.cs:100-129` publishes z 0. Both tram ways
  on the Gögginger Straße bridge (`way/343289691`, `343289694`) are in the routes (`import-summary.txt` tram routes).

### Core (read-only, submodule pin `2ff5042` = core `main`)

- **Scan filter ground stage** (`delivery_bot_scan_filter/src/scan_filter.cpp:78-115`, README "ground"): height of a return =
  `−sin(pitch)·x + cos(pitch)·sin(roll)·y + cos(pitch)·cos(roll)·z` in base_link, i.e. the height above the **world-horizontal plane
  through base_link**. Returns below `ground.min_height` (0.08) are removed. The tilt comes from `TiltEstimator` (IMU + odom, `tau` 1.0 s).
  This means:
  - level robot before an uphill ramp of slope s: the plane hits the ramp 0.515 / s ahead (8.6 m at 6 %, 5.2 m at 10 %) at
    height 0.515, and the return is **kept as an obstacle**;
  - robot on the ramp (pitched by the slope): the plane runs parallel to the ramp. The flat ground beyond a downhill ramp lies below
    base_link and is removed. The plane goes over the crest at the top: no hit.
- **Stereo** (`delivery_bot_stereo/README.md:38`): `ground_max_z` 0.08 in **base_link** (tilts with the base). For a level robot,
  ramp points ahead pass 0.08 m at 0.08 / s (1.3 m at 6 %) and become obstacles. The occupancy mapper takes `/stereo/points` optionally
  (`delivery_bot_occupancy/README.md:10-12`).
- **Occupancy mapper** (`delivery_bot_occupancy/README.md:26`): "uses planar x/y and yaw; it assumes a level robot".
- **Safety** (`delivery_bot_safety/README.md:16-23`): stops on `/scan/filtered` returns in the stop zone (0.64 m along the motion). Ramp
  returns 8.6 m ahead are outside it.
- **Odometry** (`delivery_bot_odometry/README.md:20-27`): `/odom` is planar (z, roll, pitch 0, variance 1e6). The rear-wheel distance is
  taken as planar distance, which over-reads by 1/cos(θ) − 1 on a slope (0.18 % at 6 %). IMU: only `angular_velocity.z`.
- **Localization** (`delivery_bot_localization/README.md:28-53`): 2D MCL likelihood field on `/map`. `/pose` z/roll/pitch 1e6. There is
  no tilt correction of the scan.
- **Costmap / planner / executive** (`delivery_bot_costmap/README.md:16-41`, `delivery_bot_planner/README.md:20-128`,
  `delivery_bot_executive/README.md:30-95`): 2D grids. Zones outside `zones.allowed` (`[3, 4, 6, 10]`,
  `delivery_bot_bringup/params/common.yaml:14,24,35`) are lethal. The executive checks every step's footprint against `/map/zones`.
- **Map server** (`delivery_bot_map_server/README.md:17-62`): chunked format, `layers` = raw layers on the same grid, but **only `zones`
  is published**. Raw values must be 0 … 100. There is no height layer, topic or message.
- **Maps ship in core**: `delivery_bot_map_server/maps/{augsburg,augsburg_koe,augsburg_large,city}` (README `:13, 66`). A re-export
  needs a core PR and a pin bump (same pattern as the tram beds, core#91).
- `slip_probe.py`: `ros2_ws/src/delivery_bot_core/delivery_bot_odometry/scripts/slip_probe.py` (core#47). Fixed flat profiles
  (`:95-99`). It compares the planar ground-truth distance with the encoders and `/odom`. It has no slope profile and needs a scene with a ramp.

## Contracts to respect

- **Height levels are a test contract:** `SurfaceHeights` constants are asserted in `SurfaceGeneratorTests` (`SlabTop_StaysBelowTheObstacleBand`
  `:202`, `HeightOrder_IsRespected` `:396`) and railings at `SurfaceHeights.Street` (`SurfaceGeneratorTests.cs:483`,
  `ObstacleGeneratorTests.cs:667-668`).
- **Scalar heights in the data model:**

  ```csharp
  public double BaseHeight { get; set; }   // SurfacePiece, SurfaceGenerator.cs:190
  public double TopHeight { get; set; }    // :191, used by CutByOutranking (:1724) and ZoneRasterizer.Compare (:70)
  public TriangleMesh Mesh { get; set; }   // 2D vertices, drawn at TopHeight by OsmCityImporter.MeshBuilder.AddTop(mesh, z, up, tile)
  public sealed class RailingLine { string OsmKey; double DeckHeight; List<MapPoint> Points; }   // :229-234
  ```
- **Export contract (CLAUDE.md "Static map export")**: every enabled non-trigger collider outside Robot/Dynamic is map content; the
  "obstacle band is 0.08–0.6 m above Unity Y = 0"; the city root stays at the world origin. The README map section and CLAUDE.md state the
  band as absolute. The core's `ground.min_height` default (0.08) is documented as "the lower edge of the static map's obstacle band".
- **Zone codes are append-only** (`ZoneCode.cs:5-9`, CLAUDE.md), `zones.allowed` must stay equal in `/costmap` and `/planner`; raw layer
  values ≤ 100 (map server).
- **Determinism**: import output must be byte-stable for the same snapshot (`ImportDeterminismTests`, `OsmCityImporter.cs:20-31`), and
  export output too (`OccupancyMapExportTests` `:294, :414`). Plain C# in `DeliveryBot.CityImport` stays pure (no Unity Editor API).
- **Generated assets** are never edited by hand; fixes go into the importer or `overrides.json` (CLAUDE.md "OSM city").
- **Frames**: map ↔ Unity only through `To<FLU>()` / `GeoProjection.ToUnity` (`GeoProjection.cs:64-75`). The z of `ToUnity` is the map height.
- **README topic table**: no height topic exists. Adding one (for example a map height layer) means README table + core issue together.
- **Protected paths** untouched by this work: submodule, `RosMessages/`, `DeliveryBot.prefab`, URDF output.

## Data (OSM snapshots)

Script: `/private/tmp/claude-501/s/503709427822/scratchpad/bridges.py` (+ `cat.py`, `appr.py`, `wp.py`). Segment intersection with every
non-bridge waterway/railway/highway/natural/man_made way.

**augsburg_large** (`Assets/City/Osm/augsburg_large/snapshot.osm.json`):

- 45 bridge ways (all `bridge=yes`), 35 with `layer=1`, 10 without `layer`. By type: 25 footway, 11 path, 2 tertiary, 2 service, 2 steps,
  2 tram, 1 residential. Length 2.1 / 6.5 / 93.9 m (min / median / max). Bridge tags: `incline` on 3 (`0%` once, `down` on both steps),
  **no `maxheight`, `bridge:structure` or `ele` on any bridge way**. 43 ways in the file carry `maxheight`, 2 elements `ele`.
- What lies under them: 12 over water that the sim builds, **17 over waterways the sim drops** (`layer=-1` or `tunnel=yes`, via
  `IsUnderground`, so there's neither water nor railing there today), 8 with nothing found below, 7 over rails **and streets/paths**
  (Gögginger Straße), 1 over a path (`way/144017122`, see below).
- 13 `CityClass.Bridge` outlines (matches `import-summary.txt` "Bridge: 13"): 4 `man_made=bridge` and 10 `building=bridge` (one is both).
  Most `building=bridge` are skyways between buildings with `building:min_level` 1–2. `man_made=bridge` `way/1228077390` (layer 1, beam,
  30 nodes, ~90 × 90 m) contains all 8 Gögginger ways. The deck ways' end nodes lie on this outline (they share nodes).
- **Gögginger Straße bridge** (outline centre map (−526.5, −226.8)): 8 ways, each ~92–94 m, `layer=1`: tertiary `way/51030849`
  (3 lanes) and `way/26767145` (2 lanes), paths `way/852473148`, `way/210731137` (width 3), trams `way/343289691`, `way/343289694`, service
  `way/29323572`, plus path `way/1228077391` (Stettenstraße, 3.6 m). **Underneath:** 10–12 `railway=rail` ways (DB yard/freight,
  no layer, no cutting tag), **`highway=residential` `way/237949702` Localbahnstraße (`maxheight=default`, no number) and
  `highway=path` `way/664194091` Localbahnstraße** (foot/bicycle designated, width 3). That path is `CityClass.Sidewalk` → zone 3,
  **allowed**. It passes under every Gögginger deck way.
- **The waypoint `Spawn_SouthWest`** (`Augsburg_largeSim.unity`, map (−529.9, −179.4), Y 0.004) lies 0.2 m from that path, about 25 m from
  the nearest deck edge line.
- **Gögginger approaches:** the deck ways end at at-grade junctions **4 m** (west: Stettenstraße/Hermanstraße, tertiary `way/155551983`) and
  **11–12 m** (east: Rosenaustraße secondary, via `way/23403347` with `layer=1` and no `bridge`) from the deck end. The path
  `way/852473148` meets the Rosenaustraße path `way/159138172` (989 m) **at its deck end node**. The tram ways continue at grade for
  hundreds of metres with junctions every few metres (`appr.py`). `man_made=embankment` `way/1228077387` (94 m) starts at the east deck end and
  runs SE. No approach way carries `incline`.
- `way/144017122`: a footway `bridge=yes layer=1 level=2` inside the skyway `building=bridge` `way/582290682` (`building:min_level 2`), with
  **no connecting ways**, over the path `way/582290681`. Today it is a sidewalk-line at slab height (zone 10 wins over the path's 3 by priority).
- Short footbridges: 37 of the 45 are ≤ 30 m. The 80 m footway `way/279248216` crosses the Vorderer Lech (`layer=-1`, dropped).

**augsburg and augsburg_koe** (identical bridge sets): 6 bridge ways (4 footway, 1 service, 1 path), 3.7–80.2 m, 3 with `layer=1`.
Under them: 3 over built water, 3 over dropped `layer=-1` waterways. No rails or streets under a deck. 2 outlines (`way/100594904` covered
wooden bridge, `way/391403710` aqueduct). 1 `maxheight`, 0 `ele`. Both import summaries list 6 railings.

## Robot limits (from code and README, not measured on a slope)

- Mass: 29.531 kg total at payload 0 (README "Wheels, payload and ground"; base_link 15.497 kg, `DeliveryBotSetupWindow.cs:51`), payload
  0–10 kg (`:54`), so ≤ 39.5 kg ≈ 388 N.
- Motor limit: 4 × 10 N·m / 0.085 m ≈ 470 N of traction force, more than the full weight. The motors don't limit any road-like grade.
- Grip: the effective friction is the ground's (Rubber Multiply). The bridge deck (`BridgeDeck`) has 0.7 / 0.65, slabs 0.7 / 0.65, sett
  0.65 / 0.6, grass 0.55 / 0.5 (README table). A static grip limit of tan θ ≤ 0.65–0.7 lies far above any ramp in the brainstorm (6 %).
  The 3.0 m/s² brake ramp adds to the downhill slope component (6 %: +0.6 m/s², total 3.6 m/s² < 6.4 m/s² on slabs).
- Parking brake on 6 % at 39.5 kg: about 1.0 N·m per rear wheel (`23 N × 0.085 / 2`), which is 10 % of the force limit.
- Geometry: wheelbase 0.49 m, chassis underside ≈ 0.075 m (`OccupancyMapRasterizer.cs:35-37`). A 6 % crest or sag lowers the mid-chassis by
  about L/4 × Δθ ≈ 7 mm.
- No slope tests exist: `Tests/Editor/Drive` has no slope case, and `slip_probe.py` drives only flat profiles.

## Tests at risk

- `Tests/Editor/CityImport/SurfaceGeneratorTests.cs:472-509` (railings at `SurfaceHeights.Street`, only over water), `:459`
  (`UndergroundElements_MakeNothing`), `:589` (tunnel tram makes nothing), `:396` (height order), `:650` (two runs identical), `:680-695` (a
  fixture with a `service bridge=yes`).
- `Tests/Editor/CityImport/ObstacleGeneratorTests.cs:397` (`BuildingBridge_IsNotExtruded`), `:655-681` (railing base/top at street height).
- `Tests/Editor/CityImport/ImportDeterminismTests.cs:64-71` dumps `b=IsBridge`, `z=Base:Top`, railing `z` (compares two runs, no golden file);
  `:179` `Census_NoSurfaceLiesUnderABuilding` (augsburg only); `:246` collider overlap census (lines/points vs buildings; railings not
  included).
- `Tests/Editor/CityImport/ZoneRasterizerTests.cs:80` (`HigherTopHeightWins`), `:87` (priority), `ZoneCodeTests.cs:14, 38` (code 10).
- `Tests/Editor/CitySurfaces/SurfaceCatalogTests.cs:56-68` (BridgeDeck for street/sidewalk/crosswalk/tram on a bridge).
- `Tests/Editor/OccupancyMapExportTests.cs:131-142` (absolute band: 0.3 m wall Occupied, 0.05 m curb Free), `:159-168` (no ground → Unknown),
  `:237-430` (chunked export bytes, zones on the same grid, determinism).
- `Tests/Editor/ZoneWaypointCensusTests.cs:23-26`: every waypoint of the 3 city scenes must lie in an allowed zone of `ZoneSource.Load`.
  `Spawn_SouthWest` lies on the Localbahnstraße path near the Gögginger deck.
- Not known to be failing or flaky. Unity tests don't run in CI (AGENTS.md).

## External constraints

- Core changes go through `leonst2/delivery_bot_core` (submodule read-only here): scan filter ground stage, stereo `ground_max_z`, an optional
  height layer (map server + README table), re-exported maps in `delivery_bot_map_server/maps/`. The clone
  `/Users/leonstiffel/Unity/delivery_bot_core` is on branch `fix/large-map-planning`.
- OSM is ODbL (`Assets/City/LICENSES.md`); no new data source is needed for Option B.
- Performance: the export is one OverlapBox + one Raycast per 5 cm cell (1 M cells per chunk, "about a second" per chunk,
  `ChunkedMapExport.cs:250`); augsburg_large has 30 × 23 chunks (`area.json`, 1482 × 1108 m).

## Open questions

Answered from code and data (brainstorm questions):

- *"Nothing allowed lies under a deck"*: **not true for augsburg_large.** The allowed path `way/664194091` (Localbahnstraße, zone 3) runs
  under all 8 Gögginger ways, `Spawn_SouthWest` sits on it about 25 m away, and the skyway footway `way/144017122` lies over the path
  `way/582290681`. It holds for augsburg and augsburg_koe (only water below).
- *Height sources*: no bridge way has `maxheight`, `ele` or `bridge:structure`. The only `maxheight` under a deck is `default`
  (non-numeric). Every `layer` value on bridges is `1`. `incline` is tagged on 3 bridge ways and on no Gögginger approach.
- *Approach length for ramps*: the Gögginger deck ends at at-grade intersections 4 m and 11–12 m from its ends, and a side path joins
  at a deck end node. There is no free approach way where the rise could be spread. The 94 m embankment at the east end points to the
  ground falling away to the tracks rather than the deck rising.
- *Max slope*: the motors (470 N) and grip (μ 0.65–0.7) don't limit a 6 % ramp. No slope has been measured (no slope test, `slip_probe.py` is flat).

For the user, before planning:

1. **Gögginger model:** the OSM topology says the deck is level with the streets at both ends (junctions 4–12 m away, embankment). Should
   the sim (a) raise the deck and lift the junctions/approach network with it, (b) keep the deck at street level and treat the rails,
   Localbahnstraße and the path under it as lowered ground (a cutting, i.e. a negative height for what lies under the outline), or
   (c) leave Gögginger flat via an override and only raise short footbridges?
2. **The allowed path under the deck:** under "top level wins" the Localbahnstraße path loses its cells (zone and mesh, via
   `CutByOutranking`) under the 90 m wide deck, so it splits in two. Is that acceptable (and does any mission rely on it from
   `Spawn_SouthWest`)? And should the export fail or only warn about such cases?
3. **Short footbridges:** hump or flat? 17 of the 45 cross waterways the sim drops (`layer=-1`), so a hump there would rise over plain
   ground. Should those waterways be built first (separate change), or are those bridges flat?
4. **Height in overrides:** may `overrides.json` get a new section (like `trams`) for per-bridge heights, or should heights stay a rule table only?
5. **Core scope now:** scan filter ground stage (uphill ramp ahead is kept at 0.515 / s m), stereo `ground_max_z` (base_link frame), and
   an optional height layer (raw 0…100, so for example decimetres up to 10 m) as core cards in this session, or as follow-ups?
6. **Dynamic objects:** trams on the bridge (2 tram ways in the routes) and cyclists move at Y = 0. Out of scope, or must they follow
   the deck height?
7. **Map-id spawns** (minimap "map (x, y)") are placed at Unity Y = 0 (`SimLocations.cs:112-118`). On or under a raised deck that puts the
   robot inside or under it. Is that in scope?
8. **Scope of maps:** re-export and core map bump for all three maps at once, or augsburg_large first (only it has a non-water bridge)?
9. **Ramp limit:** keep 6 % as the design value, or add a slope test (DriveTest ramp + `slip_probe.py` profile) first?

## Answers (user, 2026-12-21: "take your recommendations")

1. Gögginger Straße: (b) the deck stays at street level and what lies under it is lowered (a cutting). The 2D map keeps
   one level per cell: the deck wins, the cutting's cells under the deck drop out.
2. The path under the deck may split; the export warns (doesn't fail) when an allowed zone lies under a deck.
   Spawn_SouthWest / Goal_SouthWest move into the main component.
3. Short footbridges stay flat for now; importing the dropped `layer=-1` waterways is a separate change.
4. `overrides.json` gets a per-bridge height section (like `trams`); a rule table gives the default.
5. Core cards (scan filter ground stage, stereo ground cut, height layer) are follow-ups, not this session.
6. Trams and cyclists on decks / in the cutting: out of scope.
7. In scope: spawns picked by map coordinates take the surface height under the point.
8. Re-export augsburg_large first (the only map with more than water under a bridge).
9. Slope test first: a ramp in DriveTest plus a slope profile in `slip_probe.py` (the latter is a core follow-up) before
   the 6 % ramp limit is fixed.

## Drive-by observations

- `IsUnderground` drops every negative-`layer` element, so 17 waterways under bridges in augsburg_large (and 3 in augsburg) are missing
  (`CityClassifier.cs:110-114`). This removes water and railings there.
- `railway=rail` (DB freight/yard tracks) is classified as `Tram` (`CityClassifier.cs:156`) and becomes 3 m tram beds and possibly
  tram routes.
- `ZoneSource.Load` parses overrides but not tram overrides, and gives no override problems (`ChunkedMapExport.cs:54-57`).
- `tunnel=covered` stays dropped (brainstorm note).
- `building=bridge` skyways with `building:min_level` are skipped entirely (`ObstacleGenerator.cs:647-651`). They are elevated
  buildings, not decks, and render nothing.
