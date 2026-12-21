using System;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Pure state machine of the mission flow (#53). It owns neither the clock nor the evaluator: the MonoBehaviour
    /// feeds it the outcome and the numbers when the evaluator says so.
    /// <para>
    /// Transitions (anything else is rejected):
    /// Setup -&gt; Running via <see cref="BeginStart"/> then <see cref="CompleteStart"/>; a failed start
    /// (<see cref="FailStart"/>) stays in Setup, sets <see cref="LastError"/> and raises no
    /// <see cref="MissionFinished"/>. Running -&gt; Finished via <see cref="Finish(MissionOutcome,double,float)"/> or <see cref="Abort(double,float)"/>.
    /// Finished -&gt; Setup via <see cref="ReturnToSetup"/>, or <see cref="Restart"/> which replays the held request.
    /// </para>
    /// <para>
    /// Invalid calls return false and change nothing (no exceptions in normal use). <see cref="MissionFinished"/>
    /// is raised exactly once per mission, before <see cref="StateChanged"/> for Finished.
    /// </para>
    /// </summary>
    public class MissionStateMachine
    {
        MissionRequest m_Request;
        bool m_HasRequest;

        public MissionState State { get; private set; } = MissionState.Setup;

        /// <summary>True between <see cref="BeginStart"/> and <see cref="CompleteStart"/>/<see cref="FailStart"/>. State stays Setup.</summary>
        public bool IsStarting { get; private set; }

        /// <summary>Reason of the last failed start; null after a successful or new start attempt.</summary>
        public string LastError { get; private set; }

        /// <summary>The request of the current or last mission; only valid if <see cref="HasRequest"/>.</summary>
        public MissionRequest Request => m_Request;

        public bool HasRequest => m_HasRequest;

        /// <summary>Result of the last finished mission; null until one finished and after <see cref="BeginStart"/>.</summary>
        public MissionResult LastResult { get; private set; }

        /// <summary>Raised with the new state after every state change.</summary>
        public event Action<MissionState> StateChanged;

        /// <summary>Raised exactly once per mission when it finishes (reached, timed out or aborted).</summary>
        public event Action<MissionResult> MissionFinished;

        /// <summary>
        /// First phase of a start: only from Setup and not already starting. Stores the request, clears
        /// <see cref="LastError"/> and <see cref="LastResult"/>. The caller then resets the sim and calls
        /// <see cref="CompleteStart"/> or <see cref="FailStart"/>.
        /// </summary>
        public bool BeginStart(MissionRequest request)
        {
            if (State != MissionState.Setup || IsStarting)
            {
                return false;
            }
            m_Request = request;
            m_HasRequest = true;
            LastError = null;
            LastResult = null;
            IsStarting = true;
            return true;
        }

        /// <summary>Start succeeded: Setup -&gt; Running. Only while starting.</summary>
        public bool CompleteStart()
        {
            if (!IsStarting)
            {
                return false;
            }
            IsStarting = false;
            SetState(MissionState.Running);
            return true;
        }

        /// <summary>Start failed (reset failed, unknown scenario): stays in Setup, keeps <paramref name="error"/> in <see cref="LastError"/>.</summary>
        public bool FailStart(string error)
        {
            if (!IsStarting)
            {
                return false;
            }
            IsStarting = false;
            LastError = string.IsNullOrEmpty(error) ? "start failed" : error;
            return true;
        }

        /// <summary>
        /// Ends a running mission with <paramref name="outcome"/> and builds the result from the held request and the
        /// given numbers. Only from Running.
        /// </summary>
        public bool Finish(MissionOutcome outcome, double simDuration, float finalDistanceToGoal) =>
            Finish(outcome, simDuration, finalDistanceToGoal, null);

        /// <summary>
        /// Like <see cref="Finish(MissionOutcome,double,float)"/>, but keeps the run statistics of
        /// <paramref name="prepared"/> (#55). The machine overwrites outcome, spawn/goal ids, scenario, seed,
        /// <see cref="MissionResult.flow_signature"/>, <see cref="MissionResult.SimDuration"/> and <see cref="MissionResult.FinalDistanceToGoal"/> on that same
        /// instance, which becomes <see cref="LastResult"/>; the caller must not reuse it afterwards. A null
        /// <paramref name="prepared"/> is treated as an empty result. The machine does not sanitise
        /// <paramref name="finalDistanceToGoal"/> (the caller does, see MissionStats.ApplyTo). Returns false and
        /// changes nothing unless Running.
        /// </summary>
        public bool Finish(MissionOutcome outcome, double simDuration, float finalDistanceToGoal, MissionResult prepared)
        {
            if (State != MissionState.Running)
            {
                return false;
            }
            MissionResult result = prepared ?? new MissionResult();
            result.Outcome = outcome;
            result.SpawnId = m_Request.SpawnId;
            result.GoalId = m_Request.GoalId;
            result.Scenario = m_Request.Scenario;
            result.Seed = m_Request.Seed;
            result.flow_signature = m_Request.FlowSignature;
            result.trams_enabled = m_Request.Trams.Enabled;
            result.tram_headway = m_Request.Trams.Enabled ? TramSettings.ValidateHeadway(m_Request.Trams.HeadwaySeconds) : 0;
            result.SimDuration = simDuration;
            result.FinalDistanceToGoal = finalDistanceToGoal;
            LastResult = result;
            MissionFinished?.Invoke(LastResult);
            SetState(MissionState.Finished);
            return true;
        }

        /// <summary>Abort: <see cref="Finish(MissionOutcome,double,float)"/> with <see cref="MissionOutcome.Aborted"/>. Only from Running.</summary>
        public bool Abort(double simDuration, float finalDistanceToGoal) =>
            Finish(MissionOutcome.Aborted, simDuration, finalDistanceToGoal, null);

        /// <summary>Abort with a prepared result, see <see cref="Finish(MissionOutcome,double,float,MissionResult)"/>.</summary>
        public bool Abort(double simDuration, float finalDistanceToGoal, MissionResult prepared) =>
            Finish(MissionOutcome.Aborted, simDuration, finalDistanceToGoal, prepared);

        /// <summary>Finished -&gt; Setup. The request and result stay readable.</summary>
        public bool ReturnToSetup()
        {
            if (State != MissionState.Finished)
            {
                return false;
            }
            SetState(MissionState.Setup);
            return true;
        }

        /// <summary>
        /// Finished -&gt; Setup and a new start phase with the unchanged held request (same spawn, goal, scenario, seed).
        /// The caller then continues as after <see cref="BeginStart"/>.
        /// </summary>
        public bool Restart()
        {
            if (State != MissionState.Finished || !m_HasRequest)
            {
                return false;
            }
            SetState(MissionState.Setup);
            return BeginStart(m_Request);
        }

        void SetState(MissionState state)
        {
            State = state;
            StateChanged?.Invoke(state);
        }
    }
}
