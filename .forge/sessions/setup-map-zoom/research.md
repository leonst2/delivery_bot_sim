# Research — setup-map-zoom

- `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`: `UpdateMap` (≈818-870) places the backdrop and markers against
  `m_Minimap.FullView` (the square around the content) in `mapArea`; `m_MapView` is the active view used by `TryScreenToMap`
  (≈944-950) and `PlacingYaw` (≈1035). Pointer handlers `OnPointerDown/OnDrag/OnPointerUp` (≈953-1030) pick for the Start card or a
  selected Go to (map) brick (`CanPick`) and snap through `ZoneGrid.TrySnap`. The overlay `MissionFlowOverlay` and the
  `MinimapMarkerGraphic` take `View` from the same view.
- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`: `MinimapView.ZoomAbout(anchor, factor, minSpan, bounds)` (≈97),
  `Pan(delta, bounds)` (≈111), `Follow(centre, span, aspect, bounds)`, `UvRectIn`, `MaximizedSize(canvas, fraction)` (≈208).
- `Assets/DeliveryBot/Scripts/MinimapPanel.cs`: the maximize pattern (≈200-210 `SavedRect`, `SetMaximized`: reparent to the root canvas,
  dim backdrop, restore) and the scroll/pan handlers (`OnScroll` ≈1065-1075, `PanBy`) to mirror.
- `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`: `BuildMap` (≈91-115) creates `MapArea` (400 × 400 at the window's
  top left) with `RectMask2D`, `MapImage` (raycast), `Markers` (no raycast). The setup panel lives in the overlay canvas (`OverlaySlot`).
