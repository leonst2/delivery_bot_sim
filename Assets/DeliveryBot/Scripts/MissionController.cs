using System;
using System.Globalization;
using System.Threading.Tasks;
using DeliveryBot.Locations;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using RosMessageTypes.DeliveryBotInterfaces;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryBot
{
    /// <summary>
    /// Thin MonoBehaviour around <see cref="MissionStateMachine"/> (#53). The start sequence runs entirely on fixed
    /// steps in FixedUpdate, so the same request always gives the same step schedule:
    /// <list type="number">
    /// <item>wait for the next 10 Hz grid step (<see cref="SensorGrid.StepsUntilGrid"/>, computed once),</item>
    /// <item><see cref="SimControl.ResetAsync"/> at the spawn pose (polled via <c>IsCompleted</c>, no continuation),</item>
    /// <item><see cref="settleStepsAfterReset"/> steps, then <see cref="SimControl.LoadScenario"/>,</item>
    /// <item><see cref="settleStepsAfterScenario"/> steps, then the goal through <see cref="GoalPublisher"/>,</item>
    /// <item>Running, drive gate open.</item>
    /// </list>
    /// While Running, every fixed step feeds the ground-truth pose into <see cref="MissionEvaluator"/>. Planar frame:
    /// both the goal (<c>mapX</c>/<c>mapY</c>) and the robot (<c>robot.Root.transform.position.To&lt;FLU&gt;()</c>) are in
    /// the map frame (FLU, x/y), metres. Reached and timeout end the mission; the drive gate closes and one
    /// <c>SetCommand(0, 0)</c> stops the robot, whatever the outcome. Esc (<c>abortKey</c>) is read in Update and
    /// applied on the next fixed step: while Running it aborts and returns to Setup; during the start sequence it cancels
    /// the start (<c>Fail("aborted")</c>, back to Setup).
    /// <para>
    /// A brick flow (<see cref="StartFlow"/>) is run by the core mission manager: the last step of the sequence calls
    /// <c>/mission/start</c> instead of publishing a goal, and Running begins when it is accepted. While Running the
    /// controller follows <c>/mission/state</c> (recorder, current brick, current target through
    /// <see cref="GoalPublisher.NotifyGoal"/>) and finishes on its end state (succeeded = Reached, partial, failed,
    /// cancelled = Aborted). Esc calls <c>/mission/cancel</c> and finishes as Aborted at once; the overall timeout from
    /// the flow cancels and finishes as TimedOut. Any <c>/goal_pose</c> cancels a mission in the stack, so a minimap
    /// click would end the flow: the controller holds <see cref="GoalPublisher.LockGoalClicks"/> for the whole flow
    /// and releases it on every exit path. The evaluator decides only on the legacy path (a one-brick flow without ROS).
    /// </para>
    /// </summary>
    public class MissionController : MonoBehaviour
    {
        public const string EmptyScenario = "empty_street";

        enum Phase
        {
            None,
            WaitGrid,
            Resetting,
            SettleReset,
            SettleScenario,
            CancelStale,
            AwaitStart,
        }

        [Header("References (found automatically if empty)")]
        [SerializeField] SimControl sim;
        [SerializeField] DriveCommandSubscriber driveCommands;
        [Tooltip("Optional run statistics (#55). Resolved on this GameObject if empty; without one the mission runs as before.")]
        [SerializeField] MissionStatsRecorder recorder;
        [Tooltip("Client of the core mission manager. Resolved on this GameObject, or added at runtime, if empty.")]
        [SerializeField] MissionFlowClient flowClient;
        [Tooltip("Simulated trams. Resolved in the scene, or added to this GameObject at runtime, if empty.")]
        [SerializeField] TramSpawner tramSpawner;

        // True when the run asked for trams but none could run (no tram network in the city). The result then says so.
        bool m_TramsNotRun;
        TramSettings m_FreeDriveTrams;

        [Header("Mission")]
        [Tooltip("Planar distance (m) to the goal that counts as reached.")]
        [SerializeField] float goalTolerance = 0.5f;
        [Tooltip("Sim seconds after which a running mission times out. For a flow it is the allowance per driving brick; the overall timeout adds every Wait.")]
        [SerializeField] float timeout = 300f;
        [Tooltip("Speed (m/s) below which the robot counts as at rest.")]
        [SerializeField] float restSpeed = 0.05f;
        [Tooltip("Sim seconds the robot has to stay below the rest speed.")]
        [SerializeField] float restTime = 0.5f;
        [Tooltip("Scenario used when the request has none (or \"none\").")]
        [SerializeField] string defaultScenario = EmptyScenario;
        [Tooltip("Aborts the mission (Running) or cancels the start. Read in Update, applied on the next fixed step.")]
        [SerializeField] Key abortKey = Key.Escape;

        [Header("Start sequence (fixed steps)")]
        [Tooltip("Steps between the finished reset and the scenario load.")]
        [SerializeField] int settleStepsAfterReset = 10;
        [Tooltip("Steps between the scenario load and the goal publish.")]
        [SerializeField] int settleStepsAfterScenario = 5;
        [Tooltip("Steps to wait for the reset task before the start fails (SimControl.restTimeout is 5 s = 250 steps).")]
        [SerializeField] int resetTimeoutSteps = 400;
        [Tooltip("Steps to wait for a /mission/start or /mission/cancel response before the start fails (250 = 5 s).")]
        [SerializeField] int flowCallTimeoutSteps = 250;
        [Tooltip("Fixed steps without a ROS connection while a flow runs before it finishes as Failed (250 = 5 s).")]
        [SerializeField] int flowDisconnectSteps = 250;

        readonly MissionStateMachine m_Machine = new MissionStateMachine();

        Phase m_Phase;
        int m_StepsLeft;
        int m_ResetStepsWaited;
        Task<ResetSimResponse> m_Reset;
        Task<ResetSimResponse> m_Preview; // fire-and-forget Setup preview; only polled to log a failure
        SimLocation m_Spawn;
        SimLocation m_Goal;
        readonly MissionEvaluator m_Evaluator = new MissionEvaluator();
        bool m_AbortRequested;
        bool m_Finishing; // re-entrancy guard: MissionFinished fires while State is still Running

        // Brick flow (delivery_bot_core#22). m_Flow is the snapshot taken at StartFlow, so the setup can keep editing.
        MissionFlow m_Flow;
        FlowLocationResolver m_Resolver;
        bool m_UseRos;          // the core mission manager runs the flow (otherwise the legacy one-goal path)
        string m_MissionId = string.Empty;
        double m_FlowStartT;
        bool m_CoreMayRun;      // a /mission/start was sent and may have been accepted: cancel it if the start fails
        int m_CancelsSent;
        string m_StartJson = string.Empty;
        MissionStateDoc m_PendingDoc;   // newest document of this mission, handled on the next fixed step
        MissionStateDoc m_FlowDoc;      // last handled document of this mission
        bool m_CoreEnded;               // the stack reported an end state: no cancel needed
        bool m_FlowSubscribed;
        double m_FlowTimeout;
        double m_FlowElapsed;
        float m_FlowDistance = float.PositiveInfinity;
        Vector2 m_FlowTarget;
        bool m_HasFlowTarget;
        int m_NotifiedStep = -1;
        bool m_AbortPending;            // Esc during AwaitStart: handled when the start response arrives
        int m_DisconnectedSteps;
        string m_EndMessage = string.Empty;

        // Service call in flight. The callbacks only set these fields; FixedUpdate polls them (deterministic steps).
        int m_CallToken;
        bool m_CallDone;
        bool m_CallOk;
        string m_CallMessage = string.Empty;
        string m_CallMissionId = string.Empty;
        int m_CallWaited;

        public MissionState State => m_Machine.State;
        public bool IsStarting => m_Machine.IsStarting;
        public string LastError => m_Machine.LastError;
        public MissionRequest CurrentRequest => m_Machine.Request;
        public bool HasRequest => m_Machine.HasRequest;
        public MissionResult LastResult => m_Machine.LastResult;

        public float GoalTolerance => goalTolerance;
        public float Timeout => timeout;
        public float RestSpeed => restSpeed;
        public float RestTime => restTime;

        /// <summary>Latest planar distance to the goal (m, ground truth). +Infinity before the first sample.</summary>
        public float DistanceToGoal => m_UseRos ? m_FlowDistance : m_Evaluator.DistanceToGoal;

        /// <summary>Sim seconds since the first Running sample.</summary>
        public double Elapsed => m_UseRos ? m_FlowElapsed : m_Evaluator.Elapsed;

        /// <summary>True while a flow runs in the core mission manager (Running, not the legacy local path).</summary>
        public bool IsFlowRunning => State == MissionState.Running && m_UseRos;

        /// <summary>Index of the running brick of the current flow, -1 when none or not a flow run.</summary>
        public int CurrentBrickIndex => IsFlowRunning && m_FlowDoc != null ? m_FlowDoc.current : -1;

        /// <summary>The newest <c>/mission/state</c> document of the running flow, null before the first one.</summary>
        public MissionStateDoc FlowDoc => IsFlowRunning ? m_FlowDoc : null;

        public event Action<MissionState> StateChanged;
        public event Action<MissionResult> MissionFinished;

        void Awake()
        {
            m_Machine.StateChanged += OnMachineStateChanged;
            m_Machine.MissionFinished += OnMachineFinished;
            m_Resolver = ResolveFlowLocation;
        }

        void Start()
        {
            ResolveReferences();
            ApplyGate();
        }

        void OnEnable() => ApplyGate();

        void Update()
        {
            if (State != MissionState.Running && !IsStarting) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && abortKey != Key.None && keyboard[abortKey].wasPressedThisFrame)
                m_AbortRequested = true;
        }

        void OnDisable()
        {
            m_AbortRequested = false;
            if (IsStarting) Fail("controller disabled");
            else if (IsFlowRunning && !m_CoreEnded && flowClient != null)
            {
                m_CoreEnded = true;
                flowClient.Cancel(null); // do not leave the flow running in the stack
            }
            if (driveCommands != null) driveCommands.AcceptCommands = false;
            HudInput.Unblock(this);
            GoalPublisher.UnlockGoalClicks(this);
        }

        void OnDestroy()
        {
            m_Machine.StateChanged -= OnMachineStateChanged;
            m_Machine.MissionFinished -= OnMachineFinished;
            HudInput.Unblock(this);
            GoalPublisher.UnlockGoalClicks(this);
            if (flowClient != null && m_FlowSubscribed) flowClient.StateReceived -= OnFlowStateReceived;
            m_FlowSubscribed = false;
            if (driveCommands != null) driveCommands.AcceptCommands = false;
        }

        /// <summary>True when the current run asked for trams but the city has no tram network, so none ran.</summary>
        public bool TramsUnavailable => m_TramsNotRun;

        void ReconcileTrams(MissionResult result)
        {
            if (!m_TramsNotRun || result == null) return;
            result.trams_enabled = false;
            result.tram_headway = 0;
        }

        /// <summary>The trams choice used by <see cref="StartFreeDrive"/> (the setup panel pushes it).</summary>
        public void SetFreeDriveTrams(TramSettings trams) => m_FreeDriveTrams = trams;

        /// <summary>
        /// Free drive: clears the trams and, when the remembered setup choice is on, starts them with the current
        /// <see cref="SimRandom.Seed"/>. Esc and <see cref="ReturnToSetup"/> leave trams running; the next start,
        /// preview reset or free drive clears them.
        /// </summary>
        public void StartFreeDrive()
        {
            if (State == MissionState.Running || IsStarting)
            {
                Debug.LogWarning($"[Mission] Free drive trams ignored in state {State}{(IsStarting ? " (starting)" : "")}.");
                return;
            }
            ResolveReferences();
            tramSpawner.Begin(m_FreeDriveTrams, SimRandom.Seed);
            m_TramsNotRun = false;
        }

        void ResolveReferences()
        {
            if (sim == null) sim = FindFirstObjectByType<SimControl>();
            if (driveCommands == null) driveCommands = FindFirstObjectByType<DriveCommandSubscriber>();
            if (recorder == null) recorder = GetComponent<MissionStatsRecorder>();
            if (flowClient == null) flowClient = GetComponent<MissionFlowClient>();
            if (flowClient == null) flowClient = FindFirstObjectByType<MissionFlowClient>();
            if (flowClient == null) flowClient = gameObject.AddComponent<MissionFlowClient>();
            if (tramSpawner == null) tramSpawner = FindFirstObjectByType<TramSpawner>();
            if (tramSpawner == null) tramSpawner = gameObject.AddComponent<TramSpawner>();
            if (!m_FlowSubscribed)
            {
                flowClient.StateReceived += OnFlowStateReceived;
                m_FlowSubscribed = true;
            }
        }

        void OnFlowStateReceived(MissionStateDoc doc)
        {
            // Documents of other missions (an earlier session's, or before our start was accepted) are ignored here;
            // CompleteRosStart picks up the client's latest one.
            if (doc != null && m_UseRos && State == MissionState.Running && doc.mission_id == m_MissionId)
                m_PendingDoc = doc;
        }

        // Named locations of the scene (any kind) for the flow model; map ids are parsed by MissionFlow itself.
        bool ResolveFlowLocation(string id, out Vector2 position, out float yawDeg)
        {
            position = default;
            yawDeg = 0f;
            var locations = SimLocations.Current;
            if (locations == null || string.IsNullOrEmpty(id) || !locations.TryGet(id, out SimLocation location)) return false;
            position = new Vector2((float)location.mapX, (float)location.mapY);
            yawDeg = (float)(location.mapYaw * Mathf.Rad2Deg);
            return true;
        }

        static bool TryResolveLocation(SimLocations locations, string id, LocationKind preferred, out SimLocation location) =>
            locations.TryResolve(id, preferred, out location) || locations.TryGet(id, out location);

        // Stops the recorder if one is attached and recording (it disables itself).
        void EndRecorder()
        {
            if (recorder != null && recorder.IsRecording) recorder.End();
        }

        // ---------------------------------------------------------------- API

        /// <summary>
        /// Starts a mission. Returns false (and logs why) if it is not accepted: not in Setup, already starting, or an
        /// unknown spawn/goal id (then <see cref="LastError"/> is set). The rest of the start can still fail later;
        /// watch <see cref="State"/> and <see cref="LastError"/>.
        /// </summary>
        public bool StartMission(string spawnId, string goalId, string scenario, uint seed, TramSettings trams = default)
        {
            // A spawn to goal mission is a one-brick flow.
            var flow = new MissionFlow();
            flow.SetStart(spawnId);
            flow.Append(MapLocationId.IsMapId(goalId) ? FlowBrick.GoToMap(goalId) : FlowBrick.GoToLocation(goalId));
            return StartFlow(flow, scenario, seed, trams);
        }

        /// <summary>
        /// Starts a brick flow: the robot is reset at the flow's start, then the core mission manager gets the flow
        /// through <c>/mission/start</c>. The flow is copied, so the caller may keep editing it. Returns false (and
        /// logs why) if it is not accepted: not in Setup, already starting or a null flow. An invalid flow is
        /// accepted and then fails the start with the reason in <see cref="LastError"/>. Without a ROS connection a
        /// one-brick flow runs the legacy local path (goal only logged, the evaluator decides); a longer flow is
        /// refused.
        /// </summary>
        public bool StartFlow(MissionFlow flow, string scenario, uint seed, TramSettings trams = default)
        {
            if (flow == null)
            {
                Debug.LogWarning("[Mission] Start rejected: no flow.");
                return false;
            }
            string resolved = ResolveScenario(scenario);
            if (!m_Machine.BeginStart(new MissionRequest(flow.Clone(), resolved, seed, trams)))
            {
                Debug.LogWarning($"[Mission] Start rejected in state {State}{(IsStarting ? " (already starting)" : "")}.");
                return false;
            }
            return BeginSequence();
        }

        /// <summary>
        /// Aborts a running mission: closes the gate, sends one stop, finishes as Aborted with the current numbers and
        /// returns to Setup right away. No-op (false) outside Running or while a finish is in progress.
        /// </summary>
        public bool Abort()
        {
            if (State != MissionState.Running || m_Finishing) return false;
            if (!FinishMission(MissionOutcome.Aborted)) return false;
            ReturnToSetup();
            return true;
        }

        /// <summary>Replays the last request after a finished mission.</summary>
        public bool Restart()
        {
            if (m_Finishing || !m_Machine.Restart()) return false;
            m_Evaluator.Cancel();
            EndRecorder();
            return BeginSequence();
        }

        /// <summary>Finished back to Setup.</summary>
        public bool ReturnToSetup()
        {
            if (m_Finishing || !m_Machine.ReturnToSetup()) return false;
            m_Evaluator.Cancel();
            EndRecorder();
            return true;
        }

        /// <summary>
        /// Setup preview: puts the robot at the spawn right away (immediate reset, no grid wait, no scenario, no goal,
        /// no state change, not recorded). Only in Setup while no start or finish is in progress. A later
        /// <see cref="StartMission"/> does its own grid-aligned reset, which supersedes a pending preview reset; the start
        /// sequence only polls its own task. Rejections are logged and leave <see cref="LastError"/> alone.
        /// </summary>
        public bool PreviewSpawn(string spawnId, uint seed = 42)
        {
            if (State != MissionState.Setup || IsStarting || m_Finishing)
            {
                Debug.LogWarning($"[Mission] Preview rejected in state {State}{(IsStarting ? " (starting)" : "")}.");
                return false;
            }
            ResolveReferences();
            var locations = SimLocations.Current;
            if (locations == null)
            {
                Debug.LogWarning("[Mission] Preview rejected: no SimLocations in the scene.");
                return false;
            }
            if (!locations.TryResolve(spawnId, LocationKind.Spawn, out SimLocation spawn))
            {
                Debug.LogWarning($"[Mission] Preview rejected: unknown spawn '{spawnId}'.");
                return false;
            }
            if (sim == null)
            {
                Debug.LogWarning("[Mission] Preview rejected: no SimControl in the scene.");
                return false;
            }
            m_Preview = sim.ResetAsync(spawn.position, spawn.rotation, seed);
            Debug.Log($"[Mission] Preview: robot at {spawnId}");
            return true;
        }

        // Logs a failed preview reset once; a superseded one (canceled or replaced by the start's reset) is ignored.
        void PollPreview()
        {
            if (m_Preview == null || !m_Preview.IsCompleted) return;
            var task = m_Preview;
            m_Preview = null;
            if (task.IsFaulted || (!task.IsCanceled && !task.Result.success))
                Debug.LogWarning($"[Mission] Preview reset failed: {(task.IsFaulted ? "reset task failed" : task.Result.message)}");
        }

        // ---------------------------------------------------------------- start sequence

        string ResolveScenario(string scenario)
        {
            if (string.IsNullOrEmpty(scenario) || string.Equals(scenario, "none", StringComparison.OrdinalIgnoreCase))
                scenario = string.IsNullOrEmpty(defaultScenario) || string.Equals(defaultScenario, "none", StringComparison.OrdinalIgnoreCase)
                    ? EmptyScenario
                    : defaultScenario;
            return scenario;
        }

        // Called right after the machine accepted BeginStart. Validates the locations, then arms the sequence.
        bool BeginSequence()
        {
            ResolveReferences();
            ApplyGate();
            var request = m_Machine.Request;

            m_Flow = request.Flow;
            m_UseRos = false;
            m_CoreMayRun = false;
            m_CancelsSent = 0;
            m_MissionId = string.Empty;
            m_PendingDoc = null;
            m_FlowDoc = null;
            m_CoreEnded = false;
            m_HasFlowTarget = false;
            m_NotifiedStep = -1;
            m_AbortPending = false;
            m_DisconnectedSteps = 0;
            m_EndMessage = string.Empty;
            m_FlowElapsed = 0.0;
            m_FlowDistance = float.PositiveInfinity;
            m_CallToken++; // a late response of an earlier start is ignored
            var locations = SimLocations.Current;
            if (locations == null) return Fail("no SimLocations in the scene");
            if (m_Flow == null) return Fail("no flow");
            string invalid = m_Flow.Validate(m_Resolver);
            if (invalid.Length > 0) return Fail(invalid);
            if (!TryResolveLocation(locations, m_Flow.StartId, LocationKind.Spawn, out m_Spawn))
                return Fail($"unknown start '{m_Flow.StartId}'");
            if (m_Flow.Count > 1 && !RosBridgeStatus.IsConnected)
                return Fail("a flow with several bricks needs the ROS stack, which is not connected");
            if (m_Flow.Count == 1 && !TryResolveLocation(locations, m_Flow.LastTargetId, LocationKind.Goal, out m_Goal))
                return Fail($"unknown goal '{m_Flow.LastTargetId}'");
            if (sim == null) return Fail("no SimControl in the scene");

            m_StepsLeft = -1; // computed once on the first FixedUpdate
            m_Preview = null; // a pending preview reset is superseded by the start's own reset
            m_Reset = null;
            m_Phase = Phase.WaitGrid;
            return true;
        }

        bool Fail(string reason)
        {
            m_AbortRequested = false;
            m_AbortPending = false;
            m_Phase = Phase.None;
            m_Reset = null;
            m_CallToken++;
            if (m_CoreMayRun)
            {
                // The start may have been accepted without us knowing: do not leave a mission running in the stack.
                m_CoreMayRun = false;
                if (flowClient != null) flowClient.Cancel(null);
            }
            GoalPublisher.UnlockGoalClicks(this);
            EndRecorder();
            m_Machine.FailStart(reason);
            Debug.LogWarning($"[Mission] Start failed: {m_Machine.LastError}");
            ApplyGate();
            return false;
        }

        void FixedUpdate()
        {
            PollPreview();
            if (m_AbortRequested)
            {
                m_AbortRequested = false;
                if (IsStarting)
                {
                    // The start may already be accepted: wait for the response, then cancel (see AwaitStart).
                    if (m_Phase == Phase.AwaitStart) m_AbortPending = true;
                    else Fail("aborted");
                    return;
                }
                if (State == MissionState.Running)
                {
                    Abort();
                    return;
                }
            }
            if (State == MissionState.Running)
            {
                RunningStep();
                return;
            }
            if (m_Phase != Phase.None && sim == null)
            {
                Fail("SimControl destroyed");
                return;
            }
            switch (m_Phase)
            {
                case Phase.WaitGrid:
                    if (m_StepsLeft < 0)
                    {
                        m_StepsLeft = SensorGrid.StepsUntilGrid(Time.fixedTimeAsDouble, Time.fixedDeltaTime);
                        if (m_StepsLeft < 0)
                        {
                            Fail("fixed time step never hits the 10 Hz sensor grid");
                            return;
                        }
                    }
                    if (m_StepsLeft > 0)
                    {
                        m_StepsLeft--;
                        return;
                    }
                    m_Reset = sim.ResetAsync(m_Spawn.position, m_Spawn.rotation, m_Machine.Request.Seed);
                    m_ResetStepsWaited = 0;
                    m_Phase = Phase.Resetting;
                    break;

                case Phase.Resetting:
                    if (!m_Reset.IsCompleted)
                    {
                        if (++m_ResetStepsWaited > resetTimeoutSteps) Fail("reset did not complete");
                        return;
                    }
                    if (m_Reset.IsFaulted || m_Reset.IsCanceled || !m_Reset.Result.success)
                    {
                        string why = m_Reset.IsCompleted && !m_Reset.IsFaulted && !m_Reset.IsCanceled
                            ? m_Reset.Result.message
                            : "reset task failed";
                        Fail($"reset failed: {why}");
                        return;
                    }
                    m_StepsLeft = Mathf.Max(0, settleStepsAfterReset);
                    m_Phase = Phase.SettleReset;
                    break;

                case Phase.SettleReset:
                    if (m_StepsLeft > 0)
                    {
                        m_StepsLeft--;
                        return;
                    }
                    var request = m_Machine.Request;
                    if (!sim.LoadScenario(request.Scenario, request.Seed, out string message))
                    {
                        Fail($"scenario load failed: {message}");
                        return;
                    }
                    // The reset and the scenario load above cleared the old trams; start this run's.
                    tramSpawner.Begin(request.Trams, request.Seed);
                    m_TramsNotRun = request.Trams.Enabled && !tramSpawner.Running;
                    m_StepsLeft = Mathf.Max(0, settleStepsAfterScenario);
                    m_Phase = Phase.SettleScenario;
                    break;

                case Phase.SettleScenario:
                    if (m_StepsLeft > 0)
                    {
                        m_StepsLeft--;
                        return;
                    }
                    m_Phase = Phase.None;
                    if (m_Flow.Count > 1 || RosBridgeStatus.IsConnected)
                    {
                        BeginRosStart();
                        break;
                    }
                    // The recorder begins before the publish so it sees the stack's new-goal HALT state.
                    if (recorder != null) recorder.Begin(m_Goal.mapX, m_Goal.mapY);
                    try
                    {
                        GoalPublisher.Instance.Publish(m_Goal.mapX, m_Goal.mapY, m_Goal.mapYaw, "mission");
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e, this); // Fail ends the recorder
                        Fail($"goal publish failed: {e.Message}");
                        return;
                    }
                    m_Evaluator.GoalTolerance = goalTolerance;
                    m_Evaluator.RestSpeed = restSpeed;
                    m_Evaluator.RestTime = restTime;
                    m_Evaluator.Timeout = timeout;
                    m_Evaluator.Start(new Vector2((float)m_Goal.mapX, (float)m_Goal.mapY));
                    m_Machine.CompleteStart();
                    ApplyGate(); // IsStarting is false now: release the keyboard block
                    var started = m_Machine.Request;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "[Mission] Running: {0} → {1}, scenario {2}, seed {3}, goal map ({4:F2}, {5:F2}), timeout {6:0.#} s",
                        started.SpawnId, started.GoalId, started.Scenario, started.Seed, m_Goal.mapX, m_Goal.mapY, timeout));
                    break;

                case Phase.CancelStale:
                    if (!m_CallDone)
                    {
                        if (++m_CallWaited > flowCallTimeoutSteps) Fail("/mission/cancel did not answer");
                        return;
                    }
                    SendStart(); // success false just means no mission was running
                    break;

                case Phase.AwaitStart:
                    if (!m_CallDone)
                    {
                        if (++m_CallWaited > flowCallTimeoutSteps) Fail("/mission/start did not answer");
                        return;
                    }
                    if (m_AbortPending)
                    {
                        if (m_CallOk && flowClient != null)
                        {
                            m_CoreMayRun = false;
                            flowClient.Cancel(OnCancelAnswered);
                        }
                        Fail("aborted");
                        return;
                    }
                    if (m_CallOk && string.IsNullOrEmpty(m_CallMissionId))
                    {
                        Fail("mission manager returned no mission id"); // Fail cancels what may be running
                        return;
                    }
                    if (m_CallOk)
                    {
                        CompleteRosStart();
                        break;
                    }
                    m_CoreMayRun = false;
                    // A mission the stack still runs (a stale one of an earlier session) refuses the start: cancel it, retry once.
                    if (m_CancelsSent < 2 && m_CallMessage.IndexOf("running", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        SendCancel();
                        break;
                    }
                    Fail($"mission manager refused the flow: {m_CallMessage}");
                    return;
            }
        }

        // ---------------------------------------------------------------- flow start (core mission manager)

        // At the step where the legacy path published the goal: cancel a stale mission, then send the flow.
        void BeginRosStart()
        {
            GoalPublisher.LockGoalClicks(this); // released by Fail and by every finish path
            if (!RosBridgeStatus.IsConnected)
            {
                Fail("ROS is not connected");
                return;
            }
            if (!m_Flow.TryToMissionJson(m_Resolver, out m_StartJson, out string error))
            {
                Fail(error);
                return;
            }
            m_UseRos = true;
            MissionStateDoc latest = flowClient != null ? flowClient.LatestDoc : null;
            if (latest != null && latest.IsRunning) SendCancel();
            else SendStart();
        }

        void SendCancel()
        {
            m_CancelsSent++;
            int token = ++m_CallToken;
            m_CallDone = false;
            m_CallWaited = 0;
            m_Phase = Phase.CancelStale;
            flowClient.Cancel((ok, message) =>
            {
                if (token != m_CallToken) return;
                m_CallDone = true;
                m_CallOk = ok;
                m_CallMessage = message;
            });
        }

        void SendStart()
        {
            int token = ++m_CallToken;
            m_CallDone = false;
            m_CallWaited = 0;
            m_Phase = Phase.AwaitStart;
            m_CoreMayRun = true;
            flowClient.StartMission(m_StartJson, (accepted, message, missionId) =>
            {
                if (token != m_CallToken) return;
                m_CallDone = true;
                m_CallOk = accepted;
                m_CallMessage = message;
                m_CallMissionId = missionId;
            });
        }

        // The manager accepted the flow: Running starts now (the gate opens in ApplyGate through StateChanged).
        void CompleteRosStart()
        {
            m_Phase = Phase.None;
            m_MissionId = m_CallMissionId;
            m_FlowStartT = Time.fixedTimeAsDouble;
            m_FlowTimeout = m_Flow.EstimatedTimeout(timeout);
            m_DisconnectedSteps = 0;
            m_FlowElapsed = 0.0;
            m_FlowDistance = float.PositiveInfinity;
            SetInitialFlowTarget();
            if (recorder != null) recorder.BeginFlow(m_Flow, m_Resolver);
            m_Machine.CompleteStart();
            ApplyGate();
            var started = m_Machine.Request;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[Mission] Running flow {0}: {1} bricks from {2}, scenario {3}, seed {4}, /mission/start accepted ({5})",
                m_MissionId, m_Flow.Count, started.SpawnId, started.Scenario, started.Seed, m_CallMessage));
            // The first document may have arrived before the response.
            MissionStateDoc latest = flowClient != null ? flowClient.LatestDoc : null;
            if (latest != null && latest.mission_id == m_MissionId) m_PendingDoc = latest;
        }

        // Distance before the first document: the first driving brick (a Return to start drives to the start).
        void SetInitialFlowTarget()
        {
            m_HasFlowTarget = false;
            for (int i = 0; i < m_Flow.Count; i++)
            {
                FlowBrick brick = m_Flow.Bricks[i];
                if (brick.Kind == FlowBrickKind.Wait) continue;
                string id = brick.Kind == FlowBrickKind.ReturnToStart ? m_Flow.StartId : brick.TargetId;
                if (MissionFlow.TryResolve(id, m_Resolver, out Vector2 position, out _))
                {
                    m_FlowTarget = position;
                    m_HasFlowTarget = true;
                }
                return;
            }
        }

        // ---------------------------------------------------------------- helpers

        // Ground-truth planar position of base_link in the map frame (FLU x/y), the frame of the goal.
        // yaw: rad, CCW from map x (ROS convention), from the root rotation via To<FLU>().
        bool TryGetRobotPlanar(out Vector2 position, out double yaw)
        {
            var robot = sim != null ? sim.Robot : null;
            if (robot == null || robot.Root == null)
            {
                position = default;
                yaw = 0;
                return false;
            }
            var t = robot.Root.transform;
            Vector3<FLU> p = t.position.To<FLU>();
            Quaternion<FLU> q = t.rotation.To<FLU>();
            position = new Vector2((float)p.x, (float)p.y);
            yaw = MinimapGeometry.YawFromQuaternion(q.x, q.y, q.z, q.w);
            return true;
        }

        void RunningStep()
        {
            if (m_Finishing) return;
            if (!TryGetRobotPlanar(out Vector2 position, out double yaw)) return;
            double now = Time.fixedTimeAsDouble;
            if (recorder != null) recorder.Sample(now, position.x, position.y, yaw);
            if (m_UseRos)
            {
                FlowRunningStep(now, position);
                return;
            }
            switch (m_Evaluator.Sample(now, position))
            {
                case MissionStatus.Reached:
                    FinishMission(MissionOutcome.Reached);
                    break;
                case MissionStatus.TimedOut:
                    FinishMission(MissionOutcome.TimedOut);
                    break;
            }
        }

        void UpdateFlowMetrics(double now, Vector2 position)
        {
            m_FlowElapsed = now - m_FlowStartT;
            m_FlowDistance = m_HasFlowTarget ? Vector2.Distance(position, m_FlowTarget) : float.PositiveInfinity;
        }

        // Flow Running step: hand the newest state document to the recorder, follow its target, finish on an end state or
        // on the overall timeout (the manager has no watchdog of its own).
        void FlowRunningStep(double now, Vector2 position)
        {
            MissionStateDoc doc = m_PendingDoc;
            m_PendingDoc = null;
            if (!RosBridgeStatus.IsConnected)
            {
                if (++m_DisconnectedSteps >= flowDisconnectSteps)
                {
                    m_CoreEnded = true; // no cancel call is possible
                    m_EndMessage = "ROS connection lost";
                    Debug.LogWarning("[Mission] ROS connection lost; finishing the flow as Failed.");
                    UpdateFlowMetrics(now, position);
                    FinishMission(MissionOutcome.Failed);
                    return;
                }
            }
            else
            {
                m_DisconnectedSteps = 0;
            }
            if (doc != null)
            {
                if (doc.RunState == FlowRunState.Unknown)
                    Debug.LogWarning($"[Mission] /mission/state has an unknown state '{doc.state}'; relying on the timeout.");
                m_FlowDoc = doc;
                if (recorder != null) recorder.OnFlowState(doc);
                MissionStateStep step = doc.CurrentStep;
                if (step != null && step.HasGoal && step.Started)
                {
                    m_FlowTarget = new Vector2(step.goal.x, step.goal.y);
                    m_HasFlowTarget = true;
                    if (m_NotifiedStep != doc.current)
                    {
                        m_NotifiedStep = doc.current;
                        GoalPublisher.Instance.NotifyGoal(step.goal.x, step.goal.y, step.goal.yaw, "mission");
                    }
                }
            }
            UpdateFlowMetrics(now, position);
            if (doc != null && doc.IsTerminal && MissionFlowOutcome.TryFromRunState(doc.RunState, out MissionOutcome outcome))
            {
                m_CoreEnded = true;
                Debug.Log($"[Mission] Flow {doc.mission_id} ended {doc.state}: {doc.message}");
                if (outcome == MissionOutcome.Aborted)
                {
                    // Cancelled from outside (for example a /goal_pose that pre-empted it): back to Setup like an Esc.
                    if (FinishMission(outcome)) ReturnToSetup();
                }
                else
                {
                    FinishMission(outcome);
                }
                return;
            }
            if (m_FlowElapsed >= m_FlowTimeout)
            {
                Debug.LogWarning($"[Mission] Flow timed out after {m_FlowElapsed:0.#} s sim time; cancelling it.");
                FinishMission(MissionOutcome.TimedOut);
            }
        }

        // Closes the gate, sends one stop, then finishes. m_Finishing blocks re-entrant Abort/Finish/Restart from
        // MissionFinished handlers (the machine is still Running while the event fires).
        bool FinishMission(MissionOutcome outcome)
        {
            if (State != MissionState.Running || m_Finishing) return false;
            m_Finishing = true;
            try
            {
                if (outcome == MissionOutcome.Aborted && TryGetRobotPlanar(out Vector2 position, out double yaw))
                {
                    double now = Time.fixedTimeAsDouble;
                    if (m_UseRos) UpdateFlowMetrics(now, position);
                    else m_Evaluator.Sample(now, position); // current numbers for the result
                    if (recorder != null) recorder.Sample(now, position.x, position.y, yaw);
                }
                float distance = DistanceToGoal;
                double elapsed = Elapsed;
                if (driveCommands != null) driveCommands.AcceptCommands = false;
                var robot = sim != null ? sim.Robot : null;
                if (robot != null) robot.SetCommand(0f, 0f);
                if (m_UseRos && recorder != null && recorder.IsRecording)
                    recorder.SetOpenLegFinal(LegStatusFor(outcome), m_EndMessage.Length > 0 ? m_EndMessage : LegMessageFor(outcome));
                if (m_UseRos && !m_CoreEnded && flowClient != null)
                {
                    // Esc or the overall timeout: stop the flow in the stack too (once).
                    m_CoreEnded = true;
                    flowClient.Cancel(OnCancelAnswered);
                }
                LogFinished(outcome, elapsed, distance);

                if (recorder == null || !recorder.IsRecording)
                {
                    return m_Machine.Finish(outcome, elapsed, distance);
                }

                // A fresh result per mission: the machine keeps it as LastResult. The machine overwrites
                // FinalDistanceToGoal, so pass a finite value (+Infinity, no sample yet, becomes 0 as in MissionStats.ApplyTo).
                var result = new MissionResult();
                recorder.FillResult(result);
                float finalDistance = float.IsFinite(distance) ? distance : 0f;
                bool finished = m_Machine.Finish(outcome, elapsed, finalDistance, result);
                if (finished) recorder.AppendJsonl(m_Machine.LastResult);
                recorder.End();
                return finished;
            }
            finally
            {
                m_Finishing = false;
                GoalPublisher.UnlockGoalClicks(this); // the click lock ends with the flow, whatever the outcome
            }
        }

        static string LegStatusFor(MissionOutcome outcome)
        {
            switch (outcome)
            {
                case MissionOutcome.TimedOut: return "timed_out";
                case MissionOutcome.Failed: return "failed";
                default: return "cancelled";
            }
        }

        static string LegMessageFor(MissionOutcome outcome)
        {
            switch (outcome)
            {
                case MissionOutcome.TimedOut: return "flow timed out";
                case MissionOutcome.Failed: return "flow failed";
                default: return "cancelled by the user";
            }
        }

        void OnCancelAnswered(bool success, string message)
        {
            if (!success && message != "no mission running")
                Debug.LogWarning($"[Mission] /mission/cancel: {message}");
        }

        void LogFinished(MissionOutcome outcome, double elapsed, float distance)
        {
            var request = m_Machine.Request;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[Mission] Finished: {0} in {1:F1} s sim time, {2:F2} m from {3} ({4} → {3}, {5}, seed {6}){7}",
                outcome, elapsed, distance, request.GoalId, request.SpawnId, request.Scenario, request.Seed,
                outcome == MissionOutcome.Aborted ? "; returning to Setup" : ""));
        }

        void ApplyGate()
        {
            if (driveCommands != null) driveCommands.AcceptCommands = State == MissionState.Running;
            // The keyboard stays blocked for the whole start sequence (it ends in Running or Fail, both call this).
            if (IsStarting) HudInput.Block(this);
            else HudInput.Unblock(this);
        }

        void OnMachineStateChanged(MissionState state)
        {
            ApplyGate();
            StateChanged?.Invoke(state);
        }

        void OnMachineFinished(MissionResult result)
        {
            // Before anyone sees the result: a run whose trams could not run is recorded as trams off.
            ReconcileTrams(result);
            MissionFinished?.Invoke(result);
        }

        [ContextMenu("Start test mission (first spawn → first goal)")]
        void StartTestMission()
        {
            var locations = SimLocations.Current;
            if (locations == null || locations.Spawns.Count == 0 || locations.Goals.Count == 0)
            {
                Debug.LogWarning("[Mission] Test mission needs at least one spawn and one goal in SimLocations.");
                return;
            }
            if (IsStarting)
            {
                Debug.LogWarning("[Mission] A mission is starting; use Esc or Abort mission to cancel it.");
                return;
            }
            if (State == MissionState.Running)
            {
                Debug.LogWarning("[Mission] A mission is running; use Esc or Abort mission first.");
                return;
            }
            if (State == MissionState.Finished) ReturnToSetup();
            StartMission(locations.Spawns[0].id, locations.Goals[0].id, EmptyScenario, 42);
        }

        [ContextMenu("Preview first spawn")]
        void PreviewFirstSpawnMenu()
        {
            var locations = SimLocations.Current;
            if (locations == null || locations.Spawns.Count == 0)
            {
                Debug.LogWarning("[Mission] Preview needs at least one spawn in SimLocations.");
                return;
            }
            PreviewSpawn(locations.Spawns[0].id);
        }

        [ContextMenu("Restart mission")]
        void RestartMissionMenu()
        {
            if (!Restart())
                Debug.LogWarning($"[Mission] Restart rejected in state {State}; it needs a finished mission.");
        }

        [ContextMenu("Return to setup")]
        void ReturnToSetupMenu()
        {
            if (!ReturnToSetup())
                Debug.LogWarning($"[Mission] Return to setup rejected in state {State}; it needs a finished mission.");
        }

        [ContextMenu("Abort mission")]
        void AbortMissionMenu()
        {
            if (!Abort())
                Debug.LogWarning($"[Mission] Abort rejected in state {State}; it needs a running mission.");
        }
    }
}
