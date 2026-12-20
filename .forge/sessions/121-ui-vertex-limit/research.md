# Research — 121-ui-vertex-limit

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: thin polylines in screen space with a minimum spacing and a hard point cap, in a pure helper.

## Code map

- `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs`
  - Draws the plan in `OnPopulateMesh`: `for (i = 1; i < m_PlanCount; i++) AddLine(...)`, lines ~103–104.
  - `AddLine` emits 4 vertices and 2 triangles (lines ~215–226).
  - `SetPlan(Vector2[] points, int count)` takes map-frame points; `ToLocal` maps them to local units.
- `Assets/DeliveryBot/Scripts/MinimapPanel.cs`
  - Copies `/plan` poses into `m_Plan` (line ~486–492, growing to `NextPowerOfTwo(count)`).
  - Calls `markers.SetPlan(m_Plan, showPlan ? m_PlanCount : 0)` and `SetVerticesDirty()` every update (line ~692–694).
- `Assets/DeliveryBot/Scripts/MissionTraceGraphic.cs`: draws `layout.points` (the driven trajectory) with the same 4-vertex `AddLine`. Bounded today (about 0.25 m spacing), but unbounded in principle.
- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`: pure assembly `DeliveryBot.Minimap` (namespace `DeliveryBot.Minimap`, `MinimapView`). This is the home for the new helper.
- `Assets/DeliveryBot/Tests/Editor/Minimap/`: the test asmdef `DeliveryBot.Minimap.Tests` already references it.

## Contracts to respect

- Unity limit: one `VertexHelper` mesh can hold at most 65,000 vertices. `AddLine` = 4 vertices per segment, so a line's segment budget must leave room for the markers (spawn/goal discs: `k_CircleSegments`; cyclists: 4 corners + outline).
- `MinimapMarkerGraphic` back-to-front order (plan, goal, cyclists, estimated pose, true pose) must stay.
- Determinism: no randomness; same input gives the same output.
- The plan array is reused (`m_Plan` grows, never shrinks). The helper should write into a caller-owned buffer, so the per-frame rebuild allocates nothing.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Minimap/*`: MinimapGeometry tests are unaffected (new file only).
- No tests cover `MinimapMarkerGraphic` or `MissionTraceGraphic` (MonoBehaviours in Assembly-CSharp). The behaviour change is in the pure helper, which gets its own tests.

## External constraints

- EditMode tests can't reference `Assembly-CSharp`, so the logic must live in the pure asmdef.
- The fix is visible only in Play mode (a long route on the minimap), so it goes under Manual checks.
