# Research — 99-realistic-physics

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: in-project generated brick/cobblestone textures and URP Lit materials, plus per-surface physics materials, applied to
`City.prefab` by an editor tool. A `Rubber` physics material on the wheel spheres and a sim-only payload mass on `base_link` (setup-window
field, default 0 kg, range 0–10 kg), both applied by `ConfigureRobot`.

## Code map

Robot setup (Assembly-CSharp-Editor, no asmdef):

- `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs:54-87` — window GUI (project, scene, robot sections; only field today: URDF path).
- `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs:314-374` — `ConfigureRobot`: removes the importer `Controller`, sets the layer,
  gives frame-only links 0.01 kg (`:327-334`, skips links with `UrdfInertial`), `ConfigureWheelColliders`, adds the components and mounts,
  then `SaveAsPrefabAssetAndConnect` to `DeliveryBot.prefab` and saves the scene.
- `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs:383-402` — `ConfigureWheelColliders`: replaces each wheel's MeshCollider with a
  `SphereCollider`; `sphere.sharedMaterial = mesh.sharedMaterial` (the importer's hull has no material → `null`). Idempotent only on the
  first run: once the MeshCollider is gone, the loop finds nothing, so a later Configure does **not** touch existing spheres.
- `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs:170-234` — DriveTest ground: `Floor` cube with `Ground.mat` and
  `Floor.physicMaterial` (`GetPhysicsMaterial`, created only if missing).
- `Assets/DeliveryBot/Scripts/Drive/WheelContact.cs` — pure helper in the `DeliveryBot.Drive` asmdef (sphere radius from the hull bounds);
  tested by `Tests/Editor/Drive/WheelContactTests.cs`. The pattern for testable setup logic: pure functions in an asmdef, called by the
  window.

Robot mass (URDF importer, `Library/PackageCache/com.unity.robotics.urdf-importer@4ed58f8d00fe/Runtime/UrdfComponents/UrdfInertial.cs`):

- `Create` (`:39-64`) sets `ArticulationBody.mass` from the URDF and stores the centre of mass and inertia in the component's fields
  (`centerOfMass`, `inertiaTensor`, `inertiaTensorRotation`, `useUrdfData = true`). **The mass itself is not stored** in `UrdfInertial`.
- `Start` → `UpdateLinkData` (`:68-92`) re-applies the stored `centerOfMass`/`inertiaTensor`/`inertiaTensorRotation` to the
  ArticulationBody at runtime. Anything written only to the ArticulationBody's COM/inertia at Configure is overwritten at Play; the mass
  is not.
- URDF masses (`Assets/URDF/delivery_bot/urdf/delivery_bot.urdf`): `base_link` 15.497 kg, COM (0.2364, 0.0095, 0.2697) m (ROS FLU),
  diagonal inertia (0.639, 0.825, 0.939); arms 2×0.896 + 2×0.377, steering 2×0.084, wheels 4×2.800. Sum of the inertial links
  29.411 kg; 14 frame-only links add 0.14 kg in Unity. Body collision box: 0.66 × 0.54 × 0.346 m centred at (0.245, 0, 0.348).

City ground (`Assets/City/City.prefab`, hand-built from primitives; no builder script exists):

- `Ground/…/Plane` — street: Unity Plane, scale (10, 1, 10) → 100 × 100 m at y = 0, `MeshCollider` with `Floor.physicMaterial`. UVs
  span 0–1 over the 100 m.
- `Block_0..3` — sidewalk/building blocks: cubes 44.75 × 0.05 × 44.75 m at y = 0.025 (the 0.05 m curbs), `BoxCollider` with
  `Floor.physicMaterial`. A cube's faces each map UV 0–1, so the top is 44.75 m per UV unit and the 0.05 m curb faces are stretched.
- `Crosswalk`, `Crosswalk (1..3)` — cubes 10.5 × 0.01 × 4 m at y = 0.005, renderer only (no collider).
- Every renderer in the prefab (houses, cars, traffic lights, blocks, street, crosswalks) uses URP's built-in default material
  (`Packages/com.unity.render-pipelines.universal/Runtime/Materials/Lit.mat`, guid `31321ba1…`). The crosswalks are therefore not white
  today; they show as the same grey as the street.
- `Assets/DeliveryBot/Scenes/CitySim.unity` has no material overrides on the City instance (no `m_Materials` modifications).
- `Assets/City/LICENSES.md` — "no third-party assets".

Physics settings:

- `ProjectSettings/DynamicsManager.asset` — `m_DefaultMaterial: {fileID: 0}` (Unity default 0.6/0.6, Average), PGS (`m_SolverType: 0`),
  patch friction (`m_FrictionType: 0`).
- `Assets/DeliveryBot/Materials/Floor.physicMaterial` — static 1.0, dynamic 0.9, bounciness 0, combine Average. Used by the DriveTest
  floor, the street and the four blocks.
- Effective tyre–ground friction today (PhysX uses the higher-priority combine mode of the pair, Average < Minimum < Multiply < Maximum):
  wheel default 0.6 with Floor 1.0/0.9, both Average → **0.8 static / 0.75 dynamic**. Session 80's research assumed 0.9
  (`.forge/sessions/80-drive-physics/research.md:58`).

## Contracts to respect

- `DeliveryBot.prefab` is protected: only `ConfigureRobot` writes it (`CLAUDE.md`, `.claude/settings.json`). Session 81 handled this with
  a "re-run Configure" task whose prefab diff is committed with that task but not listed in Files
  (`.forge/sessions/81-wheel-underread/plan.md:40-50`). Configure also leaks DriveTest scene overrides into the prefab (CLAUDE.md gotcha),
  so the prefab diff must be checked.
- The URDF must stay byte-identical with `delivery_bot_core` (`scripts/check_urdf_sync.sh`); the payload can't be expressed in it.
- `DeliveryBotDrive` measures the wheel radius from the wheel collider bounds (`DeliveryBotSetupWindow.cs:378-381`); the sphere's
  radius and centre must not change.
- Drive dynamics (#80): ramps 1.5 m/s² up / 3.0 m/s² down, steering wait ≤ 0.5 s, servo 5.9 N·m with the front wheels 4.45 cm outboard
  of the steering axes (CLAUDE.md). Friction changes the scrub torque on the steering at standstill and the traction limit μ·g.
- Map export (`Assets/DeliveryBot/Editor/MapExport/OccupancyMapRasterizer.cs:84-95`) reads only enabled, non-trigger colliders and their
  bounds/layers, not materials. Obstacle band 0.08–0.6 m.
- `Assets/DeliveryBot/Tests/Editor/Locations/SimLocationsTests.cs:13-21` loads `City.prefab` (waypoints and goals; not the ground).
- Setup logic that needs tests goes into an asmdef (test assemblies can't reference `Assembly-CSharp-Editor`).
- URP Lit material properties: `_BaseMap`, `_BaseColor`, `_BumpMap` + keyword `_NORMALMAP`, `_BumpScale`, `_Smoothness`; tiling via
  `_BaseMap` scale/offset. Normal maps need the importer's `TextureImporterType.NormalMap`.

## Tests at risk

- `Tests/Editor/Drive/*` — pure maths; unaffected unless the payload/friction helpers go into `DeliveryBot.Drive`.
- `Tests/Editor/OccupancyMapExportTests.cs` — builds its own colliders; unaffected.
- `Tests/Editor/Locations/SimLocationsTests.cs` — loads `City.prefab`; unaffected as long as the waypoint/goal objects stay.
- No test covers `ConfigureRobot` itself (it's in Assembly-CSharp-Editor).
- Play-mode drive behaviour (servo stall, odometry, coasting) is checked manually only; `slip_probe.py` (core odometry scripts) measures it.

## External constraints

- No new packages; textures must be generated in the project (city stays free of third-party assets).
- Literature values for the tyre–ground pair (rubber, dry): concrete paving bricks ≈ 0.7–0.8, granite setts/cobblestone ≈ 0.6–0.7
  (lower on polished stone, ≈ 0.4–0.5 wet). Traction limit at μ = 0.6 is about 5.9 m/s², still above the 3.0 m/s² brake ramp.

## Open questions

1. The DriveTest floor uses the same `Floor` material. Should it keep today's behaviour, or become one of the stone surfaces?
   **Answer (user, 2026-12-13):** keep its behaviour: its effective friction against the rubber tyres stays 0.8/0.75, so the #80/#81
   drive measurements stay comparable.
2. The crosswalks are default grey today. Should the surface tool also give them a white paint material, so they stay visible on the
   cobblestone? **Answer (user, 2026-12-13):** yes, white paint, applied by the same surface tool.

## Drive-by observations

- `LICENSES.md` says "Materials were created by the project team", but every city renderer uses URP's default `Lit.mat`.
- `ConfigureWheelColliders` silently skips wheels that are already spheres, so any later change to the sphere settings needs a branch
  for existing spheres.
- Session 80's traction estimate (μ 0.9) didn't account for the wheels' default material.

## Amendment (2026-12-13)

The brick/cobblestone design was replaced by concrete slabs (sidewalk) and asphalt (street) after the user rejected the generated look.
Literature for the new pair (rubber, dry): rubber-asphalt about 0.7-0.8 and rubber-concrete about 0.7-0.8, with smooth slabs toward the
lower end. The brick and cobblestone values above no longer apply.
