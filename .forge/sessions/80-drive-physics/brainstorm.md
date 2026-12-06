# Brainstorm — 80-drive-physics

> Divergent options. No commitments. No code.

## Topic

Make the simulated drive physics something wheel odometry can follow:

- the steering servos must reach their targets in every phase of a three-point turn
- a stop must not make the robot slide beyond its wheels

## Context

Issue [#80](https://github.com/leonst2/delivery_bot_sim/issues/80), found during delivery_bot_core#47 with
`slip_probe.py`. The rear wheels read +8.5 % in a three-point turn (the left steering servo stalls at its +0.454 rad
limit while reversing) and −2.6…−3.5 % on instant stops, against 0.7 % when the stops are ramped.

`DeliveryBotDrive` applies speed commands instantly. Its four hub motors can brake at about 16 m/s², while the
tyres grip at about 8.8 m/s². The URDF puts each front wheel 4.45 cm outboard of its kingpin, with 2 cm of trail.

## Options

### Option A: Acceleration ramp plus front wheel speeds from the measured steering angles

**Approach.** Ramp the commanded rear-axle speed inside `DeliveryBotDrive`, with separate acceleration and
deceleration limits, like a hub-motor controller. Compute the front wheel speed targets from the actual steering
joint angles instead of the commanded angle, so that the front motors don't push scrub forces into the kingpins
while the servos slew.

**Requires.** A small pure-logic asmdef (ramp, Ackermann geometry) with EditMode tests, and two new
`DeliveryBotDrive` fields that get their defaults from code, so the prefab doesn't change.

**Costs.** About a day. Stops take longer (6 cm extra from 0.6 m/s at 3 m/s²), so the step controller overshoots a
little more.

**Enables.** Realistic motor behaviour for both the keyboard and `/drive_cmd`. The ramp limits double as domain
randomisation parameters later.

**Indicator.** ✅

---

### Option B: Raise the servo force limit and lower the wheel force limit

**Approach.** Give the servo more torque than the kingpin moment can reach, and cap the hub motor torque below the
traction limit.

**Requires.** Changing existing defaults, so Configure has to be re-run and the prefab is rewritten.

**Costs.** It departs from the real DS5160 and the real hub motors. Instant speed steps still jerk the robot, just
more slowly.

**Enables.** A quick fix.

**Indicator.** ⚠️

---

### Option C: Change the URDF geometry (zero scrub offset)

**Approach.** Move the wheel joint onto the kingpin axis so that tyre forces give no steering moment.

**Requires.** A URDF change in both repos (sync check) and a re-import.

**Costs.** It no longer matches the physical robot. Large blast radius.

**Enables.** Nothing the real robot gets.

**Indicator.** ❌

---

## Considered and rejected

- **Ramping in the core step controller only:** it doesn't cover the keyboard or `DriveCommandSubscriber`'s stop
  on timeout, and a real motor controller ramps regardless. It's still a worthwhile core follow-up (#19).
- **Higher tyre friction:** it hides the slide, but the instant torque steps stay unrealistic.

## Recommendation

Option A. It removes both causes where they arise (unrealistic torque steps, and front motors that fight the
steering) while keeping the real part limits and the URDF. If the measurement shows that the stall survives A, a
front-motor force cap is the contained fallback.

## Open questions

- Ramp limits: 1.5 m/s² for acceleration and 3.0 m/s² for deceleration proposed. Both are well under the traction
  limit.

## Decision

Chosen: Option A — 2026-12-06 — plan approved in chat (with the front-motor force cap as a measured fallback).
