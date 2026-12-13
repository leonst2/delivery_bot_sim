# Brainstorm — 99-realistic-physics

> Divergent options. No commitments. No code.

## Topic

Make the sim's contact physics and ground more realistic (#99): rubber tyres, a realistic total weight and stone ground surfaces
(sidewalks: paving bricks, street: cobblestone). The scope decisions were taken with the user before the issue was written:

- **Weight:** keep the URDF/CAD masses (about 29.4 kg, byte-identical with `delivery_bot_core`) and add a sim-only payload mass on
  `base_link`.
- **Ground:** looks + friction only. The colliders stay flat (map export, LiDAR and odometry unaffected).
- **Surfaces:** brick sidewalks, cobblestone street, crosswalk stripes on top.

The options below therefore cover *how* to build it, not *what*.

## Context

- Issue: [#99](https://github.com/leonst2/delivery_bot_sim/issues/99).
- Wheel contact: `SphereCollider` per wheel from `ConfigureWheelColliders` (`Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs`, #81).
  It copies the importer's empty material, so the tyres use Unity's default material (0.6/0.6, Average).
- Ground: `Assets/City/City.prefab`. The street `Plane` (MeshCollider) and the sidewalk `Block_0..3` (BoxCollider) all use
  `Floor.physicMaterial` (1.0/0.9, Average) and one plain render material. The `DriveTest` floor uses the same `Floor`.
  The effective tyre–ground friction is therefore about 0.8 static / 0.75 dynamic today.
- The city uses no third-party assets (`Assets/City/LICENSES.md`).
- The drive dynamics (#80: ramps, steering wait, servo stall margins) and the wheel odometry (#81) were tuned at today's friction.

## Options

### Option A: Generated assets, applied by editor tools

**Approach.** An editor step generates the brick and cobblestone textures (albedo + normal map, tileable, deterministic) as PNG assets and
builds URP Lit materials from them. `City.prefab`'s street and sidewalk renderers and colliders get these materials, plus one physics
material per surface (rubber-on-stone friction). `ConfigureRobot` assigns a new `Rubber` physics material to the wheel spheres and adds
the payload mass to `base_link` (setup-window field). Unity's friction combine is chosen so that the ground material alone decides the
tyre–ground value.

**Requires.** New editor code (texture generator, surface applier), a few material assets, a setup-window extension, EditMode tests.
No new packages, no third-party assets.

**Costs.** Moderate: procedural textures take some tuning to look convincing. Regenerating is cheap and repeatable. PNGs add a few MB.

**Enables.** Other surfaces (asphalt, grass) are just new presets. Friction values stay in reviewable assets.

**Indicator.** ✅

---

### Option B: Procedural surface shader

**Approach.** A custom URP shader (Shader Graph or HLSL) draws bricks and setts from world-space coordinates, with no texture
assets. The physics materials, the rubber material and the payload are the same as in A.

**Requires.** A custom shader and its URP compatibility upkeep, plus the same physics/setup changes as A.

**Costs.** Higher risk: custom URP shaders break more easily across Unity/URP upgrades and are harder to review. It costs some GPU in
the stereo/mono camera renders.

**Enables.** No tiling seams, any scale, no texture memory.

**Indicator.** ⚠️

---

### Option C: Imported CC0 photo textures

**Approach.** Import photo-scanned brick and cobblestone texture sets (CC0, e.g. ambientCG or Poly Haven), add them to the license table
and use them in URP Lit materials. The physics side is the same as in A.

**Requires.** Third-party assets (license row, source tracking) and a download step outside the repo tooling.

**Costs.** Looks best, but adds tens of MB to git, and the city's "no third-party assets" status ends.

**Enables.** Photorealistic images for the stereo matching.

**Indicator.** ⚠️

---

### Option D (payload variant): runtime payload component instead of a setup-window field

**Approach.** Instead of baking the payload into the prefab at Configure, a small runtime component on the robot sets `base_link`'s
mass (and centre of mass) from a serialized payload value in `Awake`. A mission could later vary it.

**Requires.** A new runtime script plus wiring in `ConfigureRobot` (so it doesn't fight the prefab).

**Costs.** Small. It adds a second place where the mass is decided, besides the URDF.

**Enables.** Per-mission or per-scenario loads without a re-Configure.

**Indicator.** ⚠️ (combinable with A–C; the static setup field is simpler)

## Considered and rejected

- **Bumpy cobblestone colliders:** rejected by the user (they would affect the map export, odometry and IMU).
- **Changing the URDF masses:** rejected by the user (the CAD masses are realistic; changing them means a core repo change).
- **Terrain system for the ground:** it needs a heightmap and terrain layers. It's overkill for flat blocks and would change the map export path.

## Recommendation

Option A with the payload as a setup-window field. It keeps the city free of third-party assets, needs no custom shader, and keeps every
value (friction, payload) in reviewable assets or setup code that Configure re-applies, which matches how the robot prefab is already
owned by the setup window.

## Open questions

- Payload default: a realistic loaded parcel is about 5 kg (range 0–10 kg). Is 5 kg the right default, or should the default be empty (0 kg)?

## Decision

Chosen: Option A (generated assets, applied by editor tools; payload as a setup-window field) — 2026-12-13 — payload default
0 kg (empty robot, total 29.4 kg); range 0–10 kg.
