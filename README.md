# delivery_bot_sim

Unity simulation of the **delivery_bot** (URDF V-0.2) for developing and testing its navigation stack. The robot is
imported from its URDF as an ArticulationBody chain and is driven by a deterministic, classical robotics pipeline:
a self-written **ROS 2** navigation stack ([delivery_bot_core](https://github.com/leonst2/delivery_bot_core), no Nav2),
connected to Unity over TCP.

> **Status:** migration in progress. The project started as a Reinforcement Learning (ML-Agents) test environment
> and is moving to a ROS 2 navigation stack. This README describes the target architecture. The parts that aren't
> built yet are tracked in the [GitHub issues](https://github.com/leonst2/delivery_bot_sim/issues) and the
> *delivery_bot_sim* project board. Paths marked *(planned)* don't exist yet.

## Why a classical ROS 2 stack instead of RL

The robot's behaviour has to be predictable, debuggable and the same in simulation and on the physical robot. A
learned policy gives none of that. In the ROS 2 stack, perception, mapping, planning and control are separate,
inspectable nodes, and the simulation runs exactly the same navigation code as the real robot. The stack is written
from scratch on ROS 2 core only (Nav2, slam_toolbox and robot_state_publisher are deliberately not used), so every
step of the grid-step loop is under our control and deterministic. Unity's job is
now only to simulate the world, the robot's physics and its sensors.

## Architecture

```text
┌──────────────────────────── Unity 6.3 (host) ─────────────────────────────┐
│  City scene: static objects (buildings, parked cars) + dynamic objects    │
│  (cyclists)                                                               │
│  delivery_bot (URDF → ArticulationBodies)                                 │
│    sensors:   2D LiDAR → /scan, stereo → /stereo/*, side cams → /mono/*   │
│    state:     /joint_states, /imu, /ground_truth/odom, /clock             │
│    actuation: /drive_cmd → DeliveryBotDrive (Ackermann)                   │
│  UI: minimap, LiDAR view, camera views, path overlay                      │
│                     ROS-TCP-Connector (ROSConnection)                     │
└─────────────────────────────────┬─────────────────────────────────────────┘
                                  │ TCP 127.0.0.1:10000
┌─────────────────────────────────┴───── Docker (network_mode: host) ───────┐
│  ros_tcp_endpoint                                                         │
│  odometry (wheels + IMU, own EKF) → /odom, /tf (odom→base_link)           │
│  description publisher (URDF from the shared submodule → /tf_static)      │
│  perception / dynamic obstacle tracking → /tracked_obstacles              │
│  map server, occupancy mapping, costmaps, Hybrid-A* planner               │
│  grid-step executive, step controller, safety → /drive_cmd, /plan,        │
│    /grid_step/state                                                       │
│  ros2_ws/src/delivery_bot_core ← shared Git submodule (same as robot)     │
└───────────────────────────────────────────────────────────────────────────┘
```

- **Unity ⇄ ROS 2:** Unity Robotics [ROS-TCP-Connector](https://github.com/Unity-Technologies/ROS-TCP-Connector)
  in the editor talks to `ros_tcp_endpoint` over TCP on port 10000. ROS 2 is Jazzy, and all nodes run with
  `use_sim_time:=true` on the `/clock` that Unity publishes.
- **Docker:** all ROS 2 nodes run in one container with `network_mode: host`, so the endpoint is reachable on
  `127.0.0.1` and DDS discovery works without port mapping. On macOS, enable host networking in Docker Desktop
  (Settings → Resources → Network). On Windows it needs Docker Desktop 4.34+, signed in. Tested on 4.100.1 (WSL 2): with host
  networking on, the plain compose file makes port 10000 reachable from Windows (DDS discovery from the host is
  untested). Without host networking, publish port 10000 instead with `docker/compose.ports.yaml`.
- **Shared navigation code:** the robot description and navigation packages live in
  [delivery_bot_core](https://github.com/leonst2/delivery_bot_core). That repo is included here as a Git submodule
  at `ros2_ws/src/delivery_bot_core`, pinned to a commit. The physical robot
  ([delivery_bot_os](https://github.com/leonst2/delivery_bot_os)) uses the same repository. It has one package per
  component (`delivery_bot` for the URDF + meshes, `delivery_bot_bringup` for the launch, plus C++, Rust and Python
  packages for the stack), listed in its README. Sim-only differences (`use_sim_time`, topic remaps) go only into
  `delivery_bot_bringup/params/sim.yaml`, which `stack.launch.py sim:=true` applies.

### Grid-step navigation loop

The robot doesn't drive continuously. It runs a discrete, deterministic loop:

1. **Halt.** Command zero velocity until the robot is at rest (|v| < 0.02 m/s).
2. **Perceive.** Wait for a fresh LiDAR scan and stereo pair taken after the halt. Detect and track dynamic
   objects (cyclists).
3. **Map.** Wait until the local costmap has been updated with those observations.
4. **Plan.** (Re)compute the path to the goal with the stack's planner (`PlanPath`) and publish it on `/plan`.
5. **Move one cell.** Follow the path for exactly `step_size` metres (default 0.5 m) of arc length, then go back
   to step 1.

If a tracked object is predicted to cross the next step, the robot **yields** (stays halted and perceives again).
If an object blocks the path and stays put, the robot **re-plans** around it. With the same map, start and goal,
the robot always takes the same sequence of steps.

The minimum turning radius is about 1.25 m, so a 0.5 m step is an arc segment along the planned path, not a
turn in place. The planner (`delivery_bot_planner`) is an Ackermann-feasible Hybrid-A* that reaches the goal with
Reeds-Shepp shots.

### ROS interface

| Topic | Type | Direction | Frame |
| --- | --- | --- | --- |
| `/clock` | `rosgraph_msgs/Clock` | Unity → ROS | |
| `/tf` | `tf2_msgs/TFMessage` (`odom → base_link`, from the stack's odometry, core#7) | ROS | `odom` |
| `/tf_static` | `tf2_msgs/TFMessage` (sensor frames) | `delivery_bot_description_publisher` | |
| `/odom` | `nav_msgs/Odometry` (the stack's odometry, core#7) | ROS | `odom` → `base_link` |
| `/joint_states` | `sensor_msgs/JointState` (wheel and steering joints, encoder ticks and noise; every physics step) | Unity → ROS | |
| `/ground_truth/odom` | `nav_msgs/Odometry` (true pose and twist; evaluation only, the stack must not use it) | Unity → ROS | `map` → `base_link` |
| `/scan` | `sensor_msgs/LaserScan` | Unity → ROS | `lidar_link` |
| `/imu` | `sensor_msgs/Imu` (angular velocity, specific force; no orientation; every physics step) | Unity → ROS | `base_link` |
| `/scan/filtered` | `sensor_msgs/LaserScan` (from the scan filter; shown in the LiDAR panel) | ROS → Unity | `lidar_link` |
| `/stereo/{left,right}/image_raw` | `sensor_msgs/Image` (rgb8) | Unity → ROS | `stereo_{left,right}_camera_optical_frame` |
| `/stereo/{left,right}/camera_info` | `sensor_msgs/CameraInfo` | Unity → ROS | `stereo_{left,right}_camera_optical_frame` |
| `/stereo/left/depth_gt` | `sensor_msgs/Image` (32FC1, m; optional ground truth) | Unity → ROS | `stereo_left_camera_optical_frame` |
| `/mono/{left,right}/image_raw` | `sensor_msgs/Image` (rgb8; side cameras, stamps on the shared capture grid, matching the stereo pair on common ticks: every 1 s at 2/5 Hz) | Unity → ROS | `mono_{left,right}_camera_optical_frame` |
| `/mono/{left,right}/camera_info` | `sensor_msgs/CameraInfo` | Unity → ROS | `mono_{left,right}_camera_optical_frame` |
| `/stereo/disparity` | `sensor_msgs/Image` (32FC1, px; shown in the camera panel) | ROS → Unity | `stereo_left_camera_optical_frame` |
| `/perception/side_points` | `sensor_msgs/PointCloud2` (x/y/z, one ground point per side detection; shown in the camera panel) | ROS → Unity | `base_link` |
| `/drive_cmd` | `delivery_bot_interfaces/AckermannCommand` (speed at the rear-axle centre, bicycle steering angle) | ROS → Unity | `base_link` |
| `/map` | `nav_msgs/OccupancyGrid` (latched; chunked map: active window; core#73, PR delivery_bot_core#74 *(pending)*) | ROS | `map` |
| `/map/coarse` | `nav_msgs/OccupancyGrid` (latched; chunked map: whole area, 0.25 m; core#73, PR delivery_bot_core#74 *(pending)*) | ROS | `map` |
| `/map/zones` | `nav_msgs/OccupancyGrid` (latched; cell value = zone code, same window as `/map`; #108, core#65; Unity also subscribes for the mission zone metric, #109) | ROS | `map` |
| `/map/zones/coarse` | `nav_msgs/OccupancyGrid` (latched; cell value = zone code, whole area, 0.25 m; #108, core#65; the Unity minimap subscribes it as its backdrop, #111) | ROS → Unity | `map` |
| `/plan` | `nav_msgs/Path` (shown as the 3D path overlay) | ROS → Unity | `map` |
| `/goal_pose` | `geometry_msgs/PoseStamped` | Unity → ROS | `map` |
| `/mission/start` | service `delivery_bot_interfaces/StartMission` (inline JSON mission: `frame: map`, `goto`/`wait`/`return_to_start` steps, `on_failure`; delivery_bot_core#22) | Unity → ROS | `map` |
| `/mission/cancel` | service `std_srvs/Trigger` (cancels the running mission; delivery_bot_core#22) | Unity → ROS | |
| `/mission/state` | `std_msgs/String` (JSON, transient-local; mission state, current step and per-step status, counters and goal; drives the HUD brick strip and the result legs; delivery_bot_core#22) | ROS → Unity | `map` |
| `/pose` | `geometry_msgs/PoseWithCovarianceStamped` (the stack's estimated pose; shown on the minimap, used by the run statistics) | ROS → Unity | `map` |
| `/grid_step/state` | `delivery_bot_interfaces/GridStepState` (transient-local; status bar, clears the path overlay on DONE/FAILED) | ROS → Unity | |
| `/tracked_obstacles` | `delivery_bot_interfaces/TrackedObstacleArray` (shown in the LiDAR panel) | ROS → Unity | `map` |
| `/safety/state` | `std_msgs/String` (`STATE[: detail]`, transient-local; status bar and the LiDAR panel's stop-zone colour) | ROS → Unity | |
| `/health` | `diagnostic_msgs/DiagnosticArray` (transient-local; one entry per node, level OK/WARN/ERROR/STALE; status bar) | ROS → Unity | |
| `/safety/stop_zone` | `geometry_msgs/PolygonStamped` (latched, current stop zone; shown in the LiDAR panel) | ROS → Unity | `base_link` |
| `/sim/reset` | service `delivery_bot_interfaces/ResetSim` (robot pose + seed) | ROS → Unity | `map` |
| `/sim/load_scenario` | service `delivery_bot_interfaces/LoadScenario` (scenario name + seed) | ROS → Unity | `map` |
| `/sim/collisions` | `delivery_bot_interfaces/CollisionEvent` (every robot contact; wheels on the ground excluded) | Unity → ROS | `map` |
| `/ground_truth/dynamic_objects` | `delivery_bot_interfaces/TrackedObstacleArray` (true id, position, velocity, radius of the cyclists (ids from 1) and the tram modules (ids from 1000, see [Trams](#trams)); 20 Hz; **evaluation only**) | Unity → ROS | `map` |

`/drive_cmd` carries `speed` (m/s, + forward) and `steering_angle` (rad, + left); `DriveCommandSubscriber` passes
them to `DeliveryBotDrive.SetCommand`, which does the Ackermann geometry. Unity uses RUF coordinates (right, up,
forward) and ROS uses FLU (forward, left, up). Convert with the ROS-TCP-Connector helpers (`To<FLU>()` /
`From<FLU>()`).

### Trams

The mission setup overlay has a **Trams** switch (off by default) and an interval of 1, 2 (default) or 5 minutes. The choice is
part of the mission request (`MissionRequest.Trams`, replayed by Restart), is written to the result (`trams_enabled`,
`tram_headway`, 0 when off or when the map has no tram network) and also applies to free drive (the Free drive buttons and `O` call
`MissionController.StartFreeDrive()` with the choice made in the setup overlay). With trams on and no network in the city, the setup
shows a hint ("This map has no tram network") and the run records trams as off. The result panel shows "Trams: off" or "Trams: every
120 s", and the history row gets a "trams 120 s" suffix only for runs with trams.

`TramSpawner` (created by `MissionController` at runtime, one per scene) draws one value per route from a stream seeded by the run
seed (`"trams"`, its own stream) and builds a schedule: the first departure of a route is the draw times the interval, then one per
interval. A tram is five kinematic box modules (8 × 2.4 × 3.4 m) on the `Dynamic` layer, tagged `Obstacle`, so the LiDAR sees
them, robot contacts count as collisions and the static map export ignores them. They are stepped from
`DynamicObjectSpawner.FixedUpdate` after the ground truth and the cyclists, and cleared by `/sim/reset` and a scenario load.
The speed controller (`TramMotion`, pure and tested) follows the segment limit (`maxspeed`, default 30, capped at 50 km/h) and
anticipates lower limits; it accelerates at 1.0 m/s², brakes at 1.3 m/s² (service) or 2.7 m/s² (emergency, when the service brake
can't make it), stops 5 m before anything in a 3.0 m wide envelope along the track ahead (1 m samples up to 90 m, robot and
dynamic objects) and drives on after 2 s of clear track. A departure is skipped when the start of the route is blocked. A tram
that touches the robot stops for good. Each module is a ground-truth obstacle on `/ground_truth/dynamic_objects` (ids from 1000,
5 per tram, radius 4.17 m) and three circles per module go into the `dynamic_min_m` clearance. The minimap draws the modules as
amber boxes.

The look is generic (no real livery): each module is one procedural mesh built from `TramVisualLayout` (body, nose on the head
module and a cap on the tail, two roof units, a pantograph on the middle module, bogie skirts and gangway bellows), with explicit
UVs and tangents and three submeshes (`TramBody`, `TramRoof`, `TramDark`). The meshes are shared per `TramSpawner` (one per module
kind) and destroyed with it; the visuals have no collider, the module box colliders are unchanged. The materials come from
serialized references on `TramNetworkAsset` (set by the importer, so no `Resources` lookup). A city prefab imported before they
existed gets plain `Shader.Find` fallback materials and one warning in the log: re-import the city.

### Simulation control

`SimControl` (in CitySim) lets the scenario runner (delivery_bot_core#24) drive the simulation reproducibly:

- **`/sim/load_scenario`** replaces the scenario objects with those of the named scenario and sets the seed. The
  definitions are JSON files in `Assets/DeliveryBot/Resources/DeliveryBot/Scenarios/` (map frame; static boxes and
  cyclist routes). Benchmark suite v1: `empty_street`, `static_obstacles`, `narrow_passage`, `u_turn`,
  `cyclist_crossing`, `cyclist_oncoming`, `cyclist_overtaking`, `multi_stop`. The static ones are on the street south
  of the central intersection. The cyclist scenarios assume the robot drives south in the right-hand lane (map
  y ≈ 1.6): a cyclist crossing the central intersection, one oncoming head-on and a faster one overtaking from behind.
- **`/sim/reset`** removes dynamic objects, sets the seed and places `base_link` at the requested `map` pose (yaw only).
  It answers once the robot has been at rest for 10 physics steps (about 0.65 s), or with `success = false` after 5 s.
  Scenario boxes stay; cyclists are removed. **Per run, call `/sim/reset` first, then `/sim/load_scenario`**: loading
  spawns the cyclists, and their routes start at that moment.
- **`/sim/collisions`** reports every contact between a robot link and another object, except wheels rolling on the
  ground.

**Cyclists** (`DynamicObjectSpawner` in CitySim, `CyclistAgent`): kinematic bodies (1.8 × 0.6 × 1.7 m) that ride their
scenario route at a constant speed (1–8 m/s, default 4), optionally after a start delay. Speed and start delay can get
a random offset per scenario (`speedJitter`, `startDelayJitter`) drawn from the seed. Their motion is a function of sim
time only: they keep riding while the robot is halted and stop only when they hit it. The LiDAR sees them. They are on
the **`Dynamic`** layer, which the static map export skips; put every moving object on that layer. Their true state is
published on `/ground_truth/dynamic_objects` for evaluation; the stack must not use it.

**One seed for everything:** every random source draws from its own named stream of `SimRandom`
(`SimRandom.Stream("lidar")`, `"imu"`, …) and recreates it on `SimRandom.Reseeded`. New noise sources (encoders, cyclist
spawning) do the same; never use `UnityEngine.Random`. Sensors capture on the absolute sim-time grid `k / rate`, so they
run in the same phase after every reset. **Tools > Delivery Bot > Check Determinism** (Play mode, CitySim) drives the
same script three times and checks that seed 42 twice gives bit-identical trajectories and LiDAR scans and seed 43
different noise.

## UI layout

| Region | Content |
| --- | --- |
| Top left (`LidarSlot`) | LiDAR panel: polar scan plot (raw, filtered or mock; `L` cycles) with tracked obstacles, an arrow to each one's predicted position one step ahead, and the stop zone |
| Bottom left (`MinimapSlot`) | Minimap panel: the zone grid from `/map/zones/coarse` as a colour-coded backdrop (street, sidewalk, marked and unmarked crosswalk, tram, meadow, water, bridge, building; maps without zones, e.g. CityTest, fall back to the camera height render). The map is square. In normal size the view follows the robot with a square window of one chunk (50 × 50 m, `followSpan`), clamped to the map content at the border. On top: the true and the estimated pose (`/pose`), goal, cyclists, `/plan` and the global costmap as a toggleable overlay (`M`; `/costmap/global` is subscribed only while the overlay is shown); clicking publishes `/goal_pose` (drag sets the heading; the robot only drives during a [mission](#mission-controller)). While a flow runs, goal clicks are locked (the hint says so; a click would cancel the mission in the stack) and the flow's start, numbered targets and connectors are drawn on top. **Maximize (N)** or the button shows the whole map content in a window of the map's own aspect (no margins above or below a wide city), as large as fits in 90 % of the screen, over a dimmed HUD for precise goals. While maximized the mouse wheel zooms about the cursor (down to 20 m, `minZoomSpan`) and right or middle drag pans, both clamped to the map; left click and drag still set the goal. `N`, a click outside it, or setting a goal restores it and resets the zoom |
| Right column, about 23 % wide (`CameraSlot`) | Camera panel: feeds stacked vertically; Stereo (left over right), Disparity (stereo left over false-colour disparity) or Side (left side, right side, stereo left); `V` cycles. The disparity is streamed only while the Disparity view is open (otherwise it would delay `/drive_cmd` in the endpoint's send queue) |
| Top centre-right (`PerformanceSlot`, left of the camera column) | Performance card: FPS, frame time, main/render thread time, physics time per step and CPU load of the process (the whole Editor in the Editor); `F` collapses it to its header |
| Remaining centre area | Unobstructed 3D view; the planned-path overlay remains visible. The follow camera keeps the robot in this strip |
| Top centre (`FlowHudSlot`) | Flow HUD (`MissionFlowHud`): a read-only brick strip (current brick highlighted, per-brick status from `/mission/state`), shown only while a multi-brick [flow](#mission-controller) runs |
| Full screen (`OverlaySlot`) | Mission setup overlay (the flow editor) and mission result panel (modal, own canvas above the HUD): setup has the start pick, the brick strip, palette, failure policy, scenario, seed, the Trams switch with its interval and Start; the result panel shows the finished mission with its legs, see [Mission controller](#mission-controller). `O` hides and shows them when no mission is running (not while one is starting) |

`Assets/DeliveryBot/UI/SimHUD.prefab` provides the Screen Space Overlay canvas and independently replaceable panel slots.
Its anchored layout scales with the screen at 16:9, 16:10 and 21:9. The panels are translucent overlays, leaving the
main camera viewport unchanged. The status bar shows ROS connection, grid-step state, the safety state and the
stack health. Safety reads `Safety: FORWARDING` (green), `SLOWING` (amber), `STOPPED_LATCHED`, `WATCHDOG_STOP`, `BLOCKED` or
`NO_SCAN` (red), anything else in the neutral colour. Stack health reads `Stack: OK (N nodes)` (green) or the failing nodes
(`Stack: ERROR: a, b | STALE: c | WARN: d`, worst level first, at most four names then `+N more`; red for ERROR and STALE,
amber for WARN). Without a `/health` message for 5 s it shows `Stack: no /health` (red) until the next one. Both fields keep
their `waiting for ...` placeholder until the first message.
See the [HUD layout and panel integration guide](Assets/DeliveryBot/UI/README.md) for panel setup and validation.

**Follow camera** (`FollowCamera` on CitySim's `Main Camera`, #72): the 3D view follows the robot in third person,
4 m behind and 2 m above it, looking 1.5 m ahead. It is smoothed, snaps after a sim reset, is pulled in front of
buildings, and keeps the robot in the free strip between the HUD panels (`robotViewportX`). **C** switches to the
fixed overview and back. Display only: it changes no physics, sensors or topics.

**Planned-path overlay** (`PlanPathOverlay` in CitySim): draws `/plan` as a flat line 5 cm above the ground in the 3D
view. The plan is cyan, the current step (the next `step_size`, 0.5 m, from the robot's `base_link`) orange, and
reverse segments are dashed. Parts covered by the robot or buildings show faintly through them. A new `/plan` replaces
the line; `/grid_step/state` DONE or FAILED clears it. **P** toggles a test path in front of the robot (straight, a
1.5 m-radius left arc, then reverse) to check the overlay without ROS.

## Requirements

| | Version |
| --- | --- |
| Unity | 6000.3.26f1 (Unity 6.3), URP |
| URDF Importer | `com.unity.robotics.urdf-importer` v0.5.2 (git) |
| ROS-TCP-Connector | `com.unity.robotics.ros-tcp-connector` (git, pinned tag `v0.7.1`) |
| ROS 2 | Jazzy, in Docker: core dev image (`ros:jazzy-ros-core` + C++/Python/Rust) + sim layer with `ros_tcp_endpoint` v0.7.0 |
| Docker | Docker Desktop. On macOS either enable host networking or use `docker/compose.ports.yaml`. On Windows enable host networking (4.34+, signed in) or use `docker/compose.ports.yaml` |

## Quick start

> The ROS 2 container builds the shared workspace and starts `docker/sim.launch.py`: the TCP endpoint and
> `stack.launch.py sim:=true`. The stack's nodes are still stubs that only publish heartbeats, until their
> delivery_bot_core cards land. `ros2 run delivery_bot_bringup health_check` shows the state of every node. Pressing Play in Unity connects to the endpoint
> automatically (`Assets/Resources/ROSConnectionPrefab.prefab`) and publishes `/clock`.

```bash
git clone --recurse-submodules https://github.com/leonst2/delivery_bot_sim.git
# or, in an existing clone:
git submodule update --init --recursive

docker compose -f docker/compose.yaml up -d     # endpoint on 0.0.0.0:10000 + stack (Linux, or macOS or Windows with host networking)
docker compose -f docker/compose.yaml -f docker/compose.ports.yaml up -d   # macOS without host networking, and Windows
docker compose -f docker/compose.yaml exec ros bash -lc "source /opt/ros/jazzy/setup.bash && ros2 node list"
ROS_DOMAIN_ID=7 docker compose -f docker/compose.yaml up -d                # other DDS domain (default 0)
docker compose -f docker/compose.yaml run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py stack:=false   # endpoint only
```

The C# types of `delivery_bot_interfaces` are generated into `Assets/DeliveryBot/RosMessages/`. After a submodule bump
that changes the interfaces, run **Tools > Delivery Bot > Generate ROS Messages** in Unity and commit the result.

Once Unity is in Play mode, `/clock` shows up in the container:
`docker compose -f docker/compose.yaml exec ros bash -lc "source /opt/ros/jazzy/setup.bash && ros2 topic echo /clock"`.
A source change on the host only needs `docker compose -f docker/compose.yaml restart ros`; the entrypoint copies
`ros2_ws/src` (mounted read-only) into the container and rebuilds the workspace incrementally.

`docker compose build` builds two images:

- **`delivery_bot_core_dev:jazzy`** from `ros2_ws/src/delivery_bot_core/docker/` (the shared repo): ROS 2 Jazzy
  ros-core with the C++, Python and Rust toolchains. Its build fails if a forbidden package (Nav2, slam_toolbox, AMCL,
  map_server, robot_state_publisher, kdl_parser) is present, which is why it is based on `ros:jazzy-ros-core` rather
  than `ros:jazzy`.
- **`delivery_bot_sim_ros:jazzy`** from `docker/` (this repo): the core image plus the Unity ROS-TCP-Endpoint and an
  entrypoint that builds `ros2_ws/src` on every start (cached in named volumes, so restarts take seconds). Five patches
  (`docker/patches/`) are applied to the pinned endpoint at build time:
  - `ros_tcp_endpoint-reregister.patch`: keeps the endpoint alive when Unity reconnects and registers its topics again.
  - `ros_tcp_endpoint-sender-race.patch`: a Unity disconnect during a send no longer ends the endpoint's executor (`AttributeError` on the sender queue).
  - `ros_tcp_endpoint-remove-subscriber.patch`: the endpoint honours the connector's `__remove_subscriber` (a subscriber is dropped when Unity unsubscribes); unknown SysCommands are reported to Unity instead of raising.
  - `ros_tcp_endpoint-raw-relay.patch`: the endpoint's subscribers take the raw CDR bytes and relay them to Unity unchanged (no deserialize + serialize; that held the GIL ~0.8 s on the 9 MB costmap and the 39k-pose old-town plan and delayed `/drive_cmd`).
  - `ros_tcp_endpoint-qos.patch`: the endpoint's subscribers (ROS → Unity) used to be volatile, so latched samples published
    before Unity connected (`/safety/state`, `/health`, `/grid_step/state`, `/mission/state`) never arrived. Now each
    subscriber starts with the default profile and, within 3 s of the registration, switches to reliable + transient-local
    if every publisher of the topic offers exactly that, or to best-effort if every publisher is best-effort (so `/stereo/disparity` and `/perception/side_points` reach Unity; decision logged once per topic in the endpoint log). Limitation:
    the publisher must exist within 3 s of Unity subscribing, otherwise (none or mixed publishers) the topic
    stays volatile until the endpoint restarts or the topic is registered again. A latched sample may arrive after a
    live one. Rebuild the image after changing a patch.

**Windows (PowerShell):** use the ports overlay, as above. It works without host networking. Alternatively enable
host networking (4.34+, signed in, Settings → Resources → Network → Enable host networking): tested on Docker Desktop
4.100.1 (WSL 2), the plain compose file then makes port 10000 reachable from Windows. DDS discovery from the host and the
viz service are untested with it.

```bash
docker compose -f docker/compose.yaml -f docker/compose.ports.yaml up -d   # Windows (PowerShell)
```

In that mode the ROS 2 CLI works only inside the container (use the `exec ros bash -lc` form above). In Git Bash, set
`MSYS_NO_PATHCONV=1` (or start the path with `//`) for the commands that pass a container path as a bare argument, such as
`run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py ...`. PowerShell and quoted `bash -c` strings need nothing.

### RViz in the browser

```bash
docker compose -f docker/compose.yaml --profile viz up -d        # stack + RViz viewer
docker compose -f docker/compose.yaml -f docker/compose.ports.yaml --profile viz up -d   # without host networking (macOS, Windows)
docker compose -f docker/compose.yaml --profile viz down         # stops both (without --profile viz, viz keeps running)
```

Then open **http://localhost:6080** and press Play in Unity. RViz runs in its own container (`viz`, image
`delivery_bot_viz:jazzy` from the core's `docker/viz/`) on a virtual display that noVNC serves to the browser, so
nothing has to be installed on the host. It follows `/clock` and loads the config shipped in delivery_bot_core
(`delivery_bot_viz/rviz/delivery_bot.rviz`, fixed frame `map`):

- robot model, TF, `/scan` and `/scan/filtered`, the point clouds, `/odom` and `/ground_truth/odom`, `/pose`,
  `/particles`, `/map` and the costmaps, `/plan`, `/goal_pose` and `/safety/stop_zone`
- the `/viz/*` debug markers: tracked obstacles with velocity and prediction, the true cyclists, the grid-step
  state, the footprint, the drive command arc, collisions, the planner's search tree and the running step
- camera images, off by default to keep the stream light

`sim.launch.py` starts the stack with `viz:=true` (the markers) and `localization:=ground_truth`. MCL needs `/map`,
and until the map server (delivery_bot_core#12) publishes one, only ground truth provides `map → odom`. To try MCL,
stop the running `ros` service first (`docker compose -f docker/compose.yaml stop ros`; a second one would start a
second endpoint and stack), then
`docker compose -f docker/compose.yaml run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py localization:=mcl`.
The markers are off by default on the robot (`stack.launch.py viz:=false`).

### Shared code (submodule)

```bash
scripts/check_urdf_sync.sh      # Unity URDF + meshes byte-identical to delivery_bot_core (also runs in CI)
scripts/check_core_build.sh     # colcon build + test of the pinned submodule in its dev image (needs Docker)

# Move to a newer delivery_bot_core commit:
git submodule update --remote ros2_ws/src/delivery_bot_core
git add ros2_ws/src/delivery_bot_core && git commit -m "Bump delivery_bot_core"
```

Change navigation code in [delivery_bot_core](https://github.com/leonst2/delivery_bot_core), not here. Then bump the
pin. CI runs the URDF check on every push (`.github/workflows/core-build.yml`), and builds and tests the pinned core
in its dev image whenever `docker/` or the submodule changes (`.github/workflows/docker.yml`).

Then open `Assets/DeliveryBot/Scenes/CitySim.unity` in Unity and press **Play**. Set a goal by clicking on the minimap or from ROS (the robot only drives during a mission, see [Mission controller](#mission-controller)):

```bash
ros2 topic pub --once /goal_pose geometry_msgs/msg/PoseStamped \
  "{header: {frame_id: map}, pose: {position: {x: 10.0, y: 5.0}, orientation: {w: 1.0}}}"
```

### Spawn and goal points

The city has 3 spawn points (tag `Respawn`) and 5 goal points (tag `Finish`) as direct children of `City/Waypoints`
(`Spawn_West`, `Goal_Bakery`, ...). They are empty marker objects (no collider, no mesh), so they stay out of LiDAR,
cameras and the map export. `SimLocations` (on `Waypoints`, `Assets/DeliveryBot/Scripts/Locations`, namespace
`DeliveryBot.Locations`) reads them at runtime: `SimLocations.Current.Locations` / `Spawns` / `Goals` /
`TryGet(id, out loc)`. Each `SimLocation` has `id` (object name), `displayName` (name after the first `_`), `kind`,
the Unity pose (`position`, `rotation`, for `SimControl.ResetAsync`) and the map pose (`mapX`, `mapY`, `mapYaw`, FLU
via `To<FLU>()`, for `/goal_pose`). Order is the hierarchy order. A pose picked on the map (a map-coordinate spawn or goal) takes the surface height: a downward probe from 100 m
gives the Unity Y (0 if nothing is hit), so a pick on a deck, or under a `building:part` with `min_height`, gets the top of that slab.

To add a point, add a child of `Waypoints`, name it `Spawn_<Name>` / `Goal_<Name>` and give it the tag `Respawn` /
`Finish`; no code change. After changing a tag from a script, call `SimLocations.Refresh()`. Spawn headings point along
the road into the city on the right-hand side (West 90, East 270, South 0 degrees about Unity Y). The points are drawn
as labelled gizmos (green spawn with heading line, red goal) in the Scene view.

At runtime `MissionMarkers` (`Assets/DeliveryBot/Scripts/MissionMarkers.cs`, rules in `Scripts/Mission/MissionMarkerLogic.cs`)
draws the selected points in the 3D scene, on the new layer `SimOverlay` (layer 10, no collider): a green spawn ring, a
red goal pillar with a semi-transparent red goal-tolerance ring (`goalTolerance`) and a name/distance label. Visibility:
in `Setup` with the overlay open the markers preview the current selection; `Running` hides the spawn and keeps the goal;
`Finished` keeps the goal, also after the result panel is dismissed; free drive and New mission -> Free drive show nothing.
Reaching the goal plays a short arrival pulse. The robot cameras and the minimap camera do not render `SimOverlay`
(`SimOverlayLayer`, `Scripts/SimOverlayLayer.cs`), so the markers never appear in camera topics. The minimap shows the
selection as icons too (green spawn, red goal). `PlanPathOverlay` can move to `SimOverlay` later.

Useful checks: `ros2 topic echo /clock`, `ros2 run delivery_bot_bringup health_check`, and RViz at
http://localhost:6080 (see [RViz in the browser](#rviz-in-the-browser)).

### Mission controller

`MissionController` (object `Mission` in CitySim, `Assets/DeliveryBot/Scripts/MissionController.cs`, helpers in
`Scripts/Mission/`) runs one mission at a time: a **flow** of bricks (tasks), a scenario and a seed. States: `Setup`, `Running`,
`Finished`. A flow has a start pose, an ordered brick list (at most 12) and a failure policy. Brick kinds: **Go to** (a
map pick), **Go to named location** (a `SimLocations` entry), **Wait** (seconds) and **Return to start**. The core
mission manager (delivery_bot_core#22) runs the flow; Unity builds its strict JSON mission (`MissionFlow.ToMissionJson`:
`frame: map`, `goto`/`wait`/`return_to_start` steps, goal tolerance, `on_failure`; no unknown fields) and judges nothing
itself. Old one-leg missions are one-brick flows (spawn → goal).

- **API:** `StartFlow(flow, scenario, seed)`, `StartMission(spawnId, goalId, scenario, seed)` (builds a one-brick
  flow), `Abort()`, `Restart()`, `ReturnToSetup()`; `State`,
  `LastError`, `LastResult`, `DistanceToGoal`, `Elapsed`; events `StateChanged` and `MissionFinished(MissionResult)`.
- **Start sequence:** wait for the 10 Hz grid, reset to the spawn (like `/sim/reset`), load the scenario (no scenario =
  `empty_street`), cancel a stale mission left in the stack, then call `/mission/start` with the flow JSON; `Running` begins when the
  service accepts it (a flow does not publish `/goal_pose` itself, the mission manager does). A failed start (including
  a rejected mission) goes back to `Setup` with `LastError`.
- **Following the flow:** while `Running` the controller follows the latched `/mission/state` (`MissionFlowClient`):
  current brick, per-brick status and the current target (shown as the goal on the minimap and the markers). The
  document ends in `succeeded` (outcome `Reached`), `partial` (`Partial`: some bricks were skipped under the skip
  policy), `failed` (`Failed`) or `cancelled` (`Aborted`). The recorder cuts the run statistics into legs at brick
  changes. A lost ROS connection fails the flow (`Failed`, "ROS connection lost").
- **ROS offline:** a one-brick flow keeps the legacy path (reset, scenario, `/goal_pose`, `MissionEvaluator` judges
  goal reached from ground truth, as before). A multi-brick flow is refused at start ("needs the ROS stack"), because
  only the mission manager can sequence it. The setup overlay shows the same reason.
- **Goal reached:** judged from ground truth, independent of the stack: the robot is within `goalTolerance` (0.5 m) of the
  goal and at rest (below 0.05 m/s for 0.5 s); this judges the legacy one-brick path only, a flow ends with the
  manager's end state. Timeout (`timeout`; for a flow the allowance **per driving brick**, and the overall timeout adds
  every Wait): 2400 sim seconds in CitySim, where the longest spawn→goal pair is about 520 m apart in a straight line
  (East→West, 324 m, took 783 s), and 300 s in CityTest. **Esc** or `Abort()` ends the mission as
  `Aborted` and returns to `Setup`; a flow also calls `/mission/cancel`. The overall timeout cancels the flow too and
  ends it as `TimedOut`. Esc during the start sequence cancels the start (back to `Setup`, `LastError` = aborted).
- **`/drive_cmd` gate:** with the controller in the scene, `/drive_cmd` reaches the robot only while `Running`
  (`DriveCommandSubscriber.AcceptCommands`). A minimap goal outside a mission is still published, but the robot does not
  drive. The keyboard always works, so without ROS you can start a mission, drive with WASD and still get goal detection.
- **Goal publisher:** `/goal_pose` is published only through the shared `GoalPublisher`, used by the minimap and the
  legacy mission path. Any `/goal_pose` cancels a mission in the stack, so `MissionController` holds the minimap click
  lock (`LockGoalClicks`/`UnlockGoalClicks`, owner-keyed) for the whole flow and releases it on every exit; the minimap
  ignores goal clicks meanwhile. Flow targets reach the minimap through `GoalPublisher.NotifyGoal` (no publish). The minimap shows mission goals ("from mission") and the selection in the setup overlay (#57). Cyclists that finished their route are hidden on the minimap.
- **Setup overlay** (`MissionSetupPanel` in `OverlaySlot` of the HUD, model in `Scripts/Mission/MissionSetupModel.cs`):
  shown at Play start and on every return to `Setup` (unless Free drive was chosen; it lasts until the next mission
  starts); hidden while `Running`. It no longer shows after `Reached`/`TimedOut` (the result panel does). **Free drive**
  hides it for keyboard driving. **O** hides and shows it in `Setup` (not while a mission is starting or running, not
  while typing the seed).
  - **Flow editor:** the overlay replaces the old spawn/goal dropdowns. The setup map picks the **start** first (a flow
    starts with a click on the map; the pose also doubles as the spawn). Below the map, a brick strip (Start card, then
    one card per brick, `+` to append) with a palette for the four kinds, per-brick editors (target pick on the map or
    a named location, wait seconds), move up/down and remove. Further fields: failure policy (`abort`, `skip`, `retry`
    with N retries), Scenario ("none" = `empty_street`) and Seed (default 42). The seed feeds `SimRandom` (sensor noise
    and scenario jitter): the same inputs give the same run. Start is disabled with the validation message from
    `MissionFlow.Validate` (no start, no Go to, wait <= 0, consecutive targets closer than `MinSeparation`, more than 12
    bricks, retries out of range) or for an invalid seed. A ROS line shows the connection state. The map draws the start
    and numbered targets (`MissionFlowOverlay`).
  - **Expanded map:** a click on the small setup map (or its `+` corner button) enlarges it to a square of 90 % of the
    canvas's shorter side above a dim backdrop, centred on the clicked point at a 120 m view. There the wheel zooms about
    the cursor (down to 10 m), right or middle drag pans (both clamped to the map), and a left click or drag picks for the
    Start card or a selected Go to (map) brick as below, after which the map collapses (`collapseAfterPick`). With another
    brick selected a click only shows the note. **Esc** (while expanded only, a running mission still aborts on it), a click
    on the backdrop or the `X` button collapses it and resets the zoom. The small map always shows the full view.
  - **Map picks:** click sets the point, drag sets the heading. The pick snaps
    to the nearest point within 5 m whose 0.45 m footprint disc lies on allowed zones (sidewalk, marked crosswalk,
    island, bridge), otherwise it is refused. Without zone data it is accepted unchecked. A picked pose has the id
    `map:x,y,yawDeg` (0.1 m, 1 degree), used as `SpawnId`/`GoalId` in `missions.jsonl`, the result and the history. Named
    `SimLocations` stay selectable. `GoalId` of a flow is its last target (Return to start = the start id).
  - **`PreviewSpawn(spawnId, seed)`** moves the robot to the selected spawn (a reset without a mission) on open in
    `Setup` and on every spawn change (from `Finished` the change returns to `Setup` first). The preview isn't recorded;
    Start does its own grid-aligned reset with the chosen seed. Start hides the overlay; a failed start brings it back
    with the error in red.
- **Result panel** (`MissionResultPanel` in `OverlaySlot`, formatting in `Scripts/Mission/MissionResultFormatter.cs`):
  shown after a mission that ended on its own (`Reached`/`Partial`/`Failed`/`TimedOut`), not after Abort (which goes straight to Setup) or a
  failed start. It shows the outcome, spawn → goal, durations, distance, path efficiency, speeds, collisions and the
  optional groups that carry data, the trace in a square window around the route (a margin, at least one 50 m chunk) over
  the minimap backdrop at its true aspect (zones or city image, clipped; neutral background without it), and the last
  5 runs of the same spawn → goal pair from `missions.jsonl` (aborted runs left out, the current run highlighted; a note
  when there is no data). A flow result adds a **legs** block (one row per driving or waiting brick: type, target,
  status, duration, distance, final distance), the trace window fits all targets, targets are drawn as numbered
  diamonds (number = brick number) joined by status-coloured dashed connectors, and the history is the **flow
  history**: the last runs with the same `flow_signature` (start id, brick kinds, targets and wait seconds; not
  policy, scenario or seed) instead of the spawn → goal pair. Buttons: **New mission** (back to `Setup`) and **Free drive** (hides the panel). **O** hides and
  shows it while `Finished`; **Esc** = New mission. It holds the `HudInput` gate while visible.
- **Run statistics** (#55): `MissionStatsRecorder` (next to the controller; maths in `Scripts/Mission/MissionStats.cs`)
  fills `MissionResult` while a mission runs. Units: metres, m/s, radians, map frame (ROS FLU); all values are finite,
  and a `has_*` flag says whether a group (`clearance`, `grid`, `localization`, `zone`) carries data (0 otherwise).
  - **Path:** `driven_m` is the sum of the ground-truth sample distances, `straight_m` the distance from the first
    `Running` sample to the final pose, `path_efficiency` = `straight_m / driven_m` (0 below 1 cm driven),
    `avg_speed_mps` = `driven_m` / sample span, `max_speed_mps`. `trajectory` holds a map-frame point every 0.25 m
    driven plus the last one.
  - **Collisions:** `collision_events` are the raw `/sim/collisions` events, `collisions` merges events of the same
    object within 0.5 s of each other (sliding window) into one contact; `max_collision_impulse` in N*s.
  - **Clearance:** `dynamic_min_m` is the minimum distance from the robot footprint (0.66 x 0.54 m, centred 0.245 m
    ahead of `base_link`) to a cyclist's circle (centre distance minus radius); negative = overlap.
  - **Grid counters:** `steps`, `replans`, `yields` from `/grid_step/state`, counted only after the stack's new-goal
    `HALT` for the mission goal (earlier states belong to the previous goal).
  - **Localization:** `mean/max_position_error_m` and `mean/max_yaw_error_rad` compare each `/pose` (map frame) with the
    ground truth interpolated at the `/pose` stamp (gap at most 0.1 s, history of 128 samples). Only meaningful with
    `localization:=mcl`; with `ground_truth` the error is about 0. Without the stack the group stays empty.
  - **Zone violations** (#109, uses the zone layer of #108): the recorder subscribes to `/map/zones` (needs the map server;
    without it, free drive and the `city` map show "not measured") and checks every sample against the codes under the
    robot. The allowed set is `ZoneCode.DefaultAllowed` and must equal core's `zones.allowed`.
    - `zone_outside_s` / `zone_outside_m` / `zone_excursions` (headline): a sample is outside when any zone cell under the
      0.66 x 0.54 m footprint has a known code that is not allowed. Seconds are sim time, metres the ground-truth driven
      distance (so `zone_outside_m <= driven_m`), `zone_excursions` counts the transitions into the outside state (a start
      outside counts 1).
    - `zone_centre_outside_s` / `zone_centre_outside_m`: the same for the `base_link` centre alone (gross violations).
    - `zone_unknown_s`: time the centre had code 0, or lay outside the window or before a window arrived; this time is
      not counted as outside.
    - `has_zone_data` is true when at least one sample's centre had a code greater than 0; old `missions.jsonl` lines read
      as false.
    - The panel shows "Outside zones: X m, Y s (N x)" in the statistics and a "Zones: centre outside ..., unknown ..."
      line in the optional block, or "not measured". The history row gets "off X m" only when `has_zone_data` is true.
    - Limits: diagonal window corners are coarse and "allowed wins", so small overhangs there are under-reported.
      Core parity in `delivery_bot_evaluation` is a follow-up in delivery_bot_core.
  - **Deterministic vs report-only:** everything above derives from sim time and ground truth and repeats for the same
    inputs. `wall_duration_s` (real seconds) is report-only and varies between runs.
  - **`missions.jsonl`:** one `JsonUtility` line per finished mission, aborted ones included, appended under
    `Application.persistentDataPath` (the recorder's `writeJsonl` toggle turns it off). The line carries the
    `MissionResult` fields (PascalCase `Outcome`, `SpawnId`, `GoalId`, `Scenario`, `Seed`, `SimDuration`,
    `FinalDistanceToGoal`, then the snake_case statistics and `trajectory` as `[{"x":..,"y":..}]`). Flows add
    `flow_signature` (empty for one-leg missions) and `legs` (per brick: `index`, `type`, `target_id`, `status`,
    `sim_duration_s`, `driven_m`, `final_distance_m`, `steps`, `replans`, `yields`, `message`, target position); old
    lines without them read as one-leg missions. The `Outcome` values are `Reached`, `TimedOut`, `Aborted`, `Failed`,
    `Partial`.
  - **Relation to core#23:** where metrics overlap, the definitions of `delivery_bot_evaluation`'s metrics
    recorder are the same, and so are the flattened leaf key names (except `collisions` = core's `collisions.count` and
    `localization_count` = core's `localization.count`); `FinalDistanceToGoal` corresponds to core's `goal_error_m`. The goal
    tolerance differs (core 0.25 m, `MissionEvaluator` 0.5 m), so core's `success` and `Reached` can disagree.
- **Keyboard block:** `HudInput` is an owner-keyed gate. While the setup overlay or result panel is open, all keys (driving, `V` `L` `M` `N` `C`
  `P` `F`) are blocked; `MissionController` also blocks them while a mission is starting (until `Running`). **Esc** is never
  blocked.
- **Checks:** the component's context menu has "Start test mission (first spawn → first goal)" (from `Finished` it
  returns to `Setup` first; while a mission runs it only warns), "Restart mission", "Return to setup" and "Abort mission"
  (each warns with the state when rejected). On `MissionRestartCheck` there is "Run restart determinism check" (run it
  without the stack publishing `/drive_cmd`). The Inspector doesn't show `State`; read it from the console lines
  `[Mission] Running: Spawn_West → Goal_Bakery, scenario empty_street, seed 42, ...` and `[Mission] Finished: Reached in
  99.8 s sim time, ...` (`Aborted` adds "; returning to Setup"). A failed start logs `[Mission] Start failed: <reason>`.

- **Restart note:** the mission manager comes with the core pin (delivery_bot_core#22). After a pin bump, recreate the
  ROS container (`docker compose -f docker/compose.yaml up -d --force-recreate`, it rebuilds on start); a stack that was
  not recreated has no `/mission/start`, so flows fail to start.

## Project layout

```text
Assets/
  DeliveryBot/
    Scripts/Locations/  SimLocations: spawn and goal points of the city (`City/Waypoints`)
    Scripts/Mission/    mission logic (state machine, evaluator, result, stats, geometry, sensor grid, MissionSetupModel, MissionResultFormatter, MissionHistory, MissionTraceGeometry, MissionFlow, MissionStateDoc, MissionFlowOutcome); MissionController and GoalPublisher live in Scripts/
    Scripts/      MissionMarkers (3D spawn/goal markers on layer SimOverlay), SimOverlayLayer (camera culling), Mission/MissionMarkerLogic (visibility rules), MissionSetupPanel (flow editor), MissionFlowClient (/mission/* ROS client), MissionFlowHud, FlowBrickStrip, MissionFlowOverlay, MissionResultPanel + MissionTraceGraphic (result panel), MissionStatsRecorder (run statistics, missions.jsonl), HudInput (keyboard block for overlays and missions)
    Scripts/      DeliveryBotDrive (Ackermann drive), DeliveryBotKeyboardDrive, SensorPoseRandomizer, LinkCollisionReporter,
                  RosClockPublisher (/clock), RosBridgeStatus (connection state)
    Editor/       DeliveryBotSetupWindow (Tools > Delivery Bot > Setup: URDF import + robot configuration)
                  MissionResultPanelPrefabBuilder (Tools > Delivery Bot > Build Mission Result Panel)
      MapExport/  Tools > City > Export Occupancy Map: static city → map.pgm + map.yaml (+ benchmark tiles), or chunked
      OsmCityImporter  Tools > City > Import OSM Map: OSM snapshot → generated city (CityImport)
    Tests/Editor/ EditMode tests (Window > General > Test Runner), e.g. map frame conversion
    Scenes/       CitySim.unity: main scene (Augsburg city centre from OSM), only build scene
                  AugsburgKoeSim.unity: CitySim copy with the augsburg_koe city (same area, newer OSM snapshot)
                  Augsburg_largeSim.unity: CitySim copy with the augsburg_large city (1482 × 1108 m, 14 waypoints)
                  Augsburg_oldtownSim.unity: CitySim copy with the augsburg_oldtown polygon city (12 waypoints)
                  CityTest.unity: the hand-built city (`City.prefab`) with the old scenarios
                  DriveTest.unity: walled test ground with one robot, for drive and sensor tests
    Prefabs/      DeliveryBot.prefab
    Materials/    ground and wall materials, Floor and Rubber physics materials
  URDF/
    delivery_bot/ URDF package (urdf/, meshes/, package.xml, README.md with the robot description)
docker/                         simulation layer on the core dev image (Dockerfile, compose.yaml, compose.ports.yaml for macOS/Windows without host networking)
ros2_ws/src/delivery_bot_core/  shared submodule: robot description + navigation packages
scripts/                        check_urdf_sync.sh, check_core_build.sh, fetch_osm.py (OSM snapshot)
Assets/City/                    City.prefab (hand-built), Osm/<name>/ (area.json + snapshot), <Name>/ (generated city), Surfaces/, LICENSES.md
```

## The robot in the simulation

Robot details (frames, masses, actuators, sensor poses) are in
[Assets/URDF/delivery_bot/README.md](Assets/URDF/delivery_bot/README.md). The simulation uses them as follows.

### Geometry and drive

Measured from the imported model at start-up:

| | Value |
| --- | --- |
| Wheelbase | 0.49 m |
| Track width (front and rear) | 0.485 m |
| Wheel radius | 0.085 m |
| Top speed (35 rad/s hub motors) | 2.98 m/s; commands are limited to 2.0 m/s forward and 0.6 m/s in reverse |
| Max steering angle (bicycle model) | 21.4°; inner wheel 26°, outer wheel 20° |
| Min turning radius (rear-axle centre) | ≈ 1.25 m |
| Total mass | ≈ 29 kg |

`DeliveryBotDrive` takes a forward speed and a steering angle (`SetCommand`). It sets **Ackermann** angles on the
two steering joints and a matching speed on each of the four driven wheels. `/drive_cmd` maps onto it directly
(speed and bicycle steering angle). Collisions of any link are reported through `DeliveryBotDrive.Collided`.

The drive behaves like the robot's motor controllers, so wheel odometry can follow it (#80):

- **Speed ramp:** speed changes are ramped (`maxAcceleration`, `maxDeceleration`; 0 = off). Stops therefore take
  a little longer than the command: about 6 cm from 0.6 m/s, about 17 cm from 1 m/s.
- **Front wheel speeds:** they follow the *measured* steering angles, plus the rolling that the steering rotation
  forces on each tyre (its contact point sits 4.45 cm outboard of the steering axis).
- **Steer before drive:** from standstill the drive waits until both front wheels are within 5° of their targets,
  at most 0.5 s (`steeringStartTolerance`, `steeringStartTimeout`).

Without these, the left servo stalled at full lock when reversing, and instant stops made the robot slide.

**Wheel contact (#81):** each wheel collides as a sphere of the wheel radius (0.085 m). The setup window replaces
the importer's convex cylinder hulls, because PhysX simplifies a hull to a polygon and the wheels rode up on its
facets as speed rose. The encoders under-read by 2.4 % at 1 m/s and up to 4 % at 1.5 m/s. With spheres, the
rolling radius is within 0.1 % at 0.3–1.5 m/s, and `slip_probe.py` is within 0.1 % on every profile. The OSM city has
no curbs: sidewalk slabs top out 4 mm above Unity Y = 0 (street 2 mm, crosswalk 3 mm), so all drivable surfaces are level.

**Manual driving:** press Play and use **W/S** or **↑/↓** for throttle and **A/D** or **←/→** for steering
(`DeliveryBotKeyboardDrive`). It only sends commands while a key is held, so it doesn't fight commands from ROS.

| Joint | Drive in Unity |
| --- | --- |
| Steering (servo) | position: stiffness 1000, damping 50, force limit 5.9 Nm, slew limit 7 rad/s |
| Wheels (4 hub motors) | velocity: damping 10, force limit 10 Nm; parking brake on the rear wheels at standstill with a zero command (position hold, stiffness 10 Nm/°; the front wheels stay free for the steering); speed ramp 1.5 m/s² up, 3.0 m/s² down (hub-motor controller, below the grip limit of 6.4 m/s² on the slabs, see [Wheels, payload and ground](#wheels-payload-and-ground)) |
| Suspension (passive) | spring: 333 Nm/rad front, 210 Nm/rad rear, damping 10 |

Physics runs at 50 Hz (`Fixed Timestep` 0.02 s in `ProjectSettings/TimeManager.asset`, 12/4 solver iterations). Unity frames: robot forward = +Z,
left = −X, up = +Y. `base_link` origin = ground point under the rear-axle centre. Joint signs follow the URDF:
positive steering = left turn, positive wheel speed = forward.

### Wheels, payload and ground

The wheels are spheres with the `Rubber` physics material (friction 1.0 / 1.0, Multiply). PhysX takes the Multiply mode
over Average, so the effective friction is the ground's value. Colliders without a material use Unity's default
(0.6 / 0.6 Average) and behave the same way.

| Ground | Static / dynamic friction |
| --- | --- |
| DriveTest floor | 0.8 / 0.75 |
| City asphalt (street) | 0.75 / 0.7 |
| City concrete slabs (sidewalks) | 0.7 / 0.65 |
| Augsburg: sett (cobbles) | 0.65 / 0.6 |
| Augsburg: grass | 0.55 / 0.5 |
| Augsburg: bare ground | 0.6 / 0.55 |
| Augsburg: bridge deck, curb material (no curb faces are generated any more) | 0.7 / 0.65 |
| Augsburg: crosswalk paint | 0.65 / 0.6 |
| Augsburg: obstacles (buildings, walls, furniture) | 0.6 / 0.6 |
| Other colliders (default material) | 0.6 / 0.6 |

The brake ramp (3.0 m/s²) stays below the lowest limit, on grass: dynamic friction 0.5, about 4.9 m/s² (0.5 × 9.81).

**Payload:** the Setup window has a `Payload (kg)` field (default 0, range 0–10, sim only). **Configure** adds a uniform
box in the cargo bay to `base_link` (mass, centre of mass and inertia). The robot weighs 29.531 kg at 0 kg; the URDF is unchanged.

**City surfaces:** **Tools > City > Build Surfaces** generates large light-grey concrete slabs (sidewalks), dark asphalt
(street) and white crosswalk paint (textures, materials and physics materials in `Assets/City/Surfaces`) and assigns them
in `City.prefab` by object name. Geometry and collider shapes stay as they were (only the Plane and Block colliders get
physics materials), so the occupancy map doesn't change. The crosswalk paint is visual only: the crosswalks have no
collider, so the tyres touch the asphalt underneath. Re-running the tool is safe. The catalog (`SurfaceCatalog`) also lists the
tram surfaces, all generated and seeded: `TramBed` (256 px, 3 m tile, worn dark concrete, non-directional) and `Rail` (128 px, 1 m
tile, brushed steel) keep their friction, and `TramBody` (512 px, window band, livery stripe, doors, skirt; seamless horizontally),
`TramRoof` (256 px) and the plain dark `TramDark` are the tram vehicle materials (no physics). On a fresh checkout the first run
leaves the legacy material slots empty and a second run settles them; after Build Surfaces, re-import the city so that the prefab
links the tram materials.

### OSM city import and chunked map

The Augsburg city centre (about 620 × 290 m) is generated from OpenStreetMap data. An area is one folder
`Assets/City/Osm/<name>/` with `area.json` (bbox, origin, query file name), the Overpass query and `overrides.json`.

**New map from a geojson.io rectangle (default path):** draw the area on [geojson.io](https://geojson.io), save the
`.geojson`, open **Tools > City > New Map from GeoJSON**, pick the file, check the name (lowercase `[a-z0-9_]`) and the
preview (bbox, size, chunk count, warnings), and press **Create map**. The window runs steps 1, 2 and 4 below:

- it writes the area folder: the bbox and the origin (the bbox centre, rounded to 5 decimals), the Augsburg query as
  the template, and an empty `overrides.json`. With *Overwrite*, an existing `overrides.json` is kept.
- it fetches the snapshot from Overpass in C#, with the same bytes as `fetch_osm.py`.
- it imports the city.
- it exports the chunked map with zones from a temporary empty scene into `Build/maps/<name>/` (git-ignored). Your
  open scenes are restored afterwards and nothing is saved.

A failed step stops the run and names the step. The public Overpass servers are often busy: HTTP 429/502/503/504, an
HTML error page instead of JSON, network errors and timeouts are retried with backoff (5 s up to 60 s). The retries
rotate between overpass-api.de and the mirrors overpass.private.coffee and overpass.kumi.systems, for up to 15 min; the
progress bar shows the server and the attempt. If it still fails, run again later with *Overwrite*. Sides over 1.5 km ask for confirmation. The rest stays manual, and the window prints it
as a checklist: a scene with the city prefab and the `SimMapLoader` map name, spawn and goal locations,
`Assets/City/LICENSES.md`, and steps 5–6 below. `OsmAreaWizardWindow.RunFromCli` and `CliStatus` drive the same run
without the window. For CLI runs no open scene may have unsaved changes.

The single steps by hand:

1. `scripts/fetch_osm.py Assets/City/Osm/<name>` writes `snapshot.osm.json` (Python 3 standard library, stable
   formatting; the snapshot is committed, so imports don't need the network). Write `area.json` by hand for this path.
2. **Tools > City > Import OSM Map** builds `Assets/City/<Name>/` (a prefab plus `Generated/` meshes) from the snapshot:
   surfaces (street, sidewalk, sett, grass, ground, water, bridge decks, crosswalks), buildings, walls, trees
   and furniture, cut into 50 m chunks. The import is deterministic and updates the generated assets in place.
3. **Tools > City > Build Surfaces** only when the surface catalogue (textures, physics materials) changed.
4. **Tools > City > Export Occupancy Map** with mode *Chunked (50 m)* and the area folder writes `map.yaml` (index),
   `coarse.*` (0.25 m, whole area) and `chunks/rRR_cCC.*` (50 m, 0.05 m, only chunks with content).
5. Copy the folder to `delivery_bot_core/delivery_bot_map_server/maps/<name>/` in the core repo.
6. Open the core PR and bump the pin after the merge. The format, the
   `/map` window and loading by name are described in the
   [map server README](ros2_ws/src/delivery_bot_core/delivery_bot_map_server/README.md), the coarse search in the
   [planner README](ros2_ws/src/delivery_bot_core/delivery_bot_planner/README.md). They aren't repeated here.

Buildings are solid for the map: besides the hollow wall colliders they get a collider-only fill slab. Tree crowns and
water are not obstacles.

**Polygon areas (`osm-polygon-area`):** `area.json` may have an optional `"polygon"` key, an open ring of
`{"lat", "lon"}` points (at least 3 distinct; a repeated closing point is accepted and dropped). **New Map from GeoJSON** accepts a
non-rectangular polygon and writes it open next to the bbox (the bbox of the polygon); an axis-aligned rectangle writes no polygon key. Without the key the area is the whole bbox, as before. The polygon is projected with the
area's origin and turned into a chunk mask (`AreaMask`, `ChunkGrid.Mask`):

- **Chunk mask:** a 50 m chunk is included only if it lies wholly inside the polygon. The mask is derived from the polygon on every
  import, never stored by hand. The grid stays the bbox grid (rows, columns, origin).
- **Clipping and stray features:** geometry is clipped at the mask. A piece whose bounds centre falls in an excluded chunk is re-homed to
  an included chunk (counted in the summary line below).
- **Mask barrier:** `mask-barrier` collider pieces (0.2 m thick, 0 to 0.5 m high) run on the included side along the mask border and are
  closed at concave corners, so the robot can't leave the area. They are in the occupancy export like any wall.
- **Trams:** tram routes are cut at the mask, so a tram enters and leaves at the mask border and never leaves the mask.
- **Chunked export:** excluded chunks are skipped. `map.yaml` keeps the bbox grid (`rows`, `cols`, origin) and `chunk_files` lists only the
  included chunks; the core treats a missing chunk as unknown, zone 0.
- **Summary:** `import-summary.txt` gets the line `Area mask: included chunks N, excluded M, cut K, re-homed pieces R, unplaced pieces U,
  polygon area A m2`.
- **Known limits:** a bow-tie (self-intersecting) ring is not detected. A hole that straddles a mask seam is dropped with a problem line
  (its text says "crosses the mask border", which also covers seams). Railings may extend up to 2 m past the border. There is no barrier at
  bridge-deck height. The `ImportDeterminismTests` hash pins are verified only on macOS. Loading the zones of `augsburg_oldtown` for the
  census test takes about 130 s idle.

**Classification:** `CityClassifier` maps each OSM element to a class (street, sidewalk, crosswalk, traffic island, tram,
meadow, water, bridge, building, vegetation, barrier, furniture, steps, ...) with one ordered rule table: the first matching
rule wins, specific rules before general ones. Per-element fixes go into the area's `overrides.json`, applied after the
rules: the key is `"type/id"` (`node/123`, `way/456`, `relation/789`), the value a `CityClass` name (case-insensitive) or
`crosswalk` (marked) / `crosswalk_unmarked`; keys starting with `_` are comments. The import writes
`Assets/City/<Name>/import-summary.txt` with the unclassified elements and the problems (bad overrides, skipped pieces).
It changes only when the result changes, so it shows up in the diff of a re-import.

**Crosswalk rule:** crossing ways (`footway=crossing`) and crossing nodes (`highway=crossing`) are classified first. A crossing
is *marked* when `crossing:markings` is present and not `no`, or, without that tag, when `crossing` is `marked`, `zebra` or
`traffic_signals`. A crossing way becomes a 3 m wide strip along the way. A crossing node on a street way becomes a 3 m strip
across that street (skipped when a crossing way already covers it, and reported when it lies on no street). The strips sit
3 mm above Unity Y = 0, above the street (2 mm), so they win the zone raster. Marked crosswalks are zone 4 (allowed),
unmarked ones zone 5, which is forbidden like the street. The robot therefore crosses streets only at marked crosswalks.
To fix a crossing, override it with `crosswalk` or `crosswalk_unmarked`.

**Tram railway:** the `railway=tram` ways (and `light_rail`, `rail`, `tram_crossing`) become a 3.0 m wide **tram bed** at 2.5 mm
above Unity Y = 0 and visual-only **rails** (1000 mm gauge, no collider, below the 0.08 m obstacle band, so the occupancy map
doesn't change). The bed beats street, ground and meadow (2 mm and below) and loses to marked and unmarked crosswalks (3 mm),
slabs, strips, traffic islands and mapped sidewalks (4 mm), so pedestrian surfaces stay on top and a footway crossing the track
remains zone 3. The Augsburg import gives 46 tram beds, 90 rails and 6 routes. `import-summary.txt` lists the pieces, rails,
routes and what was dropped. A `trams` section in `overrides.json` (`{"trams": {"way/123": "exclude"}}`) can steer the routes per way id (values `include`, `exclude`,
`forward`, `backward`, `both`; yard and siding ways have beds and rails but no route unless included). The importer also writes
`Generated/tram_network.json` (routes in map metres with a speed per segment) and puts a `TramNetworkAsset` on the root of
the city prefab, which is how the runtime finds the routes. The routes are derived from the ways: shared nodes are switches
(turns above 35 degrees are not followed), a route must run from one border of the section to another (clipped per segment, not per
node), and a route shorter than 50 m is dropped. Direction comes from `railway:preferred_direction` or `oneway`, otherwise both ways. In
Augsburg there are routes from the west, east and south border, each branching to both other exits; two border stubs under 50 m
were dropped. The zone map shows tram as code 7 (core#91 holds the re-exported Augsburg zones; only street, ground and meadow
cells changed, the occupancy and the allowed area didn't). After a change to the tram beds, re-export the map and update it in the
core again. The minimap colours code 7 in a saturated amber. The bed and rails are textured (`TramBed`, `Rail`); the bed texture has no rail grooves, because the bed UVs follow
the world axes, not the track.

**Bridges (`osm-bridges-tunnels`):** a bridge is a way with `bridge=*` (a deck way). `BridgeModel` finds what lies under it
(a crossing way with a lower `layer`, or water) and picks a mode per bridge:

- **flat** (default): the deck is at street level, as before. Used when only water or a path lies under it (a footbridge over a canal, for example).
- **cutting** (default when a street or rail lies under the deck, for example Gögginger Straße in `augsburg_large`): the deck stays at
  street level and the way below is lowered into a trench under it. The trench gets a floor and 1 m railings along the deck edges over the trench, and 1 m
  collider walls (`cutting-wall`) along the outline edges that no deck covers, so the robot can't drive in. The depth is the clearance.
- **raised** (override only): the deck lies at street height + `height`, with 6 % ramps (`BridgeClearance.MaxRampSlope`) down to grade on
  the approach ways from each bridge end. Junction nodes stay at grade. If the approach is too short for the ramp, the bridge stays flat and
  the `import-summary.txt` problems list says so. The street under a raised deck is removed from the scene. A rail or tram deck, an area or a closed way stays flat (reported in the problems list). Runtime trams and cyclists move at Y = 0 and
  don't follow deck or ramp heights, so keep their routes off raised decks.

The clearance (cutting depth, default raised height) comes from the crossing way with the largest value: Water 2.0 m, Path 2.75 m,
Street 4.5 m, Rail or tram 5.25 m (`BridgeClearance`). A numeric `maxheight` on the way below replaces the table value
(plus 0.5 m), and every `layer` level beyond the first adds 4.5 m.

A `bridges` section in `overrides.json` changes this per bridge. The key is `"way/123"` or `"123"` (any deck way of the bridge), the
value a mode (`"flat"`, `"cutting"`, `"raised"`) or an object with a height in metres (`"depth"` is a synonym, above 0 and at most
30 m; ignored for `flat`):

```json
{"bridges": {"way/123": "cutting", "way/456": {"mode": "raised", "height": 6.0}}}
```

Bad keys, unknown ways, two overrides for one bridge and bad values go into the `import-summary.txt` problems. Tunnels and
underground ways are still dropped by the importer; they don't become surfaces.

Known limits: approach ways of a raised deck get no sidewalk strips; a side street that joins a raised deck mid-deck gets no ramp
(the height step is not reported); the footway ramp ends 2 mm below the flat footway slab; under a deck the lowered pieces
and the cutting floor are cut away, so the floor is only visible from inside the trench.

**Chunked map:** the importer and the export use the same chunk size (50 m) and chunk names. The map server publishes
`/map` as the active window and `/map/coarse` for the whole area (details in the map server README above; core#73).

**Zone layer (#108):** the chunked export also writes where the robot may drive. With *Write zones* on (export window), the
folder gets `zones/chunks/rRR_cCC.{pgm,yaml}` and `zones/coarse.{pgm,yaml}`, and the index lists `layers: [zones]`. The YAML has
`mode: raw`: a pixel value is the zone code, not an occupancy. The raster is built from the `SurfaceGenerator` pieces of the
snapshot, not from colliders. The piece with the highest `TopHeight` wins per cell, and building footprints are forced to code 11.
The codes come from `ZoneCode` (append-only, the core README documents the same table):

| Code | Zone | Code | Zone |
| --- | --- | --- | --- |
| 0 | no data | 6 | traffic island (allowed) |
| 1 | ground | 7 | tram |
| 2 | street | 8 | meadow |
| 3 | sidewalk (allowed) | 9 | water |
| 4 | marked crosswalk (allowed) | 10 | sidewalk bridge deck (allowed) |
| 5 | unmarked crosswalk | 11 | building |

The coarse map takes "allowed wins" per block: one allowed fine cell opens the coarse cell, otherwise a forbidden block takes its
majority code. Otherwise a 2 m crosswalk over a 6 m street would close at 0.25 m and no coarse route could cross the street.
On the stack side (delivery_bot_core, core#65) the map server publishes `/map/zones` (same window as `/map`) and
`/map/zones/coarse`. The costmap makes forbidden codes lethal before the inflation, and the planner's coarse search uses the coarse
zones. The allowed set is the parameter `zones.allowed` (default 3, 4, 6, 10 in `delivery_bot_bringup` `common.yaml`); `/costmap`
and `/planner` must have the same value. `ZoneWaypointCensusTests` checks that every spawn and goal of CitySim,
AugsburgKoeSim and Augsburg_largeSim lies in an allowed zone of its map.
For goals outside the window the planner follows a 2D route on the coarse map and runs the kinematic search only inside the
window (route guide, core#65), which keeps long routes well under the executive's 1 s limit. The step zone check and goal
snapping (a goal on a forbidden cell moves to the nearest allowed one within 5 m) come with core#66 (PR
leonst2/delivery_bot_core#76, not in the current pin yet).
Known limitation: a passage that the 2D route takes but that the robot can't drive with its 1.25 m turning radius makes the
plan fail there (the likely cause of the slow searches before the route guide); the route isn't rerouted around it yet
(core#77).

**Obstacle band (relative to a deck or ramp):** the band is 0.08-0.6 m above Unity Y = 0, except where a walkable top surface lies
above the ground: there it is applied above that surface. Such a surface is a bridge deck (a flat collider group named `BridgeDeck`, which
the importer does for its bridge surfaces, at least 1.5 m above the next collider below, with an empty absolute band) or a sloped
`MeshCollider` (a generated ramp). A flat deck must lie above 0.6 m, a sloped surface above Y = 0, and the surface normal Y must be at least 0.99. The topmost one wins per cell. A parapet or railing on the deck then lies in the band above the deck,
and a roof, a canopy or a building part never qualifies. Cells without such a surface keep the absolute band, so maps without raised
decks export the same bytes as before (same for the 4 mm slabs and the tram beds). Hand-built decks must be named `BridgeDeck` to count.
The probe goes up to 12 m (`MaxSurfaceHeight`). The core's `ground.min_height` (scan filter, 0.08 m) is the same lower edge, measured above the ground under `base_link`, so it follows a deck or ramp like the relative band does.

**Hidden allowed zones:** the chunked export checks the zone pieces and logs
`[MapExport] hidden allowed zone (chunk rRR_cCC): key=way/12 kind=sidewalk zone=3 reason=UnderDeck area=4.25 m2 at (x, y) piece top 0.004 m`
for an allowed piece that the robot could not use: `UnderDeck` (cells under a higher bridge deck) or `Lowered` (below -0.5 m in a
cutting, not under a deck, usually walled off in the pit). The export reads the same `bridges` overrides as the import, so both agree.
Fix it with a `bridges` override (for example `flat` for that bridge) or an `overrides.json` class for the piece, then re-import and re-export.

**Scenes:** `CitySim` is the Augsburg scene (`SimMapLoader` with map `augsburg`, 3 spawns and 3 goals, no scenarios
yet). `AugsburgKoeSim` is a copy of it with the `augsburg_koe` city and map (created with New Map from GeoJSON: same
bbox and origin, snapshot of 2026-12-21, so the same waypoints apply). `Augsburg_largeSim` has the `augsburg_large` city
and map (1482 × 1108 m, 24 × 30 chunks, origin 48.3627 / 10.89751): the six Augsburg waypoints re-projected into its frame plus
eight spawn and goal points in the north, north-west, south-west and north-east, placed on sidewalk with clearance by a
one-off script; mission timeout 6000 s for the longer distances. `Augsburg_oldtownSim` has the `augsburg_oldtown` city (polygon area from an old-town GeoJSON: 821 of the 36 × 40 bbox chunks
included, origin as in its `area.json`), 12 waypoints and a mission timeout of 9000 s; it isn't in Build Settings, its `SimMapLoader` map is
`augsburg_oldtown` (the core map is pending in delivery_bot_core). `CityTest` is the hand-built city with `SimMapLoader` map `city` and the 8 scenarios; it isn't in Build Settings.
`SimMapLoader` calls `/load_map` once per connection, and its map name also filters the scenarios of the mission setup.
The OSM data is © OpenStreetMap contributors under the ODbL (`Assets/City/LICENSES.md`); maps derived from it carry the
same attribution.

### Sensors

| Sensor | Frame | Simulated as |
| --- | --- | --- |
| 2D LiDAR | `lidar_link` | raycast fan, 360°, 1° resolution, 0.1–12 m, 10 Hz → `/scan` *(planned)* |
| Stereo cameras | `stereo_left_camera`, `stereo_right_camera` | Unity cameras, 640×480, 5 Hz → `/stereo/*` (vertical FOV is a 50° placeholder; `ConfigureRobot` sets the rate, because the single-threaded TCP endpoint relays the raw images) |
| Side cameras | `mono_left_camera`, `mono_right_camera` (±21.7° outward) | Unity cameras, 640×360, 2 Hz → `/mono/*` (horizontal FOV is a 1.2 rad placeholder; rate set by `ConfigureRobot` like the stereo rate) |
| IMU | `base_link` | `ImuPublisher` on the robot root: angular velocity and specific force (+9.81 m/s² on z at rest) from the base_link pose of consecutive physics steps (about one step of lag), white noise, constant bias and bias random walk per axis (placeholder MEMS values; `noiseFree` turns them off), 50 Hz → `/imu`. Check: **Tools > Delivery Bot > Check IMU** |
| Radar left/right | `radar_*_link` | frames available in the URDF, not simulated yet |

Sensor rays ignore the robot itself (`Robot` layer). Sensors sit on child "mount" objects under the links, because
the links are ArticulationBodies.

**Stereo cameras** (`StereoCameraPublisher` on the robot root): it adds a Camera to the two `CameraSensor` mounts and
renders both on demand at the configured rate. Resolution, vertical FOV, rate and the optional ground-truth depth are
inspector fields. Both images of a pair carry the same sim-time stamp and are published in the optical frames
(z forward, x right, y down). `camera_info` is exact: zero distortion, `cx = (W-1)/2`, `cy = (H-1)/2`,
`fy = (H/2)/tan(vfov/2) = fx`, and `P[3] = -fx * baseline` on the right camera. Other Unity components read
`LeftTexture` / `RightTexture` (and `PairCaptured`) directly.

**Side cameras** (`SideCameraPublisher` on the robot root): the same render / readback / publish path
(`SimCameraChannel`) on the `CameraSensor` mounts under `mono_{left,right}_camera`. Resolution, horizontal FOV and rate
are inspector fields. `camera_info` has zero distortion and no `Tx` (monocular). Both feeds are registered in
`SideCameraFeeds` for the camera panel.

All cameras capture on the sim-time grid `k / rate` (`SensorCaptureClock`), so at equal rates the side images carry the
same stamp as the stereo pair of the same capture. **Tools > Delivery Bot > Check Cameras** (in Play mode) checks all of
them: poses against the URDF, `camera_info`, the reprojection of known points (≤ 1 px), the optional ground-truth depth
and the shared stamps.

### Re-import the robot after a URDF change

1. Replace the files in `Assets/URDF/delivery_bot/`.
2. Delete the old `delivery_bot` object from the scene.
3. **Tools > Delivery Bot > Setup → Import URDF and configure robot.**

The tool imports with Y-axis settings, removes the URDF Importer's keyboard joint controller, places the robot
and re-saves the prefab.

The same URDF and STL meshes must also go into `delivery_bot_core/delivery_bot/` (commit there, then bump the
submodule), so the TF tree in ROS matches the simulated robot. `scripts/check_urdf_sync.sh` fails CI until both
copies match.

## Legacy (RL)

Before this migration, the robot was trained with Unity ML-Agents (PPO) to drive to a goal (`DeliveryBotAgent`,
`TrainingArena`, `config/delivery_bot_ppo.yaml`, Python trainer in `.venv`). That approach was dropped in favour of
the ROS 2 stack, and the ML-Agents package, code and training config were removed (issue #3). See the git history
before that change for the old setup. A local `.venv/` or `results/` folder from that time is git-ignored and can be
deleted.

## Known limitations

- Masses, inertias and the radar antenna positions are estimates (see the URDF README).
- The camera field of view is a placeholder.
- The `<gazebo>` blocks in the URDF are ignored in Unity.
