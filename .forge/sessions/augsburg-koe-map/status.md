# Status — augsburg-koe-map

- **Base branch**: main (stacked on forge/osm-area-wizard)
- **Session branch**: `forge/augsburg-koe-map`

## Log

- started: 2026-12-21, mode: B
- T1 done: dd406cc (generated area and city committed unchanged).
- T2 done: AugsburgKoeSim.unity copied from CitySim, city instance replaced (references kept), map name augsburg_koe; diff vs CitySim: map name, prefab source and name, plus three zero RectTransform overrides on a layout-driven HUD rect (same pattern as the existing ones). CitySim unchanged.
- T3 done: census parametrized over CitySim/augsburg and AugsburgKoeSim/augsburg_koe; MapExport tests 16/16.
- T4 done: LICENSES row, README and CLAUDE.md scene lists.
- T5 (lead): core branch feat/augsburg-koe-map (0592bab): maps/augsburg_koe, setup.py, tests for both maps, README; map_server colcon test 93/93; core PR leonst2/delivery_bot_core#92. Pin bump and container rebuild after the merge.
- T1–T4 review: approved (no stale references to the old city prefab; CitySim unchanged).
- Pin bump f03371e (core 9033f06, PR #92 merged); images rebuilt, workspace 22/22, ros and viz recreated; health_check all nodes OK; `/load_map augsburg_koe` → "Loaded augsburg_koe".

## Manual checks

- [ ] Open AugsburgKoeSim, Play with the stack running: `/load_map augsburg_koe` ok, minimap and zones show, free drive and a mission between waypoints work.
- [ ] AugsburgKoeSim HUD layout looks the same as in CitySim.

## Drive-by observations

- `Assets/City/Osm/augsburg_big/` (untracked leftover of a failed run) left for the user.

## Completion

All 5 tasks done and reviewed. Sim PR pending (stacked on forge/osm-area-wizard).
