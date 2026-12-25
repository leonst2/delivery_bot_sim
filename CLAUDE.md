# CLAUDE.md

@AGENTS.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Unity 6.3 (6000.3.26f1, URP) simulation of the URDF-imported **delivery_bot**. The robot is navigated by a
deterministic, self-written ROS 2 (Jazzy) stack (ROS 2 core only, no Nav2) running in Docker and connected over
ROS-TCP-Connector. It is no longer controlled by Reinforcement Learning. README.md has the architecture diagram, the ROS topic table, the grid-step
loop and the UI layout. Read it first and don't duplicate it here.

**Migration status:** most of the ROS 2 side is still to be built. Work is tracked in GitHub issues #2–#21 and the
*delivery_bot_sim* project. In the README, *(planned)* marks paths that don't exist yet. Check before assuming they
exist. The shared submodule `ros2_ws/src/delivery_bot_core` exists (#6), and so does the ROS 2 container
(#5: core dev image with C++/Python/Rust + this repo's endpoint layer; `docker/sim.launch.py` starts the endpoint and `stack.launch.py sim:=true` from `delivery_bot_bringup`). The stack's
nodes are still stubs that only publish heartbeats, until their core cards land.

## FORGE workflow (Claude Code adapter)

`AGENTS.md` (imported above) has the project context, the Forge settings and the house rules. This section only maps
the harness-neutral contract (`.forge/workflows/README.md`) to Claude Code. It must not redefine phases, task schema or
safety rules.

- **Commands**: `.claude/commands/forge-*.md` → `/forge-brainstorm <topic|#issue>`, `/forge-research <id>`,
  `/forge-plan <id>`, `/forge-validate <id>`, `/forge-execute <id>`, `/forge-status`, `/forge-diff <id>`,
  `/forge-abort <id>`.
- **Subagents**: `.claude/agents/forge-architect.md`, `forge-implementer.md`, `forge-reviewer.md`. Delegate to them with
  the Agent tool as the commands describe. If delegation is unavailable, perform the same bounded role yourself.
- **Rules**: `.claude/rules/forge-workflow.md` (always loaded) and `.claude/rules/forge-plans.md` (loaded for `.forge/**`).
- **Permissions** (`.claude/settings.json`): `deny` blocks edits in the protected paths (submodule, `RosMessages/`,
  `DeliveryBot.prefab`, URDF importer output); push, PR creation/merge and PR/issue comments always ask; read-only
  checks are allowed. Never work around a denied edit (Bash, Unity script); surface it.
- **Plan mode**: Claude Code's built-in plan mode is optional; FORGE plans always live in `.forge/sessions/<id>/plan.md`.
- **GitHub**: `gh issue view <n> --comments`, `gh pr create`. A `/forge-brainstorm` topic may be an issue reference like
  `#42`: read the issue first, link it in the brainstorm's Context section, and prefix the session id with the number
  (`42-minimap-bottom-left`).
- **Usage budget**: hand subagents file paths instead of file contents; keep chat narration short.
- **Legacy**: `.forge/sessions/52-sim-locations/` predates the kit (spec/implementation/test/review files). Leave it as is.

## Commands

There is no linter and no command-line build. Compile errors show up in the Unity console
(`Unity_GetConsoleLogs` via MCP). EditMode tests live in `Assets/DeliveryBot/Tests/Editor` (Test Runner window);
code they test needs its own asmdef, because test assemblies can't reference `Assembly-CSharp-Editor`.

```bash
git submodule update --init --recursive          # shared code (delivery_bot_core)
scripts/check_urdf_sync.sh                       # Unity URDF/meshes == submodule copy (CI too)
scripts/check_core_build.sh                      # colcon build + test of the submodule in its dev image (needs Docker)
git submodule update --remote ros2_ws/src/delivery_bot_core   # bump the pin, then commit the submodule
```

ROS 2 runs only in Docker (there's no native ROS 2 on the host):

```bash
docker compose -f docker/compose.yaml build      # builds the core dev image (submodule) + the sim layer on top
docker compose -f docker/compose.yaml up -d      # endpoint on :10000 (host networking, enabled in Docker Desktop)
docker compose -f docker/compose.yaml -f docker/compose.ports.yaml up -d   # fallback: macOS or Windows without host networking
docker compose -f docker/compose.yaml --profile viz up -d   # + RViz viewer at http://localhost:6080 (noVNC)
docker compose -f docker/compose.yaml --profile viz down    # plain `down` leaves the viz service running
docker compose -f docker/compose.yaml exec ros bash -lc "source /opt/ros/jazzy/setup.bash && ros2 topic list"
docker compose -f docker/compose.yaml run --rm ros bash -c "cd /ws && colcon test && colcon test-result --verbose"
docker compose -f docker/compose.yaml exec ros bash -c "source /ws/install/setup.bash && ros2 run delivery_bot_bringup health_check"
docker compose -f docker/compose.yaml down       # named volumes keep the workspace build cache
```

**Image split:** the build environment (ros-core + C++/Python/Rust toolchains, ros2_rust overlay, forbidden-package
check) is `delivery_bot_core/docker/Dockerfile` in the submodule. Change toolchains there, in delivery_bot_core.
`docker/Dockerfile` in this repo is only the simulation layer `FROM` that image: ROS-TCP-Endpoint + an entrypoint
that copies `ros2_ws/src` (mounted read-only) into a writable `/ws/src` and rebuilds it incrementally on every
start, so a restart picks up submodule changes. The copy is needed because colcon-ros-cargo makes cargo rewrite
the Rust packages' `Cargo.lock` files on incremental builds. `SKIP_BUILD=1` skips the build. `docker/patches/` holds patches applied to the pinned ROS-TCP-Endpoint at image
build time. `ros_tcp_endpoint-reregister.patch` stops the endpoint from crashing (`InvalidHandle`, then "Connection
refused" in Unity) when Unity reconnects and registers its topics again. `ros_tcp_endpoint-qos.patch` makes the
endpoint's subscribers reliable + transient-local when every publisher of the topic is (see the latched-topics gotcha). `ros_tcp_endpoint-raw-relay.patch` relays ROS → Unity messages as raw CDR bytes instead of deserializing and re-serializing them (large topics held the GIL and delayed `/drive_cmd`). `ros_tcp_endpoint-sender-race.patch` stops a Unity disconnect during a send from
ending the endpoint's executor (`AttributeError` on the sender queue). `ros_tcp_endpoint-remove-subscriber.patch` makes the endpoint honour the connector's `__remove_subscriber` (unknown SysCommands are reported to Unity instead of raising). Rebuild
the image after changing a patch.

## Architecture rules

- **Unity only simulates:** physics, sensors (LiDAR `/scan`, stereo `/stereo/*`, `/imu`, `/joint_states`), state
  (`/ground_truth/odom`, `/clock`) and actuation. `/drive_cmd` (`AckermannCommand`) maps onto
  `DeliveryBotDrive.SetCommand(speed, steeringAngle)`, which does the Ackermann geometry. `/odom` and `odom → base_link`
  come from the stack's odometry. Keep perception, mapping, planning and the grid-step controller out of Unity C#.
- **Navigation logic lives in the shared submodule** `ros2_ws/src/delivery_bot_core`
  ([leonst2/delivery_bot_core](https://github.com/leonst2/delivery_bot_core)), which the physical robot uses too.
  Never fork or copy that logic into this repo, and don't edit files inside the submodule from this repo. Change
  them in delivery_bot_core, push, then bump the pin here. Sim-only differences go only into
  `delivery_bot_bringup/params/sim.yaml` (applied by `stack.launch.py sim:=true`).
- **The ROS description package is named `delivery_bot`**, not `delivery_bot_description`, because the URDF's mesh
  URIs are `package://delivery_bot/...` and Unity imports the same file.
- **Grid-step loop:** halt → perceive → update costmap → (re)plan → move exactly `step_size` (0.5 m) → repeat. A
  step is an arc along the path (min turning radius ≈ 1.25 m), not a turn in place. The loop must be
  deterministic: no randomness and fixed tie-breaking.
- **Frames:** Unity is RUF, ROS is FLU. Convert with ROS-TCP-Connector's `To<FLU>()` / `From<FLU>()`, never by
  hand. All ROS nodes use `use_sim_time:=true` with the `/clock` that Unity publishes. Camera images and
  `camera_info` use the URDF's `*_optical_frame` (z forward, x right, y down), not the body frame of the camera link.
- **Topic names and types** are fixed by the README table. The issues were written against it so they can be
  worked on in parallel. Change the table and the affected issues together.
- **`Editor/DeliveryBotSetupWindow.cs` (Tools > Delivery Bot > Setup)** imports the URDF and configures the robot
  in `ConfigureRobot`: layer, frame-link masses, `DeliveryBotDrive` + `DeliveryBotKeyboardDrive`, and sensor
  mounts. It then re-saves `DeliveryBot.prefab`, so hand edits to those components are overwritten by the next
  Configure. Change the setup code instead.
- **Command sources must not fight:** `DeliveryBotKeyboardDrive` only calls `SetCommand` while a key is held (plus
  one stop on release). Any new command source should behave the same way, or own the drive
  exclusively. `DriveCommandSubscriber.AcceptCommands` gates `/drive_cmd`; `MissionController` owns it
  (closed outside Running). `/goal_pose` is published only through `GoalPublisher` (minimap and legacy mission path share
  it). Any `/goal_pose` cancels a running mission in the core's manager, so `MissionController` holds the owner-keyed
  `GoalPublisher.LockGoalClicks` for a whole flow (minimap goal clicks ignored); release it on every exit path. A flow
  is started and cancelled only through `MissionFlowClient` (`/mission/start`, `/mission/cancel`, `/mission/state`);
  the mission JSON is the core's strict format (`MissionFlow.ToMissionJson`: no unknown fields, invariant culture), so
  change it together with the core. Flow targets reach the UI via `GoalPublisher.NotifyGoal` (no publish). Details in
  the README's mission controller section.
  Keyboard input goes through `HudInput` (owner-keyed block: overlays block while visible, `MissionController` while
  starting); new key readers must check `HudInput.KeyboardBlocked`, Esc excepted.
- **Static map export** (`Editor/MapExport`, Tools > City > Export Occupancy Map): every enabled, non-trigger
  collider outside the `Robot`/`Dynamic` layers is static map content. Anything that moves (cyclists, pedestrians)
  must be on the `Dynamic` layer (9). Obstacle band is 0.08–0.6 m above Unity Y = 0, so the 4 mm sidewalk
  slabs (no curb faces) stay drivable. Where a bridge deck (flat collider group named `BridgeDeck`, hand-built decks too) or a sloped
  `MeshCollider` ramp lies above ground, the band is relative to that top surface; without one it stays absolute. The city root stays at the world origin (map frame origin = Unity world origin). The chunked mode writes
  50 m chunks plus a 0.25 m coarse map.
  The zone layer (`zones/`, #108) comes from `SurfaceGenerator` pieces, not colliders. Zone codes (`ZoneCode`) are append-only and
  documented in the README and in core; `zones.allowed` must stay equal in `/costmap` and `/planner`.
- ML-Agents is gone (#3). Don't reintroduce `Unity.MLAgents` types.
- **Scenes:** `Scenes/CitySim.unity` is the main scene (the Augsburg city from OSM, UI, dynamic objects) and the only one
  in Build Settings. `Scenes/AugsburgKoeSim.unity` is a CitySim copy with the `augsburg_koe` city (made with New Map from
  GeoJSON, same area and waypoints, newer snapshot; not in Build Settings). `Scenes/Augsburg_largeSim.unity` is a CitySim copy with
  the 1.5 × 1.1 km `augsburg_large` city (own origin, 14 waypoints, timeout 6000 s; not in Build Settings). `Scenes/Augsburg_oldtownSim.unity` is a CitySim copy with the polygon-area `augsburg_oldtown`
  city (821 chunks, 12 waypoints, timeout 9000 s, map `augsburg_oldtown`; not in Build Settings). `Scenes/CityTest.unity` is the hand-built city (`City.prefab`) with the old scenarios.
  `Scenes/DriveTest.unity` is a walled `TestGround` with one robot for quick drive/sensor tests. The setup window
  creates/opens it and imports the URDF into it. The robot reaches CitySim only as a `DeliveryBot.prefab` instance.

## Gotchas

- **URDF package root:** the importer resolves `package://delivery_bot/...` relative to the folder that contains the
  `.urdf`. `PrepareUrdfForImport` therefore writes `Assets/URDF/delivery_bot.import.urdf` next to the package
  folder and imports that copy (git-ignored). Don't move the URDF out of `delivery_bot/urdf/` without checking this.
  `Assets/URDF/Materials`, `Assets/URDF/meshes` and `meshes/*.asset|*.prefab` are importer output that the
  prefabs reference. Never delete them.
- **Same URDF on both sides:** `delivery_bot_core/delivery_bot/{urdf,meshes}` (read by the stack's own
  `description_publisher` for `/tf_static`) must stay byte-identical to `Assets/URDF/delivery_bot/{urdf,meshes/*.stl}`, or the ROS TF tree
  won't match the simulated robot. `scripts/check_urdf_sync.sh` enforces this in CI. After a URDF change, update
  both repos.
- **Latched topics and the endpoint:** the endpoint's subscribers pick reliable + transient-local only if every publisher of
  the topic offers it and one exists within 3 s of Unity's registration (`ros_tcp_endpoint-qos.patch`, decision in the endpoint
  log); if every publisher is best-effort they switch to best-effort instead (so `/stereo/disparity` and `/perception/side_points` reach Unity; same 3 s window); otherwise they stay volatile, so a latched sample (`/safety/state`, `/health`, `/grid_step/state`, `/mission/state`) is
  missed until the endpoint restarts or the topic registers again. The image must be rebuilt after changing the patch.
- **Latched topics and the CLI:** `/grid_step/state`, `/robot_description` and `/tf_static` are transient-local.
  `ros2 topic echo` without `--qos-*` flags matches that. Overriding only `--qos-durability` falls back to
  best-effort and never receives the latched sample.
- **Camera rates:** `ConfigureRobot` sets stereo 5 Hz and side 2 Hz to keep the endpoint below saturation (10 Hz caused watchdog stops); hand edits on the prefab are overwritten.
- **Frame-only links** (sensor and optical frames) have no `<inertial>`, so Unity would give each one 1 kg. The
  setup window sets them to 0.01 kg.
- **Sensors go on child "mount" objects** under the links (for example `LidarSensor`). The links are
  ArticulationBodies, so you can't move their transforms at runtime.
- **The importer's `Controller` component** (keyboard joint control) overrides the drive settings in `Start()`. The
  setup window removes it; keep it removed.
- **Wheel colliders are spheres (#81):** `ConfigureRobot` replaces each wheel's convex mesh hull (importer output)
  with a `SphereCollider` of the wheel radius. The polygonal hull made the wheels ride up with speed (encoders
  −2.4 % at 1 m/s). Configure overwrites hand edits. A fresh URDF import brings the hulls back until Configure runs.
  Configure also saves the configured instance as the prefab, so scene overrides on the DriveTest robot (for
  example `drawDebugRays`) end up in `DeliveryBot.prefab`. Check the prefab diff after Configure.
- **Drive dynamics (#80):** `DeliveryBotDrive` ramps the speed (1.5 m/s² up, 3.0 m/s² down), so a stop coasts
  v²/6 m. From standstill it holds still until the steering is within 5° (at most 0.5 s). With a zero command at
  standstill a parking brake holds the rear wheels (rear only, see below; #108 T14). The front hub motors
  follow the measured steering angle and rate. Both front wheels sit 4.45 cm outboard of their steering axes, so
  motor force or braking against the steering rotation overpowers the 5.9 N·m servo, which then stalls at a lock
  when reversing. Keep these when touching the drive. `slip_probe.py` (core odometry scripts) measures it.
  Tyres use `Rubber` (1.0, Multiply), so the ground material's friction is the effective value (Floor 0.8 / 0.75,
  asphalt 0.75 / 0.7, slabs 0.7 / 0.65, default colliders 0.6 / 0.6; the table is in the README). Floor was retuned to
  keep 0.8 / 0.75. Session 80 assumed 0.9 (≈ 8.8 m/s² grip), which was off.
- **Payload:** `ConfigureRobot` writes mass, COM and inertia of `base_link` (URDF + box payload, `PayloadMass`), because
  `UrdfInertial` re-applies COM and inertia at Play. The URDF mass isn't stored, so `DeliveryBotSetupWindow` keeps it
  as a constant (15.497 kg) and Configure never accumulates. Payload 0 restores the URDF values.
- **OSM city (#103):** a new area starts with **Tools > City > New Map from GeoJSON** (geojson.io rectangle → area folder, C# fetch with the same bytes as `fetch_osm.py`, import, export to `Build/maps/<name>/`). `Assets/City/Osm/<name>/` (`area.json`, `snapshot.osm.json`, `overrides.json`) → **Import OSM Map**
  → `Assets/City/<Name>/` (README: [OSM city import](README.md#osm-city-import-and-chunked-map)). A re-import updates
  the generated assets in place (GUIDs stay stable). Never edit `Assets/City/<Name>/Generated` or the generated prefab by
  hand, change the importer or the snapshot. Classification is one ordered rule table in `CityClassifier` (first match
  wins); fix single elements in `overrides.json`, not in the rules or `Generated/`. Only marked crosswalks are an allowed
  zone, so the robot crosses streets only there (crosswalk rule in the README). The chunk size (50 m) is shared by
  importer and export (same EditorPrefs default and `ChunkGrid`), so change both together. Each scene loads its map by name through `SimMapLoader`
  (`/load_map`: CitySim `augsburg`, CityTest `city`) and the name filters the scenarios. OSM data is ODbL: keep
  `Assets/City/LICENSES.md` current and attribute derived maps. Bridges: flat by default, a cutting (deck at street level, trench below with walls) when a street or rail lies under it,
  raised only through the `bridges` section of `overrides.json` (README); tunnels and underground ways are still dropped. The chunked export
  warns about allowed zones hidden under a deck or in a cutting (`[MapExport] hidden allowed zone`). Buildings have collider-only fill slabs, otherwise the
  export sees only a 1-cell wall outline. Chunked export deletes a `map.yaml` in its folder: don't point it at a
  single-file export folder.
- **Polygon areas:** an optional `polygon` in `area.json` gives a chunk mask (only chunks wholly inside); geometry is clipped there, a
  `mask-barrier` wall keeps the robot in, and the chunked export skips excluded chunks (README, OSM city import).
- **Trams:** tram beds (0.0025 m) and rails lie below the 0.08 m obstacle band, so they never change the occupancy map; pedestrian
  surfaces win the zone raster by height (bed under crosswalks 0.003 and slabs 0.004), so zone 7 only appears under bare track. A change
  to the tram beds needs a map re-export and a core update (Augsburg: core#91). Runtime trams (`TramSpawner`, README [Trams](README.md#trams)) are kinematic modules on
  the `Dynamic` layer, stepped from `DynamicObjectSpawner.FixedUpdate` after the cyclists, and cleared with the dynamic objects.
- **City surfaces:** Tools > City > Build Surfaces regenerates `Assets/City/Surfaces` and reassigns materials in
  `City.prefab` by name; it changes no geometry or collider shapes, only their physics materials. The tram materials reach the
  city prefab only through a re-import after Build Surfaces (`TramNetworkAsset` links them).
- **Joint signs:** the importer maps the URDF axes so that the URDF conventions hold (positive steering = left,
  positive wheel velocity = forward). Verified in Play mode: a 15° command gave a 1.91 m turning radius against a
  predicted 1.87 m. `invertSteering`/`invertWheels` exist only as a fallback.
- **Re-running Configure** unpacks the outer prefab instance before re-saving the robot prefab, because Unity can't
  save a nested part of a prefab instance as its own prefab.
- **Package pins** (`Packages/manifest.json`): URDF Importer from git `#v0.5.2`. The template packages are pinned to
  the versions 6.3 resolves. Input System 1.12.0 fails to compile on 6.3 (`BuildTarget.ReservedCFE`), so don't
  downgrade it. `com.unity.ai.assistant` provides the Unity MCP bridge. ROS-TCP-Connector is pinned to `#v0.7.1`,
  which accepts our endpoint v0.7.0.
- **ROS-TCP-Connector setup:** ROS 2 mode is the scripting define `ROS2` (Standalone, in `ProjectSettings`). Without
  it, `TimeMsg`/`HeaderMsg` silently use the ROS 1 layout. The connection settings are in
  `Assets/Resources/ROSConnectionPrefab.prefab`.
- **C# ROS messages:** `Assets/DeliveryBot/RosMessages/` is generated from the pinned `delivery_bot_interfaces`. After a
  bump that changes them, run `Tools > Delivery Bot > Generate ROS Messages` and commit the result. Don't edit it by hand.
- **ROS-TCP-Connector pitfalls:**
  - Publishers must skip publishing while `RosBridgeStatus.IsConnected` is false. The connector queues registrations
    behind queued messages, so anything published while disconnected is rejected with `Not registered to publish topic`.
  - Everything ROS → Unity shares one endpoint send queue, so a large topic (an image) delays `/drive_cmd` past
    `DriveCommandSubscriber.commandTimeout` (0.5 s) and the robot stops. Subscribe to large topics only while shown
    (`CameraPanel` disparity, `MinimapPanel` costmap overlay); the endpoint relays raw bytes (`ros_tcp_endpoint-raw-relay.patch`), so only the bytes queue; unsubscribing removes the endpoint subscriber.
  - Don't use `LastMessageReceivedRealtime` for connection checks: keepalive replies don't update it.
  - The connector logs a lost connection with `Debug.LogError`, so with the Console's Error Pause on, the sim pauses
    when the endpoint stops or is missing at Play. `IsConnected` is stale while paused, because nothing is sent.
  - `ros2 topic list` shows `/clock` as soon as the stack runs, because `use_sim_time` nodes subscribe to it. Use
    `ros2 topic echo /clock` to see whether Unity is publishing.
  - A domain reload during Play clears the connection without reconnecting. After editing scripts, wait for the
    compile before entering Play.
- **Project settings:** physics 50 Hz. The rate is configured only by `Fixed Timestep` (0.02 s) in
  `ProjectSettings/TimeManager.asset`, and `/clock` and the per-step topics follow it. Unity 6 stores it as a rational
  (`m_Count` / `m_Rate`); the exact 0.02 s is `m_Count: 2822400` over 141120000. Editing the value in Project Settings > Time
  writes the truncated `m_Count: 2822399` (0.0199999921 s, about 8 ns of drift per step), so after any change there check
  the file and set `m_Count` back to 2822400 by hand. Solver iterations 12/4,
  `Robot` layer (8) doesn't collide with itself. Sensor rays must exclude the `Robot` layer. Keep Version Control mode on *Visible Meta
  Files* and Run In Background on, since the sim has to keep running while ROS tools have focus.
- **Docker on macOS and Windows:** `network_mode: host` needs host networking enabled in Docker Desktop (Settings →
  Resources → Network). It's on for the Mac. On Windows it needs Docker Desktop 4.34+ and a signed-in account. Tested on
  Docker Desktop 4.100.1 (WSL 2 backend): with "Enable host networking" on, the plain `compose.yaml` makes port 10000
  reachable from Windows (DDS discovery from the host and the viz service are untested). With the setting off or
  unavailable, plain `compose.yaml` leaves 10000 unreachable, so use `docker/compose.ports.yaml`, which publishes 10000.
  In that mode ROS 2 CLI tools only work inside the container. In Git Bash, set `MSYS_NO_PATHCONV=1` (or start the path with `//`) for commands
  that pass a container path as a bare argument, for example `run --rm ros ros2 launch /opt/...`. PowerShell and quoted
  `bash -c` strings need nothing.
- **Docker image base:** the core dev image is `ros:jazzy-ros-core`, not `ros:jazzy`. The ros-base image ships
  `robot_state_publisher` and `kdl_parser`, which the stack must not use, and `check_forbidden_packages.sh` fails the
  image build if any forbidden package is present. Add dependencies to the core Dockerfile; never run
  `rosdep install` in the container, because it could pull a forbidden package back in.
- **RViz viewer (core#6):** the `viz` compose service (profile `viz`) builds the core's `docker/viz/` image: rviz2
  on Xvfb with software OpenGL, served by noVNC on :6080. The config and the `/viz/*` markers live in
  `delivery_bot_viz` in the submodule; change them there. `sim.launch.py` defaults to `viz:=true
  localization:=ground_truth`, because MCL has no `/map` until the map server (core#12) lands, and without
  `map → odom` RViz's fixed frame `map` is empty.
- **Rust in ROS 2:** rclrs comes from crates.io and message types from the `ros-env` crate. Message packages only get
  Rust bindings if they're built with `rosidl_generator_rs` present, which the core image provides in
  `/opt/ros2_rust` (sourced by the entrypoints).

## Working with the Unity MCP tools

- Check compile errors with `Unity_GetConsoleLogs` after editing scripts. The MCP connection drops for about 10 s
  during each domain reload (after a refresh and on entering/leaving Play).
- `Unity_RunCommand` can't do anything that opens a dialog. Delete assets from the shell, then `AssetDatabase.Refresh()`.
- The editor doesn't advance Play mode while Unity is not the focused app (`Time.frameCount` stays put). Bring Unity
  to the front for Play-mode tests.
- Unity only writes ProjectSettings to disk on save. Call `AssetDatabase.SaveAssets()` after changing settings.

## Conventions

- Unity frames: robot forward +Z, left −X, up +Y; `base_link` origin = ground point under the rear-axle centre.
- Namespace `DeliveryBot`, code under `Assets/DeliveryBot/`.
