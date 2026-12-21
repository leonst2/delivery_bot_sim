# Brainstorm — tram-textures

> Divergent options. No commitments. No code.

## Topic

Give the simulated trams, the tram track bed and the rails the same textured look as the rest of the city: procedurally
generated albedo and normal maps, built by Tools > City > Build Surfaces.

## Context

User request (2026-12-21), after a satisfied live check of the trams session (`forge/trams`).

**The city's style:** procedurally generated albedo and normal textures from `SurfacePatterns` (seeded), written by
`CitySurfaceBuilder` into `Assets/City/Surfaces/`. That covers asphalt, slabs, sett, grass, ground, water, facades and roofs.

**The tram today:**
- `TramAgent.BuildVisual` builds primitive boxes with one flat material. The material is created at runtime with
  `Shader.Find`, which may break in a stripped standalone build (trams review).
- `TramBed` and `Rail` are flat-colour catalog entries (`SurfaceTextureKind.None`).

## Options

### Option A: Generated tram textures in the surface pipeline + project material assets

**Approach.**
- **Body texture:** a new `SurfacePatterns` generator draws a generic tram body texture (albedo plus normal):
  - window band with frames
  - door panels with seams
  - a livery stripe
  - a lower skirt
  - roof panels
- **Track textures:** a track-bed texture (asphalt or sett with grooves along the rails) and a steel rail texture.
- **Assets:** Build Surfaces writes them as materials (`TramBody`, `TramWindow`, `TramRoof`, `TramBed`, `Rail`).
- **Runtime lookup:** the city prefab's `TramNetworkAsset` gets serialized material references, set by the importer.
  The runtime takes them from there, with no `Shader.Find`.
- **Geometry:** `TramAgent` gets UVs mapped per face, and slightly richer primitives: nose taper, roof units,
  a pantograph frame on one module, bogie skirts, gangway bellows between modules.

**Requires.** Generator code and tests, catalog or builder changes, the material references in `TramNetworkAsset` and
the importer, the `TramAgent` visual, a re-run of Build Surfaces and a re-import.

**Costs.** Moderate. The textures are deterministic, so the diffs are stable. No map or physics changes: colliders stay one
box per module.

**Enables.** A consistent look, a standalone-build-safe material, and later per-route liveries.

**Indicator.** ✅

---

### Option B: Imported texture or model asset

**Approach.** Hand-made or downloaded tram textures or an FBX model.

**Requires.** External assets and their licences.

**Costs.** It breaks the generated, deterministic style. Licensing questions, and risk of copying a real vehicle design.

**Indicator.** ❌

---

### Option C: Materials only (colour and smoothness tuning, no textures)

**Approach.** Project material assets with tuned colours, plus separate window and roof colours on the existing boxes.

**Requires.** Little.

**Costs.** It doesn't match the textured city.

**Indicator.** ⚠️

## Considered and rejected

- **Custom shader:** the URP Lit materials are enough.
- **Per-module mesh generation with bevels:** the extra work doesn't pay at a sim camera distance.

## Recommendation

Option A. It matches the existing generated-texture style, and it fixes the runtime `Shader.Find` risk.

## Open questions

None blocking. The design stays generic (no real livery). The colours are picked to read well against the city palette.

## Decision

Chosen: Option A — 2026-12-21 — user: "plan the tram texturing" after the proposal in chat.
