# Plan — 81-wheel-underread

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Replace each wheel's convex mesh hull with a sphere collider of the wheel radius in the setup window's
`ConfigureRobot`, then re-run Configure. The polygonal hull makes the wheels ride up as speed rises, so the
encoders under-read by up to 4 %. The sphere measured within ±0.1 % at 0.3–1.5 m/s (research.md).

## Tasks

### T1: Add a pure helper that derives a wheel sphere from the cylinder collider

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Drive/WheelContact.cs`, `Assets/DeliveryBot/Tests/Editor/Drive/WheelContactTests.cs`

From a mesh's local bounds (centre, extents) and the collider object's lossy scale, compute the sphere's local
centre and local radius. The world radius is the largest scaled extent, which is the rim, because the cylinder
axis has the smallest one. Keeping this in `DeliveryBot.Drive` makes it testable (the setup window lives in
`Assembly-CSharp-Editor`).

Tests included: the robot's case (scale (0.17, 0.03, 0.17), a unit cylinder → world radius 0.085), non-uniform
axes, and an offset centre.

### T2: Give the wheel links sphere colliders in ConfigureRobot

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs`

For the four wheel links (the same joint names the drive uses), replace each convex `MeshCollider` under the link
with a `SphereCollider` on the same object, sized with T1, and keep the material. Remove the mesh collider rather
than disabling it, because `DeliveryBotDrive.MeasureGeometry` reads collider bounds. Make it idempotent: a wheel
that already has a sphere is left alone. Add a comment with the research numbers.

### T3: Re-run Configure so the prefab and DriveTest get the sphere wheels

- **Status**: pending
- **Category**: chore
- **Depends on**: T2
- **Files**: `Assets/DeliveryBot/Scenes/DriveTest.unity`

Run the setup window's "Configure selected robot" on the DriveTest robot, which saves the DriveTest scene. The
window also re-saves `DeliveryBot.prefab`, which is protected and so not listed here: it's written by the setup
window as CLAUDE.md requires, and committed with this task. CitySim picks up the change through its prefab
instance.

### T4: Document the sphere wheel contact

- **Status**: pending
- **Category**: docs
- **Depends on**: T3
- **Files**: `README.md`, `CLAUDE.md`

- `README.md`: the wheel contact in the robot section.
- `CLAUDE.md`: a gotcha line saying that the setup window replaces the importer's wheel mesh hulls with spheres
  (why, and that hand edits are overwritten), and that `slip_probe.py` checks it.

## Execution batches

| Batch | Tasks | Strategy   | Notes                                   |
| ----- | ----- | ---------- | --------------------------------------- |
| B1    | T1    | sequential | Pure helper and tests                   |
| B2    | T2    | sequential | Setup window                            |
| B3    | T3    | sequential | Editor action, Unity driven by the main session only |
| B4    | T4    | sequential | Docs                                    |

## Critical path

T1 → T2 → T3 → T4 (4 tasks)

## Manual checks

- [ ] T3 – CitySim street + container – `slip_probe.py` – every profile within 1 % of ground truth
- [ ] T3 – CitySim street – constant-speed probe – r_eff within ±0.5 % at 0.3–1.5 m/s with the prefab's colliders (no runtime variant)
- [ ] T3 – CitySim street – #80 three-point turn probe – steering joints still reach their targets
- [ ] T3 – CitySim – drive onto and along a 0.05 m curb – stays drivable, no snagging on the side
- [ ] T3 – DriveTest – keyboard drive – feels unchanged

## Out of scope

- Physics settings (solver, friction type): ruled out by the measurement.
- The front wheel drive: rear-only drive made no difference.
- Encoder semantics with suspension: locked suspension made no difference.

## Rollback strategy

Revert the PR and re-run Configure, which restores the importer's mesh hulls only after a fresh import ("Import
URDF and configure robot"). Alternatively, revert the prefab file together with the setup-window change.
