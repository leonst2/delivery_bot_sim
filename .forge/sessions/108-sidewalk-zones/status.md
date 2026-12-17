# Status — 108-sidewalk-zones

- **Base branch**: main (stacked on `forge/103-maps3d-city`)
- **Session branch**: `forge/108-sidewalk-zones`

## Log

started: 2026-12-15T22:10:00Z, mode: B, base: forge/103-maps3d-city (precondition 103 T17 done: 4bc000f)
validation warnings (DAG_MISSING_DEP precondition, BOUNDARY_NEW_PATH) acknowledged by Claude on the user's "work on your own"
T1 done: df331ca (reviewed: approved; nit: unused using)
T2 done: 991b9bb (reviewed: approved; 5 tests)
T3 done: 8627e7e (reviewed: approved)
T4 done: 0b3b37d (reviewed: approved; 12 tests; nit: EqualClassGoesToOsmKey doesn't show the key tie-break)
T5 done: e69fb74 (reviewed: approved; partial far-edge blocks use existing cells, accepted)
T6 done: 50e0752 (reviewed: approved; 6 tests). CityImport.Tests 234 passed
B1-B6 done
T7 done: 12c073d + review fixup (reviewed: approved; notes fixed: empty zones folders removed, ring-assembly comment; open nit: window toggle resets the saved preference without a snapshot). Augsburg export zones1/zones2 identical, 84 chunks + 84 zone chunks, 93 s; allowed codes 8.8 % of the area
T8 done: f285af5 (reviewed: approved; 3 tests). T9 done: 69b0ff7 (reviewed: approved; all 6 waypoints in code 3). T10 done: no-op, census passed
EditMode 688 passed (reviewer run); after the fixup MapExport.Tests 15 and CityImport.Tests 234 passed
Coarse connectivity check (Claude, scratchpad bfs.py, 4-connected, allowed and free): all three spawn/goal pairs in the largest allowed component (251,666 of 321,975 coarse cells)
B7-B9 done
T12 (export): final export = zones1 with the window's comment header restored (PGMs identical to zones1, occupancy identical to run6), /private/tmp/claude-501/s/503709427822/scratchpad/augsburg-map/final; committed into core feat/65-zone-layer as 38a8dd0 (maps/augsburg + zones, setup.py installs zones/, test that the 3 CitySim spawns are sidewalk). Core tests 220 passed
Live check (stack in Docker on core feat/65-zone-layer, no Unity, /load_map augsburg, /initialpose at the spawn, PlanPath with explicit start):
- West 110.4 m in 0.11 s, East 165.5 m in 0.22 s, both on sidewalk (zone 3 only in the window part)
- Centre (230 m straight) times out at 20 s; with 120 s: 334 m in 23.9 s, 964k expansions, all on sidewalk. Start heading doesn't matter (908k-932k expansions)
- Segments from the Centre spawn along the 2D route: 49 m 0.24 s; 97 m point -> 218.9 m route in 10 s (a detour: the 2D route passes something the kinematic search can't); later points 1.5-2.3 s
- Cause is not the heuristic clearance (experiment with no slack on the coarse grid: unchanged). Likely kinematic traps: parallel 2 m sidewalk strips separated by forbidden ground and jogs at side-street mouths that a 1.25 m turning radius can't take, so the weighted A* fills the basin before backing out
- Executive plan_time_limit is 1.0 s: Centre would fail as TIMEOUT; routes > ~150 m take 1.5-2.3 s
T11 done: 03ff597 (reviewed by Claude inline: docs only, code table and core README cross-checked)
T12 done: export recorded above
B10-B11 done
T13 (added 2026-12-17, user: robot tilted at spawn, wants one height) done: 00c70fa + 5933f63 + README nit (reviewed: approved). SlabTop 0.05 -> 0.004 (order Area < Street < Crosswalk < SlabTop kept), no curb faces below MinCurbHeight 0.02 (73 Curb meshes gone, 612 mesh assets), re-import idempotent, waypoints y 0.05 -> 0.004, EditMode 688 passed. Export /private/tmp/claude-501/s/503709427822/scratchpad/augsburg-map/level2 (== level1) is byte-identical to the core maps/augsburg (38a8dd0): no core map change
B12 done
T14 (added 2026-12-17, user Play test: reset "robot not at rest after 5 s") done: 758e430 + fixup (reviewed: changes requested -> reset now releases the brake for real; CLAUDE.md drive gotcha mentions the brake). Cause: 0.15 deg roll across the mm steps at Spawn_West, free-rolling wheels crept 1.5 mm/s. Resets settle at West/Centre/East in 3.7/0.9/2.6 s. EditMode 688 passed
B13 done
Core (delivery_bot_core feat/65-zone-layer): route guide 9481be0..2a67736; live: Centre 0.11 s (was 24 s), West 0.12 s, East 0.11 s, West spawn -> Goal_Centre 0.11 s (was TIMEOUT). Full colcon test 643, only Performance.FiveHertzAt640By480 (stereo, pre-existing on Docker for macOS) fails; lint clean (isolated ROS_DOMAIN_ID: the live stack's /plan_path answered the test clients otherwise)

## Manual checks

- [ ] CitySim Play, mission West or East: the robot stays on sidewalks and crosses only at marked crosswalks (needs the submodule pin with core#65, or the compose override on feat/65-zone-layer)
- [ ] Scene view near Spawn_Centre: sidewalks and streets stop at building corners (103 T17)
- [ ] CitySim Play: robot sits level at all 6 waypoints, no bump across sidewalk/street borders (T13)
- [ ] CitySim Play: mission West -> Centre plans and drives (route guide), robot stays on sidewalks
- [ ] Reset while holding a drive key: the robot drives normally afterwards (T14)
- [ ] Export window: *Write zones* toggle on, export once through the menu

## Drive-by observations

- Stale "0.05 m sidewalk curbs" comments: OccupancyMapRasterizer.cs:35, OccupancyMapExportWindow.cs:72, ObstacleGenerator.cs:794 ("the sidewalk slab is the curb"); no test covers the curb-wall branch for slabs >= MinCurbHeight.

- OPEN (user decision): coarse route search over hard zones is slow/trapped for long routes (see the live check). Options: (a) a 2D grid route on the coarse map (Dijkstra field, already computed for the heuristic) as a guide, with the kinematic search only in the fine window toward a route waypoint; (b) clean the zone raster (morphological opening/closing to remove slivers and join parallel strips); (c) a larger coarse plan_time_limit for the first plan; (d) soft zones on the coarse map only (hard in the fine window).

## Completion

All 12 tasks done (T10 no-op). Commits df331ca..03ff597 on forge/108-sidewalk-zones (stacked on forge/103-maps3d-city). Core counterpart: delivery_bot_core feat/65-zone-layer (19896e0..38a8dd0), not pushed. PR: pending the user's go-ahead and the open coarse-route decision.
