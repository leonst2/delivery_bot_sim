# Research — 76-fixed-timestep

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: re-save the fixed timestep in Project Settings > Time so Unity serializes it as a rational, keeping the fix as small as possible (fallback: B, hand-edit).

## Code map

- `ProjectSettings/TimeManager.asset` — only holds the legacy float key `Fixed Timestep: 0.02`, plus `Maximum Allowed Timestep: 0.33333334`, `m_TimeScale: 1`, `Maximum Particle Timestep: 0.03`. No `m_Count`/`m_Rate` keys are serialized in the file today; the truncated rational (2822399 / 141120000) is only the in-memory conversion described in issue #76.
- `CLAUDE.md:171-172` — "Project settings" gotcha ("physics 50 Hz. The rate is configured only by `Fixed Timestep` (0.02 s) in `ProjectSettings/TimeManager.asset`"); the issue asks to update it.
- `README.md:446` — also states `Fixed Timestep` 0.02 s; still correct, probably no change.
- `Assets/DeliveryBot/Scripts/Mission/SensorGrid.cs:29-36` — drift-tolerant tick logic; its doc comment names the float 0.0199999921 and the ~8e-9 s drift per step. The comment becomes stale once the fix lands.
- Readers of the timestep (behaviour should be unchanged, only more exact): `LidarScanPublisher.cs:110`, `ImuPublisher.cs:105,118`, `DynamicObjectSpawner.cs:69-72`, `GoalPublisher.cs:105`, `DeliveryBotDrive.cs:273,288`, `Editor/DeterminismCheck.cs:45`, `Editor/ImuCheck.cs:50,78,87`.
- No script sets `Time.fixedDeltaTime` (grep finds no assignment), so nothing at runtime overrides the project setting.

## Contracts to respect

Unity API (Unity 6000.3 docs, `Time.fixedDeltaTime`):

```
public static float fixedDeltaTime { get; set; }
```

The docs say Unity uses an internal high-resolution representation to avoid drift; the value is quantized to that grid, and the float getter "can differ by a single bit (one unit of least precision)" from the original value. The target rational is exact: 2822400 / 141120000 = 0.02.

Project specifics:
- Physics 50 Hz is the only rate source; `/clock` and the per-step topics follow it (README, CLAUDE.md).
- `TimeManager.asset` is not in the protected paths (CLAUDE.md / `.claude/settings.json` deny list), so it may be edited. A plan must list it, since it changes through the Editor.
- Unity only writes ProjectSettings to disk on save: call `AssetDatabase.SaveAssets()` (CLAUDE.md "Working with the Unity MCP tools").
- No asmdef, topic, frame, prefab or scene is affected. Nothing in `delivery_bot_core` is involved.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Mission/SensorGridTests.cs` — covers the drift-tolerant grid logic with explicit dt values; independent of the project setting, so it should stay green.
- `Tools > Delivery Bot > Check Determinism` (`Editor/DeterminismCheck.cs`) — an acceptance criterion; the step count × dt printout will change by rounding only. It must be re-run.
- `Tools > Delivery Bot > Check IMU` (`Editor/ImuCheck.cs`) — uses `Time.fixedDeltaTime` for rate checks; re-run as a regression check.
- No test asserts the exact value 0.0199999921 (grep for `0.0199` finds only the `SensorGrid.cs` comment and `SensorGridTests.cs`/`MissionController.cs`/`MissionRestartCheck.cs` references to SensorGrid; those were not inspected for the literal value).

## External constraints

- Unity 6.3 (6000.3.26f1) converts the timestep to a rational internally. Whether the Project Settings > Time UI preserves a typed 0.02 as 2822400 is exactly what is unknown; it is not documented in the pages I found.
- Verification needs an Editor with this project open and Play mode (1000 s of sim time, Unity focused, since Play only advances while Unity is the focused app).
- "In a build": there is no build in the repo's workflow (no command-line build in AGENTS.md); `ProjectSettings` is what a build reads.

## Open questions

Answered by the human (2026-12-08):

1. Float read-back: no preference. Recommendation (accepted by default): the criterion counts as met when `m_Count` is 2822400 and the 1000 s grid check passes. A one-ULP difference of the float getter (per the Unity docs) is not a failure.
2. The 1000 s grid check is done manually and recorded under `## Manual checks` in `status.md`. No automated test.
3. Yes: the stale `SensorGrid.cs` doc comment (float 0.0199999921) is updated in this session. Only the comment; the drift-tolerant logic stays.
4. No override expected; verified by grep: no script assigns `Time.fixedDeltaTime`, and no scene/prefab references `TimeManager` or `Fixed Timestep`. `DeliveryBotSetupWindow.cs:100` states the physics rate is deliberately not set in code.

## Drive-by observations

- `SensorGrid.cs` and `SensorCaptureClock` keep the drift workaround; it remains valid and harmless after the fix.
- README.md:446 and CLAUDE.md:171 repeat the same setting description; only the CLAUDE.md gotcha needs the rational note.
- Many `.forge/sessions/5x` files show as modified in `git status`; unrelated to this session.
- `Assets/DeliveryBot/Scripts/ProprioceptionPublisher.cs:20` — doc comment says "Fixed Timestep must be 0.02 s"; still correct.
