# Proposed issue edits (not applied; GitHub issues are edited by a human)

Note: `/map/zones` and `/map/zones/coarse` are proposed names only; the final names are to be fixed in #108.

Background: delivery_bot_core#73 (PR #74) makes `/map` the active window of a chunked map (3 x 3 chunks of 50 m around
the robot, 0.05 m) and adds `/map/coarse` (whole area, 0.25 m, latched, `nav_msgs/OccupancyGrid`, `map_server` ->
planner). The zone layer from #108 has to follow the same split. The index `map.yaml` already reserves `layers`.

## delivery_bot_sim#108 (zone map export)

Replace the acceptance criteria with:

- [ ] `Editor/MapExport` (chunked mode) writes a zone raster per chunk (`zones/rRR_cCC.*`, 0.05 m) and a coarse zone
      raster (0.25 m) next to the occupancy files, with the same resolution, origin and chunk grid as the occupancy
      map; the index `map.yaml` lists them under `layers`.
- [ ] The core map server loads the zone chunks together with the occupancy chunks and publishes `/map/zones` (proposed name) as the
      same 3 x 3 window as `/map` (`nav_msgs/OccupancyGrid`, latched, zone code per cell). The coarse zone layer goes on
      `/map/zones/coarse`. Topic names and types are added to the README topic table (companion change in
      delivery_bot_core).
- [ ] Export is deterministic (same scene -> byte-identical files).

Add a note: the zone classes come from the importer's surface classes (street, sidewalk, crosswalk, sett, grass, ground,
water, bridge deck), so the exporter should read the surface type of the collider, not guess from names.

## delivery_bot_core#65 (planner: sidewalk-only paths)

- Replace "consumes the zone layer from the map server" with: "consumes `/map/zones` (proposed name; window, fine) and
  `/map/zones/coarse` (whole area) next to `/map` and `/map/coarse`; the coarse search (core#73) applies the same zone
  rules (street cells outside crosswalks lethal) on the coarse lattice, and the fine window overrides it where it
  exists".
- Add criterion: "A goal outside the `/map` window is checked against the coarse zone layer; no path on it reports
  'no path'".

## delivery_bot_core#66 (step controller / safety: reject steps leaving zones)

- The step check reads the fine zone layer (`/map/zones`, proposed name; the window around the robot). A step never reaches beyond the
  window (0.5 m steps, the window extends at least 50 m from the robot), so the coarse layer is not needed here.
- Add criterion: "While the window switches (robot crosses a chunk border by `chunk_hysteresis`), the zone check keeps
  using the last complete window; no step is accepted without zone data".
- Goal snapping to the nearest sidewalk cell may use the coarse zone layer for goals outside the window.

## Topic table change (README, applies to all three)

| Topic | Type | Direction | Frame |
| --- | --- | --- | --- |
| `/map` | `nav_msgs/OccupancyGrid` (latched; chunked map: the active window, 3 x 3 chunks of 50 m around the robot) | ROS | `map` |
| `/map/coarse` | `nav_msgs/OccupancyGrid` (latched; chunked map: whole area at 0.25 m; `map_server` -> planner) | ROS | `map` |
| `/map/zones`, `/map/zones/coarse` (proposed, #108) | `nav_msgs/OccupancyGrid` (latched; zone codes, same window and coarse area) | ROS | `map` |
