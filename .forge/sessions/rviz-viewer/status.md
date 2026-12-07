# Status — rviz-viewer

- **Base branch**: main
- **Session branch**: `forge/rviz-viewer`

## Log

started: 2026-12-07T12:05:34Z, mode: B, base: main
T1 done: a129687 (reviewed: approved; PR gate: pin is a local core commit until core#6 is merged)
T2 done: ee79649, 49a542b (reviewed: approved after a comment fix)
T3 done: b6c337e, e703516 (reviewed: approved after changes: stop with --profile viz, stop ros before an MCL run)
live: --profile viz build + up -d OK, all stages started, health_check all nodes OK, viewer on :6080
manual check 1 (user running CitySim): RViz showed nothing. Fixes: viewer on UDPv4 (shared memory doesn't cross containers), /pose covariance drawn as a planar marker (RViz drew the unknown z/roll/pitch variance as a huge ellipsoid), markers frame-locked and status markers stamped 0. After them: robot, TF, scan, footprint, pose and grid-step state show and follow the robot.

## Manual checks

- [x] T2 – CitySim – `docker compose -f docker/compose.yaml --profile viz up -d`, Play, open http://localhost:6080 – RViz shows the robot model, TF, scans and `/viz/footprint` in frame `map`, and they move when driving
- [ ] T2 – CitySim – start a mission from the setup overlay – `/plan`, `/viz/planner/search_tree`, `/viz/step` and `/viz/grid_step` appear
- [ ] T2 – compose.ports.yaml fallback – `-f docker/compose.yaml -f docker/compose.ports.yaml --profile viz up -d` – :6080 loads, RViz shows /scan and TF from the ros container (DDS across the default bridge)
- [ ] T3 – `docker compose -f docker/compose.yaml --profile viz down` – both containers are removed

## Drive-by observations

- `README.md` still says "The stack's nodes are still stubs"; most core cards have landed.

## Completion
