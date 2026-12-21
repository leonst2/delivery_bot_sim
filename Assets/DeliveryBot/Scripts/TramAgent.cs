using System.Collections.Generic;
using DeliveryBot.CityImport;
using DeliveryBot.Trams;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// One simulated tram: five kinematic box modules (layer Dynamic, tag Obstacle) that follow a <see cref="TramRoute"/>.
    /// Like <see cref="CyclistAgent"/> it is moved once per physics step by its spawner (<see cref="Step"/>), after the
    /// ground truth was published, so <see cref="ModulePosition"/> always describes the current physics pose. Unlike a
    /// cyclist it brakes: every step it sweeps a 3 m wide envelope along the track ahead (1 m samples, boxes over the
    /// Robot and Dynamic layers, ignoring its own modules) and feeds the free distance to <see cref="TramMotion"/>.
    /// A touch with the robot stops it for good, as a crash stops a cyclist.
    /// </summary>
    public class TramAgent : MonoBehaviour
    {
        public const string DynamicLayer = "Dynamic";
        public const float ModuleWidth = TramVisualLayout.BodyWidth, ModuleHeight = TramVisualLayout.BodyHeight, ModuleLength = (float)TramPlacement.ModuleLength;

        /// <summary>Radius of the circle around one module footprint (m), as reported in the ground truth.</summary>
        public static float Radius => 0.5f * Mathf.Sqrt(ModuleLength * ModuleLength + ModuleWidth * ModuleWidth);

        /// <summary>Module that reports robot contacts to its tram.</summary>
        sealed class Module : MonoBehaviour
        {
            public TramAgent Tram;
            public Rigidbody Body;

            void OnCollisionEnter(Collision collision)
            {
                if (Tram != null && collision.gameObject.layer == LayerMask.NameToLayer("Robot")) Tram.Crashed = true;
            }
        }

        static readonly int k_RobotMask = LayerMask.GetMask("Robot", "Dynamic");

        /// <summary>First module id; module i has <c>FirstId + i</c>.</summary>
        public uint FirstId { get; private set; }
        public int ModuleCount => m_Modules.Length;
        public double HeadArc => m_Head;
        public float Speed => (float)m_State.Speed;
        /// <summary>True while braking for or holding at an obstacle.</summary>
        public bool Stopping => m_State.Stopping;
        /// <summary>True after a module has touched the robot; the tram no longer moves.</summary>
        public bool Crashed { get; private set; }
        /// <summary>True once the tail has left the end of the route.</summary>
        public bool Finished => m_Head >= TramPlacement.TailLeftArc(m_Route);
        /// <summary>Sim seconds since the tram was spawned.</summary>
        public float Age { get; private set; }

        TramRoute m_Route;
        Module[] m_Modules;
        TramMotionState m_State;
        double m_Head;
        readonly Collider[] m_Hits = new Collider[16];
        readonly System.Collections.Generic.List<ModulePose> m_Poses = new System.Collections.Generic.List<ModulePose>(TramPlacement.ModuleCount);
        Vector3[] m_Velocity;

        /// <summary>Creates a tram with its head at the start of the route.</summary>
        public static TramAgent Create(Transform parent, uint firstId, TramRoute route, TramVisuals visuals)
        {
            var go = new GameObject($"tram_{firstId}");
            go.transform.SetParent(parent, false);
            var agent = go.AddComponent<TramAgent>();
            agent.FirstId = firstId;
            agent.m_Route = route;
            agent.m_Modules = new Module[TramPlacement.ModuleCount];
            agent.m_Velocity = new Vector3[TramPlacement.ModuleCount];
            int layer = LayerMask.NameToLayer(DynamicLayer);
            if (layer < 0) Debug.LogError($"[Tram] Layer '{DynamicLayer}' is missing (ProjectSettings > Tags and Layers).");

            for (int i = 0; i < agent.m_Modules.Length; i++)
            {
                var m = new GameObject($"module_{i}");
                m.transform.SetParent(go.transform, false);
                m.tag = "Obstacle";
                if (layer >= 0) m.layer = layer;
                var box = m.AddComponent<BoxCollider>();
                box.size = new Vector3(ModuleWidth, ModuleHeight, ModuleLength);
                box.center = new Vector3(0f, 0.5f * ModuleHeight, 0f);
                var body = m.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var module = m.AddComponent<Module>();
                module.Tram = agent;
                module.Body = body;
                agent.m_Modules[i] = module;
                BuildVisual(m.transform, visuals, layer, i);
            }
            agent.Place(teleport: true);
            return agent;
        }

        // One child with a shared procedural mesh (see TramVisuals) and no collider; the module's box collider is unchanged.
        static void BuildVisual(Transform root, TramVisuals visuals, int layer, int moduleIndex)
        {
            var part = new GameObject("visual");
            part.layer = layer >= 0 ? layer : 0;
            part.transform.SetParent(root, false);
            part.AddComponent<MeshFilter>().sharedMesh = visuals.GetMesh(moduleIndex, TramPlacement.ModuleCount);
            part.AddComponent<MeshRenderer>().sharedMaterials = visuals.Materials;
        }

        /// <summary>Map-frame to Unity-world position of a module centre (ground point).</summary>
        public Vector3 ModulePosition(int module) => m_Modules[module].Body.position;

        /// <summary>Unity-world velocity of a module (m/s).</summary>
        public Vector3 ModuleVelocity(int module) => m_Velocity[module];

        /// <summary>Unity-world yaw direction of a module.</summary>
        public Quaternion ModuleRotation(int module) => m_Modules[module].Body.rotation;

        /// <summary>
        /// One physics step: sweeps the track, updates the speed and moves the modules. Returns false once the tram
        /// has left the route (the spawner then removes it).
        /// </summary>
        public bool Step(float dt)
        {
            Age += dt;
            if (Crashed)
            {
                m_State = new TramMotionState(0.0, 0.0, true, true);
                for (int i = 0; i < m_Velocity.Length; i++) m_Velocity[i] = Vector3.zero;
                return true;
            }

            double limitHere = m_Route.SpeedLimitAt(m_Head);
            LimitAhead(limitHere, out double limitAhead, out double distanceAhead);
            double free = FreeDistance();
            m_State = TramMotion.Step(m_State, limitHere, limitAhead, distanceAhead, free, dt);
            m_Head += m_State.Speed * dt;
            Place(teleport: false);
            return !Finished;
        }

        /// <summary>Most constraining lower speed limit within the lookahead and its distance.</summary>
        void LimitAhead(double limitHere, out double limitAhead, out double distance)
        {
            limitAhead = limitHere;
            distance = 0.0;
            double best = limitHere;
            int first = m_Route.SegmentAt(m_Head);
            for (int i = first + 1; i < m_Route.SegmentSpeed.Count; i++)
            {
                double d = m_Route.Arc[i] - m_Head;
                if (d > TramMotion.Lookahead) break;
                double v = m_Route.SegmentSpeed[i];
                if (v >= limitHere) continue;
                double allowed = System.Math.Sqrt(v * v + 2.0 * TramMotion.ServiceBrake * System.Math.Max(0.0, d));
                if (allowed < best)
                {
                    best = allowed;
                    limitAhead = v;
                    distance = System.Math.Max(0.0, d);
                }
            }
        }

        /// <summary>Free distance to the nearest blocker on the track ahead; +Infinity when it is clear.</summary>
        public double FreeDistance()
        {
            var half = new Vector3(0.5f * (float)TramMotion.EnvelopeWidth, 0.9f, 0.5f * (float)TramMotion.SampleSpacing);
            int samples = (int)System.Math.Floor(TramMotion.Lookahead / TramMotion.SampleSpacing + 1e-9);
            for (int k = 0; k <= samples; k++)
            {
                double arc = m_Head + k * TramMotion.SampleSpacing;
                if (arc < 0.0) continue;
                if (arc > m_Route.Length) break;
                MapPoint p = TramPlacement.PointAt(m_Route, arc);
                Vector3 centre = ToUnity(p.X, p.Y) + new Vector3(0f, 0.8f, 0f);
                Quaternion rot = Quaternion.LookRotation(Direction(TramPlacement.HeadingAt(m_Route, arc)), Vector3.up);
                int n = Physics.OverlapBoxNonAlloc(centre, half, m_Hits, rot, k_RobotMask, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < n; h++)
                {
                    if (m_Hits[h] != null && !m_Hits[h].transform.IsChildOf(transform))
                        return System.Math.Max(0.0, k * TramMotion.SampleSpacing - 0.5 * TramMotion.SampleSpacing);
                }
            }
            return double.PositiveInfinity;
        }

        void Place(bool teleport)
        {
            TramPlacement.ModulePoses(m_Route, m_Head, m_Poses);
            for (int i = 0; i < m_Modules.Length; i++)
            {
                ModulePose pose = m_Poses[i];
                Vector3 position = ToUnity(pose.X, pose.Y);
                Vector3 dir = Direction(pose.Yaw);
                Quaternion rotation = Quaternion.LookRotation(dir, Vector3.up);
                Rigidbody body = m_Modules[i].Body;
                if (teleport)
                {
                    m_Modules[i].transform.SetPositionAndRotation(position, rotation);
                    body.position = position;
                    body.rotation = rotation;
                }
                else
                {
                    body.MovePosition(position);
                    body.MoveRotation(rotation);
                }
                m_Velocity[i] = dir * (float)m_State.Speed;
            }
        }

        static Vector3 ToUnity(double x, double y) => new Vector3<FLU>((float)x, (float)y, 0f).toUnity;

        static Vector3 Direction(double yaw) =>
            new Vector3<FLU>((float)System.Math.Cos(yaw), (float)System.Math.Sin(yaw), 0f).toUnity.normalized;
    }

    /// <summary>
    /// The meshes and material array that the modules of a spawner's trams share. Meshes are built lazily, once per module kind
    /// (head, tail, pantograph, middle) from <see cref="TramVisualLayout"/>, so spawning a tram allocates none. The owner
    /// calls <see cref="Dispose"/> to destroy the meshes.
    /// </summary>
    public sealed class TramVisuals
    {
        readonly Mesh[] m_Meshes = new Mesh[4];
        readonly List<TramBox> m_Boxes = new List<TramBox>(16);

        /// <summary>Body, roof, dark, in <see cref="TramMaterialSlot"/> order.</summary>
        public Material[] Materials { get; }

        public TramVisuals(TramMaterialSet set)
        {
            Materials = new[] { set.Body, set.Roof, set.Dark };
        }

        /// <summary>The shared mesh of a module (built on first use).</summary>
        public Mesh GetMesh(int moduleIndex, int moduleCount)
        {
            int kind = moduleIndex == 0 ? 0 : moduleIndex == moduleCount - 1 ? 1 : moduleIndex == TramVisualLayout.PantographModule(moduleCount) ? 2 : 3;
            if (m_Meshes[kind] == null) m_Meshes[kind] = Build(moduleIndex, moduleCount, kind);
            return m_Meshes[kind];
        }

        /// <summary>Destroys the meshes this object created.</summary>
        public void Dispose()
        {
            for (int i = 0; i < m_Meshes.Length; i++)
            {
                if (m_Meshes[i] != null) { if (Application.isPlaying) Object.Destroy(m_Meshes[i]); else Object.DestroyImmediate(m_Meshes[i]); }
                m_Meshes[i] = null;
            }
        }

        // Explicit tangents (along +u of the face UV, w = UV handedness) for the normal maps; deterministic, no RecalculateTangents.
        // The quad's corners are 0..3 with corner 1 one step along t1 and corner 3 one step along t2.
        static void AddTangents(List<Vector4> tangents, List<Vector3> vertices, List<Vector2> uvs, int first, Vector3 normal)
        {
            Vector3 e1 = vertices[first + 1] - vertices[first], e2 = vertices[first + 3] - vertices[first];
            Vector2 d1 = uvs[first + 1] - uvs[first], d2 = uvs[first + 3] - uvs[first];
            float det = d1.x * d2.y - d2.x * d1.y;
            float r = Mathf.Abs(det) > 1e-12f ? 1f / det : 0f;
            Vector3 t = (e1 * d2.y - e2 * d1.y) * r;
            Vector3 b = (e2 * d1.x - e1 * d2.x) * r;
            t = t.sqrMagnitude > 1e-12f ? t.normalized : e1.normalized;
            float w = Vector3.Dot(Vector3.Cross(normal, t), b) < 0f ? -1f : 1f;
            for (int i = 0; i < 4; i++) tangents.Add(new Vector4(t.x, t.y, t.z, w));
        }

        Mesh Build(int moduleIndex, int moduleCount, int kind)
        {
            TramVisualLayout.Boxes(moduleIndex, moduleCount, m_Boxes);
            var vertices = new List<Vector3>(m_Boxes.Count * 20);
            var normals = new List<Vector3>(m_Boxes.Count * 20);
            var uvs = new List<Vector2>(m_Boxes.Count * 20);
            var tangents = new List<Vector4>(m_Boxes.Count * 20);
            var triangles = new List<int>[] { new List<int>(), new List<int>(), new List<int>() };

            foreach (TramBox box in m_Boxes)
            {
                Vector3 h = 0.5f * box.Size;
                for (int axis = 0; axis < 3; axis++)
                {
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        if (axis == 1 && sign < 0) continue;   // the underside is never seen
                        TramMaterialSlot slot = axis == 1 ? box.TopSlot : box.Slot;
                        int p = (axis + 1) % 3, q = (axis + 2) % 3;
                        int t1 = sign > 0 ? p : q, t2 = sign > 0 ? q : p;   // t1 x t2 points along the outward normal
                        var normal = Vector3.zero;
                        normal[axis] = sign;
                        int first = vertices.Count;
                        for (int corner = 0; corner < 4; corner++)
                        {
                            float a = corner == 0 || corner == 3 ? -1f : 1f;
                            float b = corner >= 2 ? 1f : -1f;
                            Vector3 pos = box.Center;
                            pos[axis] += sign * h[axis];
                            pos[t1] += a * h[t1];
                            pos[t2] += b * h[t2];
                            vertices.Add(pos);
                            normals.Add(normal);
                            uvs.Add(TramVisualLayout.Uv(pos, normal, slot));
                        }
                        AddTangents(tangents, vertices, uvs, first, normal);
                        List<int> tris = triangles[(int)slot];
                        tris.Add(first); tris.Add(first + 1); tris.Add(first + 2);
                        tris.Add(first); tris.Add(first + 2); tris.Add(first + 3);
                    }
                }
            }

            var mesh = new Mesh { name = "TramModule" + kind };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTangents(tangents);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
