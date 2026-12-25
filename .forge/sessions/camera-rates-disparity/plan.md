# Plan — camera-rates-disparity

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Lower the simulated camera rates (stereo 5 Hz, side 2 Hz) through `ConfigureRobot`, let the endpoint subscribe
best-effort to topics whose publishers are all best-effort (disparity and side points reach Unity), and document both.

## Tasks

### T1: Set the camera rates in ConfigureRobot

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs`, `Assets/DeliveryBot/Scripts/StereoCameraPublisher.cs`, `Assets/DeliveryBot/Scripts/SideCameraPublisher.cs`

Add named constants (stereo 5 Hz, side 2 Hz, with a one-line reason: endpoint load) and have `ConfigureRobot` write them
to the two publishers it adds, so Configure stays idempotent. Change both field defaults to the same values. No test: the
setup window has no test harness and the rates are plain values; the prefab diff after Configure is the check
(manual check). The prefab itself is re-saved by the user.

### T2: Swap the endpoint subscriber to best-effort for best-effort topics

- **Status**: done
- **Category**: implementation
- **Depends on**: none
- **Files**: `docker/patches/ros_tcp_endpoint-qos.patch`, `docker/Dockerfile`

In `_probe_and_swap`, add a second case: if every publisher is best-effort, swap to a best-effort, volatile subscription
and log it; the latched case and the 3 s window stay. Regenerate the patch against the pinned endpoint source; update the
Dockerfile comment. Tested by an image build and the endpoint log/`ros2 topic hz` after a Play connect.

### T3: Document rates and the best-effort swap

- **Status**: done
- **Category**: docs
- **Depends on**: T1, T2
- **Files**: `README.md`, `CLAUDE.md`

Sensor table rates and that Configure sets them; mono stamps match the stereo pair only on shared ticks; the
endpoint gotcha covers the best-effort swap; one CLAUDE.md line on why the camera rates are low.

### T4: Stop the endpoint crashing when Unity disconnects

- **Status**: done
- **Category**: implementation
- **Depends on**: T2
- **Files**: `docker/patches/ros_tcp_endpoint-sender-race.patch`, `docker/Dockerfile`, `CLAUDE.md`

Added 2026-12-25 on the user's request, after the endpoint died when Unity left Play: `UnityTcpSender` checks
`self.queue is not None` and then calls `self.queue.put(...)`, while the connection thread sets `queue` to None on
disconnect, so a subscriber callback hit `AttributeError: 'NoneType' object has no attribute 'put'` and the exception ended
the executor. The best-effort swap (T2) makes this likelier, because disparity and side points now stream to Unity. A new
patch reads the queue once into a local in every sender method (a message put into a dead thread's queue is dropped
harmlessly), applied in the Dockerfile after the other two, with a Dockerfile comment and a short CLAUDE.md note next to
the other endpoint patches. Tested by patch application on a fresh pinned clone, py_compile, the image build, and a
Play stop with the endpoint surviving (manual check).

### T5: Let the endpoint remove a subscriber when Unity unsubscribes

- **Status**: done
- **Category**: implementation
- **Depends on**: T4
- **Files**: `docker/patches/ros_tcp_endpoint-remove-subscriber.patch`, `docker/Dockerfile`

Added 2026-12-25 on the user's request. In a live old-town run the commands stayed at 0.5 m/s but the robot stopped
about every 1.5 s: `DriveCommandSubscriber` brakes after 0.5 s without `/drive_cmd`, and since T2 the ~1.2 MB disparity
frames share the endpoint's one send queue to Unity with it (endpoint >100 % CPU). The user chose: disparity only while
the Disparity view is open. The connector's `Unsubscribe` sends `__remove_subscriber`, but endpoint v0.7.0 has no such
SysCommand, and `handle_syscommand` uses `getattr` without a default, so an unknown command raises in the client thread.
A new patch (on top of reregister, qos and sender-race) adds `remove_subscriber(topic)` that takes the topic's subscriber
out of the tables and the executor via the existing `unregister_node`, so a later `__subscribe` creates a fresh one, and
makes an unknown SysCommand an error message to Unity instead of an exception. Tested by patch application on a fresh
pinned clone, py_compile and the image build; runtime via the T6 manual check.

### T6: Subscribe to the disparity only while the Disparity view is shown

- **Status**: done
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/CameraPanel.cs`

`CameraPanel` subscribes to `/stereo/disparity` when the view becomes Disparity and unsubscribes when it leaves it (and on
disable), instead of subscribing once in Start. While unsubscribed the panel forgets the last disparity frame, so coming
back shows "waiting for" until a fresh frame arrives. The view switch is detected where the panel already reacts to
`view` (buttons and the `V` key both just set `view`). Compile check via the Unity console; behaviour via manual checks.

### T7: Document the on-demand disparity and the new endpoint patch

- **Status**: done
- **Category**: docs
- **Depends on**: T5, T6
- **Files**: `README.md`, `CLAUDE.md`

README camera panel row: the disparity streams only while the Disparity view is open (endpoint load). CLAUDE.md: one
sentence for `ros_tcp_endpoint-remove-subscriber.patch` next to the other endpoint patches, and that large ROS → Unity
topics share one send queue with `/drive_cmd` (subscribe on demand).

### T8: Relay ROS → Unity messages as raw bytes in the endpoint

- **Status**: pending
- **Category**: implementation
- **Depends on**: T5
- **Files**: `docker/patches/ros_tcp_endpoint-raw-relay.patch`, `docker/Dockerfile`

Added 2026-12-25 on the user's request. With the disparity closed the robot still stopped every grid step: Unity's
`CommandsFresh` dropped for ~0.8 s each ~1.3 s. Once per step the stack publishes `/costmap/global` (3000 × 3000, 9 MB) and
`/plan` (39 470 poses on the 1.8 km old-town route); the endpoint's subscribers deserialize each into Python objects and
`ClientThread.serialize_message` serializes them again, holding the GIL long enough that `/drive_cmd` reaches Unity late.
The Unity → ROS direction already publishes raw bytes (`publisher.py`). A new patch (on top of the other four) subscribes
with `raw=True` in both `create_subscription` calls of `subscriber.py` and makes the serialize path pass `bytes` through
unchanged (same CDR bytes Unity already decodes). Tested by patch application, py_compile, the image build, and a short
in-container check that a raw-relayed message equals `serialize_message` of the same message.

### T9: Subscribe to the global costmap only while the minimap overlay shows it

- **Status**: pending
- **Category**: implementation
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

Like T6 for the disparity: `MinimapPanel` subscribes to `/costmap/global` only while the costmap overlay (`M`) is on and
unsubscribes when it is turned off or the panel is disabled, using a cached `ROSConnection` (no connection created at
teardown); the overlay forgets the last grid on unsubscribe. Compile check via the Unity console; behaviour via manual checks.

### T10: Document the raw relay and the on-demand costmap

- **Status**: pending
- **Category**: docs
- **Depends on**: T8, T9
- **Files**: `README.md`, `CLAUDE.md`

README endpoint patch list and minimap row; CLAUDE.md patches paragraph and the shared-send-queue pitfall (large
topics: raw relay, subscribe on demand).

## Execution batches

| Batch | Tasks  | Strategy   | Notes                     |
| ----- | ------ | ---------- | ------------------------- |
| B1    | T1, T2 | parallel   | Disjoint files (run sequentially, Mode B) |
| B2    | T3     | sequential | Docs after both           |
| B3    | T4     | sequential | Added after execution (user request) |
| B4    | T5     | sequential | Added after the live run (user request) |
| B5    | T6     | sequential | Needs T5 for unsubscribing to take effect |
| B6    | T7     | sequential | Docs |
| B7    | T8, T9 | parallel   | Disjoint files (run one after another, Mode B) |
| B8    | T10    | sequential | Docs |

## Critical path

T1 → T3 (2 tasks)

## Manual checks

- [ ] T8/T9 – Augsburg_oldtownSim, Play, costmap overlay off – mission across the old town – robot drives through the steps without braking
- [ ] T9 – same run – minimap `M` on – costmap overlay appears; `M` off – endpoint log shows `RemoveSubscriber(/costmap/global)`

- [ ] T6 – Augsburg_oldtownSim, Play, Stereo view – mission across the old town – robot drives continuously (no stop every ~1.5 s)
- [ ] T6 – same run – switch to Disparity (`V`) – false-colour disparity appears; switch away – endpoint log shows the subscriber removed

- [ ] T4 – any sim scene – enter and leave Play twice – endpoint stays up (`Disconnected from` without a traceback), Unity reconnects

- [ ] T1 – Tools > Delivery Bot > Setup – run Configure – `DeliveryBot.prefab` diff shows only the two `rateHz` values (5, 2)
- [ ] T1 – Augsburg_oldtownSim, Play – mission across the old town – no repeated watchdog stops (compare with 178)
- [ ] T2 – any sim scene, Play – camera panel Disparity view (`V`) – false-colour disparity visible
- [ ] T2 – any sim scene, Play – Side view – side detection markers appear

## Out of scope

- Raising the watchdog timeout or a sim-time watchdog (core).
- Subscribing to disparity only while the view is open.
- `CameraCheck` stamp comparison at unequal rates.

## Rollback strategy

Revert the session commits, rebuild the image, run Configure again.
