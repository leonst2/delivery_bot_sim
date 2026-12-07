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
    /// the start (<c>Fail("aborted")</c>, back to Setup). Minimap clicks while Running only reach the stack; the mission
    /// keeps its own goal.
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
        }

        [Header("References (found automatically if empty)")]
        [SerializeField] SimControl sim;
        [SerializeField] DriveCommandSubscriber driveCommands;
        [Tooltip("Optional run statistics (#55). Resolved on this GameObject if empty; without one the mission runs as before.")]
        [SerializeField] MissionStatsRecorder recorder;

        [Header("Mission")]
        [Tooltip("Planar distance (m) to the goal that counts as reached.")]
        [SerializeField] float goalTolerance = 0.5f;
        [Tooltip("Sim seconds after which a running mission times out.")]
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
        public float DistanceToGoal => m_Evaluator.DistanceToGoal;

        /// <summary>Sim seconds since the first Running sample.</summary>
        public double Elapsed => m_Evaluator.Elapsed;

        public event Action<MissionState> StateChanged;
        public event Action<MissionResult> MissionFinished;

        void Awake()
        {
            m_Machine.StateChanged += OnMachineStateChanged;
            m_Machine.MissionFinished += OnMachineFinished;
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
            if (driveCommands != null) driveCommands.AcceptCommands = false;
            HudInput.Unblock(this);
        }

        void OnDestroy()
        {
            m_Machine.StateChanged -= OnMachineStateChanged;
            m_Machine.MissionFinished -= OnMachineFinished;
            HudInput.Unblock(this);
            if (driveCommands != null) driveCommands.AcceptCommands = false;
        }

        void ResolveReferences()
        {
            if (sim == null) sim = FindFirstObjectByType<SimControl>();
            if (driveCommands == null) driveCommands = FindFirstObjectByType<DriveCommandSubscriber>();
            if (recorder == null) recorder = GetComponent<MissionStatsRecorder>();
        }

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
        public bool StartMission(string spawnId, string goalId, string scenario, uint seed)
        {
            string resolved = ResolveScenario(scenario);
            if (!m_Machine.BeginStart(new MissionRequest(spawnId, goalId, resolved, seed)))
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
            if (!locations.TryGet(spawnId, out SimLocation spawn) || spawn.kind != LocationKind.Spawn)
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

            var locations = SimLocations.Current;
            if (locations == null) return Fail("no SimLocations in the scene");
            if (!locations.TryGet(request.SpawnId, out m_Spawn) || m_Spawn.kind != LocationKind.Spawn)
                return Fail($"unknown spawn '{request.SpawnId}'");
            if (!locations.TryGet(request.GoalId, out m_Goal) || m_Goal.kind != LocationKind.Goal)
                return Fail($"unknown goal '{request.GoalId}'");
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
            m_Phase = Phase.None;
            m_Reset = null;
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
                    Fail("aborted");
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
                    m_Evaluator.Sample(now, position); // current numbers for the result
                    if (recorder != null) recorder.Sample(now, position.x, position.y, yaw);
                }
                float distance = m_Evaluator.DistanceToGoal;
                double elapsed = m_Evaluator.Elapsed;
                if (driveCommands != null) driveCommands.AcceptCommands = false;
                var robot = sim != null ? sim.Robot : null;
                if (robot != null) robot.SetCommand(0f, 0f);
                LogFinished(outcome, elapsed, distance);

                if (recorder == null || !recorder.IsRecording)
                    return m_Machine.Finish(outcome, elapsed, distance);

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
            }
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

        void OnMachineFinished(MissionResult result) => MissionFinished?.Invoke(result);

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
