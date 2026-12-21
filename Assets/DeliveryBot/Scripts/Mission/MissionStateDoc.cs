using System;

namespace DeliveryBot.Mission
{
    /// <summary>State of the whole mission in a <c>/mission/state</c> document (core: <c>MissionState</c>).</summary>
    public enum FlowRunState
    {
        Unknown,
        Idle,
        Running,
        Succeeded,
        Partial,
        Failed,
        Cancelled,
    }

    /// <summary>Status of one step in a <c>/mission/state</c> document (core: <c>StepStatus</c>).</summary>
    public enum FlowStepStatus
    {
        Unknown,
        Pending,
        Active,
        Succeeded,
        Failed,
        Skipped,
        Cancelled,
    }

    /// <summary>The pose a step sent, map frame (metres, radians).</summary>
    [Serializable]
    public class MissionStateGoal
    {
        public float x;
        public float y;
        public float yaw;
    }

    /// <summary>One step of a <c>/mission/state</c> document. Field names are the JSON keys.</summary>
    [Serializable]
    public class MissionStateStep
    {
        public string type = string.Empty;
        public string label = string.Empty;
        public string status = string.Empty;
        public int attempts;
        public string message = string.Empty;
        public int steps;
        public int replans;
        public int yields;

        // JsonUtility turns a JSON null into 0, so use StepStarted / StepEnded, not these numbers, to tell "not set".
        public double start_time;
        public double end_time;

        // Null in the document for a wait. JsonUtility cannot tell, so use HasGoal.
        public MissionStateGoal goal = new MissionStateGoal();

        public FlowStepStatus Status => MissionStateDoc.ParseStepStatus(status);

        /// <summary>True for a step that carries a pose (goto, return_to_start); a wait has no goal.</summary>
        public bool HasGoal => type != "wait";

        /// <summary>
        /// The step has begun: active or finished after running. A step the manager closed as <c>cancelled</c> with
        /// the message <c>not run</c> never started.
        /// </summary>
        public bool Started
        {
            get
            {
                switch (Status)
                {
                    case FlowStepStatus.Active:
                    case FlowStepStatus.Succeeded:
                    case FlowStepStatus.Failed:
                    case FlowStepStatus.Skipped:
                        return true;
                    case FlowStepStatus.Cancelled:
                        return message != "not run";
                    default:
                        return false;
                }
            }
        }

        /// <summary>The step is over (succeeded, failed, skipped or cancelled).</summary>
        public bool Ended
        {
            get
            {
                FlowStepStatus s = Status;
                return s == FlowStepStatus.Succeeded || s == FlowStepStatus.Failed || s == FlowStepStatus.Skipped
                    || s == FlowStepStatus.Cancelled;
            }
        }
    }

    /// <summary>
    /// A parsed <c>/mission/state</c> JSON document of the core mission manager (delivery_bot_core#22): mission id,
    /// name, state, current step index (-1 when none) and the steps with status, counters, times and goal. Unknown
    /// extra fields are ignored. Use <see cref="TryParse"/>, which never throws.
    /// </summary>
    [Serializable]
    public class MissionStateDoc
    {
        public string mission_id = string.Empty;
        public string name = string.Empty;
        public string state = string.Empty;
        public int current = -1;
        public string message = string.Empty;
        public MissionStateStep[] steps = new MissionStateStep[0];

        public FlowRunState RunState => ParseRunState(state);

        /// <summary>True once the mission is over (succeeded, partial, failed or cancelled).</summary>
        public bool IsTerminal
        {
            get
            {
                FlowRunState s = RunState;
                return s == FlowRunState.Succeeded || s == FlowRunState.Partial || s == FlowRunState.Failed
                    || s == FlowRunState.Cancelled;
            }
        }

        public bool IsRunning => RunState == FlowRunState.Running;

        /// <summary>The active step, or null when no mission runs or <see cref="current"/> is out of range.</summary>
        public MissionStateStep CurrentStep =>
            steps != null && current >= 0 && current < steps.Length ? steps[current] : null;

        /// <summary>Parses a document. Returns false (and a null result) for empty, malformed or truncated input.</summary>
        public static bool TryParse(string json, out MissionStateDoc doc)
        {
            doc = null;
            if (string.IsNullOrWhiteSpace(json))
                return false;
            string text = json.Trim();
            if (text[0] != '{' || text[text.Length - 1] != '}')
                return false;
            try
            {
                MissionStateDoc parsed = UnityEngine.JsonUtility.FromJson<MissionStateDoc>(text);
                if (parsed == null || string.IsNullOrEmpty(parsed.state))
                    return false;
                parsed.steps = parsed.steps ?? new MissionStateStep[0];
                for (int i = 0; i < parsed.steps.Length; i++)
                {
                    if (parsed.steps[i] == null)
                        parsed.steps[i] = new MissionStateStep();
                }
                doc = parsed;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static FlowRunState ParseRunState(string state)
        {
            switch (state)
            {
                case "idle": return FlowRunState.Idle;
                case "running": return FlowRunState.Running;
                case "succeeded": return FlowRunState.Succeeded;
                case "partial": return FlowRunState.Partial;
                case "failed": return FlowRunState.Failed;
                case "cancelled": return FlowRunState.Cancelled;
                default: return FlowRunState.Unknown;
            }
        }

        public static FlowStepStatus ParseStepStatus(string status)
        {
            switch (status)
            {
                case "pending": return FlowStepStatus.Pending;
                case "active": return FlowStepStatus.Active;
                case "succeeded": return FlowStepStatus.Succeeded;
                case "failed": return FlowStepStatus.Failed;
                case "skipped": return FlowStepStatus.Skipped;
                case "cancelled": return FlowStepStatus.Cancelled;
                default: return FlowStepStatus.Unknown;
            }
        }
    }
}
