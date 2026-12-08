# Brainstorm — 76-fixed-timestep

> Divergent options. No commitments. No code.

## Topic

Make the physics step exactly 0.02 s, so `/clock` and all per-step topics run at exactly 50 Hz and sim time stays on the k / rate sensor grids.

## Context

Issue [#76](https://github.com/leonst2/delivery_bot_sim/issues/76). `ProjectSettings/TimeManager.asset` has the legacy `Fixed Timestep: 0.02`. Unity 6 converts it to a rational and truncates (`m_Count = 2822399`, `m_Rate = 141120000/1`), so `Time.fixedDeltaTime` = 0.0199999921 s and `Time.fixedTimeAsDouble` drifts about 8 ns per step (~0.4 ms after 1000 s) against the 10 Hz sensor grid. Found in #53, where mission starts failed after ~200 s of Play. `SensorGrid` and `SensorCaptureClock` already tolerate the drift. Acceptance: `fixedDeltaTime` reads 0.02 (`m_Count` 2822400), grid times exact after 1000 s, `/clock` advances exactly 20 ms per step, Check Determinism passes. The current asset still has only the legacy float key; no rational fields are serialized yet.

## Options

### Option A: Re-save the setting in Project Settings > Time

**Approach.** Open Project Settings > Time in the Editor, re-enter 0.02 (or set it through the Editor UI) so Unity serializes the rational form, then `AssetDatabase.SaveAssets()` and inspect the `TimeManager.asset` diff. Update the "Project settings" gotcha in CLAUDE.md.

**Requires.** One Editor session and a diff of `TimeManager.asset` plus a CLAUDE.md edit. No code. Risk: the UI may round-trip through the same float conversion and give 2822399 again.

**Costs.** Minutes if it works; otherwise it only tells us the UI path is lossy.

**Enables.** The smallest fix, with no runtime dependence.

**Indicator.** ✅ (try first)

---

### Option B: Hand-edit `TimeManager.asset` with the rational fields

**Approach.** Write the rational fields (`m_Count` 2822400, `m_Rate` 141120000/1) directly into the YAML, then reload and check what `Time.fixedDeltaTime` reads back. 2822400/141120000 is exactly 0.02. Verify that Unity keeps the values after a save and does not re-truncate.

**Requires.** Knowing the exact serialized field names (take them from a Unity-written asset or from the Unity 6 docs). The file is a project setting, not a protected path.

**Costs.** Low, but Unity may rewrite the file on the next save, so it must be checked after a reimport and a save.

**Enables.** A deterministic, reviewable diff even if the UI path is lossy.

**Indicator.** ✅ (fallback if A is lossy)

---

### Option C: Set the timestep at runtime from a script

**Approach.** A bootstrap script (RuntimeInitializeOnLoad) assigns `Time.fixedDeltaTime` or the rational `Time.fixedTimeRational` API on startup, for the Editor and builds.

**Requires.** New C# code and a place in an asmdef; a decision on the setting living in code rather than in ProjectSettings.

**Costs.** Hidden second source of truth next to `TimeManager.asset`. Assigning a float may hit the same truncation, so it only works if a rational API exists.

**Enables.** Protects against someone changing the project setting, but only if the rational setter is exact.

**Indicator.** ⚠️

---

### Option D: Accept the drift and rely on the tolerant code

**Approach.** Keep the setting and leave `SensorGrid` and `SensorCaptureClock` drift-robust.

**Requires.** Nothing.

**Costs.** `/clock` stays at 50.00002 Hz and the acceptance criteria stay unmet. Any code expecting exact grid times can fail again after a long run.

**Enables.** Nothing new.

**Indicator.** ❌

---

## Considered and rejected

- Change the timestep to a value with an exact float/rational representation (for example 1/64 s): breaks the fixed 50 Hz rate in the README topic table.
- Drive `/clock` from a separate integer step counter: clock and physics would disagree, and it still leaves `fixedTimeAsDouble` inexact for other publishers.

## Recommendation

Try Option A first and fall back to B, because both fix the root cause in `TimeManager.asset` without adding code. Verify with the four acceptance checks (read-back, grid check after 1000 s, `/clock` step, Check Determinism) and record the new serialized form in the CLAUDE.md gotcha.

## Open questions

- Does the Unity 6.3 UI preserve 2822400, or does it truncate again? (Decides A vs B.)
- Should the check after 1000 s be automated as an EditMode/Play test, or stay a manual check?
- Is there a build in use, so that the "in a build" criterion needs verifying?

## Decision

Chosen: Option A — 2026-12-08 — keep the fix as small as possible (re-save the setting, check the diff, update the CLAUDE.md gotcha). Fall back to B only if the UI truncates again.
