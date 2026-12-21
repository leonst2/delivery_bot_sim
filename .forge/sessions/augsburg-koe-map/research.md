# Research — augsburg-koe-map

> What exists. What it constrains. What the change has to respect.

## Chosen direction

New scene `Scenes/AugsburgKoeSim.unity` from CitySim, plus the map in the core.

## Code map

- `Assets/DeliveryBot/Scenes/CitySim.unity` — roots: Main Camera, Directional Light, AugsburgCity (prefab instance of
  `Assets/City/Augsburg/AugsburgCity.prefab`), DeliveryBot, SimHUD, PlanPathOverlay, SimControl, DynamicObjects, Mission, GameObject,
  MapLoader (`SimMapLoader.mapName: augsburg`, line 234), Waypoints (scene root, tagged spawn/goal children).
- `Assets/DeliveryBot/Scripts/SimMapLoader.cs` — sends `/load_map <mapName>`.
- `Assets/DeliveryBot/Scripts/Locations/SimLocations.cs` — finds spawn/goal points under Waypoints by tag.
- Scenarios (`Resources/DeliveryBot/Scenarios/*.json`) all have `city: city` (CityTest); none for augsburg, so free drive and missions
  between waypoints are what CitySim offers.
- No runtime code names the Augsburg city or its folders (grep), so swapping the prefab instance and the map name is enough.
- `Assets/City/Augsburg_koe/Augsburg_koeCity.prefab`, `Assets/City/Osm/augsburg_koe/area.json` — same bbox and origin as augsburg
  (48.35895 / 10.90149), so the Augsburg waypoints keep their positions; snapshot 2026-12-21.
- `Tests/Editor/ZoneWaypointCensusTests.cs` — checks CitySim waypoints against the augsburg snapshot zones; extend to the new scene/area.
- `Assets/City/LICENSES.md` — third-party table with one row per OSM snapshot.
- Core (`/Users/leonstiffel/Unity/delivery_bot_core`): `delivery_bot_map_server/setup.py` installs `maps/augsburg/{,chunks,zones,zones/chunks}`;
  `test/test_chunked_map.py` checks augsburg (grid 6 × 14, consistency, spawn points on sidewalk); `README.md` lists the maps.

## Contracts to respect

- Map frame = Unity world origin; the map server loads maps by folder name from `maps_dir`.
- Generated city assets are never edited by hand.

## Tests at risk

- `ZoneWaypointCensusTests` (new case), core `test_chunked_map.py` (new map).

## External constraints

- The stack can load the map only after the core PR is merged and the pin is bumped (the container copies the submodule).

## Open questions

None.

## Drive-by observations

- `Assets/City/Osm/augsburg_big/` is a leftover of a failed run (untracked); left for the user.
