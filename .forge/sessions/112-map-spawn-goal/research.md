# Research — 112-map-spawn-goal

## Chosen direction

Option A: a map column in the setup window, snap-else-refuse on the coarse zone grid, and `map:` synthetic ids resolved by `SimLocations.TryResolve`.

## Code map (paths under `Assets/DeliveryBot/`)

- **Setup panel:**
  - `Scripts/MissionSetupPanel.cs`:
    - spawn, goal and scenario dropdowns, the seed field, and the Start and Free-drive buttons (:33-38); hint, error and ROS texts (:41-43)
    - `FillLists` (:242-271) fills the dropdowns from `SimLocations.Current`
    - `TryGetSelectedSpawn/Goal` resolves with `TryGet` (:83-99), and `NotifyIfChanged` compares ids (:101-113)
    - `TryPreview` calls `MissionController.PreviewSpawn(id, seed)` (:338-354, :392-399), and Start calls `StartMission(spawnId, goalId, scenario, seed)` (:429)
    - the `O` toggle (:160-167) reads `Keyboard.current` and is skipped while the seed field is focused
    - it blocks `HudInput` while visible (:318, :330)
  - `Scripts/Mission/MissionSetupModel.cs`: `SetupLocation{Id, Name, Position}` (:8-20), plus the selection and validation rules. Tested in `Tests/Editor/Mission/MissionSetupModelTests.cs`.
  - `Editor/MissionSetupPanelPrefabBuilder.cs`: a fixed 620×460 window over a full-screen backdrop (:17-55). Rows are a 140 px label plus a 36 px control on a 48 px pitch (:59-65). Hint, error and ROS texts sit at y 240, 284 and 328, buttons at y 372, all hard-coded. Its output is `UI/Panels/MissionSetupPanel.prefab`, nested by `SimHudPrefabBuilder` ("Tools/Delivery Bot/Build Sim HUD").
- **Controller and resolution:**
  - `Scripts/MissionController.cs`:
    - `PreviewSpawn` (:212-239) resolves with `TryGet` and checks the kind (:226)
    - `BeginSequence` resolves the spawn and goal (:271-274)
    - `ResetAsync(m_Spawn.position, m_Spawn.rotation, seed)` (:340)
    - the goal is published once via `GoalPublisher.Instance.Publish(m_Goal.mapX, mapY, mapYaw, "mission")` (:387-390)
  - `Scripts/MissionMarkers.cs:154-171`: Setup reads the panel's selection; Running and Finished use `TryGet` on the request ids. It exposes `SpawnMapPosition` and `GoalMapPosition`, with no yaw.
  - `Scripts/MinimapPanel.cs:834-844`: copies the mission markers with yaw 0.
  - `Scripts/MissionResultPanel.cs:226-227`: resolves `GoalId` with `TryGet`. History goes through `MissionHistory.Load(text, spawnId, goalId, ...)` (`Scripts/Mission/MissionHistory.cs`), which matches exact ids.
  - `Scripts/Locations/SimLocations.cs`:
    - `SimLocation{id, displayName, kind, position, rotation, mapX, mapY, mapYaw}` (:11-36)
    - built from tagged children of `City/Waypoints`
    - the map pose comes from `To<FLU>()`, and `TryGet` is linear (:77-85)
    - tested in `Tests/Editor/Locations/SimLocationsTests.cs`
- **Assemblies:**
  - `DeliveryBot.Mission` has no references (pure).
  - `DeliveryBot.Locations` references the ROS-TCP-Connector assemblies and `DeliveryBot.Minimap`.
  - `DeliveryBot.Minimap` references ROS-TCP-Connector and `DeliveryBot.CityImport`.
  - Locations → Mission adds no cycle, since Mission references nothing.
  - The panels, controller, markers and `MinimapMarkerGraphic` (`Scripts/MinimapMarkerGraphic.cs`) are in Assembly-CSharp.
- **Map backdrop:**
  - `MinimapPanel.TryGetBackdrop(out texture, out min, out size)` and the public `FullView`, `View`.
  - `MissionResultPanel.cs:231-255` places a RawImage plus a trace graphic from it, which is the pattern to copy.
  - `MinimapMarkerGraphic`: settable `View`; `HasMissionSpawn`/`MissionSpawn` (`AddSpawn` draws a disc and a heading line, :163-171); `HasMissionGoal`/`MissionGoal`; `HasPendingGoal`/`PendingGoal`.
- **Heading helper:** `MinimapGeometry.GoalYaw(goal, drag?, robot?, minDrag)` (`Scripts/Minimap/MinimapGeometry.cs`) gives the drag heading, else the direction towards the goal or robot.
- **Zones:**
  - `MinimapPanel.ApplyZones` (~670-714) converts `/map/zones/coarse` (0.25 m, the whole area) to a texture and drops the `sbyte[]`.
  - `MissionStats.TryCode` / `IsZoneAllowed` (`Scripts/Mission/MissionStats.cs:331-349`) show the cell-lookup convention: row-major, cell (0, 0) at the origin, codes as `sbyte`.
  - `ZoneCode.DefaultAllowed` = {3, 4, 6, 10} (`Scripts/CityImport/ZoneCode.cs`). `DeliveryBot.Mission` cannot see it, so allowed codes are passed in as bytes.
- **Teleport:** `SimControl.ResetAsync(Vector3, Quaternion, seed)` (`Scripts/SimControl.cs:111-131`) drops the robot from 0.02 m. Surface heights are at most 4 mm (`SurfaceGenerator.SurfaceHeights`), so Y = 0 is fine for map picks.
- **Map/Unity conversion:** `MinimapGeometry.MapToUnity(map, unityY)` and `QuaternionFromYaw(yaw)`.

## Constraints

- Topic names and types are unchanged. The goal still goes only through `GoalPublisher` in `MissionController`; the setup map only selects.
- Determinism: the snap search must have fixed tie-breaking (CLAUDE.md, grid-step determinism spirit).
- Ids must round-trip exactly (`missions.jsonl`, history) and parse with the invariant culture.
- Without zone data (CityTest has no zone layer; ROS offline), picks are accepted unchecked, with a hint.
- `HudInput`: the panel already blocks while open, and new key readers must check `KeyboardBlocked`.
- `DeliveryBot.prefab` and the scenes are not touched. The setup and HUD prefabs are rebuilt through their builders only.
