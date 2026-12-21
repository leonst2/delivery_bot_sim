# Research — augsburg-large-map

> What exists. What it constrains. What the change has to respect.

## Chosen direction

CitySim copy with the augsburg_large city, re-projected and generated waypoints, core map PR.

## Code map

- Input `~/Downloads/untitled.geojson`: a 1479 × 1102 m rectangle (48.3577178–48.3676863, 10.8875119–10.9075067) plus a stray 2 m circle
  inside it (merged, no effect). Origin = bbox centre rounded: 48.3627 / 10.89751 (Augsburg: 48.35895 / 10.90149).
- `Scripts/CityImport/GeoProjection.cs` — `ToMap`, `ToLatLon`, `FromUnity`, `ToUnity` (map x east, y north): re-projection of waypoints
  old frame → lat/lon → new frame. Rotations stay (both frames point north; the convergence over 1 km is negligible).
- CitySim waypoints (Waypoints root, tags Respawn/Finish): Goal_Centre (124.5, 39.5), Goal_West (-84.5, -103.5), Spawn_Centre (-54.5, -105.5),
  Spawn_West (-101.5, -212.5), Spawn_East (41.5, 194.5), Goal_East (-59.5, 306.5) as Unity x/z, y 0.004.
- The old section's south edge (48.35765) is 7 m south of the new one (48.35772); the waypoints are well inside.
- `Tests/Editor/ZoneWaypointCensusTests.cs` — parametrized scene/area census; `ZoneSource.Load` + its `CodeAt` sampling at 0.05 m give the zone
  raster for placing new waypoints (allowed codes `ZoneCode.IsAllowed`).
- Mission `timeout` 2400 s in CitySim (scene field `timeout`), sized for ~520 m pairs; the new area has pairs up to ~1.8 km.
- Core: as for augsburg_koe (`setup.py`, `test_chunked_map.py`, README); the grid will differ (not 6 × 14), so the consistency test needs
  per-map grid values or reads them from the index.

## Contracts to respect

- Generated assets unchanged; map frame = Unity origin; zone codes as in core.

## Tests at risk

- Census (new case), core chunked-map tests (new map, different grid and spawn points).

## External constraints

- Map size in the core repo (~2 MB per chunk incl. zones); GitHub warns above 1 GB per repo and limits a push to 2 GB.

## Open questions

None.

## Drive-by observations

- `Assets/City/Osm/augsburg_big/` untracked leftover.
