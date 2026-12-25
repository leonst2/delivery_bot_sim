# Status — camera-rates-disparity

- **Base branch**: forge/osm-polygon-area (stacked; main after its merge)
- **Session branch**: `forge/camera-rates-disparity`

## Log

started: 2026-12-25T00:26:30Z, mode: B, base: forge/osm-polygon-area
T1 done: 28b0da1c
T1 reviewed: approved (compile not verified, Unity MCP unresponsive)
T2 done: e8600093
T2 reviewed: approved (patch applies on a fresh pinned clone, blob hash matches, py_compile ok; runtime not verified)
T3 done: 33134426
T3 reviewed: approved (inline; docs match T1/T2)
diff vs forge/osm-polygon-area: 7 code/doc files, all in the plan (no scope leaks); image rebuilt, ros container recreated, endpoint up

T1 prefab: user ran Configure; prefab diff = rateHz 5/2 + parkingBrakeStiffness 10 (code default, first serialization); DriveTest drawDebugRays leak reverted on the prefab

T4 added to plan.md on user request (endpoint crash on disconnect: AttributeError in UnityTcpSender.send_unity_message)

T4 done: 27a6b307

T4 reviewed: approved (inline; all seven send methods read the queue once, apply order and Dockerfile comment correct)

Live run 2026-12-25: robot stops every ~1.5 s with steady 0.5 m/s commands (Unity commandTimeout 0.5 s; disparity frames delay /drive_cmd in the endpoint send queue); 16 watchdog stops in 15 min (was 178). T5-T7 added on user request (disparity only while viewed)
T5 done: 4791d3a6

T5 reviewed: approved (inline; remove_subscriber mirrors subscribe's table handling, unknown SysCommands now reach send_unity_error)
- T6 done: 724bacdb
- T6 review fix: e1eb23f6

T6 reviewed: changes requested (teardown created a ROSConnection to unsubscribe), fixed in e1eb23f6, approved (inline)

T7 done: ea49255a

T7 reviewed: approved (inline; docs match T4-T6)

Live run 2 (disparity closed): Unity CommandsFresh drops ~0.8 s every ~1.3 s; per step /costmap/global (9 MB) and /plan (39470 poses) are deserialized+reserialized by the endpoint. T8-T10 added on user request (raw relay + costmap on demand)
- T9 done: 00b9f97d
- T8 done: 733c5d75

T8 reviewed: approved (inline; raw=True on both subscriptions, bytes passed through, Path relay byte-identical, OccupancyGrid differs only in CDR padding)
T9 reviewed: approved (inline; overlay off by default, cached m_Ros)

- T10 done: df108d0e

T10 reviewed: approved (inline; docs match T8/T9); ros container recreated on the raw-relay endpoint

Live run 3 (raw relay, overlay off): odom steady 0.50 m/s over 10 s, /clock gaps max 0.14 s, 6 watchdog stops in 10 min (was 178 / 16), endpoint ~64 % CPU (was 100-120 %); stereo 3.9 Hz, side 1.6 Hz, lidar 10 Hz

## Manual checks

- [x] T8/T9 – Augsburg_oldtownSim, Play, costmap overlay off – mission across the old town – robot drives through the steps without braking
- [x] T9 – same run – minimap `M` on – costmap overlay appears; `M` off – endpoint log shows `RemoveSubscriber(/costmap/global)`

- [x] T6 – Augsburg_oldtownSim, Play, Stereo view – mission across the old town – robot drives continuously (no stop every ~1.5 s)
- [x] T6 – same run – switch to Disparity (`V`) – false-colour disparity appears; switch away – endpoint log shows the subscriber removed

- [x] T4 – any sim scene – enter and leave Play twice – endpoint stays up (`Disconnected from` without a traceback), Unity reconnects

- [x] T1 – Tools > Delivery Bot > Setup – run Configure – `DeliveryBot.prefab` diff shows only the two `rateHz` values (5, 2)
- [x] T1 – Augsburg_oldtownSim, Play – mission across the old town – no repeated watchdog stops (compare with 178)
- [x] T2 – any sim scene, Play – camera panel Disparity view (`V`) – false-colour disparity visible
- [x] T2 – any sim scene, Play – Side view – side detection markers appear

- [x] T1 – Augsburg_oldtownSim, Play – camera panel captions and `ros2 topic hz` – stereo about 5 Hz, side about 2 Hz; lidar stays 10 Hz
- [x] T1 – any sim scene, Play – Side view – detection markers don't flicker permanently to "side_points stale" (`CameraPanel.detectionTimeout` is 1 s at 2 Hz input)
- [x] T1 – Unity console – no compile errors after the refresh
- [x] T2 – after `up -d --force-recreate ros` and Play – endpoint log shows `QoS /stereo/disparity: best_effort` and `QoS /perception/side_points: best_effort`, `/safety/state` still reliable + transient_local, no "incompatible QoS"

## Drive-by observations

- T9: after the costmap overlay was off once, it no longer falls back to the latched static /map (shows "waiting for /costmap/global").

- T2 review nit: odd line wrap in the patch's class comment (cosmetic).

## Completion

- Manual checks: all passed (user, 2026-12-25).
- Tasks completed: 10 of 10 (T1–T3 planned, T4–T10 added during execution on the user's requests), all reviewed.
- Files touched (outside `.forge/`): 13 — DeliveryBotSetupWindow.cs, StereoCameraPublisher.cs, SideCameraPublisher.cs, DeliveryBot.prefab (via Configure), CameraPanel.cs, MinimapPanel.cs, docker/Dockerfile, four endpoint patches (qos changed; sender-race, remove-subscriber, raw-relay new), README.md, CLAUDE.md.
- Commits: 39 (without merges).
- Result (old town): steady 0.50 m/s instead of stop-go, /clock gaps max 0.14 s, 6 watchdog stops in 10 min (was 178), endpoint about 64 % CPU (was 100-120 %).
- Scope note: T1 lists three files; the prefab re-save by Configure was its planned manual step.
