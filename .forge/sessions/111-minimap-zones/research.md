# Research — 111-minimap-zones

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: a zone-coloured minimap layer from `/map/zones/coarse`, with the camera render as the fallback for maps without zones.

## Code map

- `Assets/DeliveryBot/Scripts/MinimapPanel.cs`
  - Subscribes at ~220–225: pose, plan, `/costmap/global`, `/map`, grid step state.
  - `OnGrid` keeps only the latest message, and `ApplyGrid` converts it in `Update` at most once per frame into `m_CostTexture`, using `CostmapPalette.Fill(msg.data, lut, texture.GetPixelData<Color32>(0))` plus `Apply`. It also checks `SystemInfo.maxTextureSize`.
  - `UpdateOverlayLayout` places a RawImage by the grid origin, size and yaw in the view transform.
  - `ComputeView` (~419–458) fits `m_View` to `mapBoundsMin/Max`, grown to the static collider bounds.
  - `RenderCity`/`RenderHeightMap` (~305–390) draw the camera render into `cityImage`, on request (start, scenario, refresh button).
  - `IsMapFrame` checks the frame id.
- `Assets/DeliveryBot/Scripts/Minimap/MinimapGeometry.cs`: pure `DeliveryBot.Minimap` assembly with `MinimapView` (`Fit(boundsMin, boundsMax, padding, aspect)`, `MapToNormalized`), `MinimapGeometry` (UnityToMap, YawFromQuaternion) and `CostmapPalette` (`BuildLut`, `ColorOf`, `Fill`).
- `Assets/DeliveryBot/Scripts/Minimap/DeliveryBot.Minimap.asmdef`: references only the ROS-TCP-Connector assemblies. Using `ZoneCode` needs a reference to `DeliveryBot.CityImport`, which is also pure.
- `Assets/DeliveryBot/Scripts/CityImport/ZoneCode.cs`: codes 0–11 (`NoData`, `Ground`, `Street`, `Sidewalk`, `CrosswalkMarked`, `CrosswalkUnmarked`, `TrafficIsland`, `Tram`, `Meadow`, `Water`, `BridgeSidewalk`, `Building`), `All`, `DefaultAllowed`. Codes are append-only.
- `Assets/DeliveryBot/Editor/MinimapPanelPrefabBuilder.cs` (menu Tools > Delivery Bot > Build Minimap Panel): creates `cityImage` (raycast target) and `costmapImage` (~85–92). It writes `Assets/DeliveryBot/UI/Panels/MinimapPanel.prefab`, which `SimHUD.prefab` nests (`SimHudPrefabBuilder` → `NestPanel`).
- `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs`: subscribes `/map/zones` (window). Its frame check and its handling of `OccupancyGridMsg` with `sbyte` data are the pattern for zone grids.
- `README.md`:
  - the topic table rows for `/map/zones` and `/map/zones/coarse` (~107–108)
  - the minimap description in the UI section

## Contracts to respect

- `/map/zones/coarse`: `nav_msgs/OccupancyGrid`, latched (transient local), frame `map`, cell value = `ZoneCode` (`sbyte`; codes 0–11, append-only). A single-file map (CityTest's `city`) has no zone layer, so nothing arrives.
- The minimap's draw order: city/zones backdrop, costmap overlay, markers (plan, goal, cyclists, poses). The markers stay on top.
- Connector rules (CLAUDE.md):
  - Subscriptions are fine while disconnected; only publishers must wait for `IsConnected`.
  - Latched topics need the subscriber's QoS. The minimap already subscribes the latched `/map` the same way.
- Generated prefabs: the panel prefab is written by the builder, so edit the builder and re-run it. Never hand-edit the prefab.

## Tests at risk

- `Assets/DeliveryBot/Tests/Editor/Minimap/*` (MinimapGeometry, CostmapPalette, PolylineThinning): unaffected unless `MinimapView.Fit` changes. Adding a new file is safe.
- No tests cover `MinimapPanel` (Assembly-CSharp). Everything that can be tested has to sit in the pure assembly.

## External constraints

- Texture size: 2800 × 1200 is below `SystemInfo.maxTextureSize` (≥ 8192 on the target GPUs). Keep the existing size check.
- Performance: fill once per message (the latched topic arrives once per `/load_map`), never per frame. No allocation per fill beyond the texture, which is kept and reused when the size matches.
- Play mode is needed to see the result, so the checks go under Manual checks.
