- T5 done: docker/patches/ros_tcp_endpoint-qos.patch + Dockerfile line (non-blocking timer swap to reliable+transient_local; verified git apply on pinned SHA and a throwaway-container latched/live delivery test; image not rebuilt, T6)
- T1 done: DeliveryBot.Hud module with SafetyState and StackHealth helpers (compiles clean)
- T2 done: DeliveryBot.Hud.Tests (SafetyState + StackHealth EditMode tests), full suite passes
- T3 done: status bar subscribes /safety/state and /health (colours, change-only rebuild, 5 s no /health staleness); SetSafetyState/SetStackHealth removed (no callers)
- T4 done: LidarPanel.SafetyColor uses SafetyState.Classify (4-line change; BLOCKED/NO_SCAN now stop colour)
- T5 review fixes: lock + closed flag, try/except around the swap, steady-clock timer, probe failure logged once, constants below docstring; re-verified apply order and latched test
- T5 follow-up: destroy of the old subscription failing after the swap logs a specific warning (both may deliver)
- T2 follow-up: ordinal-sort test (B before a)
- T4 follow-up: LidarPanel caches the safety class in the callback; unused using System removed (also SafetyState.cs)
- T7 done: README, CLAUDE.md and UI README updated (topic rows, status bar, both endpoint patches and the QoS limitation)
- T6 (lead): image rebuilt with both endpoint patches (final qos patch installed), ros recreated, workspace build 22/22, endpoint up on 10000. QoS swap and HUD values need Unity in Play: see Manual checks.
- T3 follow-up (lead): ROS field green/red by connection, Grid field red on FAILED and green otherwise ; colours set only on change. Waiting fields (Grid, Safety, Stack before their first message, or an empty safety state) are yellow.

## Manual checks

- [ ] CitySim Play with the stack running: "Safety: FORWARDING" and "Stack: OK (N nodes)" in green within ~1 s, robot not moved.
- [ ] `docker compose -f docker/compose.yaml logs ros | grep QoS`: one "reliable + transient_local" line per latched topic (/safety/state, /health, /grid_step/state, /mission/state, map topics); `ros2 topic info -v /safety/state` shows the endpoint subscription as TRANSIENT_LOCAL + RELIABLE.
- [ ] Drive toward an obstacle: Safety and the LiDAR stop zone go amber (SLOWING) and red (STOPPED_LATCHED/BLOCKED), green again after release.
- [ ] Stop the health monitor (or the stack): "Stack: no /health" in red after ~5 s; recovers when it returns.
- [ ] Play, stop, Play again: values reappear, the endpoint doesn't crash.
- [ ] Replayed /mission/state and /grid_step/state at Play leave the flow HUD and the plan overlay idle.
- [ ] "ROS: Connected" green; stop the endpoint: "ROS: Disconnected" red. "Grid: ..." green, red when the state is FAILED. Before the stack runs, the three "waiting for ..." fields are yellow.
