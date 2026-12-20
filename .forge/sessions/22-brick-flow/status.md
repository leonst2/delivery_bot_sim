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
