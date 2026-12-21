# Plan — tram-textures

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Give the simulated trams, the tram bed and the rails the generated, textured look of the rest of the city. Four new deterministic patterns (tram body sides, tram roof, tram bed, rail steel) join `SurfacePatterns`; the catalog gets the new texture kinds, tram body/roof/dark materials (no physics) and textured `TramBed`/`Rail` entries; Build Surfaces writes the assets. The materials reach the runtime as serialized references on `TramNetworkAsset`, set by the importer, so there is no `Shader.Find` and no `Resources` folder in the normal path. `TramAgent` builds one procedural mesh per module (explicit per-face UVs, three submeshes) from a pure, tested layout that adds generic details: nose taper, roof units, a pantograph on one module, bogie skirts and gangway bellows. Colliders stay one box per module on the `Dynamic` layer. Design is generic (no real livery). The bed texture has no rail grooves, because bed and rail UVs are world-axis aligned (see research). Build Surfaces and the re-import are lead chores. Core, map export and zones are untouched.

## Tasks

### T1: Add tram body, roof, bed and rail pattern generators

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CitySurfaces/SurfacePatterns.cs`

Four generators in the existing style (`GenerateX(size, seed)`, public default-size consts, `FinishNormals`, no new state). TramBody: one module side, seamless in the horizontal direction so abutting modules and the end faces read as one vehicle; a generic two-tone design (light body, one coloured livery stripe, dark window band with frames, door panels with seams, a dark lower skirt, faint grime and panel seams). TramRoof: pale roof sheet with panel seams and a few vents, seamless. TramBed: worn dark concrete/asphalt panel with fine grain, tone patches and shallow expansion joints, no directional features and a darker, slightly warmer tone than the road asphalt so the bed reads as its own surface. Rail: isotropic brushed steel with light wear and a rust hint. Defaults 512 (body), 256 (roof, bed), 128 (rail).

Why: all later work consumes these; keeping them pure and seeded matches the city pipeline.

### T2: Test the new pattern generators

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfacePatternsTests.cs`

Add the four generators to the existing test fixtures: same seed gives identical albedo, normal and height bytes; different seed differs; sizes and array lengths; alpha 255; the left and right edge columns (and bottom/top rows for roof, bed, rail) continue seamlessly (neighbouring-pixel difference no larger than inside the texture); the body texture has a clearly darker window band than its body band and a livery stripe of a different hue; the bed's mean luminance is below the asphalt's. Small sizes keep it fast.

### T3: Extend the surface catalog for trams

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/CitySurfaces/SurfaceCatalog.cs`, `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfaceCatalogTests.cs`

Append the texture kinds TramBody, TramRoof, TramBed and Rail to `SurfaceTextureKind` (append only). `TramBed` and `Rail` keep name, friction and `Resolve` results but become textured (tile sizes 3 m and 1 m, colour white). New entries `TramBody` and `TramRoof` (textured, no physics, like Water), and `TramDark` (plain dark colour for skirts, bellows, pantograph, no physics); constants for the names. Update the catalog tests: the two assertions that TramBed and Rail are untextured now assert the new kinds, the new entries exist with `HasPhysics` false, the all-entries loop tolerates physics-less entries other than water, `Resolve` is unchanged. Tests and code share one task because the old assertions would fail between them.

Why: the catalog is the single source for material names and tile sizes (importer and builder both read it).

### T4: Build the tram textures and materials in Build Surfaces

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Editor/CitySurfaceBuilder.cs`

Give `BuildTextures` explicit cases for the four new kinds (file prefixes TramBody, TramRoof, TramBed, Rail) so none falls into the Roof default, and make the physics-material step skip entries without physics (already how Water is handled; verify). TramDark goes through the plain-colour path. Materials get smoothness suited to paint (body 0.45), roof (0.3), bed (0.1), rail (0.5, metallic stays 0 for URP without reflection probes). Keep the idempotence rule (second run no diff).

### T5: Pure tram visual layout and its tests

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Trams/TramVisualLayout.cs`, `Assets/DeliveryBot/Tests/Editor/Trams/TramVisualLayoutTests.cs`

A pure description (no scene objects, `DeliveryBot.Trams` asmdef) of the boxes that make up one module's look, in module-local metres: main body (a box of the module's width and height; sill, window band and roof line come from the texture), roof units (two low boxes on the roof), pantograph frame (a small frame of thin boxes, only on a chosen module index), bogie skirts (two low dark boxes on each side), nose taper for the head module (a front box narrower and shorter, slightly set back) and an equal tail cap for the last module, gangway bellows (a dark slim box bridging the 0.2 m gap, on the rear end of every module but the last). Each box carries its centre, size, a material slot (body, roof, dark) and a UV scale rule (metres per texture repeat; body maps one module side to u 0..1 and height to v 0..1, roof maps length/width). Rules to test: every box lies within the module's footprint plus a small overshoot (bellows reach at most 0.3 m past the end), nothing exceeds a height bound (pantograph up to 4.2 m is allowed, the collider box is 3.4 m: the test pins the table), head and tail modules differ from middle ones, exactly one pantograph in the tram, box counts are deterministic. The layout exposes constants the agent uses, so numbers live in one place.

### T6: Serialize the tram materials on TramNetworkAsset

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/TramNetworkAsset.cs`

Add three serialized material fields (body, roof, dark) next to `network`, a small plain-data type `TramMaterialSet` with the three references and `IsComplete`, and an accessor on the asset that returns it. Existing behaviour (routes, `HasNetwork`) unchanged. No test: it is a data holder; the importer task is verified by the re-import check.

Why serialized fields: the importer already links the network text this way; the references travel with the city prefab into any build, no Resources lookup or Shader.Find.

### T7: Textured tram visual and material hand-off

- **Status**: pending
- **Category**: implementation
- **Depends on**: T5, T6
- **Files**: `Assets/DeliveryBot/Scripts/TramAgent.cs`, `Assets/DeliveryBot/Scripts/TramSpawner.cs`

`TramAgent.Create` takes the `TramMaterialSet` instead of one material. `BuildVisual` turns the T5 layout into one procedural mesh per module (merged boxes, per-face UVs from the layout rules, three submeshes mapped to the body, roof and dark materials), one MeshRenderer on a child with no collider, layer Dynamic. The mesh is created once per module kind (head, middle, tail, pantograph) per spawner and destroyed with the spawner, or per agent and destroyed on removal; the implementer picks the simpler and states it in the status. Colliders, rigidbodies, layers, tag, `Module` and all motion code are unchanged. `TramSpawner.Begin` reads the set from the asset it already finds; when the set is incomplete (a prefab imported before this session) it logs once and builds a fallback set from the existing runtime-created `Shader.Find` material, kept as the only remaining use. The spawner destroys any fallback materials in `OnDestroy`.

### T8: Importer links the tram materials

- **Status**: pending
- **Category**: implementation
- **Depends on**: T4, T6
- **Files**: `Assets/DeliveryBot/Editor/OsmCityImporter.cs`

In `SavePrefab`, next to the `network` assignment, set the three material fields through `SerializedObject` from `CitySurfaceBuilder.LoadMaterial` with the catalog names TramBody, TramRoof and TramDark. The importer's tile size lookup already uses the catalog, so bed and rail meshes pick up the new tile sizes without further change (their UVs will change once, which the re-import task checks). A second import must change nothing.

### T9: Lead chore, run Build Surfaces

- **Status**: pending
- **Category**: chore
- **Depends on**: T4
- **Files**: `Assets/City/Surfaces/TramBody_Albedo.png`, `Assets/City/Surfaces/TramBody_Normal.png`, `Assets/City/Surfaces/TramRoof_Albedo.png`, `Assets/City/Surfaces/TramRoof_Normal.png`, `Assets/City/Surfaces/TramBed_Albedo.png`, `Assets/City/Surfaces/TramBed_Normal.png`, `Assets/City/Surfaces/Rail_Albedo.png`, `Assets/City/Surfaces/Rail_Normal.png`, `Assets/City/Surfaces/TramBody.mat`, `Assets/City/Surfaces/TramRoof.mat`, `Assets/City/Surfaces/TramDark.mat`, `Assets/City/Surfaces/TramBed.mat`, `Assets/City/Surfaces/Rail.mat`

Run Tools > City > Build Surfaces. Expected diff: the new PNGs and materials, `TramBed.mat` and `Rail.mat` now textured; no change to any other asset and no new physics material (TramBed and Rail keep theirs). Run it a second time: no diff. Console free of errors. Chore: no code.

### T10: Lead chore, re-import the Augsburg map

- **Status**: pending
- **Category**: chore
- **Depends on**: T7, T8, T9
- **Files**: `Assets/City/Augsburg/AugsburgCity.prefab`, `Assets/City/Augsburg/import-summary.txt`, `Assets/City/Augsburg/Generated/`

Outside Play mode run Tools > City > Import OSM Map for `Assets/City/Osm/augsburg`. Expected diff: the `AugsburgCity.prefab` root gains the three material references on `TramNetworkAsset`; the `Chunk_*_TramBed.asset` and `Chunk_*_Rail_Visual.asset` meshes change only in their UVs (tile size changed from 1 to 3 m and 1 m); nothing else under `Generated/` (no vertex, normal or collider change, same asset counts) and `import-summary.txt` only if its text depends on it (expected unchanged). Run the import a second time: no diff. If other meshes change, stop and report. Then run the full EditMode suite (`unity command run_tests editor`, `ZoneWaypointCensusTests` included); expect the previous total plus the new tests, all green. Chore: no code.

### T11: Document tram textures

- **Status**: pending
- **Category**: docs
- **Depends on**: T10
- **Files**: `README.md`, `CLAUDE.md`

README: the surfaces/catalog description lists the new textured entries (TramBody, TramRoof, TramBed, Rail, plain TramDark), the Trams section describes the visual (generic design, details, materials from `TramNetworkAsset`, re-import fills them, fallback for old prefabs), and the tram railway paragraph notes that the bed texture is not aligned with the rails (world-axis UVs). CLAUDE.md only if it is a real gotcha: a re-import is needed after Build Surfaces for the tram materials to reach the prefab (one line in the OSM city gotcha); otherwise leave it unchanged.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                                       |
| ----- | ------ | ---------- | ----------------------------------------------------------- |
| B1    | T1, T5 | parallel   | Disjoint files: generators vs pure layout (Mode B: in turn) |
| B2    | T2, T3 | parallel   | Disjoint files; both need T1                                |
| B3    | T4, T6 | parallel   | Builder vs asset component; both need T3                    |
| B4    | T7, T8 | parallel   | TramAgent/Spawner vs importer; disjoint                     |
| B5    | T9     | sequential | Lead chore: Build Surfaces                                  |
| B6    | T10    | sequential | Lead chore: re-import and full suite                        |
| B7    | T11    | sequential | Docs                                                        |

## Critical path

T1 → T3 → T4 → T9 → T10 → T11 (6 tasks; T7 joins T10 through T5/T6).

## Manual checks

- [ ] T9 – Project window – open `Assets/City/Surfaces/TramBed.mat` and `Rail.mat` – textured, no pink, no console errors.
- [ ] T10 – CitySim Scene view – look along a tram track – the bed shows the worn texture without visible repeats or stretching, the rails read as steel strips.
- [ ] T7 – CitySim Play, Trams on – a tram passes – white/light body with the livery stripe, dark window band, roof units, one pantograph, skirts and bellows between modules, no pink or flat red, no gaps or z-fighting at module joints, no change in how it brakes.
- [ ] T7 – CitySim Play – the minimap markers and the robot's contact behaviour are unchanged (the collision boxes are the same).
- [ ] T10 – Build or Player check (optional) – a standalone build shows the same tram materials (no pink), confirming the serialized references.
