using System;

namespace DeliveryBot.Mission
{
    /// <summary>Public state of a mission (#53). A start in progress still reports <see cref="Setup"/>.</summary>
    public enum MissionState
    {
        Setup,
        Running,
        Finished,
    }

    /// <summary>How a mission ended.</summary>
    public enum MissionOutcome
    {
        Reached,
        TimedOut,
        Aborted,

        // Flow outcomes (delivery_bot_core#22). missions.jsonl stores the integers, so the values above must not change.
        /// <summary>A flow whose mission manager reported <c>failed</c> (a Go to brick failed under the abort policy).</summary>
        Failed = 3,

        /// <summary>A flow that ended with skipped bricks (<c>partial</c>).</summary>
        Partial = 4,
    }

    /// <summary>
    /// What the user asked for. Held by <see cref="MissionStateMachine"/> so a restart can replay it unchanged. A flow
    /// request (<see cref="Flow"/> set) carries the start id as <see cref="SpawnId"/> and the last target id as
    /// <see cref="GoalId"/>; classic spawn/goal requests leave <see cref="Flow"/> null.
    /// </summary>
    [Serializable]
    public struct MissionRequest
    {
        public string SpawnId;
        public string GoalId;
        public string Scenario;
        public uint Seed;

        /// <summary>Simulated trams for this run (off by default). Replayed unchanged on a restart.</summary>
        public TramSettings Trams;

        /// <summary>The brick flow, null for a classic spawn to goal request.</summary>
        [NonSerialized] public MissionFlow Flow;

        public MissionRequest(string spawnId, string goalId, string scenario, uint seed, TramSettings trams = default)
        {
            Trams = trams;
            SpawnId = spawnId;
            GoalId = goalId;
            Scenario = scenario;
            Seed = seed;
            Flow = null;
        }

        public MissionRequest(MissionFlow flow, string scenario, uint seed, TramSettings trams = default)
        {
            Trams = trams;
            Flow = flow;
            SpawnId = flow != null ? flow.StartId : string.Empty;
            GoalId = flow != null ? flow.LastTargetId : string.Empty;
            Scenario = scenario;
            Seed = seed;
        }

        public bool IsFlow => Flow != null;

        /// <summary>
        /// The flow's signature for flows of more than one brick, empty otherwise. One-brick flows are keyed by spawn
        /// and goal like classic missions, so earlier runs still list.
        /// </summary>
        public string FlowSignature => Flow != null && Flow.Count > 1 ? Flow.Signature : string.Empty;
    }
}
