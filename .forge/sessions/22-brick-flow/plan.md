# Plan — 22-brick-flow

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Replace the single spawn -> goal mission with a brick flow (delivery_bot_core#22, sim side). A pure `MissionFlow` model (Start brick,
Go to map, Go to location, Wait, Return to start, per-flow failure policy) is edited in a new setup overlay with a brick strip, sent
as inline JSON to the core mission manager (`/mission/start`), followed through `/mission/state` and cancelled with Esc
(`/mission/cancel`). Stats, `missions.jsonl`, history and the result panel gain per-leg data; a HUD strip highlights the running
brick; minimap clicks are disabled while a flow runs. A one-brick flow stays equivalent to today's mission. Execution stays in
core; Unity only edits, sends, follows and evaluates. Preconditions: core PR delivery_bot_core#90 merged (T1).

Tasks are small and ordered so that pure, tested code comes first (T3 to T11), then recorder and controller (T14 to T16), then UI
(T17 to T22, T25, T26), then the lead-run prefab rebuild (T27) and docs (T28). Losing a UI task leaves the model, controller and
tests usable; losing the controller tasks leaves the old mission path intact (the old `StartMission` signature stays).

## Tasks

### T1: Bump the core pin and generate the StartMission messages

- **Status**: pending
- **Category**: chore
- **Depends on**: none
- **Files**: `.forge/sessions/22-brick-flow/status.md`

Executed by the lead, not an implementer (the submodule and the generated `RosMessages/` folder are protected). Precondition: core
PR delivery_bot_core#90 is merged to core main; if not, stop and ask. Steps: `git submodule update --remote
ros2_ws/src/delivery_bot_core`, run `scripts/check_urdf_sync.sh`, then in Unity run `Tools > Delivery Bot > Generate ROS Messages`
and confirm `StartMissionRequest` and `StartMissionResponse` exist and the console is clean; commit the pin and the generated
output as `chore(core): bump delivery_bot_core to main with the mission manager (forge: 22-brick-flow/T1)`. The only file this task
records is `status.md` (pin SHA, generated files). Why: every Unity task that calls `/mission/start` needs the generated types.

### T2: Add the mission topics to the README topic table

- **Status**: pending
- **Category**: docs
- **Depends on**: T1
- **Files**: `README.md`

Add the rows `/mission/start` (service `delivery_bot_interfaces/StartMission`, Unity -> ROS, frame `map`, inline JSON mission),
`/mission/cancel` (service `std_srvs/Trigger`, Unity -> ROS) and `/mission/state` (`std_msgs/String` JSON, latched, ROS -> Unity,
drives the HUD strip and the result legs) to the ROS topic table next to `/goal_pose` and `/sim/reset`. Name the affected issue
(delivery_bot_core#22) in the row text. The mission section text is rewritten later in T28; this task only touches the table so the
README stays correct as soon as the messages exist.

### T3: Add the pure MissionFlow model

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionFlow.cs`

New pure class (namespace `DeliveryBot.Mission`, no UnityEngine dependency beyond `Vector2` if needed) holding the start pose (a
`map:` id or a named spawn id), the brick list and the failure policy (abort, skip, retry with N). Brick kinds: GoTo map pick, GoTo
named location, Wait with seconds, Return to start. Editing: append, insert, remove, move up/down, replace a brick's target. Validation
returns a message: start set, at least one Go to, wait > 0, consecutive targets at least `MissionSetupModel.MinSeparation` apart
(measured through a position resolver delegate, so the model stays free of `SimLocations`), a brick limit (12), retry count
within a sane range. `ToMissionJson` builds the core's strict mission document with invariant culture: ids are resolved to poses
through the resolver delegate (map ids parse through `MapLocationId`, yaw degrees to radians, label = the id), `frame: map`, the
goal tolerance, `on_failure`; never emits unknown fields. Also provides a stable `Signature` string (start id, brick kinds with
targets and wait seconds; not the policy, scenario or seed), the id of the last target (a Return to start resolves to the start
id) for `GoalId`, and an overall-timeout estimate (per Go to leg time plus the waits). Why: all flow rules in one tested place.

### T4: Test MissionFlow

- **Status**: pending
- **Category**: test
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionFlowTests.cs`

EditMode tests in the existing `DeliveryBot.Mission.Tests` assembly: edit operations (append, insert, remove, move, bounds), every
validation message (missing start, no Go to, wait <= 0, separation under 1 m including a Return to start next to the start, brick
limit), `ToMissionJson` output (strict field set, invariant decimals under a non-English culture, ids resolved through the delegate,
a missing id is reported, named vs map targets), `Signature` stability and sensitivity (order, targets, wait seconds change it;
policy and seed do not), last-target id and the timeout estimate. Why: the JSON must match core's strict parser exactly.

### T5: Add the MissionStateDoc parser

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionStateDoc.cs`

New pure class parsing the `/mission/state` JSON with `JsonUtility` into serializable data classes: mission id, name, `state`
(idle, running, succeeded, partial, failed, cancelled), `current`, message and per-step type, label, status (pending, active,
succeeded, failed, skipped, cancelled), attempts, message, steps/replans/yields, start/end time and goal. Helpers: `TryParse` that
never throws on bad or empty input, "is terminal", "step started/ended" derived from `status` (JsonUtility turns `null` into 0, so
the number alone is not trusted), and conversion of the state string to a `MissionOutcome`-ready enum. Unknown extra fields are
ignored (forward compatible). Why: the controller, recorder and HUD all read the same document.

### T6: Test MissionStateDoc

- **Status**: pending
- **Category**: test
- **Depends on**: T5
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStateDocTests.cs`

Tests with documents copied from the core README example and variants: running with an active step, every terminal state, `null`
goal and times, a wait step, retry message text, an `idle` document with `current` -1, malformed, empty and truncated input
returning false without exceptions, unknown fields ignored. Why: the parser is the only contract with core's JSON.

### T7: Extend the result model for flows

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionState.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionResult.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionStateMachine.cs`

Append `Failed` and `Partial` to `MissionOutcome` (values 3 and 4, existing values keep their numbers because `missions.jsonl` stores
integers). `MissionRequest` gains an optional flow reference (null for classic requests; `SpawnId` = start id, `GoalId` = last target
id). `MissionResult` gains `flow_signature` (empty for one-leg missions) and a serializable `legs` list; a leg holds type, target id,
outcome/status, sim duration, driven metres, final ground-truth distance to the target, steps, replans, yields and message. All
new names are snake_case (see research, evaluation compatibility); old readers and old files still parse. The state machine keeps
copying the request's ids onto the result and now also copies the flow signature. Why: result data comes before the code that fills it.

### T8: Add per-leg statistics

- **Status**: pending
- **Category**: implementation
- **Depends on**: T7, T5
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionStats.cs`

`MissionStats` learns legs: begin a leg (index, type, target position), close the current leg on a leg change or at the end, and
accumulate per leg the sim duration, driven distance (from the same samples) and the ground-truth distance to the target at the
end. Per-leg steps/replans/yields are set from the state document (the core's sums per step), the flow totals in the result are
the sums over legs. A mission without legs (classic path) produces exactly the same numbers as today and an empty `legs` list.
`ApplyTo` writes the legs and the totals. Why: legs are split on `current` changes, so the maths belongs in the pure class.

### T9: Key the history by flow signature and format legs

- **Status**: pending
- **Category**: implementation
- **Depends on**: T7
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionHistory.cs`, `Assets/DeliveryBot/Scripts/Mission/MissionResultFormatter.cs`

`MissionHistory.Load` gets an overload keyed by the flow signature (used when the flow has more than one brick; the spawn/goal key
stays for one-brick flows so earlier runs still list). Same aborted-run rule and current-run marking. The formatter handles the
new outcomes in `OutcomeLabel` and `OutcomeShort` (unknown values fall back to a neutral text) and adds a leg row formatter
(index, type, target, outcome, duration, distance) and a history row suffix for flows. Why: the history of a flow must not mix with
runs of the same start and last target but different bricks.

### T10: Test the state machine and the leg statistics

- **Status**: pending
- **Category**: test
- **Depends on**: T7, T8
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionStateMachineTests.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/MissionStatsTests.cs`

State machine: flow request ids and signature copied to the result, `Failed` and `Partial` finishes, classic requests unchanged.
Stats: leg split on a leg change, per-leg driven distance and duration sum to the totals, final distance per leg, counters per leg
and flow totals, a zero-leg mission identical to the old numbers. Why: guards the one-brick equivalence.

### T11: Test history and formatting for flows

- **Status**: pending
- **Category**: test
- **Depends on**: T9
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionHistoryTests.cs`, `Assets/DeliveryBot/Tests/Editor/Mission/MissionResultFormatterTests.cs`

History: signature key vs spawn/goal key, old lines without `flow_signature` still match one-brick flows, aborted dropped, corrupt
lines skipped, current-run marking with legs. Formatter: labels of all five outcomes, leg row text, an unknown outcome value does
not throw. Why: the jsonl format is a persisted contract.

### T12: Add the notify-only path and a click lock to GoalPublisher

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/GoalPublisher.cs`

Add `NotifyGoal(x, y, yaw, source)` that raises `GoalPublished` with `published = false` and publishes nothing, so the minimap can
show the current flow target while `GoalPublisher.Publish` remains the only `/goal_pose` publisher (keeps the architecture rule).
Add an owner-keyed lock (like `HudInput`): while any owner holds it, `Publish` called with the minimap source is refused and
`GoalClicksLocked` reports true; the mission controller holds it for the whole flow. Existing callers and the event signature are
unchanged; the lock is cleared in the static reset. Why: a click during a flow would pre-empt the action goal and cancel the mission.

### T13: Add the mission flow ROS client

- **Status**: pending
- **Category**: implementation
- **Depends on**: T1, T5
- **Files**: `Assets/DeliveryBot/Scripts/MissionFlowClient.cs`

A small MonoBehaviour next to the controller (modelled on `SimMapLoader`): registers `/mission/start` and `/mission/cancel`
(`TriggerRequest`/`TriggerResponse` for cancel come from the ROS-TCP-Connector package's `RosMessageTypes.Std`, `StartMission*` from
the generated `RosMessageTypes.DeliveryBotInterfaces`) once per connection, subscribes `/mission/state` in `Awake`, parses with
`MissionStateDoc`, and exposes `Start(json, callback)`, `Cancel(callback)`, `LatestDoc` and a `StateReceived` event. Both calls are
refused immediately (callback with a message) when `RosBridgeStatus.IsConnected` is false, and a response timeout is raised to the
caller by the controller. Never publishes topics. Why: keeps ROS plumbing out of `MissionController`.

### T14: Make the recorder flow-aware

- **Status**: pending
- **Category**: implementation
- **Depends on**: T8, T5
- **Files**: `Assets/DeliveryBot/Scripts/MissionStatsRecorder.cs`

Add `BeginFlow` (no single goal), `OnFlowState(MissionStateDoc)` (closes and opens legs on `current` changes, sets per-leg counters
from the document's steps, records the leg message and the target's map position from the document's `goal`), and leg-aware
`FillResult`. The single-goal `Begin` and its `/grid_step/state` goal matching stay as they are for the classic path; during a
flow the grid counters come from the state document instead (the grid-step goal matching does not apply). `AppendJsonl` still
writes one line per mission with the legs inside. Why: counters per leg cannot come from the single-goal matcher.

### T15: MissionController flow start sequence

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3, T7, T12, T13, T14
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

Add `StartFlow(flow, scenario, seed)`: validates the flow, resolves the start id through `SimLocations`, runs the existing
fixed-step sequence unchanged (grid wait, `ResetAsync` at the start pose, settle, scenario, settle), and at the step where the goal
was published it calls the client's `/mission/start` with `ToMissionJson` instead. If a stale mission is still running (latest
document `running`) it cancels it first. The start is Running only after `accepted` came back (a refusal or a response timeout
runs the existing `Fail` path with the message); the drive gate opens at Running, and the controller takes the click lock from T12
and calls `recorder.BeginFlow`. `StartMission(spawn, goal, scenario, seed)` stays and builds a one-brick flow; without a ROS
connection a one-brick flow takes the legacy path (goal logged, evaluator decides) and a multi-brick flow is refused with a clear
message (see research, open question 1). Why: the start is deterministic fixed-step code that must stay in one place.

### T16: MissionController follow, cancel and finish

- **Status**: pending
- **Category**: implementation
- **Depends on**: T15
- **Files**: `Assets/DeliveryBot/Scripts/MissionController.cs`

While a flow is Running the controller follows `/mission/state`: forwards documents to the recorder, exposes the current brick
index and latest document (for the HUD and the minimap), notifies the current target through `GoalPublisher.NotifyGoal`, and
finishes on a terminal state (succeeded -> Reached, partial -> Partial, failed -> Failed, cancelled -> Aborted). Esc and `Abort()`
call `/mission/cancel` once and then finish as Aborted immediately (the existing return-to-Setup behaviour), after one stop
command. A `/goal_pose` from outside that cancels the mission also ends it as Aborted with the manager's message in the log. The
overall timeout (from `MissionFlow`) calls cancel and finishes `TimedOut`. The result gets the legs through the recorder and
`GoalId`/`SpawnId` from the request; `MissionFinished` and the JSONL write behave as before; the click lock is released on every
exit path including disable and destroy. The evaluator is used only on the legacy one-brick path. The XML summary is updated
(minimap clicks now cancel a mission, hence the lock). Why: closes the flow loop; split from T15 to keep each diff reviewable.

### T17: Add the map flow overlay

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/MissionFlowOverlay.cs`

New component (created at runtime as a child of a map rect, so no prefab of the minimap needs editing) that draws numbered target
markers and connecting lines for a list of map points (start, targets in order, current target highlighted, finished ones dimmed)
using the same `MinimapView` mapping as `MinimapMarkerGraphic`; numbers are pooled `Text` children, lines and markers one UI
mesh. Used by the setup map (T20) and the minimap (T19). Why: `MinimapMarkerGraphic` has no text and no multi-target drawing; a
separate small component avoids growing it.

### T18: Add the brick strip component

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3
- **Files**: `Assets/DeliveryBot/Scripts/FlowBrickStrip.cs`, `Assets/DeliveryBot/Scripts/FlowBrickCard.cs`

`FlowBrickCard` holds the references of one card (type label, target label, status accent, remove and move buttons, connector
line). `FlowBrickStrip` is a pooled horizontal list: clones one hidden template card per brick, lays them out left to right with
connector lines (like the GitHub Actions job graph), the Start card fixed first, a trailing `+` add button, and a read-only mode for
the HUD. API: bind to a `MissionFlow`, highlight/select an index, mark per-step status from a `MissionStateDoc`, events for select,
remove, move and add. No `Update` allocations (pool, dirty flag). Why: one component serves the editor and the HUD.

### T19: Minimap: lock goal clicks during a flow and show the targets

- **Status**: pending
- **Category**: implementation
- **Depends on**: T12, T16, T17
- **Files**: `Assets/DeliveryBot/Scripts/MinimapPanel.cs`

Goal placing (`OnPointerDown/Up`, `PublishGoal`) is ignored while `GoalPublisher.GoalClicksLocked` is true; zoom, pan and maximize
keep working, and the hint text says "goal clicks disabled while a flow runs". The panel creates a `MissionFlowOverlay` for its
map rect and feeds it the flow's targets and the current index from the controller; the notify-only goal event already shows the
current target through the existing `OnGoalPublished`. Why: the lock enforces the pre-emption rule, the overlay shows progress.

### T20: Rewrite the setup panel as the flow editor

- **Status**: pending
- **Category**: implementation
- **Depends on**: T3, T16, T17, T18
- **Files**: `Assets/DeliveryBot/Scripts/MissionSetupPanel.cs`

Rewrite `MissionSetupPanel` (same class name so the prefab and HUD wiring stay) around `MissionFlow`: opens in "pick start" mode so
the first map click sets the Start brick (with the start preview move as today); the strip shows the bricks; the `+` palette adds
Go to (map) (selecting such a card puts the map into pick mode for that brick), Go to (location) with a dropdown of named
locations, Wait with a seconds field, Return to start; remove and reorder from the cards; failure policy dropdown plus a retry
count field; scenario dropdown and seed field reuse `MissionSetupModel`; Start validates through `MissionFlow` and calls
`StartFlow`, Free drive stays; hint and error texts come from `MissionFlow`. Map picking, snapping (`ZoneGrid.TrySnap`, 5 m), pending
markers and the `HudInput` rules are kept; the flow overlay (T17) draws the numbered targets on the setup map. No new hotkeys
(`O` toggling unchanged). Why: the user-facing core of the feature; split from the builder because panel fields define what the
builder wires.

### T21: Rebuild the setup prefab builder and add the shared strip builder

- **Status**: pending
- **Category**: implementation
- **Depends on**: T18, T20
- **Files**: `Assets/DeliveryBot/Editor/MissionSetupPanelPrefabBuilder.cs`, `Assets/DeliveryBot/Editor/FlowBrickStripBuilder.cs`

`FlowBrickStripBuilder` is a static helper (no menu) that creates the strip hierarchy (scroll area, hidden card template, `+`
button, connectors) with `HudBuilderUtil` and wires `FlowBrickStrip`/`FlowBrickCard`; it is used by this builder and by the HUD
builder (T22). `MissionSetupPanelPrefabBuilder` is rebuilt for the new layout: map on top (existing `BuildMapColumn` map and
markers kept), the strip below, the palette, wait seconds field, location dropdown, policy dropdown and retry field, scenario and
seed, Start and Free drive; fields wired by name to the T20 component. The prefab itself is regenerated in T27, not here. Why:
builders are Editor code that can be compiled and reviewed before any asset is regenerated.

### T22: Add the running HUD strip

- **Status**: pending
- **Category**: implementation
- **Depends on**: T16, T18, T21
- **Files**: `Assets/DeliveryBot/Scripts/MissionFlowHud.cs`, `Assets/DeliveryBot/Editor/MissionFlowHudPrefabBuilder.cs`, `Assets/DeliveryBot/Editor/SimHudPrefabBuilder.cs`

`MissionFlowHud` shows a read-only `FlowBrickStrip` while a flow is Running (hidden otherwise and for one-brick legacy runs),
highlighting the current brick and statuses from the controller's latest `MissionStateDoc`; it never takes the keyboard.
`MissionFlowHudPrefabBuilder` has a `Tools > Delivery Bot > Build Mission Flow HUD` menu that writes `UI/Panels/MissionFlowHud.prefab`;
`SimHudPrefabBuilder` nests it as a top-centre panel (between the LiDAR slot and the performance slot, narrow height) so the 3D view
stays free. Why: the running progress view the user asked for.

### T23: Support several targets in the trace window

- **Status**: pending
- **Category**: implementation
- **Depends on**: none
- **Files**: `Assets/DeliveryBot/Scripts/Mission/MissionTraceGeometry.cs`

Add overloads of `SquareWindow` (and the matching fit helper) that take a list of target points instead of one goal, so the square
route window covers the trajectory and all targets; the single-goal overloads delegate to them and keep their exact results. Why:
the result trace must show every leg's target inside the window from the `result-trace-window` work.

### T24: Test the multi-target trace window

- **Status**: pending
- **Category**: test
- **Depends on**: T23
- **Files**: `Assets/DeliveryBot/Tests/Editor/Mission/MissionTraceGeometryTests.cs`

Tests: single goal result identical to before (regression), several targets all inside the window, targets far outside the
trajectory enlarge the window, minimum side kept, empty list falls back like a missing goal. Why: the window rule is pure maths.

### T25: Draw numbered targets in the trace graphic

- **Status**: pending
- **Category**: implementation
- **Depends on**: T23, T17
- **Files**: `Assets/DeliveryBot/Scripts/MissionTraceGraphic.cs`

`SetTrace` accepts the leg targets (positions in order); the graphic draws a marker and a leg-coloured connector for each target
(succeeded vs failed vs skipped) and keeps the dashed start-goal line only for one-leg results; numbers are drawn by a
`MissionFlowOverlay` child (T17) so the graphic stays one mesh. The existing single-goal call keeps its look. Why: the result must
show where each brick was.

### T26: Result panel legs, numbered targets and flow history

- **Status**: pending
- **Category**: implementation
- **Depends on**: T9, T25, T7
- **Files**: `Assets/DeliveryBot/Scripts/MissionResultPanel.cs`, `Assets/DeliveryBot/Editor/MissionResultPanelPrefabBuilder.cs`

The panel shows a leg list (pooled rows from the T9 formatter) when the result has legs, passes the resolved target positions
(map ids parsed through `MapLocationId`, named ids through `SimLocations`; positions can also come from the leg itself) to the trace
and uses the T23 window; history loads by flow signature for multi-brick results and by spawn/goal for one-leg results. The
builder adds the leg list area and the trace overlay root. The prefab is regenerated in T27. Why: the user reads the flow outcome here.

### T27: Rebuild the UI prefabs through the menus

- **Status**: pending
- **Category**: chore
- **Depends on**: T21, T22, T26
- **Files**: `Assets/DeliveryBot/UI/Panels/MissionSetupPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MissionResultPanel.prefab`, `Assets/DeliveryBot/UI/Panels/MissionFlowHud.prefab`, `Assets/DeliveryBot/UI/SimHUD.prefab`

Run by the lead (Unity must be open on the project): `Tools > Delivery Bot > Build Mission Setup Panel`, `Build Mission Result Panel`,
`Build Mission Flow HUD`, then `Build Sim HUD` (nests all of them in the slots). Use `unity command` menu execution or the editor
menu; confirm the console is clean and that no missing-reference warning comes from the panels (`WarnAboutMissingReferences`). The
known gotcha applies: a HUD rebuild adds an unsaved HUD instance to the open scene; discard it in the Scene (do not save the scene).
Why: prefabs are generated assets, so regeneration is a separate, reviewable step.

### T28: Update README, CLAUDE.md and the UI notes

- **Status**: pending
- **Category**: docs
- **Depends on**: T27
- **Files**: `README.md`, `CLAUDE.md`

README: rewrite the Mission controller section (flow API, start sequence with `/mission/start`, Esc = `/mission/cancel`, one-brick
equivalence, offline behaviour, outcomes `Failed`/`Partial`), the setup overlay description and the `OverlaySlot` UI layout row,
add the HUD strip row, the minimap row (goal clicks locked during a flow), `missions.jsonl` (`flow_signature`, `legs`, evaluation
naming note) and the file tree. CLAUDE.md: update the "Command sources must not fight" line (`GoalPublisher` notify path and click
lock, `/mission/*` owned by `MissionController`) and the migration note. Why: README and CLAUDE.md state the contracts other
sessions rely on. The lead posts the follow-up notes on core#22 afterwards (asks for permission, not part of this task).

## Execution batches

| Batch | Tasks | Strategy | Notes |
| ----- | ----- | -------- | ----- |
| B1 | T1 | sequential | Lead-run pin bump and message generation; blocks T2, T13 |
| B2 | T2, T3, T5, T12 | parallel | Disjoint files: README, MissionFlow, MissionStateDoc, GoalPublisher |
| B3 | T4, T6, T7, T13 | parallel | Flow tests, doc tests, result model, ROS client; disjoint |
| B4 | T8, T9, T17, T18 | parallel | Stats legs, history/formatter, map overlay, brick strip; disjoint |
| B5 | T10, T11, T14, T23 | parallel | Tests for T7/T8 and T9, recorder, trace geometry; disjoint |
| B6 | T15, T24, T25 | parallel | Controller start, geometry tests, trace graphic; disjoint |
| B7 | T16 | sequential | Same file as T15 |
| B8 | T19, T20, T26 | parallel | Minimap, setup panel, result panel; disjoint |
| B9 | T21 | sequential | Builders (needs T20 field names) |
| B10 | T22 | sequential | HUD strip (uses the strip builder from T21; edits SimHudPrefabBuilder) |
| B11 | T27 | sequential | Lead-run prefab regeneration |
| B12 | T28 | sequential | Docs last, so they describe what shipped |

Repo mode B runs every batch's tasks one after another; parallel batches only document independence.

## Critical path

T3 → T7 → T8 → T14 → T15 → T16 → T20 → T21 → T22 → T27 → T28 (11 tasks)

## Manual checks

Play mode with Docker running (`docker compose -f docker/compose.yaml up -d`, core stack with the mission manager) and Unity focused:

- [ ] T20 – CitySim, Play – the setup overlay opens in "pick start" mode; first map click sets the Start brick, the robot previews there – Start card appears first, marker numbered 0
- [ ] T20 – CitySim – add Go to (map), click a sidewalk target; add Wait 5 s, Go to (location) from the dropdown, Return to start – cards chain left to right with connectors; numbered markers and lines on the map
- [ ] T20 – CitySim – click a target inside a building – pick refused with the snapping message, brick unchanged
- [ ] T20 – CitySim – remove and reorder cards; Start disabled with a hint for a flow with no Go to, a Wait of 0 or two targets under 1 m apart – hints match `MissionFlow`
- [ ] T15, T16 – CitySim – Start the flow – robot resets at the start, drives the legs in order, dwells at the Wait, drives back at Return to start; the log shows `/mission/start` accepted
- [ ] T22 – CitySim – while running – the HUD strip highlights the current brick and marks finished ones; the minimap shows the numbered targets and the current one
- [ ] T19 – CitySim – while running, click on the minimap – no goal is published, the mission is not cancelled, the hint says goal clicks are disabled; after the flow a click works again
- [ ] T16 – CitySim – Esc during a leg – robot halts, setup returns, `ros2 topic echo /mission/state` shows `cancelled`
- [ ] T16 – CitySim, `ros2 topic pub --once /goal_pose` during a flow – mission ends `cancelled` (pre-empted), Unity returns to setup without a stuck gate
- [ ] T16 – CitySim – failure policies with an unreachable target (blocked scenario): abort ends `Failed`, skip continues and ends `Partial`, retry N retries then aborts
- [ ] T26 – CitySim – after a finished flow – result panel lists the legs, the trace shows all numbered targets in the square window, history lists earlier runs of the same flow
- [ ] T15 – CitySim – a one-brick flow (Start + Go to) – behaves like the old spawn -> goal mission; its history still lists the earlier runs of that spawn and goal
- [ ] T15 – CitySim, stack stopped – a one-brick flow starts offline (keyboard driving, goal detection); a multi-brick flow is refused with a message
- [ ] T15 – CitySim – start twice in a row, then stop Unity mid-flow and restart Play – the stale mission is cancelled before the new start, no "mission running" refusal
- [ ] T22 – CitySim – at 16:9, 16:10 and 21:9 – the HUD strip does not overlap the LiDAR panel, the performance card or the camera column
- [ ] T27 – DriveTest.unity (no flow) – Play still works without console errors from the new components

Unity tests: after T11, T24 and at the end run the full EditMode suite (`unity command run_tests editor --timeout 400 --format json`).

## Out of scope

- Core side of the mission manager (done in delivery_bot_core#90); new brick types (conditions, loops, parallel branches, "pick up/drop off").
- Saving, loading and naming flows or sharing them with core's YAML missions (the core can load `<name>.yaml`, the sim only sends inline JSON).
- 3D `MissionMarkers` for every target (start and last target only).
- Step timeouts or a watchdog in the manager (core limitation); Unity only has the overall flow timeout.
- Editing a flow while it runs; resuming a cancelled flow.
- Changes to `MissionSetupModel` (kept for scenario and seed), perception, planning or grid-step logic, protected paths.
- `gh issue comment` notes on delivery_bot_core#22 (lead, with permission).

## Rollback strategy

Revert the PR. The persisted data stays readable either way: `missions.jsonl` lines from flows (extra `flow_signature` and `legs`
fields, outcome values 3 and 4) are ignored by older code except that older builds map unknown outcomes through the formatter's
default; no data migration is needed. Because the old `StartMission` path and the legacy one-brick fallback stay, a partial rollback
of the UI tasks (T20 to T22, T27) leaves a working controller. The pin bump (T1) can be reverted separately by resetting the
submodule pointer and regenerating the messages.
