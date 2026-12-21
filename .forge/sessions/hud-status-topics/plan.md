# Plan — hud-status-topics

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

The status bar shows the real `/safety/state` and `/health` instead of placeholders. Pure helpers (safety classifier, health summary,
staleness check) live in a new `DeliveryBot.Hud` module with EditMode tests. A new sim-only endpoint patch makes the
endpoint's subscribers latch-aware (transient-local + reliable when every publisher is), so the values appear right after Play. Docs
are updated. Mode B: tasks run sequentially on the session branch.

## Tasks

### T1: Add the pure safety and health helpers

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Hud/DeliveryBot.Hud.asmdef`, `Assets/DeliveryBot/Scripts/Hud/SafetyState.cs`, `Assets/DeliveryBot/Scripts/Hud/StackHealth.cs`
- **Creates directory**: true

New asmdef module `DeliveryBot.Hud` (no references, pattern of `DeliveryBot.Performance`). It takes plain strings, level bytes and times, with no ROS types. The
safety helper parses `STATE[: detail]` into the state name and a colour class (OK, SLOW, STOP, UNKNOWN) and builds the status text. FORWARDING is OK,
SLOWING is SLOW, STOPPED_LATCHED, WATCHDOG_STOP, BLOCKED and NO_SCAN are STOP, anything else is UNKNOWN, matching is case-insensitive and tolerant of surrounding whitespace.

The health helper reduces a list of (level, name, message) into a summary with a severity class: "OK (N nodes)", or the worst level first
followed by node names ("ERROR: executive, costmap", "STALE: …", "WARN: …"). The display order is ERROR, STALE, WARN. Names are sorted
ordinally inside a level so the text is deterministic regardless of message order. Long lists are truncated to a fixed count with a "+N more" suffix. Level bytes
are decoded from the `sbyte`/`byte` range 0-3; out-of-range values count as ERROR. An empty list is "no nodes". A staleness check takes the last-receive time, now, and a timeout
(default a few seconds, longer than the monitor's 1 s republish) and says whether to show "no /health". Callers should avoid rebuilding the text when the summary is unchanged (the helper exposes an equality-friendly result or a cheap change check).

### T2: EditMode tests for the helpers

- **Status**: pending
- **Category**: test
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Tests/Editor/Hud/DeliveryBot.Hud.Tests.asmdef`, `Assets/DeliveryBot/Tests/Editor/Hud/SafetyStateTests.cs`, `Assets/DeliveryBot/Tests/Editor/Hud/StackHealthTests.cs`
- **Creates directory**: true

Test asmdef following `DeliveryBot.Performance.Tests`. Safety tests: every known state and its colour class, detail suffix, casing, empty/null, unknown strings.
Health tests: all OK gives the node count, worst level first, deterministic order independent of input order, ERROR before STALE before WARN, truncation of long
lists, STALE entries, level decoding including out-of-range values, empty array, and the staleness timeout boundary. Run via the Test Runner or `unity command run_tests editor`.

### T3: Wire the status bar to /safety/state and /health

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1
- **Files**: `Assets/DeliveryBot/Scripts/SimHudStatusBar.cs`

Subscribe to `/safety/state` (`StringMsg`) and `/health` (`DiagnosticArrayMsg`) in `Start`. Handlers use the helpers to set the text and tint
`Text.color` per class (OK green, WARN/SLOW amber, ERROR/STOP red, unknown/placeholder neutral), reusing the colours of the LiDAR panel's palette. No per-frame allocations:
strings are rebuilt only when a message changes the summary, and `Update` only checks the staleness timeout using the receive time (flips to "no /health" and back, once per flip).
The placeholders stay until the first message. Keep `SetSafetyState` / `SetStackHealth` or replace them with the new path, whichever leaves no dead API. No prefab or builder change is expected, because colours are runtime; the builder's placeholder literals stay valid. The status bar must keep working with a null text reference only as today (no new null handling beyond that).

### T4: Share the safety classifier in the LiDAR panel (small)

- **Status**: pending
- **Category**: refactor
- **Depends on**: T1, T3
- **Files**: `Assets/DeliveryBot/Scripts/LidarPanel.cs`

Replace the substring match in `SafetyColor()` with the shared classifier, mapping the classes onto the existing public colour fields. Only do this if it stays a few-line change; if it needs
restructuring, mark the task aborted and record that in status. The visible change: BLOCKED and NO_SCAN now show the stop colour instead of green. The panel's status text stays as is.

### T5: Endpoint patch for QoS matching

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `docker/patches/ros_tcp_endpoint-qos.patch`, `docker/Dockerfile`

New patch against the pinned SHA, touching only `ros_tcp_endpoint/subscriber.py` (same git-diff path style as the reregister patch). In `RosSubscriber.__init__`, before creating the
subscription, ask the node for the topic's publishers (`get_publishers_info_by_topic`). Because a fresh node's graph is empty for the first moments, poll for a bounded time (about 1-2 s)
until at least one publisher is seen. If at least one publisher exists and all are transient-local + reliable, subscribe transient-local + reliable (keep the configured depth). In every
other case (none seen, any volatile, any best-effort) keep today's default profile. Log the decision (topic, chosen durability/reliability and why) through the node logger. The patch must not
raise on graph errors (fall back to the default). Dockerfile: add a `git apply` line for the new patch next to the reregister one and extend the header comment to describe it. No other
endpoint behaviour changes.

### T6: Build, restart and verify the endpoint (lead)

- **Status**: pending
- **Category**: chore
- **Depends on**: T5
- **Files**: `.forge/sessions/hud-status-topics/status.md`

Run by the lead, not an implementer. Rebuild the image (`docker compose -f docker/compose.yaml build`, use 2 parallel workers if the build is resource-bound), restart the container
and confirm both patches applied. Then, with Unity connected: `ros2 topic info -v /safety/state`, `/health`, `/grid_step/state` show the endpoint subscription as transient-local + reliable; the
endpoint log shows the chosen QoS per topic; `/drive_cmd`-like volatile topics stay default. Record outcomes and any fallback seen (empty graph at registration) in `status.md`.

### T7: Documentation

- **Status**: pending
- **Category**: docs
- **Depends on**: T3, T5
- **Files**: `README.md`, `CLAUDE.md`, `Assets/DeliveryBot/UI/README.md`

README: topic table (add the `/health` row if missing: `diagnostic_msgs/DiagnosticArray`, transient-local, ROS → Unity, status bar; update the `/safety/state` row to transient-local and the
status bar), the status-bar paragraph (replace the placeholder sentence by the shown texts, colours and the "no /health" staleness), the Docker/endpoint section (the QoS patch and its limitation:
decided at first registration, publisher must exist then, otherwise default). CLAUDE.md: update the "Latched topics and the CLI" gotcha and the image-split paragraph's patch list with the QoS
patch, noting that a rebuild is needed after changing it; name the affected issues. `Assets/DeliveryBot/UI/README.md`: status-bar text and colours if it mentions placeholders.

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                                                  |
| ----- | ------ | ---------- | ---------------------------------------------------------------------- |
| B1    | T1     | sequential | Helpers first                                                          |
| B2    | T2, T3 | parallel   | Disjoint files (executes sequentially in Mode B)                       |
| B3    | T4, T5 | parallel   | Disjoint files; T4 optional                                            |
| B4    | T6     | sequential | Lead: image build and verification                                     |
| B5    | T7     | sequential | Docs after behaviour is verified                                       |

## Critical path

T1 → T3 → T7 (and T5 → T6 → T7): 3 tasks Unity side, 3 tasks container side.

## Manual checks

- [ ] T3 – CitySim, Play with stack running – status bar safety and stack fields show values with the right colours right after Play, without moving the robot.
- [ ] T3 – CitySim – stop the container's health monitor or the container – "Stack" text flips to "no /health" within the timeout, and back when it returns.
- [ ] T4 – CitySim LiDAR panel – stop zone colour follows FORWARDING/SLOWING/STOPPED states as before (BLOCKED/NO_SCAN now red).
- [ ] T6 – Play twice in a row (re-register) – the values still appear and the endpoint does not crash.
- [ ] T6 – a replayed `/mission/state` and `/grid_step/state` at Play do not start or disturb a mission (flow HUD, plan overlay stay idle).

## Out of scope

- Periodic republish in the core safety node (Option C), and any change in `delivery_bot_core`.
- `/safety/stop_zone` has no core publisher yet; follow-up in the core.
- Re-subscribing when a publisher appears after Unity registered (endpoint keeps the default QoS then); documented limitation.
- Removing the existing map-republish workaround in `SimMapLoader` and comments in `MissionFlowClient`; a follow-up once the patch is proven.
- Prefab/builder changes (not needed: colours are runtime).

## Rollback strategy

Revert the PR. The patch is separate: dropping its Dockerfile line and file and rebuilding restores the volatile default; the HUD then falls back to placeholders until the first message.
