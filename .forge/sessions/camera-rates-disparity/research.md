# Research — camera-rates-disparity

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: rates set by `ConfigureRobot`, best-effort swap in the endpoint QoS patch.

## Code map

- `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs:381-382` — `GetOrAdd<StereoCameraPublisher>(robot)`,
  `GetOrAdd<SideCameraPublisher>(robot)`; nothing sets their fields. Setup constants at lines 22-52 ("these constants,
  never what is on the robot", line 50). Configure re-saves `DeliveryBot.prefab` (line ~398).
- `Assets/DeliveryBot/Scripts/StereoCameraPublisher.cs:31` — `public float rateHz = 10f;` clamped `Mathf.Max(0.1f, …)` (139),
  captures via `m_Clock.IsDue(now, rateHz)` (185).
- `Assets/DeliveryBot/Scripts/SideCameraPublisher.cs:28` — `public float rateHz = 10f;` same pattern (127, 143).
- `Assets/DeliveryBot/Prefabs/DeliveryBot.prefab` — serialized `rateHz: 10` for both (lines 3444, 3470); edit-protected,
  written only by Configure.
- `Assets/DeliveryBot/Scripts/SensorCaptureClock.cs:18-33` — absolute grid k / rateHz; 5 Hz and 2 Hz ticks are subsets of
  the 10 Hz grid.
- `Assets/DeliveryBot/Scripts/Mission/SensorGrid.cs:11` — `Rate = 10.0` (LiDAR grid for the mission start; LiDAR stays 10 Hz).
- `Assets/DeliveryBot/Editor/CameraCheck.cs:322-323` — skips the stamp comparison when side and stereo rates differ
  (reports "stamps not compared"); still checks each on its own grid.
- `docker/patches/ros_tcp_endpoint-qos.patch` — patches `ros_tcp_endpoint/subscriber.py`: `_probe_and_swap()` swaps to
  reliable + transient-local when all publishers are latched, else default after 3 s. Applied in `docker/Dockerfile:19-24`,
  explained in the comment at `docker/Dockerfile:14-17`.
- `README.md:100` (topic table, mono "same stamps as the stereo pair"), `README.md:818-819` (sensor table, 10 Hz).
- `CLAUDE.md:143` — "Latched topics and the endpoint" gotcha.

## Contracts to respect

- Topic names/types unchanged (README table); only rates change.
- Core publishers: `/stereo/disparity` (stereo node) and `/perception/side_points` (side_vision) best-effort; tracker
  subscribes `sensor_data_qos()` (`delivery_bot_tracker/src/main.rs:509`).
- Executive PERCEIVE waits for `/scan/filtered`, `/stereo/points`, `/tracked_obstacles` newer than the halt
  (`delivery_bot_executive/README.md:29,38`); side cameras aren't waited on.
- side_vision pairs its two side cameras by stamp (`pair_timeout` 0.15 s); both side cameras share one rate.

## Tests at risk

- No EditMode test reads `rateHz`. `CameraCheck` (menu check) degrades gracefully with unequal rates.

## External constraints

- Endpoint patch is applied at image build; a rebuild is needed. The upstream source is the pinned commit
  `54c1a64b` in the image (`/opt/ros_tcp_endpoint/src/ros_tcp_endpoint`, a git checkout with both patches applied).

## Open questions

None.

## Drive-by observations

- `CameraCheck` no longer compares side vs stereo stamps at unequal rates.
- Disparity at 5 Hz adds ~6 MB/s ROS → Unity once it flows; subscribing only while the Disparity view is open would save it.
