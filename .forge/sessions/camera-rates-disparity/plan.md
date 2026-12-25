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

- **Status**: pending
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

## Execution batches

| Batch | Tasks  | Strategy   | Notes                     |
| ----- | ------ | ---------- | ------------------------- |
| B1    | T1, T2 | parallel   | Disjoint files (run sequentially, Mode B) |
| B2    | T3     | sequential | Docs after both           |
| B3    | T4     | sequential | Added after execution (user request) |

## Critical path

T1 → T3 (2 tasks)

## Manual checks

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
