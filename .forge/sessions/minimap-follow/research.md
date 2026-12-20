# Research — minimap-follow

## Chosen direction

Option A: in normal size the active view is a robot-centred window (shorter side 150 m = 3 chunks, panel aspect), clamped into the full view. Maximized uses the full view.

## Code map

- **`Assets/DeliveryBot/Scripts/MinimapPanel.cs`**
  - `m_View` is the single view used everywhere:
    - `ComputeView` (~440–478) and `RenderCity` (~329–368) set it to the collider-bounds fit, widened to the texture aspect. `RenderCity` also places the camera.
    - `ApplyZones` (~660–712) sets it to the zone grid fit.
    - `UpdateOverlayLayout` / `PlaceGridImage` (~624–657) place the zone and costmap images relative to `m_View`.
    - `markers.View` is set alongside `m_View`.
    - `TryScreenToMap` (~860) maps clicks.
    - `PlacingYaw` (~904) uses it for the drag threshold.
    - `UpdateTexts` shows its size.
  - `View` is public and is read by `MissionResultPanel`.
  - `aspectFitter.aspectRatio` = view aspect, which sets the panel shape.
  - `cityImage` is stretched over `mapArea` (prefab builder) and shows the whole render texture. It is the raycast target and stays the plain background when zones exist (#111).
  - `UpdateMarkers` (~715–788) reads the true pose from `m_Robot.Root` every frame and marks the markers dirty when it moved more than 1 cm or 0.5°, so the marker mesh is already rebuilt every frame while the robot drives.
  - `SetMaximized` (~799–840) reparents and resizes the panel, sets `m_MarkersDirty`, and calls `RequestSharpTexture` (camera render only).
  - `Update` order: zones → render → grid → overlay layout → markers → texts.
- **`Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`**
  - `MinimapView` (`min`, `size`, `Fit`, `Contains`, `MapToNormalized`, `NormalizedToMap`) is pure and tested in `Tests/Editor/Minimap/MinimapGeometryTests.cs`.
  - The Minimap assembly references `DeliveryBot.CityImport` (#111), so `ChunkGrid.ChunkSize` (50.0, `Scripts/CityImport/ChunkGrid.cs:64`) is available.
- **`Assets/DeliveryBot/Scripts/MissionResultPanel.cs`** (~230–255)
  - The trace background takes `minimap.View` and `minimap.cityImage.texture` and passes them to `traceGraphic.SetTrace(r, goal, hasWindow, min, size)`.
  - **Issue in #111:** with zones, `cityImage.texture` is null, so the result trace has no background.
  - **With following:** `View` would be the small window, while the texture covers the full view.
  - **Needed:** a backdrop accessor that returns the shown texture with the map rectangle it covers (zones: grid origin and size; camera: render view).
- **`README.md`**: the UI table row for `MinimapSlot` (#111 wording).

## Constraints

- No allocation per frame in the follow update (structs only).
- Overlay layout runs only when dirty, so set it dirty when the view changes.
- The click mapping must use the active view.
- While a goal is being dragged, the view must not move, or the start point would slide under the cursor.
- Maps smaller than the window (CityTest is about 100 m): the window collapses to the full view, so the behaviour is unchanged.
- No robot yet: the full view is shown.
- No prefab change is needed: `cityImage` stays stretched, and its `uvRect` selects the window from the full render.
