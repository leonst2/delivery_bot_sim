# Brainstorm — hud-status-topics

> Divergent options. No commitments. No code.

## Topic

Show the stack's `/safety/state` and `/health` in the HUD status bar, which today shows the placeholders "Safety: waiting
for /safety/state" and "Stack: waiting for /health".

## Context

User request (2026-12-21, with a screenshot of the status bar). The core already publishes both topics.

**What exists today:**
- **`/safety/state`:** `std_msgs/String`, reliable + transient-local, published only on a change (`safety_node.cpp:79`).
  Payload `STATE[: detail]`. The states are FORWARDING, SLOWING, STOPPED_LATCHED, BLOCKED, NO_SCAN and WATCHDOG_STOP.
- **`/health`:** `diagnostic_msgs/DiagnosticArray`, transient-local, from `health_monitor`. It arrives at about 10 Hz
  while values change, with one status per expected node: level OK/WARN/ERROR/STALE, the node name and a message.
- **`SimHudStatusBar`:** it has `SetSafetyState` / `SetStackHealth` setters that nothing calls. It subscribes only to
  `/grid_step/state`.
- **`LidarPanel`:** it subscribes to `/safety/state` for its stop-zone colour.
- **The endpoint:** ROS-TCP-Endpoint creates every subscriber with a default volatile QoS (`subscriber.py:46`), so
  Unity never gets the latched sample of a transient-local topic. It only sees the next change. `/safety/state`
  usually stays FORWARDING, so the HUD would wait forever. `MissionFlowClient` documents the same gap for
  `/mission/state`.

## Options

### Option A: Unity subscriptions + endpoint patch that matches the publisher's durability

**Approach.**
- **Status bar:** it subscribes to `/safety/state` and `/health`.
- **Pure helpers:**
  - a safety-state parser with a colour class;
  - a health summary: "OK (17 nodes)", "WARN: planner", "ERROR: executive, costmap" or "STALE: …", worst level
    first, with a fixed order;
  - a staleness check, so no `/health` for a few seconds shows "no /health".
- **Text colour:** OK, WARN and ERROR colours.
- **Endpoint patch:** a new patch in `docker/patches/` lets the endpoint subscriber look up the publishers' QoS
  (`get_publishers_info_by_topic`). If every publisher is reliable + transient-local, it subscribes the same way, so
  the latched sample reaches Unity. Otherwise it keeps the default.

**Requires.**
- the status bar script;
- a pure helper with EditMode tests;
- a new endpoint patch and its Dockerfile line;
- the README (topic table, status bar text).

**Costs.**
- Small to moderate.
- The patch is a sim-only change applied at image build, like the existing re-register patch.
- Risk: if a publisher appears after Unity subscribed, the subscriber stays volatile. The endpoint subscribes when
  Unity connects, and the stack runs long before that, so this is acceptable and documented.

**Enables.**
- The latched sample for every transient-local topic Unity subscribes to:
  - `/grid_step/state` and `/mission/state`;
  - the zones and maps it subscribes to;
  - the LiDAR panel's safety colour.
- The HUD and panels are correct right after Play starts.

**Indicator.** ✅

---

### Option B: Unity subscriptions only

**Approach.** The same HUD work without the endpoint patch.

**Costs.** The safety field stays on the placeholder until the first state change after Play. With the robot standing
in FORWARDING, that may never happen.

**Indicator.** ⚠️

---

### Option C: Unity subscriptions + periodic republish in the core safety node

**Approach.** The core safety node republishes its state every second.

**Requires.** A change in `delivery_bot_core` (a separate PR and a pin bump), affecting the physical robot too.

**Costs.**
- It fixes only `/safety/state`.
- It works around a transport detail of the sim's bridge in the shared core.

**Indicator.** ❌

## Considered and rejected

- **Polling a service for the safety state:** no such service exists, and it would mean a core change.
- **A hard-coded list of latched topics in the endpoint:** it would be duplicated knowledge. Matching the publisher's
  QoS is automatic.

## Recommendation

Option A. It shows both values at once after Play starts, and it fixes the latched-topic gap for every Unity
subscriber, without touching the shared core.

## Open questions

None blocking.

## Decision

Chosen: Option A — 2026-12-21 — lead decision for "implement/integrate these ros endpoints". A technical choice, with no
change to the contract.
