# Status — 22-brick-flow

- T1 done: core pin 2e4d4f8 → a61f07e (core#90, mission manager); URDF sync OK; generated StartMissionRequest/Response (RosMessages/DeliveryBotInterfaces/srv); compile clean.
- T2 done: README topic table rows for /mission/start, /mission/cancel, /mission/state.
- T3 done: MissionFlow model (editing, validation, mission JSON, signature, timeout estimate).
- T5 done: MissionStateDoc parser (outcome mapping left to the controller, T16).
- T4 done: MissionFlowTests (24 tests); Mission suite 389/389.
- T6 done: MissionStateDocTests; Mission suite 389/389.
- T7 done: Failed/Partial outcomes (3, 4), flow request, flow_signature and legs in MissionResult.
- T8 done: MissionStats legs (BeginLeg/CloseLeg/SetLegInfo, per-leg driven/duration/final distance, counter sums).
- T9 done: MissionHistory.LoadFlow (named LoadFlow, not an overload, to avoid null ambiguity), formatter labels for Failed/Partial, LegRow, HistoryRowSuffix.
- T10 done: state machine flow tests and leg stats tests; Mission suite 414/414 after T10+T11.
- T11 done: history by flow signature and formatter tests; Mission suite 414/414.
- T12 done: GoalPublisher.NotifyGoal, owner-keyed minimap click lock (LockGoalClicks/UnlockGoalClicks/GoalClicksLocked); compile clean.
- T13 done: MissionFlowClient (/mission/start, /mission/cancel, /mission/state); compile clean.
- T14 done: MissionStatsRecorder.BeginFlow (leg 0 at start) and OnFlowState (legs, per-leg counters, close on terminal doc); grid matcher off in flow mode.
- T15 done: MissionController.StartFlow (snapshot, validate, fixed-step start, stale cancel, /mission/start accepted -> Running, click lock, recorder.BeginFlow); StartMission builds a one-brick flow; offline one-brick keeps the legacy path.
- T16 done: controller follows /mission/state, Esc/timeout cancel, end-state outcome mapping (MissionFlowOutcome + tests), click lock released on every exit; EditMode 874/874.
- T16 note: Scripts/Mission/MissionFlowOutcome.cs and Tests/Editor/Mission/MissionFlowOutcomeTests.cs were added outside T16's Files (accepted by the lead).
- T16 follow-ups: inspector timeout as per-leg allowance, connection-loss Failed, deferred abort during AwaitStart, early click lock, final leg status, empty mission_id guard; recorder.SetOpenLegFinal added (T14 file, accepted as part of the follow-up).
- T17 done: MissionFlowOverlay (one UI mesh for start/target discs and lines, pooled Text numbers, dirty-flag rebuild, Create(mapRect)).
- T18 done: FlowBrickCard + FlowBrickStrip (pooled cards cloned from a hidden template, connectors, Start card, + button, per-step accents, selected/current highlight, read-only mode, events).
- T18 note: Scripts/Mission/FlowStripLayout.cs and Tests/Editor/Mission/FlowStripLayoutTests.cs (pure layout helper + tests) were added outside T18's Files.
- T19 done: MinimapPanel ignores goal clicks while GoalPublisher.GoalClicksLocked (no marker, no placing; a lock during a drag drops the pending goal), hint says goal clicks are disabled, own "minimap" literal replaced by GoalPublisher.MinimapSource, flow overlay fed from MissionController.FlowDoc.
- T20 done: MissionSetupPanel rewritten as the flow editor (Start pick mode, brick strip, palette, per-brick editors, policy/retries, scenario/seed, StartFlow, flow overlay on the setup map); MissionSetupPanelPrefabBuilder does not compile against it until T21.
- T21 done: FlowBrickStripBuilder.Create (shared strip hierarchy) and MissionSetupPanelPrefabBuilder rebuilt (map left, settings right, strip below, palette, editor rows, bottom texts); prefab not regenerated (T27).
- T22 done: MissionFlowHud (read-only strip, shown while a multi-brick flow runs), MissionFlowHudPrefabBuilder menu, SimHudPrefabBuilder nests it in a top-centre FlowHudSlot.
- T23 done: MissionTraceGeometry.SquareWindow/FitToContent overloads take a target list (single-goal ones delegate, same results).
- T24 done: MissionTraceGeometryTests cover the multi-target window (regression, all inside, enlarge, min side, empty list); 34 geometry tests pass.
- T25 done: MissionTraceGraphic.SetTrace(result, goal, IReadOnlyList<TraceTarget>, window...) draws status-coloured dashed connectors and a diamond per target, numbers via a lazily created MissionFlowOverlay child (transparent discs); one-target/classic calls unchanged.
- T26 done: MissionResultPanel shows legs (legsCaptionText, legRows), passes leg targets to the trace and the multi-target window, uses MissionHistory.LoadFlow for multi-brick results; builder adds the leg block (window 760 high); prefab not regenerated (T27). Full EditMode suite: 886 passed.
- T20-T22 review fixes: strip select transition None, read-only target label full width, ROS text height, shared TargetLabel, (missing) location entry.
- T24 fix: FitToContent targets test asserts a concrete goal position.
- T25/T26 fix: targets are labelled with the brick number (MissionFlowOverlay.SetPath overload with numbers; result trace uses leg index + 1); lead-approved cross-task fix also touched MinimapPanel (T19) and MissionSetupPanel (T20) to pass step/brick numbers. Result panel loads the flow history whenever flow_signature is set and moves the history block up at runtime when there are no legs.
- T27 done: rebuilt MissionSetupPanel, MissionFlowHud (new), MissionResultPanel and SimHUD prefabs via the menus (Unity CLI); all new references wired; console clean. CitySim.unity picked up three default MissionController fields from a scene save (not committed; harmless).
- T28 done: README mission controller (flows, /mission/*, outcomes, offline, click lock, legs, flow history, HUD, restart note) and CLAUDE.md command-source rule.

- T28 reviewed by the lead (docs only). Full EditMode suite 886/886 after the last code change.
- Before testing: recreate the ROS stack (`docker compose -f docker/compose.yaml up -d --force-recreate`) so it runs the mission manager.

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

