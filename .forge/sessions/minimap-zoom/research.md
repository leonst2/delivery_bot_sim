# Research — minimap-zoom

- `Assets/DeliveryBot/Scripts/MinimapPanel.cs`
  - `UpdateActiveView` (≈743-770) picks the active view: `m_FullView` when maximized, else `MinimapView.Follow(pose, span, 1, m_ContentView)`. The city image's `uvRect` is `UvRectIn(m_View, m_RenderView)`; zones and costmap images are placed by `PlaceGridImage` against `m_View` (≈636-667), so any active view works for all layers.
  - `aspectFitter.aspectRatio` is set to 1 in three places (≈374, ≈715, and the content fit in `ComputeView` ≈488-489 through `m_FullView`).
  - `SetMaximized` (≈875-920) sizes the panel with `MinimapGeometry.MaximizedSize(root.rect.size, maximizedFraction)`, a square; `RequestSharpTexture` measures `mapArea` after `Canvas.ForceUpdateCanvases`.
  - Pointer input (≈940-985): `OnPointerDown`/`OnDrag`/`OnPointerUp` handle only the left button (goal + heading). `TryScreenToMap` maps through `mapArea` and `m_View`. `PlacingYaw` converts the drag threshold with `m_View.size.x / mapArea.rect.width`. While `m_Placing`, `UpdateActiveView` keeps the view.
- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`: `MinimapView` (`Fit`, `Follow` with the clamp to bounds, `UvRectIn`, `NormalizedToMap`); `MinimapGeometry.MaximizedSize` (≈178-182).
- `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs`: the map (`mapArea`) is an `AspectRatioFitter` (FitInParent) with a `RectMask2D` inside `MapArea`, which is the panel minus the header/button bar on top and two text rows below. The chrome is therefore constant per layout and can be measured at runtime (panel size minus `MapArea` size); no prefab change is needed.
- Tests: `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs` cover `Fit`, `Follow`, `UvRectIn`, `MaximizedSize`.
- `MissionSetupPanel` and `MissionResultPanel` use `FullView` and `TryGetBackdrop`, not the active view, so they are unaffected.
- README row `MinimapSlot` (line 162) describes maximize as the square around the whole map.
