# Research — 70-minimap-maximize

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: the existing `MinimapPanel` moves into a full-screen overlay above a dim backdrop, and back on restore.

## Code map

- `Assets/DeliveryBot/Scripts/MinimapPanel.cs` — the panel. `Awake` wires the buttons (`costmapButton`,
  `planButton`, `refreshButton`); `Update` handles the `M` key (`Keyboard.current[costmapKey]`), renders on demand
  (`RequestCityRender` → `RenderCity`), lays out the overlay and updates markers and texts.
  - Clicks: `TryScreenToMap` (via `RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, …)`, then
    normalized by `mapArea.rect`, then `m_View.NormalizedToMap`).
  - Goals: `OnPointerDown`/`OnDrag`/`OnPointerUp` → `PublishGoal`.
  - Texture: `RenderCity` sizes the `RenderTexture` from `textureSize` (1024) and the view aspect.
  - Overlay: `UpdateOverlayLayout` re-lays out the costmap image when `mapArea.rect.size` changes.
- `Assets/DeliveryBot/Scripts/MinimapMarkerGraphic.cs` — marker mesh. Sizes are in canvas units
  (`robotIconSize`, `goalIconSize`, `lineWidth`), positions mapped through `View` onto its rect, so markers stay
  readable at any panel size.
- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs` (`DeliveryBot.Minimap` asmdef, no ROS): `MinimapView`
  (`MapToNormalized`, `NormalizedToMap`, `Fit`) and `MinimapGeometry` helpers. Code under test lives here.
- `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs` — EditMode tests of the geometry.
- `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs` — Tools > Delivery Bot > Build Minimap Panel: button bar
  (`HorizontalLayoutGroup`, `SmallButton`), title/caption/status texts, `MapArea` → `Map` (`AspectRatioFitter`
  FitInParent, `RectMask2D`) → `City` (raycast target), `Costmap`, `Markers`. Saves
  `Assets/DeliveryBot/UI/Panels/MinimapPanel.prefab`.
- `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs` — Build Sim HUD: canvas (`ScaleWithScreenSize`, 1920 × 1080,
  sorting order 20), slots, nests the panel prefab in `MinimapSlot`, saves `Assets/DeliveryBot/UI/SimHUD.prefab` and
  the active scene.
- `Assets/DeliveryBot/Editor/HudBuilderUtil.cs` — `CreateButton`, `CreateText`, `CreateRect`, `Stretch`, `Band`.
- `Assets/DeliveryBot/Scripts/HudPanelUtil.cs` — `HighlightButton`, `SetText`, `HideSlotPlaceholder`.

## Contracts to respect

```
public RectTransform mapArea;                    // click mapping and overlay layout use its rect
public MinimapView View => m_View;
public void RequestCityRender();
bool TryScreenToMap(PointerEventData eventData, out Vector2 map)
```

- `/goal_pose` (`geometry_msgs/PoseStamped`, frame `map`): unchanged; published on pointer-up.
- Keys in use: `M` (costmap, minimap), `L`, `P`, `V` (other panels). `Esc` is reserved for the mission controller
  (sim#53). `N` is free.
- The prefab is written by the builder: layout changes go into `MinimapPanelPrefabBuilder`, not the prefab.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Minimap/MinimapGeometryTests.cs` — view fit, axes, normalized ↔ map. New
  helpers are added; existing behaviour is unchanged.

## External constraints

- Rendering stays on demand (the card's < 1 ms GPU per frame from #18).
- `RenderTexture` sizes are capped at 4096 (`RenderCity` clamps `textureSize`).

## Open questions

None.

## Drive-by observations

- `MinimapPanel.UpdateTexts` rebuilds strings every 30 frames even when nothing changed. That's cheap; leave it.
