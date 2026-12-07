# Research — rviz-viewer

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: a noVNC viewer container from the core's `docker/viz`, started with a compose profile.

## Code map

- `docker/compose.yaml` — service `core-dev` (build only, context `../ros2_ws/src/delivery_bot_core/docker`) and
  `ros` (host network, `ROS_DOMAIN_ID`, `../ros2_ws/src:/host_src:ro`, command `ros2 launch
  /opt/delivery_bot_sim/sim.launch.py`).
- `docker/compose.ports.yaml` — fallback overlay: `ros` on bridge networking with port 10000.
- `docker/sim.launch.py` — the endpoint plus `stack.launch.py` with `{'sim': 'true'}`; argument `stack`.
- `ros2_ws/src/delivery_bot_core` — the submodule, pinned to `8dbbdfe`. `feat/6-viz` (not pushed yet) adds
  `docker/viz/{Dockerfile,viz_entrypoint.sh}`, `delivery_bot_viz` and `stack.launch.py viz:=`.
- `README.md` § Docker (lines ~186–228) and § "Useful checks" (line ~260: "RViz2 with fixed frame `map`").
- `CLAUDE.md` § Commands (docker block).
- `.github/workflows/docker.yml` — CI: image build, `colcon test`, endpoint and stack start, `health_check`.

## Contracts to respect

```
core docker/viz/viz_entrypoint.sh: source below /host_src (ro); builds delivery_bot + delivery_bot_viz;
  env VIZ_SIM_TIME (true|false), VIZ_PORT (6080), VIZ_RESOLUTION, VIZ_CONFIG
core stack.launch.py arguments: sim, map, localization (mcl|ground_truth), viz (true|false, default false), stages
```

## Tests at risk

- `.github/workflows/docker.yml`: the stack start and `health_check` run with the new defaults. They now start
  `ground_truth_localization` and the `viz` node. `health_check` follows the monitor's expected nodes, and the viz
  node is not among them.
- `scripts/check_urdf_sync.sh`: unaffected (no URDF change in the bump).

## External constraints

- Host networking must be enabled in Docker Desktop (already the case). With `compose.ports.yaml`, both services run
  on the compose bridge network, where DDS discovery between containers works. The viewer then needs port 6080
  published.
- No Unity change. `RosMessages/` doesn't change, because the bump has no interface change.

## Open questions

none

## Drive-by observations

- `README.md` still says "The stack's nodes are still stubs", but most core cards have landed.
