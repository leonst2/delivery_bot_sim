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
    }

    /// <summary>What the user asked for. Held by <see cref="MissionStateMachine"/> so a restart can replay it unchanged.</summary>
    [Serializable]
    public struct MissionRequest
    {
        public string SpawnId;
        public string GoalId;
        public string Scenario;
        public uint Seed;

        public MissionRequest(string spawnId, string goalId, string scenario, uint seed)
        {
            SpawnId = spawnId;
            GoalId = goalId;
            Scenario = scenario;
            Seed = seed;
        }
    }
}
