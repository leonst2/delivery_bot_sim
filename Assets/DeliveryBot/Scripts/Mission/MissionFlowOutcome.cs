namespace DeliveryBot.Mission
{
    /// <summary>Maps the end state of a <c>/mission/state</c> document to the outcome of a finished flow.</summary>
    public static class MissionFlowOutcome
    {
        /// <summary>
        /// succeeded -&gt; Reached, partial -&gt; Partial, failed -&gt; Failed, cancelled -&gt; Aborted. Returns false (outcome
        /// Aborted) for a state that is not terminal (idle, running, unknown).
        /// </summary>
        public static bool TryFromRunState(FlowRunState state, out MissionOutcome outcome)
        {
            switch (state)
            {
                case FlowRunState.Succeeded:
                    outcome = MissionOutcome.Reached;
                    return true;
                case FlowRunState.Partial:
                    outcome = MissionOutcome.Partial;
                    return true;
                case FlowRunState.Failed:
                    outcome = MissionOutcome.Failed;
                    return true;
                case FlowRunState.Cancelled:
                    outcome = MissionOutcome.Aborted;
                    return true;
                default:
                    outcome = MissionOutcome.Aborted;
                    return false;
            }
        }
    }
}
