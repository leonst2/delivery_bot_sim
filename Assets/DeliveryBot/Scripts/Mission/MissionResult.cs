using System;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Minimal record of a finished mission (#53). A plain class with public fields so JsonUtility can serialize it
    /// and #55 can extend it with more metrics.
    /// </summary>
    [Serializable]
    public class MissionResult
    {
        public MissionOutcome Outcome;
        public string SpawnId;
        public string GoalId;
        public string Scenario;
        public uint Seed;

        /// <summary>Sim seconds from the start of the mission to its end.</summary>
        public double SimDuration;

        /// <summary>Ground-truth distance to the goal at the end, metres.</summary>
        public float FinalDistanceToGoal;
    }
}
