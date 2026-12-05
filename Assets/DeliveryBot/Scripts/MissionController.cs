using System;
using System.Threading.Tasks;
using DeliveryBot.Locations;
using DeliveryBot.Mission;
using RosMessageTypes.DeliveryBotInterfaces;
using UnityEngine;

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
    /// Running checks, Esc, ground-truth sampling and the abort/restart details are added by the next task.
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
        SimLocation m_Spawn;
        SimLocation m_Goal;
        double m_StartTime; // sim time when Running began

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

        void OnDisable()
        {
            if (IsStarting) Fail("controller disabled");
            if (driveCommands != null) driveCommands.AcceptCommands = false;
        }

        void OnDestroy()
        {
            m_Machine.StateChanged -= OnMachineStateChanged;
            m_Machine.MissionFinished -= OnMachineFinished;
            if (driveCommands != null) driveCommands.AcceptCommands = false;
        }

        void ResolveReferences()
        {
            if (sim == null) sim = FindFirstObjectByType<SimControl>();
            if (driveCommands == null) driveCommands = FindFirstObjectByType<DriveCommandSubscriber>();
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

        /// <summary>Aborts a running mission (the next task finishes the details). No-op outside Running.</summary>
        public bool Abort()
        {
            if (State != MissionState.Running) return false;
            return m_Machine.Abort(SimTime() - m_StartTime, DistanceToGoal());
        }

        /// <summary>Replays the last request after a finished mission.</summary>
        public bool Restart()
        {
            if (!m_Machine.Restart()) return false;
            return BeginSequence();
        }

        /// <summary>Finished back to Setup.</summary>
        public bool ReturnToSetup() => m_Machine.ReturnToSetup();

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
            m_Reset = null;
            m_Phase = Phase.WaitGrid;
            return true;
        }

        bool Fail(string reason)
        {
            m_Phase = Phase.None;
            m_Reset = null;
            m_Machine.FailStart(reason);
            Debug.LogWarning($"[Mission] Start failed: {m_Machine.LastError}");
            ApplyGate();
            return false;
        }

        void FixedUpdate()
        {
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
                    try
                    {
                        GoalPublisher.Instance.Publish(m_Goal.mapX, m_Goal.mapY, m_Goal.mapYaw, "mission");
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e, this);
                        Fail($"goal publish failed: {e.Message}");
                        return;
                    }
                    m_StartTime = SimTime();
                    m_Machine.CompleteStart();
                    break;
            }
        }

        // ---------------------------------------------------------------- helpers

        static double SimTime() => Time.fixedTimeAsDouble;

        // Planar ground-truth distance of base_link to the goal (Unity XZ).
        float DistanceToGoal()
        {
            var robot = sim != null ? sim.Robot : null;
            if (robot == null || robot.Root == null) return float.NaN;
            Vector3 p = robot.Root.transform.position;
            return new Vector2(p.x - m_Goal.position.x, p.z - m_Goal.position.z).magnitude;
        }

        void ApplyGate()
        {
            if (driveCommands != null) driveCommands.AcceptCommands = State == MissionState.Running;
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
            StartMission(locations.Spawns[0].id, locations.Goals[0].id, EmptyScenario, 42);
        }
    }
}
