using System;
using DeliveryBot.Locations;
using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryBot
{
    /// <summary>
    /// 3D markers for the mission's spawn and goal (#57): a green ring at the spawn, a tall red pillar with a name and
    /// distance label at the goal, and a semi-transparent red ring with the goal tolerance radius. Visibility comes only
    /// from <see cref="MissionMarkerLogic.Evaluate"/>. In Setup the points follow the selection of
    /// <see cref="MissionSetupPanel"/>; in Running/Finished they come from the controller's request. Display only: it
    /// reads the controller and never calls into it. All visuals are built once at runtime on the SimOverlay layer,
    /// have no colliders and are depth tested, so buildings hide the pillar.
    /// </summary>
    public class MissionMarkers : MonoBehaviour
    {
        const float k_SearchInterval = 0.5f;
        const float k_GroundLift = 0.06f;

        [Header("Shape")]
        [SerializeField] private float pillarHeight = 40f;
        [SerializeField] private float pillarWidth = 0.4f;
        [SerializeField] private float spawnRingRadius = 0.8f;
        [SerializeField] private float ringWidth = 0.2f;
        [SerializeField] private float labelHeight = 8f;

        [Header("Style")]
        [SerializeField] private Color spawnColor = new Color(0.1f, 0.85f, 0.25f, 1f);
        [SerializeField] private Color goalColor = new Color(0.95f, 0.15f, 0.12f, 1f);
        [SerializeField] private Color toleranceColor = new Color(0.95f, 0.15f, 0.12f, 0.35f);

        /// <summary>The active instance, or null.</summary>
        public static MissionMarkers Current { get; private set; }

        /// <summary>The spawn marker is currently shown.</summary>
        public bool HasVisibleSpawn { get; private set; }
        /// <summary>The goal marker is currently shown.</summary>
        public bool HasVisibleGoal { get; private set; }
        /// <summary>Spawn point in map frame metres (SimLocation.mapX/mapY); meaningful while <see cref="HasVisibleSpawn"/>.</summary>
        public Vector2 SpawnMapPosition { get; private set; }
        /// <summary>Spawn heading in map frame radians (SimLocation.mapYaw, counter-clockwise from map +x); meaningful while <see cref="HasVisibleSpawn"/>.</summary>
        public float SpawnMapYaw { get; private set; }
        /// <summary>Goal point in map frame metres; meaningful while <see cref="HasVisibleGoal"/>.</summary>
        public Vector2 GoalMapPosition { get; private set; }

        /// <summary>Raised when the visibility or one of the points changed.</summary>
        public event Action Changed;

        MissionController m_Controller;
        MissionController m_SubscribedTo;
        MissionSetupPanel m_Setup;
        float m_NextSearch;

        GameObject m_Root;
        GameObject m_SpawnRing;
        GameObject m_GoalPillar;
        GameObject m_ToleranceRing;
        TextMesh m_Label;
        Mesh m_ToleranceMesh;
        Mesh m_SpawnMesh;
        bool m_LayerWarned;
        string m_LabelName;
        float m_LabelDistance = float.NaN;
        string m_LabelText;
        float m_ToleranceRadius = -1f;
        Material m_SpawnMaterial;
        Material m_GoalMaterial;
        Material m_ToleranceMaterial;

        // Spawn and goal of the controller's request, resolved once per request (map ids parse and format).
        bool m_RequestResolved;
        SimLocations m_ResolvedLocations;
        string m_ResolvedSpawnId;
        string m_ResolvedGoalId;
        bool m_RequestHasSpawn;
        bool m_RequestHasGoal;
        SimLocation m_RequestSpawn;
        SimLocation m_RequestGoal;

        bool m_PulseRequested;
        bool m_Pulsing;
        float m_PulseStart;
        string m_GoalName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;

        void OnEnable()
        {
            Current = this;
            TryBind();
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            Unsubscribe();
            if (m_Root != null) m_Root.SetActive(false);
            bool changed = HasVisibleSpawn || HasVisibleGoal;
            HasVisibleSpawn = false;
            HasVisibleGoal = false;
            if (changed) Changed?.Invoke();
        }

        void OnDestroy()
        {
            Unsubscribe();
            if (m_Root != null) Destroy(m_Root);
            if (m_ToleranceMesh != null) Destroy(m_ToleranceMesh);
            if (m_SpawnMesh != null) Destroy(m_SpawnMesh);
            if (m_SpawnMaterial != null) Destroy(m_SpawnMaterial);
            if (m_GoalMaterial != null) Destroy(m_GoalMaterial);
            if (m_ToleranceMaterial != null) Destroy(m_ToleranceMaterial);
        }

        // ---- binding ----

        void TryBind()
        {
            if (m_Controller == null) m_Controller = FindFirstObjectByType<MissionController>();
            if (m_Setup == null) m_Setup = FindFirstObjectByType<MissionSetupPanel>();
            if (!isActiveAndEnabled || m_SubscribedTo == m_Controller) return;
            Unsubscribe();
            if (m_Controller != null)
            {
                m_Controller.MissionFinished += OnMissionFinished;
                m_SubscribedTo = m_Controller;
            }
        }

        void Unsubscribe()
        {
            if (m_SubscribedTo != null) m_SubscribedTo.MissionFinished -= OnMissionFinished;
            m_SubscribedTo = null;
        }

        // Runs inside the controller's event: only set a flag.
        void OnMissionFinished(MissionResult result)
        {
            if (result != null && result.Outcome == MissionOutcome.Reached) m_PulseRequested = true;
        }

        // ---- update ----

        void LateUpdate()
        {
            if ((m_Controller == null || m_Setup == null) && Time.unscaledTime >= m_NextSearch)
            {
                m_NextSearch = Time.unscaledTime + k_SearchInterval;
                TryBind();
            }

            if (m_PulseRequested)
            {
                m_PulseRequested = false;
                m_Pulsing = true;
                m_PulseStart = Time.unscaledTime;
            }

            MissionState state = m_Controller != null ? m_Controller.State : MissionState.Setup;
            bool running = m_Controller != null && state != MissionState.Setup;

            bool hasSpawn = false, hasGoal = false;
            SimLocation spawn = default, goal = default;
            if (running)
            {
                var locations = SimLocations.Current;
                if (locations != null && m_Controller.HasRequest)
                {
                    MissionRequest request = m_Controller.CurrentRequest;
                    if (!m_RequestResolved || m_ResolvedLocations != locations
                        || m_ResolvedSpawnId != request.SpawnId || m_ResolvedGoalId != request.GoalId)
                    {
                        m_ResolvedLocations = locations;
                        m_ResolvedSpawnId = request.SpawnId;
                        m_ResolvedGoalId = request.GoalId;
                        m_RequestResolved = true;
                        m_RequestHasSpawn = locations.TryResolve(request.SpawnId, LocationKind.Spawn, out m_RequestSpawn);
                        m_RequestHasGoal = locations.TryResolve(request.GoalId, LocationKind.Goal, out m_RequestGoal);
                    }
                    hasSpawn = m_RequestHasSpawn;
                    hasGoal = m_RequestHasGoal;
                    spawn = m_RequestSpawn;
                    goal = m_RequestGoal;
                }
            }
            else if (m_Setup != null)
            {
                m_RequestResolved = false;
                hasSpawn = m_Setup.TryGetSelectedSpawn(out spawn);
                hasGoal = m_Setup.TryGetSelectedGoal(out goal);
            }

            MarkerVisibility vis = MissionMarkerLogic.Evaluate(state,
                m_Setup != null && m_Setup.IsOpen, m_Setup != null && m_Setup.IsFreeDrive, hasSpawn, hasGoal);

            bool showSpawn = vis.Spawn && hasSpawn;
            bool showGoal = vis.Goal && hasGoal;
            if ((showSpawn || showGoal) && SimOverlayLayer.Index < 0)
            {
                // Never fall back to Default: the markers would show up in the robot's cameras.
                if (!m_LayerWarned)
                {
                    m_LayerWarned = true;
                    Debug.LogWarning("MissionMarkers: the SimOverlay layer is missing, markers stay hidden.");
                }
                showSpawn = false;
                showGoal = false;
            }
            Vector2 spawnMap = showSpawn ? new Vector2((float)spawn.mapX, (float)spawn.mapY) : SpawnMapPosition;
            Vector2 goalMap = showGoal ? new Vector2((float)goal.mapX, (float)goal.mapY) : GoalMapPosition;

            float spawnYaw = showSpawn ? (float)spawn.mapYaw : SpawnMapYaw;

            bool changed = showSpawn != HasVisibleSpawn || showGoal != HasVisibleGoal
                || (showSpawn && (spawnMap != SpawnMapPosition || spawnYaw != SpawnMapYaw)) || (showGoal && goalMap != GoalMapPosition);
            HasVisibleSpawn = showSpawn;
            HasVisibleGoal = showGoal;
            SpawnMapPosition = spawnMap;
            SpawnMapYaw = spawnYaw;
            GoalMapPosition = goalMap;

            if (!showSpawn && !showGoal)
            {
                if (m_Root != null && m_Root.activeSelf) m_Root.SetActive(false);
                if (changed) Changed?.Invoke();
                return;
            }

            EnsureVisuals();
            if (!m_Root.activeSelf) m_Root.SetActive(true);

            m_SpawnRing.SetActive(showSpawn);
            if (showSpawn) m_SpawnRing.transform.position = spawn.position + Vector3.up * k_GroundLift;

            m_GoalPillar.SetActive(showGoal);
            bool showRing = vis.ToleranceRing && showGoal;
            m_ToleranceRing.SetActive(showRing);
            m_Label.gameObject.SetActive(showGoal);
            if (showGoal)
            {
                UpdateGoal(goal, running, showRing);
            }

            if (changed) Changed?.Invoke();
        }

        void UpdateGoal(SimLocation goal, bool running, bool showRing)
        {
            Vector3 p = goal.position;

            float pulse = 0f;
            if (m_Pulsing)
            {
                float t = Time.unscaledTime - m_PulseStart;
                if (t >= MissionMarkerLogic.PulseDuration) m_Pulsing = false;
                else pulse = MissionMarkerLogic.PulseFactor(t);
            }
            SetColor(m_GoalMaterial, PillarColor(pulse));
            float width = pillarWidth * (1f + 1.5f * pulse);
            var pillar = m_GoalPillar.transform;
            pillar.position = p + Vector3.up * (pillarHeight * 0.5f);
            // Unity's cylinder primitive is 2 m high and 1 m wide.
            pillar.localScale = new Vector3(width, pillarHeight * 0.5f, width);

            if (showRing)
            {
                float radius = m_Controller != null ? Mathf.Max(0.1f, m_Controller.GoalTolerance) : 1f;
                if (!Mathf.Approximately(radius, m_ToleranceRadius))
                {
                    BuildRing(m_ToleranceMesh, Mathf.Max(0.02f, radius - ringWidth), radius);
                    m_ToleranceRadius = radius;
                }
                m_ToleranceRing.transform.position = p + Vector3.up * k_GroundLift;
            }

            if (string.IsNullOrEmpty(m_GoalName) || m_GoalName != goal.displayName) m_GoalName = goal.displayName;
            string text;
            if (running)
            {
                float rounded = Mathf.Round(m_Controller.DistanceToGoal * 10f) / 10f;
                if (m_LabelText == null || m_LabelName != m_GoalName || !rounded.Equals(m_LabelDistance))
                {
                    m_LabelName = m_GoalName;
                    m_LabelDistance = rounded;
                    m_LabelText = MissionMarkerLogic.LabelText(m_GoalName, m_Controller.DistanceToGoal);
                }
                text = m_LabelText;
            }
            else
            {
                m_LabelText = null;
                text = string.IsNullOrEmpty(m_GoalName) ? "Goal" : m_GoalName;
            }
            if (m_Label.text != text) m_Label.text = text;

            Transform label = m_Label.transform;
            label.position = p + Vector3.up * labelHeight;
            Camera cam = Camera.main;
            if (cam != null)
            {
                label.rotation = cam.transform.rotation;
                float distance = Vector3.Distance(cam.transform.position, label.position);
                float scale = Mathf.Clamp(distance / 30f, 1f, 8f);
                label.localScale = Vector3.one * scale;
            }
        }

        // ---- visuals ----

        void EnsureVisuals()
        {
            if (m_Root != null) return;
            int layer = SimOverlayLayer.Index;
            m_Root = new GameObject("MissionMarkerVisuals") { hideFlags = HideFlags.DontSave };
            m_Root.transform.SetParent(transform, false);
            m_Root.layer = layer;

            m_SpawnMaterial = CreateMaterial(spawnColor, false);
            m_GoalMaterial = CreateMaterial(PillarColor(0f), true);
            m_ToleranceMaterial = CreateMaterial(toleranceColor, true);

            m_SpawnMesh = new Mesh { name = "SpawnRing" };
            BuildRing(m_SpawnMesh, Mathf.Max(0.02f, spawnRingRadius - ringWidth), spawnRingRadius);
            m_SpawnRing = CreateMeshObject("SpawnRing", m_SpawnMesh, m_SpawnMaterial, layer);
            m_SpawnRing.transform.SetParent(m_Root.transform, false);

            m_ToleranceMesh = new Mesh { name = "ToleranceRing" };
            m_ToleranceRing = CreateMeshObject("ToleranceRing", m_ToleranceMesh, m_ToleranceMaterial, layer);
            m_ToleranceRing.transform.SetParent(m_Root.transform, false);

            m_GoalPillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            m_GoalPillar.name = "GoalPillar";
            RemoveColliders(m_GoalPillar);
            m_GoalPillar.GetComponent<MeshRenderer>().sharedMaterial = m_GoalMaterial;
            SetupRenderer(m_GoalPillar.GetComponent<MeshRenderer>());
            m_GoalPillar.layer = layer;
            m_GoalPillar.transform.SetParent(m_Root.transform, false);

            var labelObject = new GameObject("GoalLabel");
            labelObject.layer = layer;
            labelObject.transform.SetParent(m_Root.transform, false);
            m_Label = labelObject.AddComponent<TextMesh>();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            m_Label.font = font;
            m_Label.fontSize = 64;
            m_Label.characterSize = 0.1f;
            m_Label.anchor = TextAnchor.LowerCenter;
            m_Label.alignment = TextAlignment.Center;
            m_Label.color = Color.white;
            var labelRenderer = labelObject.GetComponent<MeshRenderer>();
            if (font != null) labelRenderer.sharedMaterial = font.material;
            SetupRenderer(labelRenderer);
        }

        static GameObject CreateMeshObject(string name, Mesh mesh, Material material, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            SetupRenderer(renderer);
            return go;
        }

        static void SetupRenderer(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static void RemoveColliders(GameObject go)
        {
            foreach (Collider c in go.GetComponents<Collider>()) Destroy(c);
        }

        // Same opacity as the tolerance ring; the arrival pulse lightens the colour and makes it opaque.
        Color PillarColor(float pulse)
        {
            var color = new Color(goalColor.r, goalColor.g, goalColor.b, toleranceColor.a);
            Color lit = Color.Lerp(color, Color.white, pulse);
            lit.a = Mathf.Lerp(toleranceColor.a, 1f, pulse);
            return lit;
        }

        static Material CreateMaterial(Color color, bool transparent)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader) { hideFlags = HideFlags.DontSave };
            SetColor(material, color);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
            if (transparent && shader.name.StartsWith("Universal"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetShaderPassEnabled("ShadowCaster", false);
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            else if (transparent)
            {
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            return material;
        }

        static void SetColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        }

        // Flat ring in the XZ plane (normal up), from innerRadius to outerRadius.
        static void BuildRing(Mesh mesh, float innerRadius, float outerRadius)
        {
            const int segments = 64;
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = 2f * Mathf.PI * i / segments;
                float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                vertices[i * 2] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
                vertices[i * 2 + 1] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);
                int next = (i + 1) % segments;
                int t = i * 6;
                triangles[t] = i * 2;
                triangles[t + 1] = i * 2 + 1;
                triangles[t + 2] = next * 2;
                triangles[t + 3] = next * 2;
                triangles[t + 4] = i * 2 + 1;
                triangles[t + 5] = next * 2 + 1;
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }
    }
}
