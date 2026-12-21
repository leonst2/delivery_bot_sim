# Status — augsburg-large-map

- **Base branch**: main (stacked on forge/augsburg-koe-map)
- **Session branch**: `forge/augsburg-large-map`

## Log

- started: 2026-12-21, mode: B
- T1 done: 334b23c. Fetch needed 10 attempts (main server 502, both mirrors broken); 46290 elements, 24 × 30 chunks, 5054 mesh assets, 720/720 chunks exported (1.4 GB raw, ~26 MB compressed). Import summary: 191 unclassified POIs (addresses, man_made), water polygons in the canals partly simplified or dropped, tram routes at the 100-route cap.
- T2 done: Augsburg_largeSim from CitySim; city replaced (no old prefab references), map name augsburg_large, timeout 6000 s; 6 Augsburg waypoints re-projected (old origin 48.35895/10.90149 → 48.3627/10.89751); 8 new ones (Spawn/Goal North, NorthWest, SouthWest, NorthEast) on sidewalk with 1.25 m allowed clearance, no collider in 0.09–0.59 m within ±1 m, heading along the longest allowed run (≥ 6 m).
- T3 done: census case; MapExport tests 17/17.
- T4 done: LICENSES row, README, CLAUDE.md.
- T5 (lead): core branch feat/augsburg-large-map (d4309ce): map, setup.py, tests per map (grid and spawn points), README; map_server colcon test 95/95; core PR leonst2/delivery_bot_core#93. Pin bump and container rebuild after the merge.
- T1–T4 review: changes requested (extent 1482 × 1108 m, not 1479 × 1102; fixed in sim docs, core README and PR body); everything else approved, including the numeric check of the re-projected waypoints.
- Pin bump bb7c8218 (core 2ff5042, PR #93 merged); images rebuilt, workspace 22/22, ros and viz recreated; health_check all nodes OK; `/load_map augsburg_large` → "Loaded augsburg_large" in about 4 s (map_server window r12_c15, planner 3000 × 3000 window); ros container 1.8 GiB. Augsburg_largeSim opened in the editor.

## Manual checks

- [ ] Open Augsburg_largeSim, Play with the stack: `/load_map augsburg_large` ok, minimap and zones, the new waypoints look sensible (on sidewalk, facing along it), a mission across the area works.

## Drive-by observations

- The planner/costmap on a 6000 × 4800 coarse map is untested (Play check).
- The tram network hit the 100-route cap of the importer.

## Completion

All 5 tasks done and reviewed. Sim PR pending (stacked on forge/augsburg-koe-map); open question to the user: one asset per chunk before pushing.
