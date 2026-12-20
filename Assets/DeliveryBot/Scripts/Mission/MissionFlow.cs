using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>What a brick of a <see cref="MissionFlow"/> does.</summary>
    public enum FlowBrickKind
    {
        /// <summary>Drive to a pose picked on the map (<c>map:</c> id).</summary>
        GoToMap,

        /// <summary>Drive to a named location.</summary>
        GoToLocation,

        /// <summary>Dwell for a number of sim seconds.</summary>
        Wait,

        /// <summary>Drive back to the pose the mission started at.</summary>
        ReturnToStart,
    }

    /// <summary>What the mission manager does when a Go to brick fails (core: <c>on_failure.policy</c>).</summary>
    public enum FlowFailurePolicy
    {
        Abort,
        Skip,
        Retry,
    }

    /// <summary>Resolves a location id (a named location; map ids are parsed by the flow itself) to a map pose.</summary>
    public delegate bool FlowLocationResolver(string id, out Vector2 position, out float yawDeg);

    /// <summary>One brick of a flow. Immutable; build it with the factory methods.</summary>
    public readonly struct FlowBrick
    {
        public readonly FlowBrickKind Kind;

        /// <summary>Location id of a Go to brick, empty otherwise.</summary>
        public readonly string TargetId;

        /// <summary>Dwell time of a Wait brick, 0 otherwise.</summary>
        public readonly float Seconds;

        FlowBrick(FlowBrickKind kind, string targetId, float seconds)
        {
            Kind = kind;
            TargetId = targetId ?? string.Empty;
            Seconds = seconds;
        }

        public bool IsGoTo => Kind == FlowBrickKind.GoToMap || Kind == FlowBrickKind.GoToLocation;

        public static FlowBrick GoToMap(string mapId) => new FlowBrick(FlowBrickKind.GoToMap, mapId, 0f);

        public static FlowBrick GoToLocation(string locationId) => new FlowBrick(FlowBrickKind.GoToLocation, locationId, 0f);

        public static FlowBrick Wait(float seconds) => new FlowBrick(FlowBrickKind.Wait, null, seconds);

        public static FlowBrick ReturnToStart() => new FlowBrick(FlowBrickKind.ReturnToStart, null, 0f);

        public FlowBrick WithTarget(string targetId) => new FlowBrick(Kind, targetId, Seconds);

        public FlowBrick WithSeconds(float seconds) => new FlowBrick(Kind, TargetId, seconds);
    }

    /// <summary>
    /// A brick flow (delivery_bot_core#22, sim side): a start pose (a <c>map:</c> id or a named spawn id), an ordered
    /// list of bricks and a failure policy. All flow rules live here: editing, validation, the strict mission JSON of
    /// the core mission manager, a stable signature and a timeout estimate. Free of SimLocations: named ids are
    /// resolved through a <see cref="FlowLocationResolver"/>; map ids are parsed with <see cref="MapLocationId"/>.
    /// </summary>
    public class MissionFlow
    {
        /// <summary>Most bricks a flow may hold (the Start brick not counted).</summary>
        public const int MaxBricks = 12;

        public const int MaxRetries = 5;

        /// <summary>Core's limit for |x| and |y| of a goto step (MAX_COORDINATE), metres.</summary>
        public const float MaxCoordinate = 1e6f;

        public const string DefaultName = "flow";

        readonly List<FlowBrick> m_Bricks = new List<FlowBrick>();

        /// <summary>Location id of the start pose, empty while not set.</summary>
        public string StartId { get; private set; } = string.Empty;

        public FlowFailurePolicy Policy = FlowFailurePolicy.Abort;

        /// <summary>Retries per failed Go to brick for <see cref="FlowFailurePolicy.Retry"/> (1 to <see cref="MaxRetries"/>).</summary>
        public int Retries = 1;

        /// <summary>Goal tolerance sent with every goal, metres.</summary>
        public float GoalTolerance = MissionEvaluator.DefaultGoalTolerance;

        public IReadOnlyList<FlowBrick> Bricks => m_Bricks;

        public int Count => m_Bricks.Count;

        public bool HasStart => StartId.Length > 0;

        /// <summary>Deep copy of the start, bricks, policy, retries and tolerance (bricks are immutable).</summary>
        public MissionFlow Clone()
        {
            var copy = new MissionFlow { Policy = Policy, Retries = Retries, GoalTolerance = GoalTolerance };
            copy.StartId = StartId;
            copy.m_Bricks.AddRange(m_Bricks);
            return copy;
        }

        // ---- editing ----------------------------------------------------------------------------------------------

        public void SetStart(string locationId)
        {
            StartId = locationId ?? string.Empty;
        }

        /// <summary>Appends a brick. Returns false at the brick limit.</summary>
        public bool Append(FlowBrick brick) => Insert(m_Bricks.Count, brick);

        /// <summary>Inserts a brick before <paramref name="index"/> (Count appends). Returns false at the limit or out of range.</summary>
        public bool Insert(int index, FlowBrick brick)
        {
            if (index < 0 || index > m_Bricks.Count || m_Bricks.Count >= MaxBricks)
                return false;
            m_Bricks.Insert(index, brick);
            return true;
        }

        public bool RemoveAt(int index)
        {
            if (index < 0 || index >= m_Bricks.Count)
                return false;
            m_Bricks.RemoveAt(index);
            return true;
        }

        public bool MoveUp(int index)
        {
            if (index < 1 || index >= m_Bricks.Count)
                return false;
            (m_Bricks[index - 1], m_Bricks[index]) = (m_Bricks[index], m_Bricks[index - 1]);
            return true;
        }

        public bool MoveDown(int index)
        {
            if (index < 0 || index >= m_Bricks.Count - 1)
                return false;
            (m_Bricks[index + 1], m_Bricks[index]) = (m_Bricks[index], m_Bricks[index + 1]);
            return true;
        }

        /// <summary>Replaces the target of a Go to brick. Returns false for another kind or an out-of-range index.</summary>
        public bool SetTarget(int index, string locationId)
        {
            if (index < 0 || index >= m_Bricks.Count || !m_Bricks[index].IsGoTo)
                return false;
            m_Bricks[index] = m_Bricks[index].WithTarget(locationId);
            return true;
        }

        /// <summary>Replaces the dwell time of a Wait brick. Returns false for another kind or an out-of-range index.</summary>
        public bool SetWaitSeconds(int index, float seconds)
        {
            if (index < 0 || index >= m_Bricks.Count || m_Bricks[index].Kind != FlowBrickKind.Wait)
                return false;
            m_Bricks[index] = m_Bricks[index].WithSeconds(seconds);
            return true;
        }

        public void Clear()
        {
            m_Bricks.Clear();
            StartId = string.Empty;
        }

        // ---- validation -------------------------------------------------------------------------------------------

        /// <summary>Why the flow cannot start, empty when it can. Only the first problem is reported.</summary>
        public string Validate(FlowLocationResolver resolver)
        {
            if (!HasStart)
                return "Set the start by clicking the map.";
            if (m_Bricks.Count > MaxBricks)
                return string.Format(CultureInfo.InvariantCulture, "A flow holds at most {0} bricks.", MaxBricks);
            bool anyGoTo = false;
            for (int i = 0; i < m_Bricks.Count; i++)
                anyGoTo |= m_Bricks[i].IsGoTo;
            if (!anyGoTo)
                return "Add at least one Go to brick.";
            if (Policy == FlowFailurePolicy.Retry && (Retries < 1 || Retries > MaxRetries))
                return string.Format(CultureInfo.InvariantCulture, "Retries must be between 1 and {0}.", MaxRetries);
            if (!(Math.Round(GoalTolerance, 4) > 0.0) || float.IsInfinity(GoalTolerance))
                return "Goal tolerance must be greater than 0.";

            if (!TryResolve(StartId, resolver, out Vector2 previous, out _))
                return "Start location \"" + StartId + "\" is unknown.";
            string previousName = "the start";
            for (int i = 0; i < m_Bricks.Count; i++)
            {
                FlowBrick brick = m_Bricks[i];
                string what = "Brick " + (i + 1).ToString(CultureInfo.InvariantCulture);
                switch (brick.Kind)
                {
                    case FlowBrickKind.Wait:
                        // core sees the value as emitted (3 decimals), so that must still be > 0
                        if (!(Math.Round(brick.Seconds, 3) > 0.0) || float.IsInfinity(brick.Seconds))
                            return what + ": Wait needs more than 0 s.";
                        continue;
                    case FlowBrickKind.ReturnToStart:
                        TryResolve(StartId, resolver, out Vector2 start, out _);
                        if (Vector2.Distance(previous, start) < MissionSetupModel.MinSeparation)
                            return SeparationMessage(what, previousName, "the start");
                        previous = start;
                        previousName = "the start";
                        continue;
                }

                if (brick.Kind == FlowBrickKind.GoToMap && !MapLocationId.IsMapId(brick.TargetId))
                    return what + ": Go to (map) needs a point picked on the map.";
                if (brick.TargetId.Length == 0 || !TryResolve(brick.TargetId, resolver, out Vector2 target, out _))
                    return what + ": location \"" + brick.TargetId + "\" is unknown.";
                if (Math.Abs(target.x) > MaxCoordinate || Math.Abs(target.y) > MaxCoordinate)
                    return what + ": target is beyond " + MaxCoordinate.ToString("0e0", CultureInfo.InvariantCulture) + " m.";
                if (Vector2.Distance(previous, target) < MissionSetupModel.MinSeparation)
                    return SeparationMessage(what, previousName, "the target");
                previous = target;
                previousName = "brick " + (i + 1).ToString(CultureInfo.InvariantCulture);
            }
            return string.Empty;
        }

        static string SeparationMessage(string what, string from, string to)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}: {1} is closer than {2:0.##} m to {3}.",
                what, to, MissionSetupModel.MinSeparation, from);
        }

        /// <summary>Resolves a map id by parsing and any other id through <paramref name="resolver"/> (may be null).</summary>
        public static bool TryResolve(string id, FlowLocationResolver resolver, out Vector2 position, out float yawDeg)
        {
            position = default;
            yawDeg = 0f;
            if (string.IsNullOrEmpty(id))
                return false;
            if (MapLocationId.IsMapId(id))
                return MapLocationId.TryParse(id, out position, out yawDeg);
            return resolver != null && resolver(id, out position, out yawDeg)
                && IsFinite(position.x) && IsFinite(position.y) && IsFinite(yawDeg);
        }

        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        // ---- mission JSON -----------------------------------------------------------------------------------------

        /// <summary>
        /// Builds the strict mission document of the core mission manager (<c>frame: map</c>, goto/wait/return_to_start
        /// steps, <c>on_failure</c>), invariant culture, only fields the core accepts. Returns false with the reason
        /// when the flow is invalid.
        /// </summary>
        public bool TryToMissionJson(FlowLocationResolver resolver, out string json, out string error)
        {
            json = string.Empty;
            error = Validate(resolver);
            if (error.Length > 0)
                return false;

            var sb = new StringBuilder(256);
            sb.Append("{\"name\":").Append(Quote(DefaultName));
            sb.Append(",\"frame\":\"map\",\"goal_tolerance\":").Append(Number(GoalTolerance, 4));
            sb.Append(",\"on_failure\":{\"policy\":\"").Append(PolicyName(Policy)).Append('"');
            if (Policy == FlowFailurePolicy.Retry)
                sb.Append(",\"retries\":").Append(Retries.ToString(CultureInfo.InvariantCulture));
            sb.Append("},\"steps\":[");
            for (int i = 0; i < m_Bricks.Count; i++)
            {
                if (i > 0)
                    sb.Append(',');
                FlowBrick brick = m_Bricks[i];
                switch (brick.Kind)
                {
                    case FlowBrickKind.Wait:
                        sb.Append("{\"type\":\"wait\",\"seconds\":").Append(Number(brick.Seconds, 3)).Append('}');
                        break;
                    case FlowBrickKind.ReturnToStart:
                        sb.Append("{\"type\":\"return_to_start\"}");
                        break;
                    default:
                        TryResolve(brick.TargetId, resolver, out Vector2 position, out float yawDeg);
                        sb.Append("{\"type\":\"goto\",\"x\":").Append(Number(position.x, 4))
                            .Append(",\"y\":").Append(Number(position.y, 4))
                            .Append(",\"yaw\":").Append(Number(yawDeg * Mathf.Deg2Rad, 5))
                            .Append(",\"label\":").Append(Quote(brick.TargetId)).Append('}');
                        break;
                }
            }
            sb.Append("]}");
            json = sb.ToString();
            return true;
        }

        /// <summary>The mission JSON, or an empty string when the flow is invalid (see <see cref="TryToMissionJson"/>).</summary>
        public string ToMissionJson(FlowLocationResolver resolver) =>
            TryToMissionJson(resolver, out string json, out _) ? json : string.Empty;

        static string PolicyName(FlowFailurePolicy policy)
        {
            switch (policy)
            {
                case FlowFailurePolicy.Skip: return "skip";
                case FlowFailurePolicy.Retry: return "retry";
                default: return "abort";
            }
        }

        static string Number(double value, int decimals)
        {
            double rounded = Math.Round(value, decimals);
            if (rounded == 0.0)
                rounded = 0.0; // never "-0"
            return rounded.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture);
        }

        static string Quote(string text)
        {
            var sb = new StringBuilder(text.Length + 2);
            sb.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        // ---- derived values ---------------------------------------------------------------------------------------

        /// <summary>
        /// Stable identity of the flow: the start id and the bricks (kind, target, wait seconds). Not the policy,
        /// scenario or seed, so runs that differ only there share one history.
        /// </summary>
        public string Signature
        {
            get
            {
                var sb = new StringBuilder("start=").Append(StartId);
                for (int i = 0; i < m_Bricks.Count; i++)
                {
                    FlowBrick brick = m_Bricks[i];
                    sb.Append('|');
                    switch (brick.Kind)
                    {
                        case FlowBrickKind.Wait:
                            sb.Append("wait=").Append(Number(brick.Seconds, 3));
                            break;
                        case FlowBrickKind.ReturnToStart:
                            sb.Append("return");
                            break;
                        default:
                            sb.Append("goto=").Append(brick.TargetId);
                            break;
                    }
                }
                return sb.ToString();
            }
        }

        /// <summary>
        /// Id of the last place the flow drives to: the last Go to target, or the start id for a Return to start that
        /// comes after it. The start id when there is no driving brick.
        /// </summary>
        public string LastTargetId
        {
            get
            {
                for (int i = m_Bricks.Count - 1; i >= 0; i--)
                {
                    FlowBrick brick = m_Bricks[i];
                    if (brick.IsGoTo)
                        return brick.TargetId;
                    if (brick.Kind == FlowBrickKind.ReturnToStart)
                        return StartId;
                }
                return StartId;
            }
        }

        /// <summary>Number of bricks that drive (Go to and Return to start).</summary>
        public int LegCount
        {
            get
            {
                int legs = 0;
                for (int i = 0; i < m_Bricks.Count; i++)
                    legs += m_Bricks[i].Kind == FlowBrickKind.Wait ? 0 : 1;
                return legs;
            }
        }

        /// <summary>Overall timeout estimate in sim seconds: <paramref name="secondsPerLeg"/> per driving brick plus every wait.</summary>
        public float EstimatedTimeout(float secondsPerLeg = MissionEvaluator.DefaultTimeout)
        {
            float total = LegCount * secondsPerLeg;
            for (int i = 0; i < m_Bricks.Count; i++)
            {
                if (m_Bricks[i].Kind == FlowBrickKind.Wait)
                    total += m_Bricks[i].Seconds;
            }
            return total;
        }
    }
}
