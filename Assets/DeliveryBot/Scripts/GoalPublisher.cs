using System;
using System.Collections.Generic;
using System.Globalization;
using DeliveryBot.Minimap;
using RosMessageTypes.BuiltinInterfaces;
using RosMessageTypes.Geometry;
using RosMessageTypes.Std;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// Shared publisher for navigation goals on <c>/goal_pose</c> (<c>geometry_msgs/PoseStamped</c>, frame "map").
    /// Minimap clicks and the mission controller both go through it, so the topic is registered once and every
    /// goal is announced through <see cref="GoalPublished"/>. When ROS is not connected the goal is only logged.
    /// </summary>
    public class GoalPublisher : MonoBehaviour
    {
        const string k_MapFrame = "map";

        /// <summary>Source label of goals clicked on the minimap; refused while <see cref="GoalClicksLocked"/>.</summary>
        public const string MinimapSource = "minimap";

        static readonly HashSet<object> s_ClickLockOwners = new HashSet<object>();

        /// <summary>Raised for every goal: map x, map y, yaw (rad), source label, whether it reached ROS.</summary>
        public static event Action<double, double, double, string, bool> GoalPublished;

        static GoalPublisher s_Instance;

        [SerializeField] string goalTopic = "/goal_pose";

        ROSConnection m_Ros;
        bool m_Registered;
        int m_GoalCount;

        /// <summary>The scene's publisher; finds an existing one or creates it on a new GameObject.</summary>
        public static GoalPublisher Instance
        {
            get
            {
                if (s_Instance == null)
                {
                    s_Instance = FindFirstObjectByType<GoalPublisher>();
                    if (s_Instance == null)
                    {
                        s_Instance = new GameObject("GoalPublisher").AddComponent<GoalPublisher>();
                    }
                }
                return s_Instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            GoalPublished = null;
            s_ClickLockOwners.Clear();
        }

        /// <summary>
        /// True while at least one owner holds the click lock: a minimap goal would pre-empt the running mission
        /// (the core mission manager cancels on any /goal_pose), so <see cref="Publish"/> refuses it.
        /// </summary>
        public static bool GoalClicksLocked => s_ClickLockOwners.Count > 0;

        /// <summary>Locks minimap goal clicks for <paramref name="owner"/>. Repeated calls with the same owner count once.</summary>
        public static void LockGoalClicks(object owner)
        {
            if (owner != null) s_ClickLockOwners.Add(owner);
        }

        /// <summary>Releases the click lock of <paramref name="owner"/>; clicks work again when no other owner holds it.</summary>
        public static void UnlockGoalClicks(object owner)
        {
            if (owner != null) s_ClickLockOwners.Remove(owner);
        }

        /// <summary>
        /// Announces a goal through <see cref="GoalPublished"/> (published = false) without publishing anything, so
        /// the minimap can show the current flow target while this class stays the only /goal_pose publisher.
        /// </summary>
        public void NotifyGoal(double mapX, double mapY, double mapYaw, string source)
        {
            GoalPublished?.Invoke(mapX, mapY, mapYaw, source, false);
        }

        void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Destroy(this);
                return;
            }
            s_Instance = this;
        }

        void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        void Register()
        {
            if (m_Registered)
            {
                return;
            }
            m_Ros = ROSConnection.GetOrCreateInstance();
            m_Ros.RegisterPublisher<PoseStampedMsg>(goalTopic);
            m_Registered = true;
        }

        /// <summary>
        /// Publishes a goal in the map frame. Returns true if it was sent to ROS, false if ROS is not connected
        /// (the goal is then only logged). A minimap goal is refused (false, nothing logged as a goal, no event) while
        /// <see cref="GoalClicksLocked"/>.
        /// </summary>
        /// <param name="mapX">Map x in metres.</param>
        /// <param name="mapY">Map y in metres.</param>
        /// <param name="mapYaw">Heading in radians, counter-clockwise from map +x.</param>
        /// <param name="source">Label for the log and the event, for example "minimap" or "mission".</param>
        public bool Publish(double mapX, double mapY, double mapYaw, string source)
        {
            if (GoalClicksLocked && source == MinimapSource)
            {
                Debug.Log("[GoalPublisher] Minimap goal refused: a mission flow is running.");
                return false;
            }
            Register();
            m_GoalCount++;
            string text = string.Format(CultureInfo.InvariantCulture,
                "goal #{0}: map ({1:F2}, {2:F2}) m, yaw {3:F1}°", m_GoalCount, mapX, mapY,
                mapYaw * 180.0 / Math.PI);

            bool published = false;
            // Publishing while disconnected is rejected by the endpoint ("Not registered"), so only log then.
            if (RosBridgeStatus.IsConnected)
            {
                double time = Time.fixedTimeAsDouble; // sim time, the same clock as /clock
                int sec = (int)Math.Floor(time);
                uint nanosec = (uint)((time - sec) * 1e9);
                var q = MinimapGeometry.QuaternionFromYaw(mapYaw);
                var msg = new PoseStampedMsg
                {
                    header = new HeaderMsg { stamp = new TimeMsg { sec = sec, nanosec = nanosec }, frame_id = k_MapFrame },
                    pose = new PoseMsg
                    {
                        position = new PointMsg(mapX, mapY, 0.0),
                        orientation = new QuaternionMsg(q.x, q.y, q.z, q.w),
                    },
                };
                m_Ros.Publish(goalTopic, msg);
                published = true;
                Debug.Log($"[GoalPublisher] Published {goalTopic} ({source}) {text}");
            }
            else
            {
                Debug.Log($"[GoalPublisher] ROS not connected, not published: {goalTopic} ({source}) {text}");
            }

            GoalPublished?.Invoke(mapX, mapY, mapYaw, source, published);
            return published;
        }
    }
}
