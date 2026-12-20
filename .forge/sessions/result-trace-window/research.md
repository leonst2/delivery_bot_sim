# Research — result-trace-window

- `Assets/DeliveryBot/Scripts/MissionResultPanel.cs` `FillTrace` (≈223-244): resolves the goal through `SimLocations.TryResolve`, takes
  `TryGetBackdrop(out texture, out min, out size)` from the minimap, sets `traceBackground.texture` (stretched to the square) and calls
  `traceGraphic.SetTrace(r, goal, hasWindow, min, size)`.
- `Assets/DeliveryBot/Scripts/MissionTraceGraphic.cs`: with a window it uses `MissionTraceGeometry.MapToWindow` (normalised into the
  window), otherwise `FitToContent` with the rect's aspect. The rect is `TraceSquare` (aspect 1).
- `Assets/DeliveryBot/Scripts/Mission/MissionTraceGeometry.cs`: `MapToWindow`, `FitToContent` (content bounds of goal + trajectory with a
  margin fraction), `Sanitize`/`Finite`/`ValidSize` guards; tests in `Assets/DeliveryBot/Tests/Editor/Mission/MissionTraceGeometryTests.cs`.
  Trajectory points and the goal are map-frame metres.
- `Assets/DeliveryBot/Editor/MissionResultPanelPrefabBuilder.cs` (≈82-101): `TraceSquare` (AspectRatioFitter 1) holds `TraceBackground`
  (RawImage stretched) and `TraceGraphic`; no mask. Menu `Tools/Delivery Bot/Build Mission Result Panel`, then `Build Sim HUD` nests it.
- Backdrop bounds: zones = grid origin/size; camera render = the square render view.
