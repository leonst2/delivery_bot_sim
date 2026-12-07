# Plan — rviz-viewer

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Start RViz in the browser next to the simulation:
- bump the core pin to the core#6 commit (viewer image, viz node, RViz config)
- add a `viz` compose service under a `viz` profile
- let `sim.launch.py` turn on the markers and choose the localization mode, defaulting to `ground_truth` so the
  fixed frame `map` exists before the map server lands
- document it

## Tasks

### T1: Bump delivery_bot_core to the core#6 commit

- **Status**: pending
- **Category**: chore
- **Depends on**: none
- **Files**: `ros2_ws/src/delivery_bot_core`

Pin the submodule to the head of core `feat/6-viz`. That commit contains #50–#54 (already in main), plus the viewer
image and the `viz` launch argument. Before the PR, the commit has to be on GitHub: core PR #6 is pushed and merged,
then the pin moves to the merge commit.

### T2: Viewer service and launch arguments

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `docker/compose.yaml`, `docker/compose.ports.yaml`, `docker/sim.launch.py`

- `compose.yaml`: service `viz`, only with `--profile viz`.
  - It builds `ros2_ws/src/delivery_bot_core/docker` with `viz/Dockerfile` into `delivery_bot_viz:jazzy`.
  - Host network, the same `ROS_DOMAIN_ID`, `VIZ_SIM_TIME=true`, `../ros2_ws/src:/host_src:ro`, and `init: true`.
- `compose.ports.yaml`: `viz` on bridge with port 6080.
- `sim.launch.py`: arguments `viz` (default `true`) and `localization` (default `ground_truth`), passed through to
  `stack.launch.py`.

### T3: Document the viewer

- **Status**: pending
- **Category**: docs
- **Depends on**: T2
- **Files**: `README.md`, `CLAUDE.md`

- Commands for `--profile viz up`, the URL, and `localization:=mcl`.
- What RViz shows, and where the config and markers live (core `delivery_bot_viz`).
- Replace the "RViz2 with fixed frame `map`" hint.

## Execution batches

| Batch | Tasks | Strategy   | Notes |
| ----- | ----- | ---------- | ----- |
| B1    | T1    | sequential | pin first, the service builds from it |
| B2    | T2    | sequential | |
| B3    | T3    | sequential | |

## Critical path

T1 → T2 → T3 (3 tasks)

## Manual checks

- [ ] T2 – CitySim – `docker compose -f docker/compose.yaml --profile viz up -d`, Play, open http://localhost:6080 – RViz shows the robot model, TF, scans and `/viz/footprint` in frame `map`, and they move when driving
- [ ] T2 – CitySim – start a mission from the setup overlay – `/plan`, `/viz/planner/search_tree`, `/viz/step` and `/viz/grid_step` appear

## Out of scope

- Changes to the RViz config or the markers: they belong in delivery_bot_core#6.
- Switching the sim default back to `mcl` once the map server (#12) lands.

## Rollback strategy

Revert the PR. The viewer is opt-in (profile), and the old launch defaults come back with the revert.
