# Research — 81-wheel-underread

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A (round wheel contact). Of all the variants, only this one removes the error, so the setup window will
give each wheel link a sphere collider of the wheel radius in place of the importer's convex mesh hull.

## Code map

- `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs:310-368` — `ConfigureRobot`:
  - sets the Robot layer, frame-link masses, the drive and the sensor mounts
  - then `SaveAsPrefabAssetAndConnect` to `DeliveryBot.prefab` and saves the open scene
  - Entry points: the "Import URDF and configure robot" button (`ImportAndConfigure`, line 234) and "Configure
    selected robot (already imported)" (line 75).
  - It doesn't touch colliders today.
- **Wheel links:** `front_left_wheel`, `front_right_wheel`, `rear_left_wheel`, `rear_right_wheel` (ArticulationBody,
  continuous joints). Each holds the importer's collision child `Cylinder`:
  - a convex `MeshCollider` with no physics material
  - `lossyScale` (0.17, 0.03, 0.17), so the cylinder axis is local Y
  - 1864 render vertices, every rim vertex at 0.085 m
- `Assets/DeliveryBot/Scripts/DeliveryBotDrive.cs:180-190` — `MeasureGeometry` takes `wheelRadius` from
  `bounds.extents.y` of the rear-left wheel's colliders. A sphere of the same radius gives the same value. Disabled
  colliders have empty bounds, so the mesh collider must be removed, not disabled.
- `Assets/DeliveryBot/Scripts/Drive/` (asmdef `DeliveryBot.Drive`, pure, EditMode-tested in
  `Tests/Editor/Drive/`) — the place for a pure helper that derives the sphere from the cylinder bounds and scale.
- `ProjectSettings/DynamicsManager.asset` — PGS, patch friction, contact offset 0.01. Unchanged by this session.

## Measurement (2026-12-06, CitySim street at ROS (−12, 0), drive from #80, probe not committed)

Constant-speed straight legs, forward then reverse. Windows run from 1.5 s plus the ramp time after each leg starts.

- **r_eff:** wheel-centre path / (Δ`jointPosition` · 0.085) − 1.
- **Encoder:** rear encoder distance vs the `base_link` path.

| Variant | 0.3 m/s | 0.6 m/s | 1.0 m/s | 1.5 m/s | Wheel centre above 0.085 m |
| --- | --- | --- | --- | --- | --- |
| Baseline (mesh hull) | r_eff +0.2 %, encoder −0.2 % | +1.1 % / −1.1 % | +2.4 % / −2.3 % | +2…4 % / −1.9…−3.8 % | +0.2 / +1.0 / +2.0 / +3.3 mm |
| Rear-only drive (front force 0) | +0.1…0.3 % | +1.0 % | +2.3 % | −1.4…+4.4 % | same as baseline |
| Suspension locked | +0.2 % | +1.1 % | +2.4 % | +3.8 % | same as baseline |
| Solver 48/24 iterations | +0.2 % | +1.1 % | +2.0…2.4 % | +2.5…4.5 % | same as baseline |
| **Sphere collider r = 0.085 m** | **−0.03…+0.04 %** | **−0.1…+0.1 %** | **−0.03 %** | **−0.02…−0.07 %** | **0.0 mm** |

- The rear encoder error equals −r_eff, and the wheel centre's ride height explains it (2.0 mm / 85 mm = 2.4 %).
  The wheels ride up on the hull's facets as speed rises.
- With the sphere, the front wheels stay within ±0.6 % too, and speed tracking improves (0.998 m/s at
  1.0 commanded, against 1.013).
- **H1 (contact geometry) is confirmed.** H2 (solver), H3 (front pull) and H4 (suspension) are ruled out. For H5
  (the probe), the in-Unity measurement agrees with `slip_probe.py`'s −1.8 % at 1 m/s, so the probe is fine.

## Contracts to respect

- Configure is idempotent: re-running it must not add a second sphere or fail when the mesh collider is already
  gone.
- Never hand-edit `DeliveryBot.prefab`. Re-run Configure ("Configure selected robot" on the DriveTest robot),
  which re-saves the prefab and the DriveTest scene. CitySim gets the change through its prefab instance.
- Robot layer: new colliders must be on it (`ConfigureRobot` already sets the layer for every transform before
  later steps; the sphere sits on the existing `Cylinder` object, so it inherits the layer).

## Tests at risk

- The EditMode suite (134) doesn't cover the setup window. A new pure helper gets tests.
- Play-level checks: `slip_probe.py`, the #80 three-point turn, and curb drivability (0.05 m curbs; the sphere
  touches a curb edge like the cylinder in the wheel plane, but reaches 5.5 cm further sideways).

## External constraints

- Sphere side extent: radius 0.085 m against the tyre's half width of about 0.03 m. The Robot layer doesn't
  self-collide, so the body and arms aren't affected. Walls and curbs are touched slightly earlier sideways.
- `wheelRadius` measured at Play stays 0.085 m.

## Open questions

- None. The decision rule is met by the sphere variant.

## Drive-by observations

- A domain reload during Play still breaks `ImuPublisher` (NullReferenceException). Pre-existing, also noted in
  #80.
