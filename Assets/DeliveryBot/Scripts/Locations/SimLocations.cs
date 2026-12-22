using System;
using System.Collections.Generic;
using System.Globalization;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using UnityEngine;

namespace DeliveryBot.Locations
{
    public enum LocationKind { Spawn, Goal }

    /// <summary>One spawn or goal point of the city. Plain data: the Unity pose and the same pose in the map frame.</summary>
    public readonly struct SimLocation
    {
        /// <summary>GameObject name, for example <c>Goal_Bakery</c>.</summary>
        public readonly string id;
        /// <summary>Name after the first underscore, for example <c>Bakery</c> (whole name if there is none).</summary>
        public readonly string displayName;
        public readonly LocationKind kind;
        /// <summary>World pose in Unity (RUF). Feed this to <c>SimControl.ResetAsync</c>.</summary>
        public readonly Vector3 position;
        public readonly Quaternion rotation;
        /// <summary>Pose in the map frame (FLU, yaw in rad, counter-clockwise from +x). Feed this to <c>/goal_pose</c>.</summary>
        public readonly double mapX, mapY, mapYaw;

        public SimLocation(string id, string displayName, LocationKind kind, Vector3 position, Quaternion rotation,
            double mapX, double mapY, double mapYaw)
        {
            this.id = id;
            this.displayName = displayName;
            this.kind = kind;
            this.position = position;
            this.rotation = rotation;
            this.mapX = mapX;
            this.mapY = mapY;
            this.mapYaw = mapYaw;
        }
    }

    /// <summary>
    /// Discovers the spawn (tag <c>Respawn</c>) and goal (tag <c>Finish</c>) points among the direct children of the
    /// object it sits on (<c>City/Waypoints</c>). A new tagged child shows up without a code change. Pure data: no
    /// mission logic. Read in <c>Start</c>, not <c>Awake</c> (the list is lazy, so the order is safe anyway).
    /// </summary>
    public class SimLocations : MonoBehaviour
    {
        public const string SpawnTag = "Respawn";
        public const string GoalTag = "Finish";
        const float GizmoRadius = 0.3f;

        /// <summary>The active instance, or null if there is no city.</summary>
        public static SimLocations Current { get; private set; }

        readonly List<SimLocation> m_All = new List<SimLocation>();
        readonly List<SimLocation> m_Spawns = new List<SimLocation>();
        readonly List<SimLocation> m_Goals = new List<SimLocation>();
        bool m_Dirty = true;
        Func<float, float, float> m_HeightLookup;

        /// <summary>
        /// Surface height (Unity Y) for a map pick, given the Unity x and z. Defaults to <see cref="ProbeHeight"/> (a downward ray
        /// against the map content, 0 where nothing is hit). Tests inject a plain function. Null restores the default.
        /// </summary>
        public Func<float, float, float> HeightLookup
        {
            get => m_HeightLookup ?? ProbeHeight;
            set => m_HeightLookup = value;
        }

        const float ProbeStartHeight = 100f;
        const float ProbeDistance = 200f;

        /// <summary>
        /// Top surface at (x, z): a ray straight down from 100 m, against every non-trigger collider outside the
        /// <c>Robot</c> and <c>Dynamic</c> layers (the static map content). Falls back to 0 where nothing is hit.
        /// </summary>
        public static float ProbeHeight(float x, float z)
        {
            int mask = Physics.DefaultRaycastLayers;
            int robot = LayerMask.NameToLayer("Robot");
            int dynamic = LayerMask.NameToLayer("Dynamic");
            if (robot >= 0) mask &= ~(1 << robot);
            if (dynamic >= 0) mask &= ~(1 << dynamic);
            if (Physics.Raycast(new Vector3(x, ProbeStartHeight, z), Vector3.down, out RaycastHit hit, ProbeDistance, mask,
                    QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return 0f;
        }

        /// <summary>All points in sibling order.</summary>
        public IReadOnlyList<SimLocation> Locations { get { Ensure(); return m_All; } }
        public IReadOnlyList<SimLocation> Spawns { get { Ensure(); return m_Spawns; } }
        public IReadOnlyList<SimLocation> Goals { get { Ensure(); return m_Goals; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;

        void Awake() => m_Dirty = true;
        void OnEnable() => Current = this;
        void OnDisable() { if (Current == this) Current = null; }
        void OnTransformChildrenChanged() => m_Dirty = true;

        /// <summary>Forces a rebuild (needed after a tag change, which Unity doesn't report).</summary>
        public void Refresh()
        {
            m_Dirty = true;
            Ensure();
        }

        public bool TryGet(string id, out SimLocation location)
        {
            foreach (SimLocation l in Locations)
            {
                if (l.id == id) { location = l; return true; }
            }
            location = default;
            return false;
        }

        /// <summary>
        /// Resolves a request id of the given kind. A named id resolves as <see cref="TryGet"/> and must be of that kind.
        /// A map id (<see cref="MapLocationId"/>) builds a location from the parsed pose (Unity Y from <see cref="HeightLookup"/>, 0 if nothing is hit), display name
        /// "map (x, y)". Anything else, or a kind mismatch, returns false.
        /// </summary>
        public bool TryResolve(string id, LocationKind kind, out SimLocation location)
        {
            if (MapLocationId.IsMapId(id))
            {
                if (MapLocationId.TryParse(id, out Vector2 map, out float yawDeg))
                {
                    location = BuildFromMap(id, kind, map, yawDeg);
                    return true;
                }
                location = default;
                return false;
            }
            if (TryGet(id, out location) && location.kind == kind)
                return true;
            location = default;
            return false;
        }

        SimLocation BuildFromMap(string id, LocationKind kind, Vector2 map, float yawDeg)
        {
            double yaw = yawDeg * Mathf.Deg2Rad;
            (double x, double y, double z, double w) = MinimapGeometry.QuaternionFromYaw(yaw);
            Quaternion rot = new Quaternion<FLU>((float)x, (float)y, (float)z, (float)w).toUnity;
            string name = string.Format(CultureInfo.InvariantCulture, "map ({0:0.0}, {1:0.0})", map.x, map.y);
            Vector3 flat = MinimapGeometry.MapToUnity(map, 0f);
            Vector3 pos = MinimapGeometry.MapToUnity(map, HeightLookup(flat.x, flat.z));
            return new SimLocation(id, name, kind, pos, rot, map.x, map.y, yaw);
        }

        void Ensure()
        {
            if (!m_Dirty) return;
            m_Dirty = false;
            m_All.Clear();
            m_Spawns.Clear();
            m_Goals.Clear();
            var seen = new HashSet<string>();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                LocationKind kind;
                if (child.CompareTag(SpawnTag)) kind = LocationKind.Spawn;
                else if (child.CompareTag(GoalTag)) kind = LocationKind.Goal;
                else continue;
                if (!seen.Add(child.name))
                {
                    Debug.LogWarning($"SimLocations: duplicate id '{child.name}', ignoring the later one.", child);
                    continue;
                }
                SimLocation loc = Build(child, kind);
                m_All.Add(loc);
                (kind == LocationKind.Spawn ? m_Spawns : m_Goals).Add(loc);
            }
        }

        static SimLocation Build(Transform t, LocationKind kind)
        {
            string id = t.name;
            int us = id.IndexOf('_');
            string display = us >= 0 && us < id.Length - 1 ? id.Substring(us + 1) : id;
            Vector3 pos = t.position;
            Quaternion rot = t.rotation;
            Vector3<FLU> p = pos.To<FLU>();
            Quaternion<FLU> q = rot.To<FLU>();
            double yaw = MinimapGeometry.YawFromQuaternion(q.x, q.y, q.z, q.w);
            return new SimLocation(id, display, kind, pos, rot, p.x, p.y, yaw);
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            // Read the children directly so the gizmos also work in Edit mode with a stale cache.
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                bool spawn = child.CompareTag(SpawnTag);
                if (!spawn && !child.CompareTag(GoalTag)) continue;
                Color color = spawn ? Color.green : Color.red;
                Gizmos.color = color;
                Gizmos.DrawSphere(child.position, GizmoRadius);
                if (spawn)
                    Gizmos.DrawLine(child.position, child.position + child.forward * 1.5f);
                var style = new GUIStyle(UnityEditor.EditorStyles.boldLabel);
                style.normal.textColor = color;
                UnityEditor.Handles.Label(child.position + Vector3.up * (GizmoRadius + 0.3f), child.name, style);
            }
        }
#endif
    }
}
