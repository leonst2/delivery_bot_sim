# Plan — 99-realistic-physics

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option A from the brainstorm (issue #99). The wheel spheres get a `Rubber` physics material, and the robot gets an optional sim-only
payload mass on `base_link` (setup-window field, default 0 kg, range 0-10 kg, applied idempotently by Configure). The city ground gets
generated concrete-slab (sidewalks) and asphalt (street) textures, URP Lit materials, matching physics materials and a white crosswalk
paint material, applied to `Assets/City/City.prefab` by a new editor tool under Tools > City. The colliders stay flat, so map export,
LiDAR and odometry are unaffected. `DeliveryBot.prefab` changes only through a re-run of Configure.

Friction design (effective tyre-ground values; PhysX uses the highest-priority combine mode of the pair, Average < Minimum < Multiply <
Maximum):

- `Rubber` is 1.0 / 1.0 with combine Multiply, so each ground material's values equal the tyre-ground pair values.
- `Floor.physicMaterial` (DriveTest floor) becomes 0.8 / 0.75, so the DriveTest effective friction stays 0.8 / 0.75 as today and the
  #80/#81 measurements stay comparable.
- Asphalt street 0.75 / 0.7 (dry asphalt); concrete-slab sidewalk 0.7 / 0.65 (smooth slabs, lower end of the rubber-concrete range).
  Amendment (2026-12-13): the first design (paving bricks, cobblestone; T6-T8) was rejected after the user saw the generated look. It is
  replaced by concrete slabs and asphalt in T11-T13; T9 and T10 are rewritten accordingly.
- Multiply also changes tyre contact with colliders that use Unity's default material (houses, cars, walls at 0.6 / 0.6): the result is
  0.6 / 0.6, the same as the old Average of 0.6 and 0.6. Nothing else changes.

## Tasks

### T1: Add payload mass maths to the Drive asmdef

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Drive/PayloadMass.cs`

A pure helper in `DeliveryBot.Drive` that combines the URDF `base_link` mass, centre of mass and diagonal inertia with a uniform box
payload placed in the cargo bay. It returns the combined mass, centre of mass and inertia (parallel-axis theorem, in the link frame, ROS
FLU converted to Unity RUF by the caller). The base mass is passed in as a known value because `UrdfInertial` does not store it, so
repeated Configure runs always start from the URDF numbers and never accumulate. A payload of 0 kg returns the input unchanged.
Tests are in T2.

The cargo bay box (centre and size) is taken from the URDF body geometry (collision box 0.66 x 0.54 x 0.346 m centred at
(0.245, 0, 0.348) m is the reference); the implementer records the chosen payload box in a comment.

### T2: Test the payload mass maths

- **Status**: done
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Drive/PayloadMassTests.cs`

EditMode tests in the existing `DeliveryBot.Drive.Tests` asmdef: 0 kg is the identity, mass adds up, the COM shifts to the
mass-weighted mean, the inertia grows by the box inertia plus the parallel-axis term, a payload at the base COM leaves the COM unchanged,
and the result is independent of earlier calls (idempotent from the same base).

### T3: Assign the Rubber material to the wheels and retune Floor

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs`, `Assets/DeliveryBot/Materials/Rubber.physicMaterial`, `Assets/DeliveryBot/Materials/Floor.physicMaterial`

Add `Rubber.physicMaterial` (static 1.0, dynamic 1.0, bounciness 0, combine Multiply) and change `Floor.physicMaterial` to 0.8 / 0.75 so
the DriveTest floor keeps its effective friction. `ConfigureWheelColliders` assigns `Rubber` to every wheel sphere, including wheels
that are already spheres (the current loop skips them, so a branch for existing spheres is needed), and creates the material only if it
is missing, like the existing `GetPhysicsMaterial` helper. Add a comment with the effective friction numbers.

The rationale for one task: the Rubber assignment and the Floor retune have to land together, or DriveTest friction changes in between.

### T4: Add the payload field to the setup window

- **Status**: done
- **Category**: implementation
- **Depends on**: T1, T3
- **Files**: `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs`

Add a payload field (kg, default 0, clamped 0-10) to the robot section of the window. `ConfigureRobot` applies T1's result to `base_link`
from the known URDF base values: it writes mass, COM and inertia to the `ArticulationBody` **and** to the `UrdfInertial` component's
stored `centerOfMass`, `inertiaTensor` and `inertiaTensorRotation`, because `UrdfInertial.Start` re-applies those fields at Play and
would otherwise undo the change. The result must be idempotent: running Configure twice with the same payload gives the same numbers, and
the default 0 kg leaves the robot's physics as before (only the rubber material differs). Log the total robot mass (sum of all
articulation bodies, expected about 29.5 kg at 0 kg) at the end of Configure. It depends on T3 only because both edit the same file.

### T5: Re-run Configure so the prefab and DriveTest get the rubber wheels

- **Status**: pending
- **Category**: chore
- **Depends on**: T4
- **Files**: `Assets/DeliveryBot/Scenes/DriveTest.unity`

Run the setup window's "Configure selected robot" on the DriveTest robot with the payload at 0 kg. This saves the DriveTest scene. The
window also re-saves `DeliveryBot.prefab`, which is protected and so not listed here: it is written by the setup window as CLAUDE.md
requires, and its diff is committed with this task. Check the prefab diff: the only intended change is the wheel sphere material
reference (plus the unchanged-at-0-kg payload fields); revert and re-do any leaked DriveTest scene overrides (for example
`drawDebugRays`). CitySim picks the change up through its prefab instance.

### T6: Add the surface texture maths asmdef

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/CitySurfaces/DeliveryBot.CitySurfaces.asmdef`, `Assets/DeliveryBot/Scripts/CitySurfaces/SurfacePatterns.cs`, `Assets/DeliveryBot/Scripts/CitySurfaces/SurfaceTiling.cs`
- **Creates directory**: true

A new asmdef `DeliveryBot.CitySurfaces` (no Unity-editor dependency) with pure maths. `SurfacePatterns` generates deterministic, seamlessly
tileable pixel data for paving bricks (running-bond rows, mortar joints, per-brick tint variation) and cobblestone (irregular setts,
joints, per-stone tint variation) as a height field, from which albedo colours and a normal map are derived. Same seed gives the same
bytes; no `System.Random` without a fixed seed. `SurfaceTiling` computes the tiling factor per surface size so the pattern scale is
realistic (brick about 0.2 x 0.1 m, sett about 0.1 m): the Plane's UVs span 100 m, a block top spans 44.75 m. Tests are in T7.

### T7: Test the surface maths

- **Status**: done
- **Category**: test
- **Depends on**: T6
- **Files**: `Assets/DeliveryBot/Tests/Editor/CitySurfaces/DeliveryBot.CitySurfaces.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfacePatternsTests.cs`, `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfaceTilingTests.cs`
- **Creates directory**: true

EditMode tests with their own test asmdef: same seed gives identical output, different seeds differ, the left/right and top/bottom edges
tile seamlessly (wrap-around neighbours are continuous), normals are unit length and point up on average, joints are darker than stone
faces, and the tiling factors for 100 m and 44.75 m match the intended world pattern size.

### T8: Add the City surface builder tool

- **Status**: done
- **Category**: implementation
- **Depends on**: T6
- **Files**: `Assets/DeliveryBot/Editor/CitySurfaceBuilder.cs`

Editor tool at **Tools > City > Build Surfaces** (tests included by T7 for the maths; the tool itself is Editor glue). It creates
`Assets/City/Surfaces/` if missing and generates, with T6: `PavingBricks_Albedo.png` and `PavingBricks_Normal.png`,
`Cobblestone_Albedo.png` and `Cobblestone_Normal.png` (normal maps imported as `TextureImporterType.NormalMap`, sRGB off for them, wrap
repeat); URP Lit materials `PavingBricks.mat`, `Cobblestone.mat` (`_BaseMap`, `_BumpMap` with `_NORMALMAP`, tiling per surface from
`SurfaceTiling`) and a white `CrosswalkPaint.mat`; physics materials `PavingBricks.physicMaterial` (0.75 / 0.7) and
`Cobblestone.physicMaterial` (0.65 / 0.6), bounciness 0. Then it opens `Assets/City/City.prefab` for editing and assigns: street `Plane`
(renderer + MeshCollider) = cobblestone; `Block_0..3` (renderer + BoxCollider) = paving bricks; `Crosswalk`, `Crosswalk (1..3)` renderers
= white paint. Because each block cube stretches the 0.05 m curb faces, use a per-renderer tiling that looks acceptable (curbs may be
plain brick colour). The tool is idempotent (running twice gives identical files and no prefab diff), finds objects by name, and logs a
clear error for any missing object. It never touches houses, cars or traffic lights, and never changes colliders' shape or layers.

### T11: Replace the brick/cobblestone generators with concrete slabs and asphalt

- **Status**: pending
- **Category**: implementation
- **Depends on**: T6
- **Files**: `Assets/DeliveryBot/Scripts/CitySurfaces/SurfacePatterns.cs`, `Assets/DeliveryBot/Scripts/CitySurfaces/SurfaceTiling.cs`

Amendment (2026-12-13). In the existing `DeliveryBot.CitySurfaces` asmdef, add `GenerateConcreteSlabs`, `GenerateAsphalt` and the new tiling
constants alongside the old brick and cobblestone code, which stays until T14, so every commit compiles and the Editor can reload. Same `SurfaceTexture` API (height field, albedo, normal map), deterministic from a
fixed seed, seamlessly tileable, albedo alpha 255.

- Concrete slabs: one tile covers 3 m (2 x 2 slabs of 1.5 m), about 1 cm thin dark joints (a clear height and albedo drop), light-grey slab
  faces with a subtle per-slab tone variation, fine concrete grain, and a low normal strength so the slabs look flat. 1024 px per tile.
- Asphalt: one continuous dark-grey surface with fine aggregate grain and subtle low-frequency tone and height unevenness. No joints, no
  stones, no edges; the height range stays small. Seamless on both height and albedo. Tile of 3 m, 512 or 1024 px.
- `SurfaceTiling` gets the world tile sizes for both (slab 3 m, asphalt 3 m; the implementer may refine) and the factors for the 100 m
  Plane and the 44.75 m block top; the brick and sett sizes stay until T14.

### T12: Update the surface maths tests for concrete slabs and asphalt

- **Status**: pending
- **Category**: test
- **Depends on**: T11
- **Files**: `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfacePatternsTests.cs`, `Assets/DeliveryBot/Tests/Editor/CitySurfaces/SurfaceTilingTests.cs`

Amendment (2026-12-13). Replace the brick and cobblestone cases in the existing test asmdef (unchanged) with: same seed gives identical
output and different seeds differ (both generators); seamless wrap-around on Height and on Albedo for asphalt (and for the slabs); normals
unit length and pointing up on average; alpha 255 everywhere; slab joints darker than slab faces; asphalt has no joints (small height
range and no low-height network, for example no connected line of pixels far below the mean); and the tiling factors for the new tile
sizes on 100 m and 44.75 m.

### T13: Update the surface builder for concrete slabs and asphalt

- **Status**: pending
- **Category**: implementation
- **Depends on**: T11
- **Files**: `Assets/DeliveryBot/Editor/CitySurfaceBuilder.cs`

Amendment (2026-12-13). In Tools > City > Build Surfaces, generate `ConcreteSlabs_Albedo.png`, `ConcreteSlabs_Normal.png`,
`Asphalt_Albedo.png` and `Asphalt_Normal.png` (same import settings as before), the materials `ConcreteSlabs.mat` and `Asphalt.mat`, the
unchanged `CrosswalkPaint.mat`, and the physics materials `ConcreteSlabs.physicMaterial` (0.7 / 0.65) and `Asphalt.physicMaterial`
(0.75 / 0.7), bounciness 0. Assignment: street `Plane` = asphalt, `Block_0..3` = concrete slabs, crosswalks = white paint, with tiling
from `SurfaceTiling`. Before building, delete the obsolete `PavingBricks_*` and `Cobblestone_*` assets if present (through
`AssetDatabase.DeleteAsset`), so `City.prefab` keeps no references to stale assets. The tool stays idempotent, finds objects by name, logs
a clear error for a missing object, and never touches houses, cars, traffic lights or collider shapes and layers.

### T14: Remove the obsolete brick and cobblestone generators

- **Status**: pending
- **Category**: refactor
- **Depends on**: T12, T13
- **Files**: `Assets/DeliveryBot/Scripts/CitySurfaces/SurfacePatterns.cs`, `Assets/DeliveryBot/Scripts/CitySurfaces/SurfaceTiling.cs`

Amendment (2026-12-13). Once the tests (T12) and the builder (T13) use only the new API, delete the paving-brick and cobblestone generators
and the brick and sett tiling constants. Nothing may reference them any more (check with a search). The project must still compile and the
CitySurfaces EditMode tests must pass. It runs before T9 so the committed assets come from the final code.

### T9: Run the surface tool and commit the generated assets

- **Status**: pending
- **Category**: chore
- **Depends on**: T13, T14
- **Files**: `Assets/City/City.prefab`, `Assets/City/Surfaces/ConcreteSlabs_Albedo.png`, `Assets/City/Surfaces/ConcreteSlabs_Normal.png`, `Assets/City/Surfaces/Asphalt_Albedo.png`, `Assets/City/Surfaces/Asphalt_Normal.png`, `Assets/City/Surfaces/ConcreteSlabs.mat`, `Assets/City/Surfaces/Asphalt.mat`, `Assets/City/Surfaces/CrosswalkPaint.mat`, `Assets/City/Surfaces/ConcreteSlabs.physicMaterial`, `Assets/City/Surfaces/Asphalt.physicMaterial`
- **Creates directory**: true

Amendment (2026-12-13). The working tree holds an uncommitted earlier run of the first design (modified `City.prefab`, untracked
`Assets/City/Surfaces/` with `PavingBricks_*` and `Cobblestone_*`). Those generated assets were never committed, so this task simply
regenerates: run Tools > City > Build Surfaces (it deletes the obsolete assets and overwrites the prefab references), save, and commit the
PNGs, materials and the changed `City.prefab`. Check the final `City.prefab` diff against HEAD: only material references (`m_Materials`,
`m_Material`) on the named objects, and no mention of `PavingBricks` or `Cobblestone` GUIDs. Run the tool a second time to confirm no
further diff. Run the Locations tests (`SimLocationsTests` loads `City.prefab`) and the map-export test; both must still pass. Keep the
PNGs at 512 or 1024 px to limit repo growth.

### T10: Document the physics and surface changes

- **Status**: pending
- **Category**: docs
- **Depends on**: T5, T9
- **Files**: `README.md`, `CLAUDE.md`, `Assets/City/LICENSES.md`

- `README.md`: the wheel material (rubber), the payload field (default 0 kg, range 0-10 kg, sim-only, Configure applies it), the surface
  tool (concrete slabs on the sidewalks, asphalt on the street, white crosswalk paint) and the folder `Assets/City/Surfaces`, and the
  effective friction table (DriveTest 0.8 / 0.75, asphalt 0.75 / 0.7, concrete slabs 0.7 / 0.65, default-material colliders 0.6 / 0.6).
- `CLAUDE.md`: a short addition to the drive dynamics gotcha (tyres are `Rubber` Multiply 1.0, so the ground material's friction is the
  effective value; Floor was retuned to keep 0.8 / 0.75; Session 80's 0.9 assumption was off), a gotcha for the payload (`UrdfInertial`
  re-applies COM and inertia at Play, so Configure writes both; the URDF mass is not stored) and one line for Tools > City > Build
  Surfaces.
- `Assets/City/LICENSES.md`: state that the concrete-slab and asphalt textures and materials are generated in-project by the surface tool (still no
  third-party assets), and fix the inaccurate "materials created by the team" line.

## Execution batches

| Batch | Tasks          | Strategy   | Notes                                                                                      |
| ----- | -------------- | ---------- | ------------------------------------------------------------------------------------------ |
| B1    | T1, T3, T6     | parallel   | Done. Payload maths, rubber/Floor + window, surface maths asmdef                           |
| B2    | T2, T4, T7, T8 | parallel   | Done. Tests, window payload field, first surface tests and builder                         |
| B3    | T11            | sequential | Amendment: new generators added next to the old ones (everything still compiles)           |
| B4    | T12, T13       | parallel   | Disjoint files: surface tests, surface builder                                             |
| B5    | T14            | sequential | Remove the old generators once nothing references them (build stays green)                 |
| B6    | T5, T9         | sequential | Two Unity Editor chores (Configure, surface tool); both need the Editor, so one at a time  |
| B7    | T10            | sequential | Docs after the committed results exist                                                     |

Execution is Mode B, so parallel batches run one task after another; the file-disjointness is still kept. T11-T14 are declared before T9
in the file because a task may only depend on tasks declared earlier.

## Critical path

T6 → T11 → T13 → T14 → T9 → T10 (6 tasks); the other chain T1 → T4 → T5 → T10 is 4 tasks.

## Manual checks

- [ ] T5 – DriveTest – Play with the stack running, send +/-15 deg steering from standstill and in reverse – no servo stall at a lock, the same as #80.
- [ ] T5 – DriveTest – drive 1 m/s (slip_probe or odometry compare) – encoder error no worse than the #81 result (about -2.4 % was the old
  hull, #81 fixed it).
- [ ] T5 – DriveTest – command 1 m/s then stop – coasting distance about v²/6 (about 0.17 m).
- [ ] T4 – DriveTest – Configure with payload 0, then with 5 kg, then 0 again; Play – the Console log shows total mass about 29.5 kg at 0
  and about 34.5 kg at 5 kg; after returning to 0 it shows 29.5 kg again, and `base_link` COM does not jump at Play.
- [ ] T9 – CitySim – Scene and Game view: large light-grey concrete slabs (about 1.5 m, thin joints) on the sidewalk blocks, a uniform
  dark-grey asphalt street with no stones or joints, white crosswalks visible. Compare with the reference (a US city sidewalk of large
  light-grey slabs beside dark asphalt): no building-wall look, no visible tiling seams or repetition, no distortion on the 0.05 m curbs.
- [ ] T9 – CitySim – Play: the robot drives on street and sidewalk and the stereo/mono camera panels still look reasonable.
- [ ] T9 – CitySim – run Tools > City > Export Occupancy Map (or compare with the existing export) – the occupancy map is unchanged.
- [ ] T5 – CitySim – drive a grid step (0.5 m) on the street at 1 m/s, stop, and check the same coasting and no wheel slip at the brake ramp
  (3.0 m/s² is below the μ = 0.65 limit of about 6.4 m/s² on the slabs, and the μ = 0.6 default-material limit of about 5.9 m/s²).

## Out of scope

- Bumpy or displaced cobblestone colliders (rejected by the user: they affect map export, odometry and IMU).
- Changing the URDF masses (CAD values stay byte-identical with `delivery_bot_core`).
- Photo textures or a custom procedural shader (Options B, C).
- A runtime payload component or per-mission payload (Option D); a per-mission variation would be a follow-up.
- Wet or polished surface variants and other surfaces (grass); the tool is structured so presets can be added later.
- Lane markings on the asphalt (the reference photo shows them) and curb stones as separate geometry (curbs stay the 0.05 m block edge).
- Re-measuring the #80 drive tuning with the new friction beyond the manual checks; any retuning is a separate session.
- Houses, cars and traffic lights keep the default URP material.

## Rollback strategy

Revert the PR. Every change is in version-controlled assets and editor code: the surface assets live in their own folder, `City.prefab`
only gains material references, and `DeliveryBot.prefab` is re-created by re-running Configure after the revert. To roll back only the
friction change, set Rubber to the Unity default 0.6 / 0.6 Average and restore `Floor.physicMaterial` to 1.0 / 0.9, then re-run
Configure. Setting the payload to 0 kg and re-running Configure removes the payload.
