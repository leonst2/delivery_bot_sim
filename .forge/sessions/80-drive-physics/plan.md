# Plan — 80-drive-physics

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Give `DeliveryBotDrive` a hub-motor-style speed ramp (acceleration and deceleration limits), and drive the front
wheels at speeds that match their measured steering angles. Stops then no longer slide, and the front motors no
longer overpower the steering servos while reversing (#80).

The pure logic lives in a new tested asmdef. No prefab change: the new fields take their defaults from code.

## Tasks

### T1: Add the DeliveryBot.Drive asmdef with a speed ramp and Ackermann geometry

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Drive/DeliveryBot.Drive.asmdef`, `Assets/DeliveryBot/Scripts/Drive/SpeedRamp.cs`, `Assets/DeliveryBot/Scripts/Drive/AckermannGeometry.cs`
- **Creates directory**: true

`SpeedRamp`:

- moves a current speed toward a target, by at most the acceleration limit when the magnitude grows and the
  deceleration limit when it shrinks or crosses zero
- dt-driven and deterministic
- a limit of 0 disables it

`AckermannGeometry`:

- the per-wheel steering angles from a bicycle angle (today's `FixedUpdate` math, unchanged results)
- the per-wheel speed ratios from **measured** front steering angles: one turn centre from the mean curvature of
  both wheels, and each front wheel rolling along its own heading

This keeps the logic testable outside `Assembly-CSharp`.

### T2: Test the speed ramp and the Ackermann geometry

- **Status**: done
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Drive/DeliveryBot.Drive.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/Drive/SpeedRampTests.cs`, `Assets/DeliveryBot/Tests/Editor/Drive/AckermannGeometryTests.cs`
- **Creates directory**: true

EditMode tests.

- Ramp: the acceleration and deceleration limits, the sign crossing, zero dt, disabled at 0.
- Geometry:
  - straight
  - left and right lock giving the angles the current drive produces
  - ratios from measured angles equal to the commanded ratios when the angles match
  - a front wheel at a wrong angle gets the speed of its own heading
  - limits respected

### T3: Use the ramp and the measured-angle wheel speeds in DeliveryBotDrive

- **Status**: done
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/DeliveryBotDrive.cs`

Add `maxAcceleration` (1.5 m/s²) and `maxDeceleration` (3.0 m/s²), both 0 = off, and expose `RampedSpeed`. Then:

- `FixedUpdate` ramps the commanded speed.
- It takes the front wheel ratios from the steering joints' actual positions.
- `ResetPose` zeros the ramp.
- `SetCommand` and the existing field defaults stay unchanged, so the keyboard and `/drive_cmd` both go through
  the ramp and the prefab needs no Configure re-run.

Run the Play-mode confirmation from research.md open question 1 before this task. If the stall survives with the
ramp in place, also add a `frontWheelForceLimit` field (default = `wheelForceLimit`) and pick its value from the
measurement. If it doesn't, leave that field out.

### T3b: Let the front hub motors roll with the steering rotation

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/Drive/AckermannGeometry.cs`, `Assets/DeliveryBot/Scripts/DeliveryBotDrive.cs`, `Assets/DeliveryBot/Tests/Editor/Drive/AckermannGeometryTests.cs`

Added after the Play-mode rerun of T3 (research.md, open question 2). The stall survives the ramp and the
measured-angle speeds. Its real cause is the 4.45 cm scrub offset: turning the steering rolls each tyre along its
heading by offset × steering rate. When steering right, the left tyre rolls forward and the right tyre rolls
backward. The velocity-controlled front motor brakes that rolling whenever it disagrees with the drive direction
(the left wheel when reversing, and both wheels at standstill), and so overpowers the 5.9 N·m servo.

Changes:

- `AckermannGeometry` gets a pure helper for the rolling speed that a steering rate gives a wheel with a given
  lateral contact offset.
- `DeliveryBotDrive` measures each front wheel's lateral offset from its steering joint at initialisation and
  adds the term, from the measured steering joint velocity, to the front wheel speed targets.
- Tests included: sign per side and zero rate.

The conditional `frontWheelForceLimit` from T3 is dropped, because a force cap can't remove a braking target
velocity.

### T4: Document the ramp and the measured-angle wheel speeds

- **Status**: pending
- **Category**: docs
- **Depends on**: T3b
- **Files**: `README.md`, `CLAUDE.md`

- `README.md`: add the ramp limits to the drive table (the hub motor row).
- `CLAUDE.md`: a gotcha line saying that the drive ramps the speed and that the front wheel speeds follow the
  measured steering, so stops take a little longer than the command.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                                        |
| ----- | ------ | ---------- | ------------------------------------------------------------ |
| B1    | T1     | sequential | Pure logic                                                   |
| B2    | T2, T3 | parallel   | Disjoint files; Mode B runs them one after another           |
| B3    | T3b    | sequential | Added after the T3 Play-mode rerun                           |
| B4    | T4     | sequential | Docs after the behaviour is final                            |

## Critical path

T1 → T3 → T3b → T4 (4 tasks)

## Manual checks

- [ ] T3b – DriveTest + container – `slip_probe.py` – rear-wheel distance within 1 % of ground truth on every profile, three-point turn included
- [ ] T3b – DriveTest – `/joint_states` during the three-point turn – both steering joints reach their targets (both locks, forward and reverse)
- [ ] T3b – CitySim – `odom_eval.py` over a grid-step navigation – drift ≤ 1.56 % (the #47 result), executive DONE reached
- [ ] T3b – DriveTest – keyboard drive – no sluggish start, a stop from 1 m/s within about 0.15 m
- [ ] T3b – CitySim – minimap click-to-drive – reaches DONE

## Out of scope

- Core step controller (#19): ramp stops with `max_decel` instead of an instant 0. With the sim ramp, a stop from
  0.6 m/s coasts about 6 cm.
- Core odometry README: drop the "limitations → sim #80" note after this lands.
- URDF geometry (the scrub offset is the real robot's) and the servo force limit (the real DS5160) stay as they
  are.

## Rollback strategy

Set `maxAcceleration` and `maxDeceleration` to 0 to disable the ramp, or revert the PR. Nothing outside the drive
and its new asmdef changes, and the prefab is untouched.
