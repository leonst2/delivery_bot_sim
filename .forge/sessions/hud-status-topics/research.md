# Research — hud-status-topics

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: the status bar subscribes to `/safety/state` and `/health` through pure helpers, and a new endpoint patch makes the
endpoint's subscribers match the publishers' transient-local + reliable QoS, so Unity receives the latched sample.

## Code map

**Unity HUD**
- `Assets/DeliveryBot/Scripts/SimHudStatusBar.cs` — in `Assembly-CSharp`, namespace `DeliveryBot`. It has four serialized `Text`
  fields (connection, grid step, safety, health, lines 14-17) and `SetStatusTextReferences` (19-25). `Start` (27-31) subscribes only
  to `/grid_step/state`. `Update` (33-38) writes the connection text every frame, which allocates only a constant-string
  assignment. `SetSafetyState` / `SetStackHealth` (54-66) are uncalled and prefix "Safety: " / "Stack: ". The placeholders are the
  consts at lines 11-12 and are duplicated as literals in the builder.
- `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs:194-232` — `CreateStatusBar` makes four equal-width segments, each a `Text`
  with `HorizontalWrapMode.Wrap`, default colour from `HudBuilderUtil`. It wires the texts through
  `SetStatusTextReferences`. Colours are not set there, so setting `Text.color` at runtime needs no builder or prefab change.
  `Assets/DeliveryBot/UI/SimHUD.prefab` stays untouched unless the text fields change.
- `Assets/DeliveryBot/Scripts/LidarPanel.cs` — `/safety/state` handling at 105-109 (stores `msg.data`, sets `m_ZoneDirty`).
  `SafetyColor()` (267-273) is a case-insensitive substring match: contains "STOP" → `zoneStop` (red), contains "SLOW" →
  `zoneSlow` (amber), empty → `zoneUnknown`, else `zoneOk` (green). The colours are public fields at 45-49. Its status text
  (324-329) shows `safety: <raw>` or `no /safety/state`. Note that "STOPPED_LATCHED", "WATCHDOG_STOP" match "STOP"; "BLOCKED" and
  "NO_SCAN" match neither and show green today, which is a classification gap a shared classifier would close.
- `Assets/DeliveryBot/Scripts/HudInput.cs` — keyboard owner-keyed block only. Irrelevant: the status bar has no input.
- Other Unity subscribers: `PlanPathOverlay.cs:71`, `MinimapPanel.cs:268-274`, `MissionStatsRecorder.cs:90-94`,
  `MissionFlowClient.cs:38` (its comment at 36 documents the volatile gap), `SimMapLoader.cs:34`, `LidarPanel.cs:100-110`.

**Pure-helper pattern**
- Folder per topic under `Assets/DeliveryBot/Scripts/<Topic>/` with `DeliveryBot.<Topic>.asmdef`
  (e.g. `Performance/DeliveryBot.Performance.asmdef`: `references: []`, `autoReferenced: true`, `noEngineReferences: false`;
  `Assembly-CSharp` picks it up automatically). `PerformanceFormat.cs` is the pure-string example.
- Tests: `Assets/DeliveryBot/Tests/Editor/<Topic>/DeliveryBot.<Topic>.Tests.asmdef` with references to the module +
  `UnityEngine.TestRunner` + `UnityEditor.TestRunner`, `includePlatforms: [Editor]`, `overrideReferences: true`,
  `precompiledReferences: [nunit.framework.dll]`, `defineConstraints: [UNITY_INCLUDE_TESTS]`, `autoReferenced: false`.
  No `Hud` module exists yet, so a new `Scripts/Hud/DeliveryBot.Hud.asmdef` is needed (helpers take plain strings, bytes and
  doubles; no ROS types, so the asmdef needs no connector reference and tests stay trivial).

**Messages (ROS-TCP-Connector v0.7.1, `Library/PackageCache/com.unity.robotics.ros-tcp-connector@56f48c7eb27f/Runtime/Messages/Diagnostic/msg/`)**
- `DiagnosticArrayMsg`: `Std.HeaderMsg header; DiagnosticStatusMsg[] status;`
- `DiagnosticStatusMsg`: constants `OK = 0, WARN = 1, ERROR = 2, STALE = 3` typed `sbyte`; fields `sbyte level; string name; string
  message; string hardware_id; KeyValueMsg[] values`. The level is `sbyte`, not `byte`; a ROS `byte` of 3 fits.
  Namespace `RosMessageTypes.Diagnostic`. Check that the type is registered and available (compiled with the package).

**Core (read-only, `ros2_ws/src/delivery_bot_core/`)**
- `delivery_bot_bringup/delivery_bot_bringup/health.py` — `STALL_TIMEOUT = 1.0` s. `HealthTracker.snapshot` returns one entry per
  expected node, sorted by name. Never-seen → STALE "no heartbeat received yet"; silent > 1 s → STALE "stalled"; otherwise the
  heartbeat status mapped OK/WARN/ERROR (unknown status → ERROR) with the heartbeat's `detail` as message.
- `health_monitor.py` — `HEALTH_QOS = depth 1, TRANSIENT_LOCAL` (reliable by default). `CHECK_PERIOD = 0.1`, `REPUBLISH_PERIOD = 1.0`.
  It publishes when the snapshot changed (so up to 10 Hz while messages change) and at least every 1 s otherwise. The payload is
  a `DiagnosticArray`, `status` carrying name + level + message only (no values, no hardware_id).
- `delivery_bot_safety/src/safety_node.cpp:79` — `/safety/state` publisher `QoS(1).transient_local().reliable()`; published on
  change only via `publish_state_if_changed()` (also once in the constructor, line ~99). Payload `STATE[: detail]`. No periodic
  republish, so a volatile subscriber that joins late sees nothing until the next transition.
- `/safety/stop_zone` has no publisher in the pinned core yet (only an RViz display); the README documents it as latched.

**Endpoint (`/opt/ros_tcp_endpoint/src/ros_tcp_endpoint/` in the container, SHA `54c1a64b` pin in `docker/Dockerfile:12`, upstream main-ros2 = v0.7.0)**
- `ros_tcp_endpoint/subscriber.py` — `RosSubscriber.__init__(topic, message_class, tcp_server, queue_size=10)` builds
  `QoSProfile(depth=queue_size)` (reliable, volatile) and calls `create_subscription(msg, topic, self.send, qos_profile)`. The
  imports already include `QoSDurabilityPolicy, QoSHistoryPolicy, QoSReliabilityPolicy`, which are unused. Each subscriber is
  its own `Node` (`<topic>_RosSubscriber`, `RosReceiver`), so it is a fresh rclpy node in the endpoint's context.
- `server.py:219-232` — `RegisterSubscriber` handler: reuses an existing node, otherwise creates `RosSubscriber` and adds it to
  the executor. It runs on the connection thread when Unity registers (at Play, after Unity connects). The stack is running long
  before that.
- The existing patch `docker/patches/ros_tcp_endpoint-reregister.patch` touches only `server.py` (git-diff format, `--- a/ros_tcp_endpoint/server.py`
  paths relative to the package repo root). `docker/Dockerfile:15-25` copies `patches/`, clones, checks out the SHA, runs
  `git apply <patch>` per patch and deletes the copy. A second patch needs its own `git apply` line (`subscriber.py` and `server.py` hunks
  are disjoint, so order does not matter). Both patches must apply to the pinned SHA; the image must be rebuilt.
- Same-type re-registration keeps the existing node (reregister patch), so the QoS chosen on the first registration persists across
  Unity restarts while the endpoint runs. If the publisher started later than the first registration (stack restarted), the
  endpoint subscriber keeps its old QoS until the endpoint restarts. A volatile subscription against a transient-local publisher
  still connects; a transient-local subscription against a volatile publisher does not (incompatible QoS), hence the "all
  publishers transient-local + reliable" rule.

**rclpy graph queries (Jazzy, probed in the running container)**
- `Node.get_publishers_info_by_topic(topic_name, no_mangle=False) -> List[TopicEndpointInfo]`; each has `node_name`,
  `qos_profile.durability` and `qos_profile.reliability`.
- The graph cache is per context but is filled by DDS discovery. A freshly created node queried immediately saw **no**
  publishers for any topic (probe at 0 s: all empty); after 2 s it saw `/health`, `/grid_step/state`, `/mission/state`, `/map`,
  `/map/coarse`, `/map/zones`, `/map/zones/coarse` (all `TRANSIENT_LOCAL` + `RELIABLE`). `/safety/state` showed up
  in the first probe (`safety`, `TRANSIENT_LOCAL`, `RELIABLE`) but not in the second one, so discovery order is not
  reliable. The patch therefore has to wait/retry briefly (a bounded poll, order of 1-2 s) before it decides, or fall back to
  the default QoS. It must also handle zero publishers (fallback, log) and mixed publishers (fallback, log).
- `/drive_cmd` is `VOLATILE` + `RELIABLE`, a sanity check that the query distinguishes durability.

## Contracts to respect

- Topic names/types are fixed by the README table (`/safety/state` String, `/health` DiagnosticArray). The README rows for
  `/safety/state` (117) lack "ROS → Unity" detail for `/health`; check whether `/health` has a row and add one (names the
  status bar). Topic/message docs changes need the README table task and the affected issues named.
- Level bytes: OK 0, WARN 1, ERROR 2, STALE 3. Worst-first ordering is by severity; the product ordering is
  ERROR > STALE > WARN > OK or STALE above ERROR is a decision for the plan (this plan: ERROR, STALE, WARN as display order, noted in the helper tests).
- Safety strings: FORWARDING, SLOWING, STOPPED_LATCHED, BLOCKED, NO_SCAN, WATCHDOG_STOP, optionally `: detail`.
- HUD allocation rule: no per-frame string building; strings only when a message arrives or the staleness flips.

## Transient-local subscribers that benefit

All checked publishers in the running stack are TRANSIENT_LOCAL + RELIABLE, none mixed:
`/grid_step/state` (executive), `/mission/state` (mission_manager), `/map`, `/map/coarse`, `/map/zones`, `/map/zones/coarse`
(map_server), `/health`, `/safety/state`, and `/plan` (planner, `planner_node.cpp:167`, `latched`). `/safety/stop_zone` has no publisher yet. Unity
consumers: `/grid_step/state` (status bar, plan overlay, minimap, stats recorder), `/mission/state` (`MissionFlowClient`),
`/map/zones` (stats recorder), `/map/zones/coarse` (minimap), `/map` / `/map/coarse` (minimap, SimMapLoader republishes
today as a workaround), `/plan`, `/safety/state`, `/safety/stop_zone`. Existing workarounds (map republish in `SimMapLoader`, comment in
`MissionFlowClient`, stats recorder ordering note at `MissionStatsRecorder.cs:369`) stay valid; the stats recorder's note about
latched states of an earlier goal becomes more relevant, because a late joiner now receives the last state at Play.
Behaviour change to verify: a replayed `/mission/state` or `/grid_step/state` sample at Play must not start or confuse a mission.

## Tests at risk

- No existing EditMode test covers the status bar or `LidarPanel.SafetyColor`. New tests go in `Assets/DeliveryBot/Tests/Editor/Hud/`.
- ROS side: no test touches the endpoint patches; CI (`.github/workflows/docker.yml`) builds the image, so a patch that no longer
  applies fails the image build.

## External constraints

- The endpoint patch runs only in the sim image; it must not change behaviour for volatile publishers.
- Docker build and container restart are the lead's job (the shell here is read-only inspection).
- Protected paths untouched (`Assets/DeliveryBot/RosMessages/`, prefab, core).

## Open questions

1. None blocking. Decision for the plan: severity display order ERROR, STALE, WARN, OK; safety colour classes
   OK (FORWARDING), SLOW (SLOWING), STOP (STOPPED_LATCHED, WATCHDOG_STOP, BLOCKED, NO_SCAN), UNKNOWN.
   Classifying BLOCKED/NO_SCAN as stop is a change for the LiDAR panel (from green); judged correct because the robot is not driving.

## Drive-by observations

- The README status-bar paragraph (line ~203) says the placeholders stay until providers exist; that sentence must change.
- `LidarPanel` hard-codes the substring match; a shared classifier removes it.
