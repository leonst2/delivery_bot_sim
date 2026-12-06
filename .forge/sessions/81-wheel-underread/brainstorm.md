# Brainstorm — 81-wheel-underread

> Divergent options. No commitments. No code.

## Topic

The rear wheel encoders under-read the distance the simulated robot travels. The gap grows with speed: −0.6 % at
grid-step speeds, −1.8 % at 1 m/s. There's no measurable slide or wheelspin.

## Context

Issue [#81](https://github.com/leonst2/delivery_bot_sim/issues/81), split from #80 (PR #82, merged). `slip_probe.py`
shows the effect on every profile. It predates #80 (−1.7 % straight at 1 m/s on the old drive). Until the cause is
known, the fix direction can't be chosen, so every option below is first a hypothesis to measure.

## Options

### Option A: Round wheel contact (contact geometry)

**Approach.** If the convex-hull polygon of the wheel collider (PhysX caps it at 255 vertices) or the contact
offset gives an effective rolling radius that isn't 0.085 m and changes with speed, give the wheels a truly round
contact (a sphere, or a finer hull). Do it in `DeliveryBotSetupWindow.ConfigureRobot`, then re-run Configure.

**Requires.** Setup-window code and a Configure re-run (prefab re-saved by the window).

**Costs.** Side and curb contact change. The curb drivability needs checking.

**Enables.** Exact rolling radius, the same for any wheel speed.

**Indicator.** ⚠️ (likely)

---

### Option B: Solver and friction settings

**Approach.** If PGS patch friction lets the tyres creep with speed, change the physics settings (improved patch
friction, two-directional friction, TGS, more velocity iterations).

**Requires.** `ProjectSettings/DynamicsManager.asset`, or per-body solver iterations in the drive.

**Costs.** Affects the whole simulation (cyclists, pedestrians, determinism) and maybe performance.

**Enables.** Better contact fidelity everywhere.

**Indicator.** ⚠️ (likely)

---

### Option C: Stop the front motors pulling the rear

**Approach.** If the velocity-driven front wheels drag the rear wheels, soften or adjust the front drive in
`DeliveryBotDrive`.

**Requires.** Drive code only.

**Costs.** Small.

**Enables.** Less internal fighting between the wheels.

**Indicator.** ⚠️

---

### Option D: Suspension kinematics in the encoder

**Approach.** If arm or body rotation enters the measured wheel angle (the encoder is relative to the trailing
arm), handle it in the publisher or accept it as real-robot behaviour.

**Requires.** `ProprioceptionPublisher`, or a core odometry change.

**Costs.** It might be the real robot's behaviour too, which would make it a core concern.

**Enables.** Correct encoder semantics.

**Indicator.** ❓

---

### Option E: Measurement artefact

**Approach.** If the in-Unity measurement disagrees with `slip_probe.py`, fix the probe (core repo).

**Requires.** Core PR only.

**Costs.** None to the sim.

**Enables.** Trustworthy evaluation.

**Indicator.** ❓

## Considered and rejected

- **Changing the 0.085 m wheel radius the stack uses:** it hides the error instead of fixing it, unless the
  URDF itself turns out to be wrong.

## Recommendation

Measure first. The constant-speed effective rolling radius per wheel, with one runtime variant per option,
decides between them. A and B are the most likely.

## Open questions

- None before the measurement.

## Decision

Chosen: measure all options, fix per the decision rule (the variant that brings r_eff within ±0.5 % of 0.085 m at
every speed with the fewest side effects) — 2026-12-06 — plan approved in chat.
