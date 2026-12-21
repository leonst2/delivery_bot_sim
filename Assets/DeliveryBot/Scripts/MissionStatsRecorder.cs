using System;
using System.Collections.Generic;
using System.IO;
using DeliveryBot.CityImport;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using RosMessageTypes.DeliveryBotInterfaces;
using RosMessageTypes.Geometry;
using RosMessageTypes.Nav;
using Unity.Robotics.ROSTCPConnector;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// Collects the run statistics of the running mission (#55) into a <see cref="MissionStats"/> and appends every
    /// finished mission to <c>missions.jsonl</c>. Thin MonoBehaviour: all maths live in <see cref="MissionStats"/>.
    ///
    /// Lifecycle (driven by <see cref="MissionController"/>): <see cref="Begin"/> when the mission goes Running (resets,
    /// enables the component), <see cref="Sample"/> once per fixed step with the ground-truth pose the evaluator gets,
    /// <see cref="FillResult"/> into a fresh <see cref="MissionResult"/> at the end, then <see cref="End"/> (disables).
    /// The recorder is enabled only while Running; collision, /grid_step/state and /pose events that arrive while it is
    /// disabled are ignored. The controller also calls <see cref="AppendJsonl"/> with the finished result (it does not
    /// subscribe to <c>MissionFinished</c> itself, so it needs no controller reference).
    ///
    /// Frames: positions are map frame (FLU x/y, m) via <c>To&lt;FLU&gt;()</c>, yaw in rad, CCW from map x (ROS
    /// convention). Never publishes. Subscriptions are safe while the connection is down.
    /// </summary>
    public class MissionStatsRecorder : MonoBehaviour
    {
        public const string JsonlFileName = "missions.jsonl";

        const string k_MapFrame = "map";

        /// <summary>
        /// <c>detail</c> of the first state of a goal (HALT). Must equal <c>NEW_GOAL_DETAIL</c> in core's
        /// delivery_bot_evaluation events.py; the counters of a goal start counting from this state.
        /// </summary>
        const string k_NewGoalDetail = "new goal";

        [Header("References (found automatically if empty)")]
        [SerializeField] SimControl sim;

        [Header("Topics")]
        [SerializeField] string gridStepTopic = "/grid_step/state";
        [SerializeField] string poseTopic = "/pose";
        [Tooltip("Zone layer window (#109), same geometry as /map. Latched, but the endpoint subscribes volatile.")]
        [SerializeField] string zonesTopic = "/map/zones";

        [Header("Recording")]
        [Tooltip("Append one JSON line per finished mission (aborted ones too) to missions.jsonl in the persistent data path.")]
        [SerializeField] bool writeJsonl = true;
        [Tooltip("Planar distance (m) within which a /grid_step/state goal counts as this mission's goal.")]
        [SerializeField] float goalMatchTolerance = 0.05f;

        readonly MissionStats m_Stats = new MissionStats();
        readonly List<PlanarCircle> m_Circles = new List<PlanarCircle>();
        bool m_HooksSim;
        bool m_Recording;
        double m_GoalX, m_GoalY;
        double m_WallStart;
        bool m_WarnedFrame;
        bool m_GridArmed;

        // Flow mode: the counters come from the /mission/state document, not from the single-goal grid matcher.
        bool m_FlowMode;
        string m_FlowStartId = string.Empty;
        int m_LastLeg = -1;
        MissionStateDoc m_FlowLastDoc;

        // Newest /map/zones window. Only the reference and the metadata are kept (9 MB message, no copy).
        sbyte[] m_ZoneData;
        double m_ZoneOriginX, m_ZoneOriginY, m_ZoneResolution;
        int m_ZoneWidth, m_ZoneHeight;
        bool m_ZoneMessageSeen;
        bool m_WarnedZoneFrame;

        /// <summary>True between <see cref="Begin"/> and <see cref="End"/>.</summary>
        public bool IsRecording => m_Recording;

        /// <summary>Full path of the JSONL file.</summary>
        public static string JsonlPath => Path.Combine(Application.persistentDataPath, JsonlFileName);

        void Awake()
        {
            // Awake also runs while the component is disabled, so the topics are subscribed once at scene load.
            // ROSConnection has no Unsubscribe: the callbacks guard on m_Recording instead.
            var ros = ROSConnection.GetOrCreateInstance();
            ros.Subscribe<GridStepStateMsg>(gridStepTopic, OnGridStepState);
            ros.Subscribe<PoseWithCovarianceStampedMsg>(poseTopic, OnPose);
            // Subscribed before SimMapLoader's /load_map, which makes the map server republish the grids (the endpoint
            // subscribes volatile). Unlike the others this one stores the window while not recording.
            ros.Subscribe<OccupancyGridMsg>(zonesTopic, OnZones);
        }

        void OnEnable()
        {
            if (sim == null) sim = FindFirstObjectByType<SimControl>();
            if (sim != null && !m_HooksSim)
            {
                sim.CollisionReported += OnCollision;
                m_HooksSim = true;
            }
        }

        void OnDisable()
        {
            if (sim != null && m_HooksSim) sim.CollisionReported -= OnCollision;
            m_HooksSim = false;
            m_Recording = false;
        }

        /// <summary>
        /// Starts recording a mission (call it before, or in the same fixed step as, the goal publish, so the goal's first state is seen): clears the statistics, remembers the goal (map frame, m) and starts the wall
        /// clock. Enables the component.
        /// </summary>
        public void Begin(double goalX, double goalY)
        {
            m_Stats.Reset();
            // Must equal core's zones.allowed (delivery_bot_bringup params/common.yaml); the codes are ZoneCode's.
            m_Stats.SetZoneAllowed(ZoneCode.DefaultAllowed);
            RequestZonesIfMissing();
            m_GoalX = goalX;
            m_GoalY = goalY;
            m_WarnedFrame = false;
            m_GridArmed = false;
            m_FlowMode = false;
            m_FlowStartId = string.Empty;
            m_LastLeg = -1;
            m_FlowLastDoc = null;
            m_WallStart = Time.realtimeSinceStartupAsDouble;
            enabled = true; // OnEnable hooks the collisions
            m_Recording = true;
        }

        /// <summary>
        /// Starts recording a brick flow (no single goal): like <see cref="Begin"/>, but the grid counters come from
        /// the <c>/mission/state</c> documents given to <see cref="OnFlowState"/>, per leg, and leg 0 begins right away
        /// (from the first brick of <paramref name="flow"/>, resolved through <paramref name="resolver"/>), so the
        /// first leg is never missing when no document arrived yet.
        /// </summary>
        public void BeginFlow(MissionFlow flow, FlowLocationResolver resolver)
        {
            Begin(double.NaN, double.NaN);
            m_FlowMode = true;
            m_FlowStartId = flow != null ? flow.StartId : string.Empty;
            if (flow == null || flow.Count == 0) return;
            FlowBrick brick = flow.Bricks[0];
            Vector2 position = default;
            bool hasTarget = false;
            string type = "wait";
            string targetId = string.Empty;
            switch (brick.Kind)
            {
                case FlowBrickKind.ReturnToStart:
                    type = "return_to_start";
                    targetId = m_FlowStartId;
                    hasTarget = MissionFlow.TryResolve(m_FlowStartId, resolver, out position, out _);
                    break;
                case FlowBrickKind.Wait:
                    break;
                default:
                    type = "goto";
                    targetId = brick.TargetId;
                    hasTarget = MissionFlow.TryResolve(brick.TargetId, resolver, out position, out _);
                    break;
            }
            m_Stats.BeginLeg(0, type, targetId, hasTarget, position.x, position.y);
            m_LastLeg = 0;
        }

        /// <summary>
        /// Gives the still open leg its final status and message (the flow ended without a terminal document: Esc,
        /// timeout, lost connection) and keeps the counters of the last document. No-op without an open leg.
        /// </summary>
        public void SetOpenLegFinal(string status, string message)
        {
            if (!m_Recording || !m_FlowMode) return;
            int index = m_Stats.OpenLegIndex;
            if (index < 0) return;
            int steps = 0, replans = 0, yields = 0;
            if (m_FlowLastDoc != null && index < m_FlowLastDoc.steps.Length)
            {
                MissionStateStep step = m_FlowLastDoc.steps[index];
                steps = step.steps;
                replans = step.replans;
                yields = step.yields;
            }
            m_Stats.SetLegInfo(index, status, message, steps, replans, yields);
        }

        /// <summary>
        /// Feeds one <c>/mission/state</c> document of this flow's mission (the controller filters other mission ids):
        /// begins the legs up to the current step (a step that ran between two documents still gets its leg), updates
        /// the status, message and counters of every started step, and closes the open leg on a terminal document.
        /// </summary>
        public void OnFlowState(MissionStateDoc doc)
        {
            if (!m_Recording || !m_FlowMode || doc == null || doc.steps == null) return;
            m_FlowLastDoc = doc;
            int upTo = doc.current;
            if (doc.IsTerminal)
            {
                upTo = -1;
                for (int i = 0; i < doc.steps.Length; i++)
                {
                    if (doc.steps[i].Started) upTo = i;
                }
            }
            for (int i = m_LastLeg + 1; i <= upTo && i < doc.steps.Length; i++)
            {
                MissionStateStep step = doc.steps[i];
                if (!step.Started) continue;
                bool hasGoal = step.HasGoal;
                string targetId = step.type == "return_to_start" ? m_FlowStartId : (hasGoal ? step.label : string.Empty);
                m_Stats.BeginLeg(i, step.type, targetId, hasGoal, step.goal.x, step.goal.y);
                m_LastLeg = i;
            }
            for (int i = 0; i < doc.steps.Length; i++)
            {
                MissionStateStep step = doc.steps[i];
                if (!step.Started) continue;
                m_Stats.SetLegInfo(i, step.status, step.message, step.steps, step.replans, step.yields);
            }
            if (doc.IsTerminal) m_Stats.CloseLeg();
        }

        /// <summary>
        /// Feeds one fixed step: the ground-truth pose (map frame x/y in m, yaw in rad) at sim time
        /// <paramref name="simTime"/>. Also updates the cyclist clearance (active cyclists only; none = skip).
        /// </summary>
        public void Sample(double simTime, double x, double y, double yaw)
        {
            if (!m_Recording) return;
            m_Stats.SetZoneWindow(m_ZoneData, m_ZoneOriginX, m_ZoneOriginY, m_ZoneResolution, m_ZoneWidth, m_ZoneHeight);
            m_Stats.AddSample(simTime, x, y, yaw);

            m_Circles.Clear();
            if (DynamicObjectSpawners.Current is DynamicObjectSpawner spawner)
            {
                var agents = spawner.Agents;
                for (int i = 0; i < agents.Count; i++)
                {
                    var agent = agents[i];
                    if (agent == null || !agent.isActiveAndEnabled) continue;
                    var p = agent.Position.To<FLU>();
                    m_Circles.Add(new PlanarCircle(p.x, p.y, CyclistAgent.Radius));
                }
            }
            AddTramCircles();
            if (m_Circles.Count > 0) m_Stats.UpdateClearance(x, y, yaw, m_Circles);
        }

        /// <summary>Three circles along every tram module (radius 1.5 m, 2.7 m apart), so the clearance covers trams.</summary>
        void AddTramCircles()
        {
            TramSpawner trams = TramSpawners.Current;
            if (trams == null) return;
            var agents = trams.Agents;
            for (int a = 0; a < agents.Count; a++)
            {
                var tram = agents[a];
                if (tram == null) continue;
                for (int m = 0; m < tram.ModuleCount; m++)
                {
                    Vector3 centre = tram.ModulePosition(m);
                    Vector3 forward = tram.ModuleRotation(m) * Vector3.forward;
                    for (int k = -1; k <= 1; k++)
                    {
                        var p = (centre + forward * (2.7f * k)).To<FLU>();
                        m_Circles.Add(new PlanarCircle(p.x, p.y, 1.5));
                    }
                }
            }
        }

        /// <summary>
        /// Writes the statistics into <paramref name="result"/> and sets the wall-clock duration. Pass a fresh
        /// instance per mission (the state machine keeps it as LastResult).
        /// </summary>
        public void FillResult(MissionResult result)
        {
            m_Stats.WallDuration = Time.realtimeSinceStartupAsDouble - m_WallStart;
            m_Stats.ApplyTo(result);
        }

        /// <summary>Stops recording and disables the component (later events are ignored).</summary>
        public void End()
        {
            m_Recording = false;
            enabled = false;
        }

        /// <summary>
        /// Appends <paramref name="result"/> as one JSON line to <see cref="JsonlPath"/> when <c>writeJsonl</c> is on.
        /// Main thread, never throws: I/O errors are logged. Returns whether the line was written.
        /// </summary>
        public bool AppendJsonl(MissionResult result)
        {
            if (!writeJsonl || result == null) return false;
            try
            {
                string line = JsonUtility.ToJson(result, false);
                File.AppendAllText(JsonlPath, line + "\n");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MissionStats] Could not write {JsonlFileName}: {e.Message}");
                return false;
            }
        }

        // ---------------------------------------------------------------- zones

        // Fallback for the volatile subscription: if no /map/zones message ever arrived (the first window was published
        // before this subscription existed), have the map server republish by calling /load_map again. Once per
        // mission, only while connected.
        void RequestZonesIfMissing()
        {
            if (m_ZoneMessageSeen || !RosBridgeStatus.IsConnected) return;
            var loader = SimMapLoader.Current;
            if (loader != null) loader.RequestReload();
        }

        void OnZones(OccupancyGridMsg msg)
        {
            if (msg == null) return;
            if (msg.header != null && msg.header.frame_id != k_MapFrame)
            {
                if (!m_WarnedZoneFrame)
                {
                    m_WarnedZoneFrame = true;
                    Debug.LogWarning($"[MissionStats] {zonesTopic} is in frame '{msg.header.frame_id}', expected '{k_MapFrame}'. Ignored.");
                }
                return;
            }
            m_ZoneMessageSeen = true;
            int width = (int)msg.info.width, height = (int)msg.info.height;
            // Width 0 is the map server's "no zone layer" message: not measured instead of violations.
            if (width <= 0 || height <= 0 || msg.info.resolution <= 0f || msg.data == null || (long)width * height > msg.data.Length)
            {
                m_ZoneData = null;
                m_ZoneWidth = m_ZoneHeight = 0;
                return;
            }
            m_ZoneData = msg.data;
            m_ZoneWidth = width;
            m_ZoneHeight = height;
            m_ZoneResolution = msg.info.resolution;
            m_ZoneOriginX = msg.info.origin.position.x;
            m_ZoneOriginY = msg.info.origin.position.y;
        }

        // ---------------------------------------------------------------- events

        void OnCollision(CollisionEventMsg msg)
        {
            if (!m_Recording || msg == null) return;
            var stamp = msg.header?.stamp;
            double t = stamp != null ? stamp.sec + stamp.nanosec * 1e-9 : double.NaN;
            m_Stats.AddCollision(t, msg.other_object, msg.impulse);
        }

        void OnGridStepState(GridStepStateMsg msg)
        {
            if (!m_Recording || m_FlowMode || msg == null) return;
            // Latched topic: states of an earlier goal (even an identical one, with higher counters) can arrive
            // after Begin. Like core's runs.py, counting starts at the HALT state with detail "new goal" for this
            // mission's goal; later states count only while armed and still matching the goal.
            var goal = msg.goal;
            if (goal?.header == null || goal.header.frame_id != k_MapFrame) return;
            double dx = goal.pose.position.x - m_GoalX;
            double dy = goal.pose.position.y - m_GoalY;
            if (Math.Sqrt(dx * dx + dy * dy) > goalMatchTolerance) return;
            if (!m_GridArmed)
            {
                if (msg.state != GridStepStateMsg.HALT || msg.detail != k_NewGoalDetail) return;
                m_GridArmed = true;
            }
            m_Stats.SetGridCounters((int)msg.step_index, (int)msg.replans, (int)msg.yields);
        }

        void OnPose(PoseWithCovarianceStampedMsg msg)
        {
            if (!m_Recording || msg == null) return;
            if (msg.header.frame_id != k_MapFrame)
            {
                if (!m_WarnedFrame)
                {
                    m_WarnedFrame = true;
                    Debug.LogWarning($"[MissionStats] {poseTopic} is in frame '{msg.header.frame_id}', expected '{k_MapFrame}'. Ignored.");
                }
                return;
            }
            var p = msg.pose.pose;
            double yaw = MinimapGeometry.YawFromQuaternion(p.orientation.x, p.orientation.y, p.orientation.z, p.orientation.w);
            double stamp = msg.header.stamp.sec + msg.header.stamp.nanosec * 1e-9;
            m_Stats.AddLocalization(stamp, p.position.x, p.position.y, yaw);
        }
    }
}
