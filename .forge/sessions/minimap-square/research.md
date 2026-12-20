# Research — minimap-square

## Chosen direction

Option A: square full view and follow window, with clamping to the content bounds.

## Code map (branch `forge/minimap-follow` at 1b044cd)

- **`Assets/DeliveryBot/Scripts/MinimapPanel.cs`**
  - `m_FullView` is written by `ComputeView` (collider fit plus `padding`) and `ApplyZones` (zone grid fit plus `padding`).
  - `RenderCity` picks the texture size from the aspect, widens `m_FullView` to the texture's whole-pixel aspect, stores `m_RenderView`, and sets `aspectFitter.aspectRatio = m_FullView.Aspect`. `ApplyZones` sets the fitter the same way.
  - `UpdateActiveView` calls `MinimapView.Follow(robot, followSpan, m_FullView.Aspect, m_FullView)`. When maximized or without a pose, it uses `m_FullView`.
- **`Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`**
  - `MinimapView.Follow`: in a dimension where the bounds are not larger than the window, the window takes the bounds' min and size. The size then changes, which would break a fixed square.
  - `Fit(min, max, padding, aspect)` already widens symmetrically to an aspect.
- **`Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs`**: `Follow_BoundsSmallerThanWindow_UsesBoundsExtent` pins that behaviour.
- **`README.md`**: `MinimapSlot` row (follow wording from minimap-follow T5).
- **`Editor/MinimapPanelPrefabBuilder.cs:76-78`**: the fitter is FitInParent with ratio 1. No change is needed.

## Constraints

- The window must stay square everywhere, so `Follow` keeps its size and centres on bounds that are smaller.
- Clamp the window to the content (unpadded square margins excluded), so the window doesn't drift into the empty square margin above and below a wide city.
- When the square full view is smaller than `followSpan` (CityTest), the window is the full view, as before.
- `TryGetBackdrop` (result panel) returns the zone grid rectangle or the render view. With a square render view the trace background is square, and the result panel's layout must accept that. It takes min and size, so no change is needed there.
