# Research — tram-textures

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A of the brainstorm: generated tram, track-bed and rail textures in the surface pipeline, project material assets, serialized material references on `TramNetworkAsset`, richer tram visual.

## Code map

**Pattern generators** (`Assets/DeliveryBot/Scripts/CitySurfaces/`, asmdef `DeliveryBot.CitySurfaces`, no references)
- `SurfacePatterns.cs` — static class. `SurfaceTexture` (`:6-17`) is square: `Size`, `Height[]`, `Albedo` (Color32), `Normals`, `NormalMap`; row 0 is the bottom. Generators have the shape `GenerateX(int size = XDefaultSize, int seed = 1)`: `GenerateConcreteSlabs` `:35`, `GenerateAsphalt` `:80`, `GenerateSett` `:128`, `GenerateGrass` `:164`, `GenerateGround` `:186`, `GenerateWater` `:209`, `GenerateFacade` `:228`, `GenerateRoof` `:251`. Default sizes are public consts (`:27-28`, `:111-116`: slabs 1024, asphalt/sett 512, the rest 256). Helpers (all private): `NewTexture`, `ValueNoise` (`:281`, wrapped lattice, the period must divide into the tile), `Hash01` (`:333`, seeded integer hash, no shared state), `Shade`, `Wrap`, `FinishNormals(tex, strength)` (`:~300`, wrap-around central differences, so normals tile too). Determinism comes from `Hash01` plus pure float maths; no `System.Random`.
- `SurfaceCatalog.cs` — `SurfaceTextureKind` enum (`:8-20`: None, Slabs, Asphalt, Sett, Grass, Ground, Water, Facade, Roof; append-only in practice because assets key on it). `SurfaceMaterialSpec` (`:23-65`): Name, MaterialName, friction pair, `HasPhysics`, Smoothness, Texture, `TileWorldSize`, Color; public ctor with all fields (Water uses it directly with `hasPhysics:false`). `s_all` (`:~95-113`) lists all entries; `TramBed` (`0.30,0.27,0.26`, texture None) and `Rail` (`0.56,0.58,0.61`, smoothness 0.5, None) are flat colours today. `Resolve` maps class "Tram" to Rail (kind "rail"), BridgeDeck on a bridge, else TramBed. `Get(name)` throws for unknown names.
- `SurfaceTiling.cs` — tile-size consts for the hand-built city only.

**Builder** `Assets/DeliveryBot/Editor/CitySurfaceBuilder.cs` (Assembly-CSharp-Editor)
- `Build()` `:25` (menu Tools > City > Build Surfaces) writes the hand-built city's slab and asphalt assets, then `BuildCatalogAssets()` `:~115`, then assigns to `City.prefab`.
- `BuildCatalogAssets` generates each distinct texture kind once (`BuildTextures(kind)` `:~152`: a switch on the kind whose default branch is Roof, so a new kind needs an explicit case), then per spec: untextured -> `LoadOrCreateMaterial` plus `_BaseColor`/`_Smoothness`/`_Metallic`; textured -> `BuildMaterial(file, albedo, normal, tiling 1, smoothness)`; physics material when `HasPhysics`.
- `WriteTexture` `:~190`: PNG encoding, byte-compare to avoid rewriting, importer flags (normal map type, sRGB off for normals, Repeat, Trilinear, aniso 8, mipmaps). Wrap mode is always Repeat.
- `LoadMaterial(catalogName)` `:~72` returns `Assets/City/Surfaces/<MaterialName>.mat`, building the catalog assets when missing. Idempotent: second runs change nothing.
- Facade and roof: catalog entries `Building` (Facade, tile 4 m) and `BuildingRoof` (Roof, tile 4 m); no UV code of their own, see the importer.

**Importer** `Assets/DeliveryBot/Editor/OsmCityImporter.cs`
- `BuildGroups` `:209-272`: top of each surface piece -> `SurfaceCatalog.Resolve(...)`, `top.AddTop(mesh, z, up, TileOf(mat))`; walls via `AddWalls(..., TileOf(wallMat))`. Rails are a separate loop `:231-243` (visual-only group `Rail_Visual`). `TileOf` `:274` returns the catalog tile size, or 1 for 0.
- `MeshBuilder.AddTop` `:501`: UV = world (x, z) in metres / tile. `AddWalls` `:523`: u = distance along the wall chain / tile, v = height / tile. So UVs are **world axis aligned**, not track aligned.
- `SavePrefab` `:306-380`: adds `TramNetworkAsset` once and sets the private `network` field through `SerializedObject` (`:372-377`), then `SaveAsPrefabAsset`. Material assignment of the meshes goes through `CitySurfaceBuilder.LoadMaterial`.
- The generated diff of a re-import is the chunk meshes, the prefab and `tram_network.json`; they are deterministic (second import: no diff, per README).

**Tram rail and bed geometry** `Scripts/CityImport/SurfaceGenerator.cs`: bed 3.0 m wide at 2.5 mm (`:21,41`), rails 6 cm wide, 4 cm high, at plus/minus half the gauge (1.0 m gauge -> 0.5 m, `:1345-1380`), buffered along the way polyline. The bed's top UV is world-axis aligned, so a texture with grooves along the rails cannot line up at arbitrary track headings.

**Trams runtime** (Assembly-CSharp, no asmdef; pure parts in `Scripts/Trams/` asmdef `DeliveryBot.Trams`, references `DeliveryBot.CityImport`)
- `Scripts/TramAgent.cs`: constants `ModuleWidth 2.4`, `ModuleHeight 3.4`, `ModuleLength 8.0` (`TramPlacement.ModuleLength`, 5 modules). `Create(parent, firstId, route, Material)` `:62` builds per module: GameObject (tag Obstacle, layer Dynamic), one `BoxCollider` (size = module box, centre y = height/2), kinematic `Rigidbody`, `Module` component (reports robot touches), then `BuildVisual(root, material, layer, head)` `:100-109`: one primitive cube (collider destroyed, layer Dynamic, scale width x height x (length, minus 0.2 m for non-head modules)), the single material applied. The 0.2 m gap between modules comes from this.
- `Scripts/TramSpawner.cs`: `Begin` `:67-` finds `FindFirstObjectByType<TramNetworkAsset>()` (`:71`); `Step` creates agents with `GetMaterial()` `:146-153`, which lazily creates one runtime `Material` via `Shader.Find("Universal Render Pipeline/Lit")` (fallback Standard), colour red `(0.85,0.15,0.12)`, destroyed in `OnDestroy`. Shader.Find can fail in a stripped standalone build when no asset references the shader; the city materials do reference it, so a serialized material avoids the problem.
- `Scripts/TramNetworkAsset.cs`: MonoBehaviour on the city prefab root, `[SerializeField] private TextAsset network`, lazy `Routes`, `HasNetwork`.
- `MinimapMarker`/minimap draw modules from ground truth ids (amber boxes); unaffected by visuals.

**Docs**: README surfaces / OSM import (`Tram railway` paragraph around `:633-646`), Trams section (`:143-150`), surface table; CLAUDE.md "City surfaces" gotcha.

**Prior session**: `.forge/sessions/trams/{plan,status}.md`: T24 docs done; manual checks recorded.

## Contracts to respect

- Catalog test contract: unique names, every non-water entry has physics and `0 < dynamic <= static` friction, textured entries have `TileWorldSize > 0` (`SurfaceCatalogTests.cs:125-148`). Tests at `:67-75` assert TramBed and Rail have `Texture == None`; these must change deliberately.
- Same size and seed give the same bytes; alpha 255 (`SurfacePatternsTests` pattern and the `NewGenerators` test at `SurfaceCatalogTests.cs:150+`).
- Colliders on trams: one BoxCollider per module, layer Dynamic, tag Obstacle; `FreeDistance` and the ground-truth radius depend on module dimensions, so visuals must stay inside or near the box and must have no colliders.
- Tram bed and rails keep their physics entries (`TramBed` friction 0.75/0.7; `Rail` has `HasPhysics` although rails get no collider). Friction values must not change (the occupancy and drive behaviour).
- Never edit `Generated/` by hand, import generates it. Protected paths are not touched.

## Tests at risk

- `Tests/Editor/CitySurfaces/SurfaceCatalogTests.cs` lines 74-75 (texture None for TramBed/Rail) and the all-entries loop: updated.
- `Tests/Editor/CitySurfaces/SurfacePatternsTests.cs`: add generators next to the existing ones.
- `Tests/Editor/CityImport/*`: importer is not unit tested; `SurfaceGeneratorTests` unaffected (geometry not changed).
- `Tests/Editor/Trams/*`: pure placement/motion; unaffected. A new pure layout test goes there.
- Full EditMode suite (985 at the trams session end) must stay green.

## External constraints

- URP Lit, no custom shader. Materials need the shader referenced by an asset in the build; `.mat` files in `Assets/City/Surfaces` referenced by the prefab guarantee that.
- Texture import cost: keep the new textures at 256-512 px.
- Mesh UVs on the tram are generated in code (no art assets); a procedural `Mesh` at runtime is allowed (destroy on tram removal).

## Open questions

1. Grooves along the rails: decided impractical, see below (not blocking).

## Decisions from the research

- **Bed/rail alignment:** the bed and rail meshes use world-axis UVs (`AddTop`, `p.x/tile, p.z/tile`), and track headings are arbitrary. A groove texture would only line up on axis-aligned tracks. Decision: the bed texture has no directional features (worn concrete/asphalt panel with fine grain, slight tone patches, no stripes), and the rail texture is an isotropic brushed-steel look. The rails themselves are real 6 cm strips, so the rail line stays visible without a groove. Re-aligning UVs along the track would mean changing `SurfaceGenerator`/`MeshBuilder` and the map-affecting pipeline; out of scope.
- **Material reference:** serialized fields on `TramNetworkAsset`, set by the importer via `SerializedObject` next to `network`, because the importer already sets that reference this way, the assets are then part of the build through the city prefab (no `Resources`, no `Shader.Find`), and `TramSpawner` already looks the asset up. `Shader.Find` is kept only as a fallback for a prefab imported before this session (logged once). Existing prefab: needs a re-import (lead chore) to fill the fields.
- **Visual construction:** one procedural mesh per module (merged boxes with per-face UVs, three submeshes: body, roof, dark parts) instead of primitives, so the UV mapping is explicit and draw calls stay at 1 renderer per module. Layout of the boxes is a pure function in the `DeliveryBot.Trams` asmdef so it is EditMode testable; `TramAgent` only turns it into a mesh.

## Drive-by observations

- `BuildTextures` default branch silently means Roof for any unknown kind; the new kinds get explicit cases (and a test guards the catalog list).
- The tram is a head/mid/tail agnostic design: all modules look alike except module 0 (nose) and 4 (tail); that is by design for the plan.
