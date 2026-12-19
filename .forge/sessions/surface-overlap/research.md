# Research — surface-overlap

## Chosen direction

Option A: clip lower surface pieces against outranking pieces in the generator.

## Code map

- `Assets/DeliveryBot/Scripts/CityImport/SurfaceGenerator.cs` — `Builder.Run` builds ground, areas, footway lines, streets, strips, crosswalks, then `CutByBuildings`. `CutSet.CutMesh` already cuts a mesh by triangles.
- `Assets/DeliveryBot/Scripts/CityImport/ZoneRasterizer.cs` — fills from `SurfacePiece.Polygon` (outline before cuts), highest TopHeight wins. Not affected by mesh cuts.
- `Assets/DeliveryBot/Editor/OsmCityImporter.cs` — `BuildGroups` turns piece meshes into per-chunk, per-material meshes and colliders.
- `Assets/DeliveryBot/Tests/Editor/CityImport/SurfaceGeneratorTests.cs` — generator tests.

## Evidence

Overlap census over the committed Augsburg snapshot (642 pieces, ground and water excluded, overlaps > 1 mm2 summed per kind/material pair):

- Equal height, different material: street Sett vs street Asphalt 79.8 m2, street Asphalt vs ConcreteSlabs 57.9 m2, footway line ConcreteSlabs vs Asphalt 68.8 m2, traffic island vs footway line 38.7 m2. These are exact depth ties: z-fighting at any distance.
- Lower under higher (hidden): footway lines (Sett 1905, Ground 1156, Asphalt 762, Concrete 439 m2) over meadow, footway lines over streets (Asphalt 417, Concrete 327 m2), crosswalks over streets (578 m2), strips over streets, islands over streets.
- 1 to 4 mm steps are marginal in depth precision, so the lower piece can bleed through at range.

## Contracts to respect

- Heights, `SurfacePiece.Polygon`, `Bounds`, `HasCollider` unchanged (zone raster, occupancy map).
- Deterministic: rank is (TopHeight, build order).

## Tests at risk

- `SurfaceGeneratorTests`, `ImportDeterminismTests`, census tests that read piece meshes: may see smaller meshes.

## External constraints

Importer idempotency: a second import must give no git diff.

## Open questions

none

## Drive-by observations

- Footway lines are drawn over streets at their buffered width, so a footway that runs on a street edge stays visible on top by design (higher walkable level).
