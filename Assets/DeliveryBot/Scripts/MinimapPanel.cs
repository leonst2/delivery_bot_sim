using System;
using System.Collections.Generic;
using System.Globalization;
using DeliveryBot.CityImport;
using DeliveryBot.Locations;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using RosMessageTypes.DeliveryBotInterfaces;
using RosMessageTypes.Geometry;
using RosMessageTypes.Nav;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// HUD minimap (MinimapSlot, issue #18): a top-down view of the whole city with the robot's true pose, the stack's
    /// estimated pose (/pose), the goal, the cyclists and the plan (/plan), plus the global costmap (/costmap/global)
    /// as a toggleable overlay. The costmap is large, so it is subscribed only while the overlay is shown (it would
    /// otherwise occupy the endpoint's send queue to Unity); until a fresh grid arrives the overlay shows nothing. Clicking the map publishes /goal_pose (drag to set the heading); without ROS the goal
    /// is only logged. Display and input only: no localization, mapping or planning happens here.
    ///
    /// The city is rendered by an orthographic camera into a RenderTexture only on demand (at start, when a scenario
    /// is loaded and with the Refresh button), so the per-frame GPU cost is one textured quad plus the marker mesh.
    /// The costmap is converted to a texture only when a new grid arrives. Built by Tools > Delivery Bot > Build
    /// Minimap Panel.
    /// </summary>
    public class MinimapPanel : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IScrollHandler
    {
        const string k_MapFrame = "map";
        const float k_SearchInterval = 1f; // s between searches for the robot, the spawner and SimControl
        const int k_MaxCyclists = 64;
        const int k_MaxTramModules = 64;
        const int k_FirstRenderDelayFrames = 5;

        [Header("Topics")]
        public string poseTopic = "/pose";
        public string planTopic = "/plan";
        public string costmapTopic = "/costmap/global";
        [Tooltip("Shown in the overlay while no costmap has arrived yet (latched static map from the map server).")]
        public string staticMapTopic = "/map";
        [Tooltip("Unused: goals are published by GoalPublisher (its own goalTopic). Kept so the prefab's serialized value stays valid.")]
        public string goalTopic = "/goal_pose";
        public string gridStepTopic = "/grid_step/state";
        [Tooltip("Latched zone grid (cell value = ZoneCode). While one is present it replaces the camera-rendered city.")]
        public string zonesTopic = "/map/zones/coarse";

        [Header("View")]
        [Tooltip("Grow the view to the static colliders (everything outside the Robot/Dynamic layers that reaches "
                 + "into the obstacle band), in addition to the map bounds.")]
        public bool autoFitBounds = true;
        [Tooltip("Always shown: the extent of the exported city map (map frame, m), so the global costmap fits.")]
        public Vector2 mapBoundsMin = new Vector2(-50f, -50f);
        public Vector2 mapBoundsMax = new Vector2(50f, 50f);
        [Tooltip("Auto-fit uses only colliders that reach into this band above Unity Y = 0 (the map export's band).")]
        public float minObstacleHeight = 0.08f;
        public float maxObstacleHeight = 0.6f;
        public float padding = 2f;
        [Tooltip("Longer side of the city RenderTexture in pixels.")]
        public int textureSize = 1024;
        public Color backgroundColor = new Color(0.05f, 0.06f, 0.08f, 1f);

        [Header("Height colours (city image)")]
        public Color groundColor = new Color(0.16f, 0.18f, 0.21f, 1f);
        public Color curbColor = new Color(0.26f, 0.28f, 0.31f, 1f);
        public Color obstacleColor = new Color(0.85f, 0.62f, 0.3f, 1f);
        public Color buildingLowColor = new Color(0.45f, 0.48f, 0.55f, 1f);
        public Color buildingHighColor = new Color(0.78f, 0.81f, 0.88f, 1f);
        public Color edgeColor = new Color(0.02f, 0.02f, 0.03f, 0.9f);
        [Tooltip("Height (m) that gets the brightest building colour.")]
        public float tallestBuilding = 30f;
        public LayerMask excludedLayers;

        [Header("Overlays")]
        public bool showCostmap;
        public bool showPlan = true;
        public Key costmapKey = Key.M;
        [Range(0f, 1f)] public float costmapOpacity = 0.8f;

        [Header("Maximize (#70)")]
        [Tooltip("Toggles the large view for picking goals precisely. The button in the panel's bar does the same.")]
        public Key maximizeKey = Key.N;
        [Tooltip("Maximised size: at most this fraction of the canvas's width and height, centred on the screen, with the map's own aspect (no bands).")]
        [Range(0.3f, 1f)] public float maximizedFraction = 0.9f;
        [Tooltip("Mouse wheel zoom in the maximised map: view size factor per scroll unit (> 1). Scroll up zooms in.")]
        public float zoomPerScrollUnit = 1.15f;
        [Tooltip("Largest scroll amount (units) one wheel event counts for, so a fast flick or trackpad burst doesn't jump.")]
        public float maxScrollPerEvent = 3f;
        [Tooltip("Smallest shorter side (m) of the zoomed maximised view.")]
        public float minZoomSpan = 20f;
        [Tooltip("Shrink back to the slot after a goal was set on the maximised map.")]
        public bool restoreAfterGoal = true;

        [Header("Goal input")]
        [Tooltip("A drag shorter than this (canvas units) keeps the default heading: from the robot towards the goal.")]
        public float minDragForHeading = 8f;

        [Header("Follow")]
        [Tooltip("Shorter side (m) of the window that follows the robot in normal size. The maximised map shows the whole city.")]
        public float followSpan = (float)DeliveryBot.CityImport.ChunkGrid.ChunkSize;

        [Header("References (set by the prefab builder)")]
        public RectTransform mapArea;
        public RawImage cityImage;
        public RawImage costmapImage;
        [Tooltip("Zone backdrop (#111). Optional: without it the panel only shows the camera-rendered city.")]
        public RawImage zonesImage;
        public MinimapMarkerGraphic markers;
        public AspectRatioFitter aspectFitter;
        public Button costmapButton, planButton, refreshButton, maximizeButton;
        [Tooltip("Full-canvas dim layer shown behind the maximised panel; clicking it restores the panel.")]
        public RectTransform maximizeBackdrop;
        [Tooltip("The panel's own background while maximised (in the slot, the slot's background is used).")]
        public GameObject maximizedBackground;
        public Text title, caption, statusText;

        /// <summary>The map window currently shown (the follow window in normal size, the full view when maximised).</summary>
        public MinimapView View => m_View;
        /// <summary>The square around the whole map (what the aspect fitter, the city render and the maximised map use).</summary>
        public MinimapView FullView => m_FullView;
        public bool IsMaximized => m_Maximized;

        MinimapView m_View;
        MinimapView m_ContentView; // the map content (collider or zone fit plus padding); the follow window is clamped to it
        MinimapView m_ZoomView;    // the maximised window (wheel zoom, drag pan); starts at the content view
        MinimapView m_FullView;    // the square around the content: what maximised shows and the render covers
        MinimapView m_RenderView; // the view the camera render covers (for the image's uvRect)
        bool m_ViewForce = true;
        Camera m_Camera;
        RenderTexture m_CityTexture;
        RenderTexture m_DepthBuffer;
        Material m_HeightMaterial;
        bool m_RenderRequested = true;
        int m_FirstRenderFrame = -1;
        int m_ViewLayers;

        ROSConnection m_Ros;
        DeliveryBotDrive m_Robot;
        DynamicObjectSpawner m_Spawner;
        SimControl m_SimControl;
        SimScenario m_LastScenario;
        float m_NextSearch;

        // Costmap overlay
        Color32[] m_CostLut;
        Texture2D m_CostTexture;
        OccupancyGridMsg m_PendingGrid;
        bool m_PendingIsCostmap;
        bool m_HasCostmap, m_HasStaticMap;
        bool m_CostmapSubscribed; // costmapTopic is subscribed only while showCostmap is on and the panel is enabled
        string m_OverlayName = "";
        Vector2 m_GridOrigin;
        Vector2 m_GridSize;
        float m_GridYaw;
        Vector2 m_LastAreaSize;
        bool m_OverlayLayoutDirty;

        // Zone backdrop (replaces the camera render while a zone grid is present)
        Color32[] m_ZoneLut;
        Texture2D m_ZoneTexture;
        OccupancyGridMsg m_PendingZones;
        bool m_HasZones;
        Vector2 m_ZoneOrigin;
        Vector2 m_ZoneSize;
        string m_ZoneName = "";

        // Markers
        Vector2[] m_Plan = new Vector2[256];
        int m_PlanCount;
        readonly MinimapMarkerGraphic.Cyclist[] m_Cyclists = new MinimapMarkerGraphic.Cyclist[k_MaxCyclists];
        int m_CyclistCount;
        readonly MinimapMarkerGraphic.TramModule[] m_TramModules = new MinimapMarkerGraphic.TramModule[k_MaxTramModules];
        int m_TramModuleCount;
        bool m_HasPose;
        MinimapMarkerGraphic.Pose2D m_Pose;
        float m_PoseSigma;
        bool m_HasGoal;
        MinimapMarkerGraphic.Pose2D m_Goal;
        string m_GoalSource = "";
        bool m_MarkersDirty = true;
        MissionController m_Controller;
        MissionFlowOverlay m_FlowOverlay;
        MissionFlow m_StartFlow;
        Vector2 m_FlowStart;
        bool m_HasFlowStart;
        readonly List<Vector2> m_FlowTargets = new List<Vector2>();
        readonly List<int> m_FlowNumbers = new List<int>(); // brick number (step index + 1) of each target
        MissionMarkers m_MissionMarkers;
        MinimapMarkerGraphic.Pose2D m_LastTruePose;
        bool m_LastHasTruePose;

        // Goal input
        bool m_Placing;
        bool m_Panning;
        Vector2 m_ChromeSize; // panel size minus the map area's parent (title, bars, padding), measured before maximizing
        Vector2 m_PlaceStart;  // map
        Vector2 m_PlaceScreenStart;
        Vector2? m_PlaceDrag;  // map

        int m_TextKey = -1;

        // Maximize
        struct SavedRect
        {
            public Transform parent;
            public int siblingIndex;
            public Vector2 anchorMin, anchorMax, pivot, offsetMin, offsetMax;

            public static SavedRect Of(RectTransform rect) => new SavedRect
            {
                parent = rect.parent,
                siblingIndex = rect.GetSiblingIndex(),
                anchorMin = rect.anchorMin,
                anchorMax = rect.anchorMax,
                pivot = rect.pivot,
                offsetMin = rect.offsetMin,
                offsetMax = rect.offsetMax,
            };

            public void ApplyTo(RectTransform rect)
            {
                rect.SetParent(parent, false);
                rect.SetSiblingIndex(siblingIndex);
                rect.anchorMin = anchorMin;
                rect.anchorMax = anchorMax;
                rect.pivot = pivot;
                rect.offsetMin = offsetMin;
                rect.offsetMax = offsetMax;
            }
        }

        bool m_Maximized;
        SavedRect m_SavedPanel, m_SavedBackdrop;
        int m_MinTextureSize; // raised while maximised so the city image stays sharp

        // ---------------------------------------------------------------- lifecycle

        void Awake()
        {
            HudPanelUtil.HideSlotPlaceholder(transform);
            HudPanelUtil.EnsureEventSystem();
            m_CostLut = CostmapPalette.BuildLut();
            m_ZoneLut = ZonePalette.BuildLut();
            if (costmapButton != null) costmapButton.onClick.AddListener(ToggleCostmap);
            if (planButton != null) planButton.onClick.AddListener(() =>
            {
                showPlan = !showPlan;
                m_MarkersDirty = true;
            });
            if (refreshButton != null) refreshButton.onClick.AddListener(RequestCityRender);
            if (maximizeButton != null) maximizeButton.onClick.AddListener(ToggleMaximized);
            if (maximizedBackground != null) maximizedBackground.SetActive(false);
            if (maximizeBackdrop != null)
            {
                maximizeBackdrop.gameObject.SetActive(false);
                if (maximizeBackdrop.TryGetComponent(out Button backdrop))
                    backdrop.onClick.AddListener(() => SetMaximized(false));
            }
            if (costmapImage != null) costmapImage.enabled = false;
            if (zonesImage != null) zonesImage.enabled = false;
        }

        void Start()
        {
            m_Ros = ROSConnection.GetOrCreateInstance();
            m_Ros.Subscribe<PoseWithCovarianceStampedMsg>(poseTopic, OnPose);
            m_Ros.Subscribe<PathMsg>(planTopic, OnPlan);
            if (!string.IsNullOrEmpty(staticMapTopic))
                m_Ros.Subscribe<OccupancyGridMsg>(staticMapTopic, msg => OnGrid(msg, false));
            m_Ros.Subscribe<GridStepStateMsg>(gridStepTopic, OnGridStepState);
            if (!string.IsNullOrEmpty(zonesTopic)) m_Ros.Subscribe<OccupancyGridMsg>(zonesTopic, OnZones);
        }

        void OnEnable() => GoalPublisher.GoalPublished += OnGoalPublished;

        void OnDisable()
        {
            SetCostmapSubscribed(false);
            GoalPublisher.GoalPublished -= OnGoalPublished;
            BindMissionMarkers(null);
        }

        void OnMissionMarkersChanged() => m_MarkersDirty = true;

        void BindMissionMarkers(MissionMarkers next)
        {
            if (m_MissionMarkers == next) return;
            if (m_MissionMarkers != null) m_MissionMarkers.Changed -= OnMissionMarkersChanged;
            m_MissionMarkers = next;
            if (m_MissionMarkers != null) m_MissionMarkers.Changed += OnMissionMarkersChanged;
            m_MarkersDirty = true;
        }

        void OnDestroy()
        {
            SetCostmapSubscribed(false);
            // While maximised the backdrop lives outside the panel: don't leave it blocking the HUD.
            if (m_Maximized && maximizeBackdrop != null) Destroy(maximizeBackdrop.gameObject);
            if (m_Camera != null) Destroy(m_Camera.gameObject);
            if (m_CityTexture != null)
            {
                m_CityTexture.Release();
                Destroy(m_CityTexture);
            }
            if (m_DepthBuffer != null)
            {
                m_DepthBuffer.Release();
                Destroy(m_DepthBuffer);
            }
            if (m_HeightMaterial != null) Destroy(m_HeightMaterial);
            if (m_CostTexture != null) Destroy(m_CostTexture);
            if (m_ZoneTexture != null) Destroy(m_ZoneTexture);
        }

        void Update()
        {
            var keyboard = HudInput.KeyboardBlocked ? null : Keyboard.current;
            if (keyboard != null && keyboard[costmapKey].wasPressedThisFrame) ToggleCostmap();
            if (keyboard != null && keyboard[maximizeKey].wasPressedThisFrame) ToggleMaximized();

            SetCostmapSubscribed(showCostmap);
            FindSceneObjects();
            BindMissionMarkers(MissionMarkers.Current); // may appear after the panel, or be destroyed
            // A render request in the very first frames of Play mode comes back empty (URP isn't set up yet), so the
            // first render waits a few frames.
            if (m_FirstRenderFrame < 0) m_FirstRenderFrame = Time.frameCount + k_FirstRenderDelayFrames;
            // The zone grid replaces the camera render: apply it first, so no render (or one-frame jump) happens.
            if (m_PendingZones != null) ApplyZones();
            if (m_HasZones) m_RenderRequested = false;
            if (m_RenderRequested && Time.frameCount >= m_FirstRenderFrame) RenderCity();
            if (m_PendingGrid != null) ApplyGrid();
            UpdateActiveView();
            UpdateOverlayLayout();
            UpdateMarkers();
            UpdateFlowOverlay();
            UpdateTexts();
        }

        /// <summary>Draws the running flow's start and numbered targets above the markers; clears it when no flow runs.</summary>
        void UpdateFlowOverlay()
        {
            if (m_FlowOverlay == null)
            {
                if (markers == null) return;
                var parent = markers.transform.parent as RectTransform;
                if (parent == null) return;
                m_FlowOverlay = MissionFlowOverlay.Create(parent);
                m_FlowOverlay.transform.SetSiblingIndex(markers.transform.GetSiblingIndex() + 1);
            }

            MissionStateDoc doc = m_Controller != null ? m_Controller.FlowDoc : null;
            if (doc == null || doc.steps == null)
            {
                m_FlowOverlay.Clear();
                return;
            }
            m_FlowOverlay.View = m_View;
            m_FlowTargets.Clear();
            m_FlowNumbers.Clear();
            int current = -1;
            for (int i = 0; i < doc.steps.Length && m_FlowTargets.Count < MissionFlowOverlay.MaxTargets; i++)
            {
                var step = doc.steps[i];
                if (step == null || !step.HasGoal) continue;
                // The first target at or after the running step is current (on a wait: the next target).
                if (current < 0 && doc.current >= 0 && i >= doc.current) current = m_FlowTargets.Count;
                m_FlowTargets.Add(new Vector2(step.goal.x, step.goal.y));
                m_FlowNumbers.Add(i + 1);
            }
            if (current < 0 && doc.current >= 0) current = m_FlowTargets.Count; // past the last target: all done
            MissionFlow flow = m_Controller.HasRequest ? m_Controller.CurrentRequest.Flow : null;
            if (!ReferenceEquals(flow, m_StartFlow))
            {
                // Resolved once per flow: map ids parse, other ids are named locations.
                m_StartFlow = flow;
                m_HasFlowStart = false;
                if (flow != null && flow.HasStart)
                {
                    if (MapLocationId.IsMapId(flow.StartId) && MapLocationId.TryParse(flow.StartId, out Vector2 p, out _))
                    {
                        m_FlowStart = p;
                        m_HasFlowStart = true;
                    }
                    else if (SimLocations.Current != null &&
                             SimLocations.Current.TryResolve(flow.StartId, LocationKind.Spawn, out SimLocation loc))
                    {
                        m_FlowStart = new Vector2((float)loc.mapX, (float)loc.mapY);
                        m_HasFlowStart = true;
                    }
                }
            }
            m_FlowOverlay.SetPath(m_HasFlowStart, m_FlowStart, m_FlowTargets, m_FlowNumbers, current);
        }

        // ---------------------------------------------------------------- scene

        void FindSceneObjects()
        {
            // A newly loaded scenario adds or removes static boxes: render the city again.
            if (m_SimControl != null && m_SimControl.CurrentScenario != m_LastScenario)
            {
                m_LastScenario = m_SimControl.CurrentScenario;
                RequestCityRender();
            }

            if (m_Robot != null && m_Robot.Root != null && m_Spawner != null && m_SimControl != null && m_Controller != null) return;
            if (Time.unscaledTime < m_NextSearch) return;
            m_NextSearch = Time.unscaledTime + k_SearchInterval;
            if (m_Robot == null || m_Robot.Root == null) m_Robot = FindFirstObjectByType<DeliveryBotDrive>();
            if (m_Spawner == null) m_Spawner = FindFirstObjectByType<DynamicObjectSpawner>();
            if (m_SimControl == null) m_SimControl = FindFirstObjectByType<SimControl>();
            if (m_Controller == null) m_Controller = FindFirstObjectByType<MissionController>();
        }

        public void RequestCityRender() => m_RenderRequested = true;

        void RenderCity()
        {
            m_RenderRequested = false;
            m_ViewLayers = ~(LayerMaskOf("Robot") | LayerMaskOf("Dynamic") | LayerMaskOf("UI") | SimOverlayLayer.Mask | excludedLayers.value);
            ComputeView(out float topY, out float bottomY);

            int size = Mathf.Clamp(Mathf.Max(textureSize, m_MinTextureSize), 64, 4096);
            int width = size; // the full view is square, so is the texture
            int height = size;
            if (m_CityTexture == null || m_CityTexture.width != width || m_CityTexture.height != height)
            {
                if (m_CityTexture != null)
                {
                    m_CityTexture.Release();
                    Destroy(m_CityTexture);
                }
                m_CityTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
                {
                    name = "MinimapCity",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                m_CityTexture.Create();
                if (m_DepthBuffer != null)
                {
                    m_DepthBuffer.Release();
                    Destroy(m_DepthBuffer);
                }
                m_DepthBuffer = new RenderTexture(width, height, 32, RenderTextureFormat.Depth) { name = "MinimapDepth" };
                m_DepthBuffer.Create();
            }
            // Widen the view to the texture's exact (whole-pixel) aspect, so the camera's image, the markers and the
            // costmap overlay all use the same view transform.
            m_FullView = MinimapView.Fit(m_FullView.min, m_FullView.Max, 0f, (float)width / height);
            m_RenderView = m_FullView;
            ContentViewChanged();
            m_ViewForce = true; // UpdateActiveView applies the view, markers and overlays
            m_OverlayLayoutDirty = true;

            var cam = EnsureCamera();
            MinimapGeometry.PlaceTopDownCamera(cam, m_RenderView, topY, bottomY);
            cam.cullingMask = m_ViewLayers;
            cam.backgroundColor = backgroundColor;
            RenderHeightMap(cam);

            if (cityImage != null)
            {
                cityImage.texture = m_CityTexture;
                cityImage.color = Color.white;
            }
            m_TextKey = -1;
        }

        /// <summary>
        /// Renders only depth from above and colours it by height: from straight above, roofs and streets have the
        /// same lit colour, so the plain colour image would be one flat grey. Falls back to the colour image if the
        /// shader is missing.
        /// </summary>
        void RenderHeightMap(Camera cam)
        {
            if (m_HeightMaterial == null)
            {
                var shader = Resources.Load<Shader>("DeliveryBot/MinimapHeight");
                if (shader != null) m_HeightMaterial = new Material(shader);
            }
            if (m_HeightMaterial == null)
            {
                Debug.LogWarning("[Minimap] Resources/DeliveryBot/MinimapHeight.shader missing; showing the colour image.");
                var colour = RenderTexture.GetTemporary(m_CityTexture.width, m_CityTexture.height, 24);
                SimCameraChannel.Render(cam, colour);
                Graphics.Blit(colour, m_CityTexture);
                RenderTexture.ReleaseTemporary(colour);
                return;
            }

            SimCameraChannel.Render(cam, m_DepthBuffer);
            var m = m_HeightMaterial;
            m.SetTexture("_DepthTex", m_DepthBuffer, UnityEngine.Rendering.RenderTextureSubElement.Depth);
            m.SetVector("_DepthTex_TexelSize", new Vector4(1f / m_DepthBuffer.width, 1f / m_DepthBuffer.height,
                m_DepthBuffer.width, m_DepthBuffer.height));
            m.SetVector("_ClipPlanes", new Vector4(cam.nearClipPlane, cam.farClipPlane, cam.transform.position.y, 0f));
            m.SetVector("_Bands", new Vector4(minObstacleHeight, maxObstacleHeight, tallestBuilding, 0f));
            m.SetColor("_Background", backgroundColor);
            m.SetColor("_Ground", groundColor);
            m.SetColor("_Curb", curbColor);
            m.SetColor("_Obstacle", obstacleColor);
            m.SetColor("_BuildingLow", buildingLowColor);
            m.SetColor("_BuildingHigh", buildingHighColor);
            m.SetColor("_Edge", edgeColor);
            Graphics.Blit(null, m_CityTexture, m);
        }

        Camera EnsureCamera()
        {
            if (m_Camera != null) return m_Camera;
            var go = new GameObject("MinimapCamera") { hideFlags = HideFlags.DontSave };
            m_Camera = go.AddComponent<Camera>();
            m_Camera.enabled = false; // rendered on demand only
            m_Camera.orthographic = true;
            m_Camera.clearFlags = CameraClearFlags.SolidColor;
            m_Camera.allowHDR = false;
            m_Camera.allowMSAA = false;
            m_Camera.useOcclusionCulling = false;
            var data = m_Camera.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.requiresDepthTexture = false;
            data.requiresColorTexture = false;
            return m_Camera;
        }

        /// <summary>The map-frame view: the map bounds, grown to the static collider bounds (like the map export).</summary>
        void ComputeView(out float topY, out float bottomY)
        {
            bool found = false;
            var bounds = new Bounds();
            if (autoFitBounds)
            {
                foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
                {
                    if (!c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    if ((m_ViewLayers & (1 << c.gameObject.layer)) == 0) continue;
                    // Only what reaches into the map export's obstacle band, so that a large ground plane (top at
                    // Y ≈ 0) doesn't zoom the view out beyond the city.
                    Bounds b = c.bounds;
                    if (b.max.y < minObstacleHeight || b.min.y > maxObstacleHeight) continue;
                    if (found) bounds.Encapsulate(b);
                    else
                    {
                        bounds = b;
                        found = true;
                    }
                }
            }

            Vector2 min = Vector2.Min(mapBoundsMin, mapBoundsMax);
            Vector2 max = Vector2.Max(mapBoundsMin, mapBoundsMax);
            topY = 50f;
            bottomY = -10f;
            if (found)
            {
                // The Unity bounds box is axis-aligned; its corners map onto an axis-aligned box in the map frame.
                Vector2 a = MinimapGeometry.UnityToMap(bounds.min);
                Vector2 b = MinimapGeometry.UnityToMap(bounds.max);
                min = Vector2.Min(min, Vector2.Min(a, b));
                max = Vector2.Max(max, Vector2.Max(a, b));
                topY = bounds.max.y;
                bottomY = Mathf.Min(bounds.min.y, -1f);
            }
            m_ContentView = MinimapView.Fit(min, max, padding);
            m_FullView = MinimapView.Fit(m_ContentView.min, m_ContentView.Max, 0f, 1f);
        }

        static int LayerMaskOf(string layer)
        {
            int index = LayerMask.NameToLayer(layer);
            return index >= 0 ? 1 << index : 0;
        }

        // ---------------------------------------------------------------- ROS input

        void OnPose(PoseWithCovarianceStampedMsg msg)
        {
            if (!IsMapFrame(msg.header.frame_id, poseTopic)) return;
            var p = msg.pose.pose;
            m_Pose = new MinimapMarkerGraphic.Pose2D
            {
                position = new Vector2((float)p.position.x, (float)p.position.y),
                yaw = MinimapGeometry.YawFromQuaternion(p.orientation.x, p.orientation.y, p.orientation.z, p.orientation.w),
            };
            m_PoseSigma = MinimapGeometry.PositionSigma(msg.pose.covariance);
            m_HasPose = true;
            m_MarkersDirty = true;
        }

        void OnPlan(PathMsg msg)
        {
            if (!IsMapFrame(msg.header.frame_id, planTopic)) return;
            int count = msg.poses?.Length ?? 0;
            if (m_Plan.Length < count) m_Plan = new Vector2[Mathf.NextPowerOfTwo(count)];
            for (int i = 0; i < count; i++)
            {
                var position = msg.poses[i].pose.position;
                m_Plan[i] = new Vector2((float)position.x, (float)position.y);
            }
            m_PlanCount = count;
            m_MarkersDirty = true;
        }

        void OnGridStepState(GridStepStateMsg msg)
        {
            if (msg.state == GridStepStateMsg.DONE || msg.state == GridStepStateMsg.FAILED)
            {
                // Like the 3D path overlay: the run is over, so its plan and goal go away.
                m_PlanCount = 0;
                m_HasGoal = false;
                m_MarkersDirty = true;
                return;
            }

            // The executive's goal also covers goals sent from the ROS CLI or the scenario runner.
            if (msg.state == GridStepStateMsg.IDLE) return;
            var goal = msg.goal;
            if (goal == null || goal.header == null || goal.header.frame_id != k_MapFrame) return;
            var p = goal.pose;
            m_Goal = new MinimapMarkerGraphic.Pose2D
            {
                position = new Vector2((float)p.position.x, (float)p.position.y),
                yaw = MinimapGeometry.YawFromQuaternion(p.orientation.x, p.orientation.y, p.orientation.z, p.orientation.w),
            };
            m_HasGoal = true;
            m_GoalSource = "executive";
            m_MarkersDirty = true;
        }

        // Subscribes the global costmap while the overlay is shown and unsubscribes (the endpoint then stops queueing
        // it for Unity) when it is hidden. The last costmap is forgotten, so turning the overlay on shows nothing stale.
        void SetCostmapSubscribed(bool wanted)
        {
            if (wanted == m_CostmapSubscribed) return;
            if (wanted)
            {
                if (m_Ros == null) return; // before Start; retried next frame
                m_CostmapSubscribed = true;
                m_Ros.Subscribe<OccupancyGridMsg>(costmapTopic, msg => OnGrid(msg, true));
                return;
            }
            m_CostmapSubscribed = false;
            if (m_Ros != null) m_Ros.Unsubscribe(costmapTopic); // Unity null check: gone at teardown
            m_HasCostmap = false;
            m_HasStaticMap = false; // the latched static map is not resent: show "waiting for" until a costmap arrives
            if (m_PendingGrid != null && m_PendingIsCostmap) m_PendingGrid = null;
            m_OverlayName = "";
            if (costmapImage != null) costmapImage.texture = null;
            m_OverlayLayoutDirty = true;
            m_TextKey = -1;
        }

        void OnGrid(OccupancyGridMsg msg, bool isCostmap)
        {
            if (isCostmap && !m_CostmapSubscribed) return; // late callback after unsubscribing
            string topic = isCostmap ? costmapTopic : staticMapTopic;
            if (!IsMapFrame(msg.header.frame_id, topic)) return;
            if (isCostmap) m_HasCostmap = true;
            else
            {
                m_HasStaticMap = true;
                if (m_HasCostmap) return; // the costmap wins once it exists
            }
            // Converted in Update, at most once per frame, however many grids arrive.
            m_PendingGrid = msg;
            m_PendingIsCostmap = isCostmap;
        }

        void OnZones(OccupancyGridMsg msg)
        {
            if (!IsMapFrame(msg.header.frame_id, zonesTopic)) return;
            m_PendingZones = msg; // only the latest one is converted, in Update
        }

        bool m_WarnedFrame;

        bool IsMapFrame(string frame, string topic)
        {
            if (string.IsNullOrEmpty(frame) || frame == k_MapFrame) return true;
            if (!m_WarnedFrame)
                Debug.LogWarning($"[Minimap] Ignoring {topic}: expected frame '{k_MapFrame}', got '{frame}'.");
            m_WarnedFrame = true;
            return false;
        }

        // ---------------------------------------------------------------- costmap overlay

        void ToggleCostmap()
        {
            showCostmap = !showCostmap;
            m_OverlayLayoutDirty = true;
            m_TextKey = -1;
        }

        void ApplyGrid()
        {
            var msg = m_PendingGrid;
            m_PendingGrid = null;
            int width = (int)msg.info.width, height = (int)msg.info.height;
            if (width <= 0 || height <= 0 || msg.info.resolution <= 0f || msg.data == null) return;
            if (width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize)
            {
                Debug.LogWarning($"[Minimap] {width}×{height} grid exceeds the maximum texture size; not shown.");
                return;
            }

            if (m_CostTexture == null || m_CostTexture.width != width || m_CostTexture.height != height)
            {
                if (m_CostTexture != null) Destroy(m_CostTexture);
                m_CostTexture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                {
                    name = "MinimapCostmap",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            CostmapPalette.Fill(msg.data, m_CostLut, m_CostTexture.GetPixelData<Color32>(0));
            m_CostTexture.Apply(false, false);

            var origin = msg.info.origin;
            m_GridOrigin = new Vector2((float)origin.position.x, (float)origin.position.y);
            m_GridYaw = MinimapGeometry.YawFromQuaternion(origin.orientation.x, origin.orientation.y,
                origin.orientation.z, origin.orientation.w);
            m_GridSize = new Vector2(width * msg.info.resolution, height * msg.info.resolution);
            m_OverlayName = (m_PendingIsCostmap ? costmapTopic : staticMapTopic)
                            + $" {width}×{height} @ {msg.info.resolution.ToString("0.###", CultureInfo.InvariantCulture)} m";
            if (costmapImage != null) costmapImage.texture = m_CostTexture;
            m_OverlayLayoutDirty = true;
            m_TextKey = -1;
        }

        /// <summary>
        /// Places the grid image over the city: its pivot is the grid origin (cell (0, 0)'s outer corner) and it is
        /// rotated by the origin's yaw, in the same view transform as the city camera, so both line up exactly.
        /// </summary>
        void UpdateOverlayLayout()
        {
            if (mapArea == null) return;
            Vector2 areaSize = mapArea.rect.size;
            if (!m_OverlayLayoutDirty && areaSize == m_LastAreaSize) return;
            m_OverlayLayoutDirty = false;
            m_LastAreaSize = areaSize;
            Vector2 scale = new Vector2(areaSize.x / m_View.size.x, areaSize.y / m_View.size.y);

            if (zonesImage != null)
            {
                bool zonesVisible = m_HasZones && zonesImage.texture != null;
                zonesImage.enabled = zonesVisible;
                if (zonesVisible) PlaceGridImage(zonesImage, m_ZoneOrigin, m_ZoneSize, 0f, scale);
            }

            if (costmapImage == null) return;
            bool visible = showCostmap && m_CostTexture != null && costmapImage.texture != null;
            costmapImage.enabled = visible;
            if (!visible) return;
            PlaceGridImage(costmapImage, m_GridOrigin, m_GridSize, m_GridYaw, scale);
            costmapImage.color = new Color(1f, 1f, 1f, costmapOpacity);
        }

        void PlaceGridImage(RawImage image, Vector2 origin, Vector2 size, float yaw, Vector2 scale)
        {
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = Vector2.Scale(origin - m_View.min, scale);
            rect.sizeDelta = Vector2.Scale(size, scale);
            rect.localRotation = Quaternion.Euler(0f, 0f, yaw * Mathf.Rad2Deg);
        }

        // ---------------------------------------------------------------- zone backdrop

        /// <summary>The latest zone grid (reference to the message data, allowed = ZoneCode.DefaultAllowed); null until it arrives.</summary>
        public ZoneGrid Zones { get; private set; }

        void ApplyZones()
        {
            var msg = m_PendingZones;
            m_PendingZones = null;
            if (zonesImage == null) return; // not wired in the prefab: keep the camera-rendered city
            int width = (int)msg.info.width, height = (int)msg.info.height;
            if (width <= 0 || height <= 0 || msg.info.resolution <= 0f || msg.data == null) return;
            if (width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize)
            {
                Debug.LogWarning($"[Minimap] {width}×{height} zone grid exceeds the maximum texture size; not shown.");
                return;
            }

            if (m_ZoneTexture == null || m_ZoneTexture.width != width || m_ZoneTexture.height != height)
            {
                if (m_ZoneTexture != null) Destroy(m_ZoneTexture);
                m_ZoneTexture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                {
                    name = "MinimapZones",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            Zones = new ZoneGrid(msg.info.origin.position.x, msg.info.origin.position.y, msg.info.resolution,
                width, height, msg.data, ZoneCode.DefaultAllowed);
            ZonePalette.Fill(msg.data, m_ZoneLut, m_ZoneTexture.GetPixelData<Color32>(0));
            m_ZoneTexture.Apply(false, false);

            var origin = msg.info.origin.position;
            GridBounds.FromGrid(origin.x, origin.y, msg.info.width, msg.info.height, msg.info.resolution,
                out Vector2 min, out Vector2 max);
            m_ZoneOrigin = min;
            m_ZoneSize = max - min;
            m_ZoneName = $"zones {width}×{height} @ {msg.info.resolution.ToString("0.###", CultureInfo.InvariantCulture)} m";
            m_HasZones = true;
            if (zonesImage != null) zonesImage.texture = m_ZoneTexture;

            // Fit the view to the grid; the same Update lays the overlays out afterwards, so there is no stale frame.
            m_ContentView = MinimapView.Fit(min, max, padding);
            m_FullView = MinimapView.Fit(m_ContentView.min, m_ContentView.Max, 0f, 1f);
            ContentViewChanged();
            m_ViewForce = true;
            // The camera render is no longer shown: keep the panel (and its pointer input) filled with the background.
            if (cityImage != null)
            {
                cityImage.texture = null;
                cityImage.color = backgroundColor;
            }
            m_OverlayLayoutDirty = true;
            m_TextKey = -1;
        }

        // ---------------------------------------------------------------- active view

        bool ReadTruePose(out MinimapMarkerGraphic.Pose2D pose)
        {
            pose = new MinimapMarkerGraphic.Pose2D();
            if (m_Robot == null || m_Robot.Root == null) return false;
            Transform t = m_Robot.Root.transform;
            pose.position = MinimapGeometry.UnityToMap(t.position);
            pose.yaw = MinimapGeometry.UnityDirectionToYaw(t.forward);
            return true;
        }

        /// <summary>The content changed: the zoom starts over and the maximised panel follows the new aspect.</summary>
        void ContentViewChanged()
        {
            m_ZoomView = m_ContentView;
            ApplyAspect();
            if (m_Maximized) ResizeMaximized();
        }

        void ApplyAspect()
        {
            if (aspectFitter != null) aspectFitter.aspectRatio = m_Maximized ? m_ContentView.Aspect : 1f;
        }

        void ResizeMaximized()
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            var root = (RectTransform)canvas.rootCanvas.transform;
            ((RectTransform)transform).sizeDelta =
                MinimapGeometry.MaximizedSize(root.rect.size, maximizedFraction, m_ChromeSize, m_ContentView.Aspect);
        }

        /// <summary>
        /// The shown window: the zoom window (the whole content at first) when maximised, the full view without a robot pose, else a window of
        /// <see cref="followSpan"/> metres centred on the robot. Kept while a goal is being placed.
        /// </summary>
        void UpdateActiveView()
        {
            if (m_FullView.size.x <= 0f || m_FullView.size.y <= 0f) return;
            if (m_Placing && !m_ViewForce) return;
            MinimapView active = m_Maximized ? m_ZoomView : m_FullView;
            if (!m_Maximized)
            {
                float span = Mathf.Min(followSpan, m_FullView.size.x);
                if (span >= m_FullView.size.x)
                    active = m_FullView;
                else if (ReadTruePose(out MinimapMarkerGraphic.Pose2D pose))
                    active = MinimapView.Follow(pose.position, span, 1f, m_ContentView);
                else if (m_HasPose)
                    active = MinimapView.Follow(m_Pose.position, span, 1f, m_ContentView);
            }
            if (!m_ViewForce && active.min == m_View.min && active.size == m_View.size) return;
            m_ViewForce = false;
            if (active.size != m_View.size) m_TextKey = -1; // the caption shows the size; a moving window keeps it
            m_View = active;
            if (markers != null) markers.View = m_View;
            m_MarkersDirty = true;
            m_OverlayLayoutDirty = true;
            if (cityImage != null)
                cityImage.uvRect = !m_HasZones && cityImage.texture != null && m_CityTexture != null
                    ? MinimapView.UvRectIn(m_View, m_RenderView)
                    : new Rect(0f, 0f, 1f, 1f);
        }

        /// <summary>
        /// The image behind the markers, for the full map: the zone texture with its map-frame origin and size, else the
        /// camera render with the view it covers.
        /// </summary>
        public bool TryGetBackdrop(out Texture texture, out Vector2 min, out Vector2 size)
        {
            if (m_HasZones && m_ZoneTexture != null)
            {
                texture = m_ZoneTexture;
                min = m_ZoneOrigin;
                size = m_ZoneSize;
                return true;
            }
            if (m_CityTexture != null)
            {
                texture = m_CityTexture;
                min = m_RenderView.min;
                size = m_RenderView.size;
                return true;
            }
            texture = null;
            min = size = Vector2.zero;
            return false;
        }

        // ---------------------------------------------------------------- markers

        void UpdateMarkers()
        {
            if (markers == null) return;

            bool hasTrue = ReadTruePose(out MinimapMarkerGraphic.Pose2D truePose);
            if (hasTrue != m_LastHasTruePose ||
                (truePose.position - m_LastTruePose.position).sqrMagnitude > 1e-4f ||
                Mathf.Abs(Mathf.DeltaAngle(truePose.yaw * Mathf.Rad2Deg, m_LastTruePose.yaw * Mathf.Rad2Deg)) > 0.5f)
            {
                m_LastHasTruePose = hasTrue;
                m_LastTruePose = truePose;
                m_MarkersDirty = true;
            }

            int cyclists = 0;
            if (m_Spawner != null)
            {
                var agents = m_Spawner.Agents;
                for (int i = 0; i < agents.Count && cyclists < k_MaxCyclists; i++)
                {
                    var agent = agents[i];
                    if (agent == null || !agent.gameObject.activeInHierarchy) continue; // finished route: spawner deactivates it
                    Vector3 v = agent.Velocity;
                    Vector3 heading = v.sqrMagnitude > 1e-6f ? v : agent.transform.forward;
                    m_Cyclists[cyclists++] = new MinimapMarkerGraphic.Cyclist
                    {
                        position = MinimapGeometry.UnityToMap(agent.Position),
                        yaw = MinimapGeometry.UnityDirectionToYaw(heading),
                        radius = CyclistAgent.Radius,
                    };
                }
            }
            if (cyclists > 0 || cyclists != m_CyclistCount) m_MarkersDirty = true; // cyclists keep moving
            m_CyclistCount = cyclists;

            int tramModules = 0;
            TramSpawner trams = TramSpawners.Current;
            if (trams != null)
            {
                var tramAgents = trams.Agents;
                for (int i = 0; i < tramAgents.Count; i++)
                {
                    var tram = tramAgents[i];
                    if (tram == null) continue;
                    for (int m = 0; m < tram.ModuleCount && tramModules < k_MaxTramModules; m++)
                    {
                        m_TramModules[tramModules++] = new MinimapMarkerGraphic.TramModule
                        {
                            position = MinimapGeometry.UnityToMap(tram.ModulePosition(m)),
                            yaw = MinimapGeometry.UnityDirectionToYaw(tram.ModuleRotation(m) * Vector3.forward),
                            length = TramAgent.ModuleLength,
                            width = TramAgent.ModuleWidth,
                        };
                    }
                }
            }
            if (tramModules > 0 || tramModules != m_TramModuleCount) m_MarkersDirty = true; // trams keep moving
            m_TramModuleCount = tramModules;

            if (!m_MarkersDirty) return;
            m_MarkersDirty = false;

            markers.HasTruePose = hasTrue;
            markers.TruePose = truePose;
            markers.HasEstimatedPose = m_HasPose;
            markers.EstimatedPose = m_Pose;
            markers.EstimatedSigma = m_PoseSigma;
            var mission = m_MissionMarkers;
            bool missionSpawn = mission != null && mission.HasVisibleSpawn;
            bool missionGoal = mission != null && mission.HasVisibleGoal;
            markers.HasMissionSpawn = missionSpawn;
            if (missionSpawn)
                markers.MissionSpawn = new MinimapMarkerGraphic.Pose2D { position = mission.SpawnMapPosition, yaw = mission.SpawnMapYaw };
            markers.HasMissionGoal = missionGoal;
            if (missionGoal)
                markers.MissionGoal = new MinimapMarkerGraphic.Pose2D { position = mission.GoalMapPosition, yaw = 0f };
            // The mission's own goal is also published/echoed by the executive: draw only one of them.
            bool duplicate = missionGoal && m_HasGoal && (m_Goal.position - mission.GoalMapPosition).sqrMagnitude < 0.25f;
            markers.HasGoal = m_HasGoal && !duplicate;
            markers.Goal = m_Goal;
            markers.HasPendingGoal = m_Placing;
            if (m_Placing)
                markers.PendingGoal = new MinimapMarkerGraphic.Pose2D
                {
                    position = m_PlaceStart,
                    yaw = PlacingYaw(),
                };
            markers.SetPlan(m_Plan, showPlan ? m_PlanCount : 0);
            markers.SetCyclists(m_Cyclists, m_CyclistCount);
            markers.SetTrams(m_TramModules, m_TramModuleCount);
            markers.SetVerticesDirty();
        }

        // ---------------------------------------------------------------- maximize

        public void ToggleMaximized() => SetMaximized(!m_Maximized);

        /// <summary>
        /// Moves the panel to the top of the root canvas, centred at <see cref="maximizedFraction"/> of the shorter
        /// side, above the dim backdrop (which blocks the HUD and restores on click), or back into its slot. One panel,
        /// so drawing and input stay the same: markers are sized in canvas units and clicks map through mapArea's rect.
        /// </summary>
        public void SetMaximized(bool maximized)
        {
            if (maximized == m_Maximized) return;
            var rect = (RectTransform)transform;
            Canvas canvas = GetComponentInParent<Canvas>();
            if (maximized)
            {
                if (canvas == null) return;
                var root = (RectTransform)canvas.rootCanvas.transform;
                m_SavedPanel = SavedRect.Of(rect);
                m_ChromeSize = mapArea != null && mapArea.parent is RectTransform mapParent
                    ? Vector2.Max(rect.rect.size - mapParent.rect.size, Vector2.zero)
                    : Vector2.zero;
                if (maximizeBackdrop != null)
                {
                    m_SavedBackdrop = SavedRect.Of(maximizeBackdrop);
                    maximizeBackdrop.SetParent(root, false);
                    maximizeBackdrop.anchorMin = Vector2.zero;
                    maximizeBackdrop.anchorMax = Vector2.one;
                    maximizeBackdrop.offsetMin = maximizeBackdrop.offsetMax = Vector2.zero;
                    maximizeBackdrop.SetAsLastSibling();
                    maximizeBackdrop.gameObject.SetActive(true);
                }
                rect.SetParent(root, false);
                rect.SetAsLastSibling();
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = MinimapGeometry.MaximizedSize(root.rect.size, maximizedFraction, m_ChromeSize, m_ContentView.Aspect);
                rect.anchoredPosition = Vector2.zero;
                if (maximizedBackground != null) maximizedBackground.SetActive(true);
                m_Maximized = true;
                m_ZoomView = m_ContentView;
                ApplyAspect();
                RequestSharpTexture(canvas.rootCanvas);
            }
            else
            {
                m_SavedPanel.ApplyTo(rect);
                if (maximizedBackground != null) maximizedBackground.SetActive(false);
                if (maximizeBackdrop != null)
                {
                    maximizeBackdrop.gameObject.SetActive(false);
                    m_SavedBackdrop.ApplyTo(maximizeBackdrop);
                }
                m_Maximized = false;
                m_Panning = false;
                m_ZoomView = m_ContentView;
                ApplyAspect();
            }
            m_ViewForce = true;
            m_OverlayLayoutDirty = true;
            m_MarkersDirty = true;
            m_TextKey = -1;
            UpdateActiveView(); // a button click can come after Update: no frame with the old view
        }

        /// <summary>Renders the city again if the maximised map has more screen pixels than the texture.</summary>
        void RequestSharpTexture(Canvas rootCanvas)
        {
            if (mapArea == null || m_CityTexture == null) return;
            Canvas.ForceUpdateCanvases(); // lay out the maximised map (AspectRatioFitter) before measuring it
            Vector2 pixels = mapArea.rect.size * rootCanvas.scaleFactor;
            // The texture covers the square around the content, the maximised map shows only the content.
            Vector2 shown = m_ContentView.size;
            float coverage = shown.x > 0f && shown.y > 0f
                ? Mathf.Max(pixels.x * m_RenderView.size.x / shown.x, pixels.y * m_RenderView.size.y / shown.y)
                : Mathf.Max(pixels.x, pixels.y);
            int needed = Mathf.Min(4096, Mathf.CeilToInt(coverage));
            int current = Mathf.Max(m_CityTexture.width, m_CityTexture.height);
            if (needed <= current) return;
            m_MinTextureSize = needed;
            RequestCityRender();
            Debug.Log($"[Minimap] Maximised map is {pixels.x:F0}×{pixels.y:F0} px: rendering the city at {needed} px (was {current}).");
        }

        // ---------------------------------------------------------------- goal input

        bool TryScreenToMap(PointerEventData eventData, out Vector2 map)
        {
            map = default;
            if (mapArea == null) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position,
                    eventData.pressEventCamera, out Vector2 local))
                return false;
            bool inside = MinimapGeometry.LocalToNormalized(mapArea.rect, local, out Vector2 normalized);
            map = m_View.NormalizedToMap(normalized);
            return inside;
        }

        static bool IsPanButton(PointerEventData eventData) =>
            eventData.button == PointerEventData.InputButton.Right || eventData.button == PointerEventData.InputButton.Middle;

        /// <summary>Mouse wheel: zoom the maximised map about the cursor (not while a goal is being placed).</summary>
        public void OnScroll(PointerEventData eventData)
        {
            if (!m_Maximized || m_Placing || mapArea == null || m_Panning) return;
            float scroll = Mathf.Clamp(eventData.scrollDelta.y, -maxScrollPerEvent, maxScrollPerEvent);
            if (scroll == 0f || zoomPerScrollUnit <= 1f) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position,
                    eventData.enterEventCamera, out Vector2 local) || // a scroll has no press
                !MinimapGeometry.LocalToNormalized(mapArea.rect, local, out Vector2 anchor))
                return;
            m_ZoomView = m_View.ZoomAbout(anchor, Mathf.Pow(zoomPerScrollUnit, -scroll), minZoomSpan, m_ContentView);
            UpdateActiveView();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (IsPanButton(eventData))
            {
                m_Panning = m_Maximized && !m_Placing && mapArea != null && TryScreenToMap(eventData, out _);
                return;
            }
            if (eventData.button != PointerEventData.InputButton.Left || m_Panning) return;
            if (GoalPublisher.GoalClicksLocked) return; // a flow runs: a goal would pre-empt it
            if (!TryScreenToMap(eventData, out Vector2 map)) return;
            m_Placing = true;
            m_PlaceStart = map;
            m_PlaceScreenStart = eventData.position;
            m_PlaceDrag = null;
            m_MarkersDirty = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (m_Panning)
            {
                if (IsPanButton(eventData)) PanBy(eventData);
                return;
            }
            if (!m_Placing || eventData.button != PointerEventData.InputButton.Left) return;
            if (GoalPublisher.GoalClicksLocked)
            {
                m_Placing = false; // a flow started during the drag: drop the pending goal
                m_MarkersDirty = true;
                return;
            }
            TryScreenToMap(eventData, out Vector2 map); // outside the map still gives a usable direction
            m_PlaceDrag = map;
            m_MarkersDirty = true;
        }

        /// <summary>Moves the zoom window so the map follows the cursor (map +x right, +y up, like the local rect).</summary>
        void PanBy(PointerEventData eventData)
        {
            if (!m_Maximized || mapArea == null || mapArea.rect.width <= 0f || mapArea.rect.height <= 0f) return;
            Camera cam = eventData.pressEventCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position, cam, out Vector2 now) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position - eventData.delta, cam, out Vector2 before))
                return;
            Vector2 metresPerUnit = new Vector2(m_View.size.x / mapArea.rect.width, m_View.size.y / mapArea.rect.height);
            Vector2 delta = Vector2.Scale(before - now, metresPerUnit);
            m_ZoomView = m_View.Pan(delta, m_ContentView);
            UpdateActiveView();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (m_Panning && IsPanButton(eventData)) m_Panning = false;
            if (!m_Placing || eventData.button != PointerEventData.InputButton.Left) return;
            m_Placing = false;
            if (GoalPublisher.GoalClicksLocked)
            {
                // The lock came up during the drag: drop the pending goal, set and publish nothing.
                m_MarkersDirty = true;
                return;
            }
            m_Goal = new MinimapMarkerGraphic.Pose2D { position = m_PlaceStart, yaw = PlacingYaw() };
            m_HasGoal = true;
            m_GoalSource = GoalPublisher.MinimapSource;
            m_MarkersDirty = true;
            PublishGoal(m_Goal);
            if (m_Maximized && restoreAfterGoal) SetMaximized(false);
        }

        float PlacingYaw()
        {
            // The drag threshold is in canvas units; convert it into metres for the shared heading rule.
            float metresPerUnit = mapArea != null && mapArea.rect.width > 0f ? m_View.size.x / mapArea.rect.width : 0f;
            Vector2? robot = m_LastHasTruePose ? m_LastTruePose.position : m_HasPose ? m_Pose.position : (Vector2?)null;
            return MinimapGeometry.GoalYaw(m_PlaceStart, m_PlaceDrag, robot, minDragForHeading * metresPerUnit);
        }

        void PublishGoal(MinimapMarkerGraphic.Pose2D goal)
        {
            GoalPublisher.Instance.Publish(goal.position.x, goal.position.y, goal.yaw, GoalPublisher.MinimapSource);
            m_TextKey = -1;
        }

        /// <summary>Shows goals that other sources (for example the mission controller) published.</summary>
        void OnGoalPublished(double mapX, double mapY, double mapYaw, string source, bool published)
        {
            if (source == GoalPublisher.MinimapSource) return; // our own click already set the marker
            m_Goal = new MinimapMarkerGraphic.Pose2D
            {
                position = new Vector2((float)mapX, (float)mapY),
                yaw = (float)mapYaw,
            };
            m_HasGoal = true;
            m_GoalSource = source;
            m_MarkersDirty = true;
            m_TextKey = -1;
        }

        // ---------------------------------------------------------------- texts

        void UpdateTexts()
        {
            int key = (showCostmap ? 1 : 0) + (showPlan ? 2 : 0) + (m_HasGoal ? 4 : 0) + (m_HasPose ? 8 : 0) +
                      (m_Maximized ? 16 : 0) + (GoalPublisher.GoalClicksLocked ? 32 : 0);
            if (m_TextKey == key && Time.frameCount % 30 != 0) return;
            m_TextKey = key;

            string goalHint = GoalPublisher.GoalClicksLocked
                ? "goal clicks disabled while a flow runs"
                : "click = goal, drag = heading";
            HudPanelUtil.SetText(title, m_Maximized
                ? $"Minimap · {goalHint} · wheel = zoom, right-drag = pan · {maximizeKey} or click outside = restore"
                : $"Minimap · {goalHint} · {maximizeKey} = maximize");
            if (maximizeButton != null)
            {
                var label = maximizeButton.GetComponentInChildren<Text>();
                HudPanelUtil.SetText(label, m_Maximized ? $"Restore ({maximizeKey})" : $"Maximize ({maximizeKey})");
            }
            string view = string.Format(CultureInfo.InvariantCulture, "{0:F0}×{1:F0} m", m_View.size.x, m_View.size.y);
            string goal = m_HasGoal
                ? string.Format(CultureInfo.InvariantCulture, "goal ({0:F1}, {1:F1}) from {2}", m_Goal.position.x,
                    m_Goal.position.y, m_GoalSource)
                : "no goal";
            HudPanelUtil.SetText(caption, $"{view} · {goal}{(RosBridgeStatus.IsConnected ? "" : " · ROS offline (log only)")}");

            string pose = m_HasPose
                ? (m_LastHasTruePose
                    ? string.Format(CultureInfo.InvariantCulture, "pose error {0:F2} m",
                        (m_Pose.position - m_LastTruePose.position).magnitude)
                    : "pose ok")
                : $"no {poseTopic}";
            string overlay;
            if (!showCostmap) overlay = "costmap off (M)";
            else if (m_HasCostmap) overlay = m_OverlayName;
            else if (m_HasStaticMap) overlay = $"no {costmapTopic}, showing {m_OverlayName}";
            else overlay = $"waiting for {costmapTopic}";
            if (m_HasZones) overlay = $"{m_ZoneName} · {overlay}";
            string plan = !showPlan ? "plan off" : m_PlanCount > 1 ? $"plan {m_PlanCount} pts" : $"no {planTopic}";
            HudPanelUtil.SetText(statusText, $"{pose} · {plan} · {overlay}");

            HudPanelUtil.HighlightButton(costmapButton, showCostmap);
            HudPanelUtil.HighlightButton(planButton, showPlan);
            HudPanelUtil.HighlightButton(maximizeButton, m_Maximized);
        }
    }
}
