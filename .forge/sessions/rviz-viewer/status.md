# Status — rviz-viewer

- **Base branch**: main
- **Session branch**: `forge/rviz-viewer`

## Log

started: 2026-12-07T12:05:34Z, mode: B, base: main

## Manual checks

- [ ] T2 – CitySim – `docker compose -f docker/compose.yaml --profile viz up -d`, Play, open http://localhost:6080 – RViz shows the robot model, TF, scans and `/viz/footprint` in frame `map`, and they move when driving
- [ ] T2 – CitySim – start a mission from the setup overlay – `/plan`, `/viz/planner/search_tree`, `/viz/step` and `/viz/grid_step` appear

## Drive-by observations

- `README.md` still says "The stack's nodes are still stubs"; most core cards have landed.

## Completion
