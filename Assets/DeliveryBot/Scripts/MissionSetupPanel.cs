using System.Collections.Generic;
using System.Globalization;
using DeliveryBot.Locations;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// Behaviour of the mission setup overlay: the brick flow editor (delivery_bot_core#22, sim side). A flow starts
    /// with the Start brick, set by clicking the map (the overlay opens in "pick start" mode), followed by bricks that
    /// are added from the <c>+</c> palette of the <see cref="FlowBrickStrip"/>: Go to (map), Go to (location), Wait
    /// and Return to start. Selecting the Start card or a Go to (map) brick puts the map into pick mode for it (click =
    /// target, drag = heading, snapped to an allowed zone). The failure policy, scenario and seed are set here, Start
    /// hands a copy of the flow to <see cref="MissionController.StartFlow"/>. The rules (validation, ids) live in
    /// <see cref="MissionFlow"/>, scenario and seed handling in <see cref="MissionSetupModel"/>; the panel talks
    /// only to the controller. The overlay shows at Play start and whenever the controller returns to Setup, unless the
    /// user chose Free drive. <c>O</c> brings it back while in Setup. It does not handle Finished: the result panel
    /// owns that state and its <c>O</c> key. While it is visible it holds the <see cref="HudInput"/> gate so the
    /// keyboard doesn't drive the robot.
    /// <para>
    /// <see cref="overlayRoot"/> is the object that is shown/hidden (backdrop and window). It must be a child of the
    /// object carrying this component (or a different object), because a deactivated object can't run Update to be
    /// reopened. If it is not assigned, the direct children of this object are toggled instead.
    /// </para>
    /// </summary>
    public class MissionSetupPanel : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IScrollHandler
    {
        const float k_RefreshInterval = 0.25f;
        const uint k_FallbackSeed = 42;
        const float k_SnapDistance = 5f;      // m, how far a pick may move to reach an allowed zone
        const float k_FootprintRadius = 0.45f; // m, the robot's footprint for the zone check
        const float k_MinDragUnits = 8f;       // canvas units, shorter drags keep the default heading
        const float k_DefaultWaitSeconds = 5f;
        const int k_StartCard = -1;

        [Header("Overlay")]
        [SerializeField] public GameObject overlayRoot;
        [SerializeField] public Key openKey = Key.O;

        [Header("Controls")]
        [SerializeField] public Dropdown scenarioDropdown;
        [SerializeField] public InputField seedInput;
        [SerializeField] public Button startButton;
        [SerializeField] public Button freeDriveButton;
        [Tooltip("Switches the simulated trams on and off; its label shows the state.")]
        [SerializeField] public Button tramsToggleButton;
        [Tooltip("Tram interval (60, 120, 300 s); disabled while trams are off.")]
        [SerializeField] public Dropdown tramIntervalDropdown;

        [Header("Flow")]
        [SerializeField] public FlowBrickStrip strip;
        [Tooltip("Small palette with the four brick types; shown by the + button of the strip.")]
        [SerializeField] public GameObject paletteRoot;
        [SerializeField] public Button addGoToMapButton;
        [SerializeField] public Button addGoToLocationButton;
        [SerializeField] public Button addWaitButton;
        [SerializeField] public Button addReturnButton;
        [Tooltip("Row with the location dropdown, shown while a Go to (location) brick is selected.")]
        [SerializeField] public GameObject locationRow;
        [SerializeField] public Dropdown locationDropdown;
        [Tooltip("Row with the seconds field, shown while a Wait brick is selected.")]
        [SerializeField] public GameObject waitRow;
        [SerializeField] public InputField waitInput;
        [SerializeField] public Dropdown policyDropdown;
        [Tooltip("Row with the retry count, shown while the policy is Retry.")]
        [SerializeField] public GameObject retriesRow;
        [SerializeField] public InputField retriesInput;

        [Header("Map (set by the prefab builder)")]
        [Tooltip("Masked area that shows the minimap's full view.")]
        [SerializeField] public RectTransform mapArea;
        [Tooltip("The backdrop (zones or city render); also the click target.")]
        [SerializeField] public RawImage mapImage;
        [SerializeField] public MinimapMarkerGraphic mapMarkers;

        [Header("Expanded map (set by the prefab builder)")]
        [Tooltip("Full-canvas dim backdrop behind the expanded map, hidden otherwise; a click on it collapses the map.")]
        [SerializeField] public Button expandBackdrop;
        [Tooltip("Button over the expanded map that collapses it.")]
        [SerializeField] public Button expandCloseButton;
        [Tooltip("Button over the small map that expands it around the map centre.")]
        [SerializeField] public Button expandButton;
        [Tooltip("Hint 'click the map to enlarge', shown while the map is small.")]
        [SerializeField] public GameObject expandHint;
        [Tooltip("Side of the expanded map as a fraction of the shorter side of the root canvas.")]
        [SerializeField, Range(0.3f, 1f)] public float expandedFraction = 0.9f;
        [Tooltip("Shorter side of the view (m) when the map opens.")]
        [SerializeField] public float expandedSpan = 120f;
        [Tooltip("Smallest view (m) the wheel zooms to.")]
        [SerializeField] public float minZoomSpan = 10f;
        [Tooltip("Zoom factor per wheel unit.")]
        [SerializeField] public float zoomPerScrollUnit = 1.15f;
        [SerializeField] public float maxScrollPerEvent = 3f;
        [Tooltip("Collapse the expanded map after a pick.")]
        [SerializeField] public bool collapseAfterPick = true;

        [Header("Texts")]
        [SerializeField] public Text modeText;
        [SerializeField] public Text rosText;
        [SerializeField] public Text hintText;
        [SerializeField] public Text errorText;

        static readonly Color k_ErrorColor = new Color(1f, 0.3f, 0.3f, 1f);
        static readonly Color k_NoteColor = new Color(0.85f, 0.9f, 1f, 1f);

        enum PickResult { Exact, Snapped, Unchecked, Refused }

        readonly MissionSetupModel m_Model = new MissionSetupModel();
        readonly MissionFlow m_Flow = new MissionFlow();
        readonly List<string> m_Names = new List<string>();
        readonly List<string> m_GoalIds = new List<string>();
        readonly List<Vector2> m_Targets = new List<Vector2>();
        readonly List<int> m_TargetNumbers = new List<int>(); // brick number of each target
        FlowLocationResolver m_Resolver;
        int m_Selected = k_StartCard;
        MissionController m_Controller;
        MissionController m_SubscribedTo;
        StripSubscription m_StripSub;
        bool m_Visible;
        bool m_FreeDrive;
        bool m_AwaitingStart;
        bool m_Filled;
        bool m_WarnedMissing;
        bool m_PreviewPending;
        bool m_PreviewRetried;
        float m_NextRefresh;
        string m_NotifiedSpawn;
        string m_NotifiedGoal;
        bool m_NotifiedVisible;
        bool m_NotifiedFreeDrive;

        // Map picking
        MinimapPanel m_Minimap;
        MissionFlowOverlay m_Overlay;
        bool m_Picking;
        Vector2 m_PickStart;       // map, raw
        Vector2? m_PickDrag;       // map
        MinimapView m_MapView;
        bool m_HasMapView;
        Texture m_MapTexture;
        Vector2 m_MapBackdropMin, m_MapBackdropSize, m_MapAreaSize;
        Color m_MapIdleColor = Color.white;
        bool m_MarkersDirty = true;
        float m_SnapDistance; // m, of the last ResolvePick

        // Expanded map
        bool m_Expanded;
        bool m_Panning;
        MinimapView m_FullView;      // the whole map (bounds of the zoom)
        MinimapView m_ExpandedView;  // the zoom window while expanded
        SavedMapRect m_SavedMap;

        struct SavedMapRect
        {
            public int siblingIndex;
            public Vector2 anchorMin, anchorMax, pivot, offsetMin, offsetMax;
        }

        // Remembers which strip the handlers are on, so a rebuilt reference is never subscribed twice.
        struct StripSubscription
        {
            public FlowBrickStrip Strip;
        }

        /// <summary>
        /// Raised when the start, the last target, the overlay visibility or the free-drive flag changed. It can fire
        /// from inside <see cref="MissionController.StateChanged"/>, so handlers must only flag or read, never call
        /// the controller.
        /// </summary>
        public event System.Action SelectionChanged;

        /// <summary>The overlay is currently open.</summary>
        public bool IsOpen => m_Visible;
        /// <summary>The user chose free drive (the overlay stays closed in Setup).</summary>
        public bool IsFreeDrive => m_FreeDrive;
        /// <summary>The flow being edited (the controller gets a copy on Start).</summary>
        public MissionFlow Flow => m_Flow;
        public bool HasSelectedSpawn => m_Flow.HasStart;
        public bool HasSelectedGoal => LastGoToId().Length > 0;

        /// <summary>The flow's start as a scene location, if it is a named one (a map pick is built by SimLocations.TryResolve from the map: id).</summary>
        public bool TryGetSelectedSpawn(out SimLocation location)
        {
            return TryGetLocation(m_Flow.HasStart, m_Flow.StartId, LocationKind.Spawn, out location);
        }

        /// <summary>The flow's last Go to target as a scene location, if it is a named one or a map: id.</summary>
        public bool TryGetSelectedGoal(out SimLocation location)
        {
            string id = LastGoToId();
            return TryGetLocation(id.Length > 0, id, LocationKind.Goal, out location);
        }

        static bool TryGetLocation(bool has, string id, LocationKind kind, out SimLocation location)
        {
            location = default;
            var locations = SimLocations.Current;
            return has && locations != null && locations.TryResolve(id, kind, out location);
        }

        string LastGoToId()
        {
            for (int i = m_Flow.Count - 1; i >= 0; i--)
            {
                if (m_Flow.Bricks[i].IsGoTo && m_Flow.Bricks[i].TargetId.Length > 0)
                    return m_Flow.Bricks[i].TargetId;
            }
            return string.Empty;
        }

        void NotifyIfChanged()
        {
            string spawn = m_Flow.HasStart ? m_Flow.StartId : null;
            string goal = LastGoToId();
            if (goal.Length == 0) goal = null;
            if (spawn == m_NotifiedSpawn && goal == m_NotifiedGoal && m_Visible == m_NotifiedVisible
                && m_FreeDrive == m_NotifiedFreeDrive)
                return;
            m_NotifiedSpawn = spawn;
            m_NotifiedGoal = goal;
            m_NotifiedVisible = m_Visible;
            m_NotifiedFreeDrive = m_FreeDrive;
            SelectionChanged?.Invoke();
        }

        void Awake()
        {
            m_Resolver = ResolveLocation;
        }

        void OnEnable()
        {
            HudPanelUtil.EnsureEventSystem();
            WireControls(true);
            TryBindController();
            if (m_Filled) ApplyVisibilityFromState();
        }

        void Start()
        {
            WarnAboutMissingReferences();
            if (mapImage != null) m_MapIdleColor = mapImage.color;
            TryBindController();
            if (strip != null)
            {
                strip.TargetLabeler = TargetLabel;
                strip.Bind(m_Flow);
                strip.Select(m_Selected);
            }
            FillLists();
            if (seedInput != null) seedInput.SetTextWithoutNotify(m_Model.SeedText);
            SyncEditors();
            SetVisible(InSetup());
            Refresh();
        }

        void OnDisable()
        {
            WireControls(false);
            Unsubscribe();
            HudInput.Unblock(this);
            SetExpanded(false, default);
            m_Visible = false;
            NotifyIfChanged();
        }

        void OnDestroy()
        {
            WireControls(false);
            Unsubscribe();
            HudInput.Unblock(this);
        }

        bool TextFieldFocused()
        {
            return (seedInput != null && seedInput.isFocused) || (waitInput != null && waitInput.isFocused)
                || (retriesInput != null && retriesInput.isFocused);
        }

        void Update()
        {
            if (m_Controller == null)
            {
                if (Time.unscaledTime < m_NextRefresh) return;
                m_NextRefresh = Time.unscaledTime + k_RefreshInterval;
                TryBindController();
                if (m_Controller == null) return;
                ApplyVisibilityFromState();
            }

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard[openKey].wasPressedThisFrame
                && InSetup() && !m_Controller.IsStarting && !TextFieldFocused())
            {
                if (m_Visible) EnterFreeDrive();
                else { m_FreeDrive = false; SetVisible(true); }
            }

            // Esc is outside the HudInput gate (it aborts a running mission); here it only closes the expanded map.
            if (m_Expanded && keyboard != null && keyboard[Key.Escape].wasPressedThisFrame) SetExpanded(false, default);

            if (Time.unscaledTime < m_NextRefresh) return;
            m_NextRefresh = Time.unscaledTime + k_RefreshInterval;
            DetectFailedStart();
            TryPreview();
            if (m_Visible)
            {
                UpdateMap();
                Refresh();
            }
        }

        // ---- controller ----

        void TryBindController()
        {
            if (m_Controller == null)
                m_Controller = FindFirstObjectByType<MissionController>();
            if (!isActiveAndEnabled || m_SubscribedTo == m_Controller) return;
            if (m_SubscribedTo != null) m_SubscribedTo.StateChanged -= OnStateChanged;
            m_SubscribedTo = null;
            if (m_Controller != null)
            {
                m_Controller.StateChanged += OnStateChanged;
                m_SubscribedTo = m_Controller;
                m_Controller.SetFreeDriveTrams(m_Model.Trams);
            }
        }

        void Unsubscribe()
        {
            if (m_SubscribedTo != null) m_SubscribedTo.StateChanged -= OnStateChanged;
            m_SubscribedTo = null;
        }

        void OnStateChanged(MissionState state)
        {
            if (state == MissionState.Setup)
            {
                if (!m_FreeDrive) SetVisible(true);
                return;
            }
            m_AwaitingStart = false;
            // Finished belongs to MissionResultPanel; the overlay stays hidden there.
            m_FreeDrive = false;
            ShowError(string.Empty);
            SetVisible(false);
        }

        bool InSetup()
        {
            return m_Controller != null && m_Controller.State == MissionState.Setup;
        }

        void ApplyVisibilityFromState()
        {
            SetVisible(InSetup() && !m_FreeDrive);
        }

        void DetectFailedStart()
        {
            if (!m_AwaitingStart || m_Controller == null) return;
            if (m_Controller.State != MissionState.Setup)
            {
                m_AwaitingStart = false;
                return;
            }
            if (m_Controller.IsStarting) return;
            string error = m_Controller.LastError;
            if (!string.IsNullOrEmpty(error))
            {
                m_AwaitingStart = false;
                SetVisible(true);
                ShowError(error);
            }
        }

        // ---- locations and lists ----

        // Named locations of the scene (any kind); map ids are parsed by MissionFlow itself.
        bool ResolveLocation(string id, out Vector2 position, out float yawDeg)
        {
            position = default;
            yawDeg = 0f;
            var locations = SimLocations.Current;
            if (locations == null || string.IsNullOrEmpty(id) || !locations.TryGet(id, out SimLocation location)) return false;
            position = new Vector2((float)location.mapX, (float)location.mapY);
            yawDeg = (float)(location.mapYaw * Mathf.Rad2Deg);
            return true;
        }

        /// <summary>Display text of a target id: map ids as coordinates, named ids by display name (shared with the HUD strip).</summary>
        public static string TargetLabel(string id)
        {
            if (MapLocationId.IsMapId(id) && MapLocationId.TryParse(id, out Vector2 position, out _))
                return string.Format(CultureInfo.InvariantCulture, "({0:0.#}, {1:0.#})", position.x, position.y);
            var locations = SimLocations.Current;
            return locations != null && locations.TryGet(id, out SimLocation location) ? location.displayName : id;
        }

        void FillLists()
        {
            var locations = SimLocations.Current;
            var scenarios = new List<string> { MissionSetupModel.NoScenario };
            foreach (string name in SimScenario.AvailableNames())
            {
                if (name != MissionSetupModel.NoScenario) scenarios.Add(name);
            }
            var cities = new List<string>(scenarios.Count);
            foreach (string name in scenarios)
                cities.Add(name == MissionSetupModel.NoScenario ? null : SimScenario.Load(name)?.city);
            var loader = SimMapLoader.Current != null ? SimMapLoader.Current : FindFirstObjectByType<SimMapLoader>();
            m_Model.SetScenarios(MissionSetupModel.FilterScenarios(scenarios, cities, loader != null ? loader.MapName : null));

            if (m_Controller != null) m_Flow.GoalTolerance = m_Controller.GoalTolerance;

            m_GoalIds.Clear();
            m_Names.Clear();
            if (locations != null)
            {
                for (int i = 0; i < locations.Goals.Count; i++)
                {
                    m_GoalIds.Add(locations.Goals[i].id);
                    m_Names.Add(locations.Goals[i].displayName);
                }
            }
            if (locationDropdown != null)
            {
                locationDropdown.ClearOptions();
                locationDropdown.AddOptions(m_Names);
                locationDropdown.RefreshShownValue();
            }
            if (scenarioDropdown != null)
            {
                scenarioDropdown.ClearOptions();
                scenarioDropdown.AddOptions(new List<string>(m_Model.Scenarios));
                scenarioDropdown.SetValueWithoutNotify(Mathf.Max(0, m_Model.ScenarioIndex));
                scenarioDropdown.RefreshShownValue();
            }
            if (tramIntervalDropdown != null)
            {
                var labels = new List<string>();
                foreach (int seconds in m_Model.TramIntervals) labels.Add(TramSettings.HeadwayLabel(seconds));
                tramIntervalDropdown.ClearOptions();
                tramIntervalDropdown.AddOptions(labels);
            }
            SyncTrams();
            if (policyDropdown != null && policyDropdown.options.Count != 3)
            {
                policyDropdown.ClearOptions();
                policyDropdown.AddOptions(new List<string> { "Abort", "Skip", "Retry" });
            }
            if (policyDropdown != null)
            {
                policyDropdown.SetValueWithoutNotify((int)m_Flow.Policy);
                policyDropdown.RefreshShownValue();
            }
            if (retriesInput != null)
                retriesInput.SetTextWithoutNotify(m_Flow.Retries.ToString(CultureInfo.InvariantCulture));
            m_Filled = true;
        }

        // ---- visibility ----

        void SetVisible(bool visible)
        {
            bool wasVisible = m_Visible;
            if (visible)
            {
                if (!m_Visible && m_Filled) FillLists();
                if (seedInput != null) seedInput.SetTextWithoutNotify(m_Model.SeedText);
                if (!m_Flow.HasStart) SelectCard(k_StartCard);
                SyncEditors();
            }
            m_Visible = visible;
            if (!visible)
            {
                m_Picking = false;
                SetExpanded(false, default);
                if (paletteRoot != null) paletteRoot.SetActive(false);
            }
            m_MarkersDirty = true;
            if (overlayRoot != null)
            {
                if (overlayRoot != gameObject) overlayRoot.SetActive(visible);
            }
            else
            {
                for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(visible);
            }

            if (visible)
            {
                HudInput.Block(this);
                m_NextRefresh = 0f;
                if (!wasVisible)
                {
                    ShowError(string.Empty);
                    m_PreviewPending = true;
                    m_PreviewRetried = false;
                    TryPreview();
                }
                Refresh();
            }
            else
            {
                HudInput.Unblock(this);
                m_PreviewPending = false;
            }
            NotifyIfChanged();
        }

        // Puts the robot at the flow's start, so it stands where the mission would start. If the sim isn't ready
        // yet (no robot at the very first frame), it retries once on the next refresh tick instead of spamming warnings.
        void TryPreview()
        {
            if (!m_PreviewPending) return;
            if (m_Controller == null || m_Controller.State != MissionState.Setup || m_Controller.IsStarting
                || !m_Flow.HasStart)
            {
                m_PreviewPending = false;
                return;
            }
            if (m_Controller.PreviewSpawn(m_Flow.StartId, m_Model.SeedValid ? m_Model.Seed : k_FallbackSeed))
            {
                m_PreviewPending = false;
                return;
            }
            if (m_PreviewRetried) m_PreviewPending = false;
            m_PreviewRetried = true;
        }

        // ---- UI events ----

        void WireControls(bool on)
        {
            if (scenarioDropdown != null)
            {
                scenarioDropdown.onValueChanged.RemoveListener(OnScenarioChanged);
                if (on) scenarioDropdown.onValueChanged.AddListener(OnScenarioChanged);
            }
            if (seedInput != null)
            {
                seedInput.onValueChanged.RemoveListener(OnSeedChanged);
                if (on) seedInput.onValueChanged.AddListener(OnSeedChanged);
            }
            if (tramsToggleButton != null)
            {
                tramsToggleButton.onClick.RemoveListener(OnTramsToggled);
                if (on) tramsToggleButton.onClick.AddListener(OnTramsToggled);
            }
            if (tramIntervalDropdown != null)
            {
                tramIntervalDropdown.onValueChanged.RemoveListener(OnTramIntervalChanged);
                if (on) tramIntervalDropdown.onValueChanged.AddListener(OnTramIntervalChanged);
            }
            if (startButton != null)
            {
                startButton.onClick.RemoveListener(OnStartClicked);
                if (on) startButton.onClick.AddListener(OnStartClicked);
            }
            if (freeDriveButton != null)
            {
                freeDriveButton.onClick.RemoveListener(OnFreeDriveClicked);
                if (on) freeDriveButton.onClick.AddListener(OnFreeDriveClicked);
            }
            if (locationDropdown != null)
            {
                locationDropdown.onValueChanged.RemoveListener(OnLocationChanged);
                if (on) locationDropdown.onValueChanged.AddListener(OnLocationChanged);
            }
            if (waitInput != null)
            {
                waitInput.onValueChanged.RemoveListener(OnWaitChanged);
                if (on) waitInput.onValueChanged.AddListener(OnWaitChanged);
            }
            if (policyDropdown != null)
            {
                policyDropdown.onValueChanged.RemoveListener(OnPolicyChanged);
                if (on) policyDropdown.onValueChanged.AddListener(OnPolicyChanged);
            }
            if (retriesInput != null)
            {
                retriesInput.onValueChanged.RemoveListener(OnRetriesChanged);
                if (on) retriesInput.onValueChanged.AddListener(OnRetriesChanged);
            }
            WirePalette(expandBackdrop, OnCollapseClicked, on);
            WirePalette(expandCloseButton, OnCollapseClicked, on);
            WirePalette(expandButton, OnExpandClicked, on);
            WirePalette(addGoToMapButton, OnAddGoToMap, on);
            WirePalette(addGoToLocationButton, OnAddGoToLocation, on);
            WirePalette(addWaitButton, OnAddWait, on);
            WirePalette(addReturnButton, OnAddReturn, on);
            WireStrip(on);
        }

        void OnCollapseClicked() { SetExpanded(false, default); }

        void OnExpandClicked()
        {
            if (m_HasMapView) SetExpanded(true, m_FullView.min + 0.5f * m_FullView.size);
        }

        static void WirePalette(Button button, UnityEngine.Events.UnityAction action, bool on)
        {
            if (button == null) return;
            button.onClick.RemoveListener(action);
            if (on) button.onClick.AddListener(action);
        }

        void WireStrip(bool on)
        {
            if (m_StripSub.Strip != null)
            {
                m_StripSub.Strip.BrickSelected -= OnBrickSelected;
                m_StripSub.Strip.RemoveRequested -= OnRemoveRequested;
                m_StripSub.Strip.MoveRequested -= OnMoveRequested;
                m_StripSub.Strip.AddRequested -= OnAddRequested;
                m_StripSub.Strip = null;
            }
            if (!on || strip == null) return;
            strip.BrickSelected += OnBrickSelected;
            strip.RemoveRequested += OnRemoveRequested;
            strip.MoveRequested += OnMoveRequested;
            strip.AddRequested += OnAddRequested;
            m_StripSub.Strip = strip;
        }

        void OnScenarioChanged(int index)
        {
            m_Model.SelectScenario(index);
            Refresh();
        }

        void OnSeedChanged(string text)
        {
            m_Model.SeedText = text;
            Refresh();
        }

        void OnTramsToggled()
        {
            m_Model.TramsEnabled = !m_Model.TramsEnabled;
            SyncTrams();
            Refresh();
        }

        void OnTramIntervalChanged(int index)
        {
            m_Model.SelectTramInterval(index);
            SyncTrams();
            Refresh();
        }

        // Shows the model's trams choice in the controls and hands it to the controller for free drive.
        void SyncTrams()
        {
            if (tramsToggleButton != null)
            {
                var label = tramsToggleButton.GetComponentInChildren<Text>();
                HudPanelUtil.SetText(label, m_Model.TramsEnabled ? "Trams: on" : "Trams: off");
                HudPanelUtil.HighlightButton(tramsToggleButton, m_Model.TramsEnabled);
            }
            if (tramIntervalDropdown != null)
            {
                tramIntervalDropdown.SetValueWithoutNotify(m_Model.TramIntervalIndex);
                tramIntervalDropdown.RefreshShownValue();
                tramIntervalDropdown.interactable = m_Model.TramsEnabled;
            }
            if (m_Controller != null) m_Controller.SetFreeDriveTrams(m_Model.Trams);
        }

        // Trams are on but the city has no tram network: a note under the hint line, it never blocks Start.
        string TramsNote()
        {
            if (!m_Model.TramsEnabled) return string.Empty;
            var network = FindFirstObjectByType<TramNetworkAsset>();
            return network != null && network.Routes.Count > 0
                ? string.Empty
                : "This map has no tram network: trams will not run.";
        }

        void OnStartClicked()
        {
            if (m_Controller == null || !CanStartNow()) return;
            ShowError(string.Empty);
            if (!InSetup())
            {
                ShowError("The mission could not be started.");
                return;
            }
            if (m_Controller.StartFlow(m_Flow, m_Model.Scenario, m_Model.Seed, m_Model.Trams))
            {
                m_AwaitingStart = true;
                SetVisible(false);
            }
            else
            {
                string error = m_Controller.LastError;
                ShowError(string.IsNullOrEmpty(error) ? "The mission could not be started." : error);
            }
        }

        void OnFreeDriveClicked() => EnterFreeDrive();

        // Closes the overlay for free drive; the chosen trams start with it (clearing earlier ones).
        void EnterFreeDrive()
        {
            if (m_Controller != null)
            {
                m_Controller.SetFreeDriveTrams(m_Model.Trams);
                m_Controller.StartFreeDrive();
            }
            m_FreeDrive = true;
            SetVisible(false);
        }

        // ---- flow editing ----

        BrickKindOrNone SelectedKind()
        {
            if (m_Selected < 0 || m_Selected >= m_Flow.Count) return BrickKindOrNone.None;
            return (BrickKindOrNone)((int)m_Flow.Bricks[m_Selected].Kind + 1);
        }

        enum BrickKindOrNone { None = 0, GoToMap, GoToLocation, Wait, ReturnToStart }

        void SelectCard(int brick)
        {
            m_Selected = brick;
            if (strip != null) strip.Select(brick);
        }

        // Call after every change of the flow, the selection or an editor field.
        void FlowEdited()
        {
            if (strip != null) strip.Refresh();
            m_MarkersDirty = true;
            SyncEditors();
            Refresh();
            NotifyIfChanged();
        }

        void OnBrickSelected(int brick)
        {
            m_Selected = brick;
            m_Picking = false;
            ShowError(string.Empty);
            FlowEdited();
        }

        void OnRemoveRequested(int index)
        {
            if (!m_Flow.RemoveAt(index)) return;
            int selected = m_Selected;
            if (selected == index) selected = Mathf.Min(index, m_Flow.Count - 1);
            else if (selected > index) selected--;
            SelectCard(selected);
            m_Picking = false;
            FlowEdited();
        }

        void OnMoveRequested(int index, int direction)
        {
            bool moved = direction < 0 ? m_Flow.MoveUp(index) : m_Flow.MoveDown(index);
            if (!moved) return;
            int target = index + (direction < 0 ? -1 : 1);
            int selected = m_Selected;
            if (selected == index) selected = target;
            else if (selected == target) selected = index;
            SelectCard(selected);
            FlowEdited();
        }

        void OnAddRequested()
        {
            if (paletteRoot != null) paletteRoot.SetActive(!paletteRoot.activeSelf);
        }

        void OnAddGoToMap() { AddBrick(FlowBrick.GoToMap(string.Empty)); }

        void OnAddGoToLocation()
        {
            AddBrick(FlowBrick.GoToLocation(m_GoalIds.Count > 0 ? m_GoalIds[0] : string.Empty));
        }

        void OnAddWait() { AddBrick(FlowBrick.Wait(k_DefaultWaitSeconds)); }

        void OnAddReturn() { AddBrick(FlowBrick.ReturnToStart()); }

        void AddBrick(FlowBrick brick)
        {
            if (paletteRoot != null) paletteRoot.SetActive(false);
            if (!m_Flow.Append(brick))
            {
                ShowError("A flow holds at most " + MissionFlow.MaxBricks.ToString(CultureInfo.InvariantCulture) + " bricks.");
                return;
            }
            ShowError(string.Empty);
            m_Picking = false;
            SelectCard(m_Flow.Count - 1);
            FlowEdited();
        }

        void OnLocationChanged(int index)
        {
            if (SelectedKind() != BrickKindOrNone.GoToLocation || index < 0 || index >= m_GoalIds.Count) return;
            m_Flow.SetTarget(m_Selected, m_GoalIds[index]);
            FlowEdited();
        }

        void OnWaitChanged(string text)
        {
            if (SelectedKind() != BrickKindOrNone.Wait) return;
            float seconds = 0f;
            if (!string.IsNullOrEmpty(text))
                float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds);
            m_Flow.SetWaitSeconds(m_Selected, seconds);
            FlowEdited();
        }

        void OnPolicyChanged(int index)
        {
            m_Flow.Policy = (FlowFailurePolicy)Mathf.Clamp(index, 0, 2);
            if (retriesInput != null && m_Flow.Policy == FlowFailurePolicy.Retry)
                retriesInput.SetTextWithoutNotify(m_Flow.Retries.ToString(CultureInfo.InvariantCulture));
            FlowEdited();
        }

        void OnRetriesChanged(string text)
        {
            // An unreadable value becomes 0 so that validation names the allowed range.
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int retries)) retries = 0;
            m_Flow.Retries = retries;
            FlowEdited();
        }

        // Shows the editor rows of the selected brick and the pick-mode text.
        void SyncEditors()
        {
            BrickKindOrNone kind = SelectedKind();
            if (locationRow != null) locationRow.SetActive(kind == BrickKindOrNone.GoToLocation);
            if (waitRow != null) waitRow.SetActive(kind == BrickKindOrNone.Wait);
            if (retriesRow != null) retriesRow.SetActive(m_Flow.Policy == FlowFailurePolicy.Retry);
            if (kind == BrickKindOrNone.GoToLocation && locationDropdown != null)
            {
                string target = m_Flow.Bricks[m_Selected].TargetId;
                int index = m_GoalIds.IndexOf(target);
                bool missing = index < 0 && target.Length > 0;
                int wanted = m_Names.Count + (missing ? 1 : 0);
                if (locationDropdown.options.Count != wanted)
                {
                    // An id that is not in the list (another map) stays visible as a "(missing)" entry.
                    var options = new List<string>(m_Names);
                    if (missing) options.Add("(missing) " + target);
                    locationDropdown.ClearOptions();
                    locationDropdown.AddOptions(options);
                }
                locationDropdown.SetValueWithoutNotify(missing ? m_Names.Count : Mathf.Max(0, index));
                locationDropdown.RefreshShownValue();
            }
            else if (kind == BrickKindOrNone.Wait && waitInput != null && !waitInput.isFocused)
            {
                waitInput.SetTextWithoutNotify(m_Flow.Bricks[m_Selected].Seconds.ToString("0.###", CultureInfo.InvariantCulture));
            }
            HudPanelUtil.SetText(modeText, ModeText(kind));
        }

        string ModeText(BrickKindOrNone kind)
        {
            switch (kind)
            {
                case BrickKindOrNone.GoToMap: return "Click the map to set the target (drag to set the heading).";
                case BrickKindOrNone.GoToLocation: return "Choose the named location.";
                case BrickKindOrNone.Wait: return "Set how long the robot waits (seconds).";
                case BrickKindOrNone.ReturnToStart: return "Drives back to the start pose.";
                default:
                    return m_Selected == k_StartCard
                        ? "Click the map to set the start (drag to set the heading)."
                        : "Add bricks with +, then select the Start card or a Go to (map) brick to pick on the map.";
            }
        }

        // ---- display ----

        bool CanPick()
        {
            return m_Selected == k_StartCard || SelectedKind() == BrickKindOrNone.GoToMap;
        }

        // The reason Start is disabled, empty when it is allowed. The seed error comes first.
        string Problem()
        {
            string seedError = m_Model.SeedError;
            if (seedError.Length > 0) return seedError;
            string flowError = m_Flow.Validate(m_Resolver);
            if (flowError.Length > 0) return flowError;
            if (m_Flow.Count > 1 && !RosBridgeStatus.IsConnected)
                return "A flow with several bricks needs the ROS stack, which is not connected.";
            return string.Empty;
        }

        bool CanStartNow()
        {
            return InSetup() && !m_Controller.IsStarting && Problem().Length == 0;
        }

        void Refresh()
        {
            if (startButton != null) startButton.interactable = CanStartNow();
            string problem = Problem();
            HudPanelUtil.SetText(hintText, problem.Length > 0 ? problem : TramsNote());
            HudPanelUtil.SetText(rosText, RosBridgeStatus.IsConnected
                ? "ROS: connected"
                : "ROS: not connected - a one-brick flow still runs, but only the keyboard drives the robot");
        }

        void ShowError(string message)
        {
            if (errorText == null) return;
            errorText.color = k_ErrorColor;
            HudPanelUtil.SetText(errorText, message);
        }

        void ShowNote(string message)
        {
            if (errorText == null) return;
            errorText.color = k_NoteColor;
            HudPanelUtil.SetText(errorText, message);
        }

        // ---- map ----

        // Shows the minimap's backdrop over its full square view: the image is placed like MinimapPanel.PlaceGridImage
        // (the zone texture covers only the grid rect inside the view, the city render covers the whole view).
        void UpdateMap()
        {
            if (mapArea == null || mapImage == null) return;
            if (m_Minimap == null) m_Minimap = FindFirstObjectByType<MinimapPanel>();
            Texture texture = null;
            Vector2 bMin = default, bSize = default;
            bool hasBackdrop = m_Minimap != null && m_Minimap.TryGetBackdrop(out texture, out bMin, out bSize);
            Vector2 areaSize = mapArea.rect.size;
            if (!hasBackdrop)
            {
                if (m_MapTexture == null && m_HasMapView == false && areaSize == m_MapAreaSize) return;
                m_MapTexture = null;
                m_HasMapView = false;
                m_MapAreaSize = areaSize;
                mapImage.texture = null;
                mapImage.color = m_MapIdleColor;
                var idle = mapImage.rectTransform;
                idle.anchorMin = Vector2.zero;
                idle.anchorMax = Vector2.one;
                idle.offsetMin = idle.offsetMax = Vector2.zero;
                m_MarkersDirty = true;
                return;
            }

            MinimapView view = m_Minimap.FullView;
            if (view.size.x <= 0f || view.size.y <= 0f)
                view = MinimapView.Fit(bMin, bMin + bSize, 0f, 1f);
            m_FullView = view;
            if (m_Expanded) view = m_ExpandedView; // the small map keeps the full view
            if (m_HasMapView && texture == m_MapTexture && bMin == m_MapBackdropMin && bSize == m_MapBackdropSize
                && view.min == m_MapView.min && view.size == m_MapView.size && areaSize == m_MapAreaSize)
                return;

            m_HasMapView = true;
            m_MapTexture = texture;
            m_MapBackdropMin = bMin;
            m_MapBackdropSize = bSize;
            m_MapView = view;
            m_MapAreaSize = areaSize;

            mapImage.texture = texture;
            mapImage.color = Color.white;
            mapImage.uvRect = new Rect(0f, 0f, 1f, 1f);
            var scale = new Vector2(areaSize.x / view.size.x, areaSize.y / view.size.y);
            var rect = mapImage.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.localRotation = Quaternion.identity;
            rect.anchoredPosition = Vector2.Scale(bMin - view.min, scale);
            rect.sizeDelta = Vector2.Scale(bSize, scale);
            if (mapMarkers != null) mapMarkers.View = view;
            if (m_Overlay != null) m_Overlay.View = view;
            m_MarkersDirty = true;
        }

        bool PickingStart => m_Selected == k_StartCard;

        // ---- expanded map ----

        /// <summary>
        /// Expands the map to a square of <see cref="expandedFraction"/> of the root canvas's shorter side above a dim
        /// backdrop, showing <see cref="expandedSpan"/> metres around <paramref name="centre"/>, or puts it back into its
        /// slot and shows the full view again. The map stays a child of the window (so the panel keeps receiving its
        /// events); it only moves to the top of the window's children and over the canvas centre.
        /// </summary>
        void SetExpanded(bool expand, Vector2 centre)
        {
            if (expand == m_Expanded || mapArea == null) return;
            if (expand)
            {
                Canvas canvas = mapArea.GetComponentInParent<Canvas>();
                if (canvas == null || !m_HasMapView || !(mapArea.parent is RectTransform parent)) return;
                var root = (RectTransform)canvas.rootCanvas.transform;
                float ratio = parent.lossyScale.x > 0f ? root.lossyScale.x / parent.lossyScale.x : 1f;
                m_SavedMap = new SavedMapRect
                {
                    siblingIndex = mapArea.GetSiblingIndex(),
                    anchorMin = mapArea.anchorMin, anchorMax = mapArea.anchorMax, pivot = mapArea.pivot,
                    offsetMin = mapArea.offsetMin, offsetMax = mapArea.offsetMax,
                };
                Vector3 canvasCentre = root.TransformPoint(root.rect.center);
                if (expandBackdrop != null)
                {
                    var back = (RectTransform)expandBackdrop.transform;
                    back.anchorMin = back.anchorMax = back.pivot = new Vector2(0.5f, 0.5f);
                    back.sizeDelta = root.rect.size * ratio;
                    back.position = canvasCentre;
                    back.SetAsLastSibling();
                    expandBackdrop.gameObject.SetActive(true);
                }
                mapArea.SetAsLastSibling();
                mapArea.anchorMin = mapArea.anchorMax = mapArea.pivot = new Vector2(0.5f, 0.5f);
                mapArea.sizeDelta = MinimapGeometry.MaximizedSize(root.rect.size, expandedFraction) * ratio;
                mapArea.position = canvasCentre;
                m_ExpandedView = MinimapView.Follow(centre, expandedSpan, 1f, m_FullView);
                m_Expanded = true;
            }
            else
            {
                m_Expanded = false;
                m_Panning = false;
                m_Picking = false;
                mapArea.anchorMin = m_SavedMap.anchorMin;
                mapArea.anchorMax = m_SavedMap.anchorMax;
                mapArea.pivot = m_SavedMap.pivot;
                mapArea.offsetMin = m_SavedMap.offsetMin;
                mapArea.offsetMax = m_SavedMap.offsetMax;
                mapArea.SetSiblingIndex(m_SavedMap.siblingIndex);
                if (expandBackdrop != null) expandBackdrop.gameObject.SetActive(false);
            }
            if (expandCloseButton != null) expandCloseButton.gameObject.SetActive(m_Expanded);
            if (expandButton != null) expandButton.gameObject.SetActive(!m_Expanded);
            if (expandHint != null) expandHint.SetActive(!m_Expanded);
            m_MarkersDirty = true;
            UpdateMap(); // no frame with the old view
        }

        static bool IsPanButton(PointerEventData eventData) =>
            eventData.button == PointerEventData.InputButton.Right || eventData.button == PointerEventData.InputButton.Middle;

        /// <summary>Mouse wheel: zooms the expanded map about the cursor.</summary>
        public void OnScroll(PointerEventData eventData)
        {
            if (!m_Visible || !m_Expanded || m_Picking || m_Panning || mapArea == null) return;
            float scroll = Mathf.Clamp(eventData.scrollDelta.y, -maxScrollPerEvent, maxScrollPerEvent);
            if (scroll == 0f || zoomPerScrollUnit <= 1f) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position,
                    eventData.enterEventCamera, out Vector2 local) // a scroll has no press
                || !MinimapGeometry.LocalToNormalized(mapArea.rect, local, out Vector2 anchor))
                return;
            m_ExpandedView = m_ExpandedView.ZoomAbout(anchor, Mathf.Pow(zoomPerScrollUnit, -scroll), minZoomSpan, m_FullView);
            m_MarkersDirty = true;
            UpdateMap();
        }

        // Moves the zoom window so the map follows the cursor (map +x right, +y up, like the local rect).
        void PanBy(PointerEventData eventData)
        {
            if (!m_Expanded || mapArea == null || mapArea.rect.width <= 0f || mapArea.rect.height <= 0f) return;
            Camera cam = eventData.pressEventCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position, cam, out Vector2 now)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position - eventData.delta, cam, out Vector2 before))
                return;
            var metresPerUnit = new Vector2(m_ExpandedView.size.x / mapArea.rect.width, m_ExpandedView.size.y / mapArea.rect.height);
            m_ExpandedView = m_ExpandedView.Pan(Vector2.Scale(before - now, metresPerUnit), m_FullView);
            m_MarkersDirty = true;
            UpdateMap();
        }

        void UpdateMapMarkers()
        {
            if (mapMarkers == null || !m_HasMapView) return;
            if (m_Overlay == null)
            {
                // Drawn over the markers, in the same rect, with the same view.
                m_Overlay = MissionFlowOverlay.Create(mapMarkers.rectTransform);
                m_Overlay.View = m_MapView;
            }

            bool startPending = m_Picking && PickingStart;
            bool targetPending = m_Picking && !PickingStart;
            PickResult result = PickResult.Refused;
            Vector2 pos = default;
            float yaw = 0f;
            if (m_Picking) result = ResolvePick(out pos, out yaw);
            bool showPending = m_Picking && result != PickResult.Refused;

            Vector2 startPosition = default;
            bool hasStart = m_Flow.HasStart
                && MissionFlow.TryResolve(m_Flow.StartId, m_Resolver, out startPosition, out float startYawDeg);
            if (showPending && startPending)
            {
                mapMarkers.HasMissionSpawn = true;
                mapMarkers.MissionSpawn = new MinimapMarkerGraphic.Pose2D { position = pos, yaw = yaw };
            }
            else if (hasStart)
            {
                MissionFlow.TryResolve(m_Flow.StartId, m_Resolver, out _, out float yawDeg);
                mapMarkers.HasMissionSpawn = true;
                mapMarkers.MissionSpawn = new MinimapMarkerGraphic.Pose2D { position = startPosition, yaw = yawDeg * Mathf.Deg2Rad };
            }
            else mapMarkers.HasMissionSpawn = false;

            mapMarkers.HasMissionGoal = false; // the flow overlay draws the numbered targets
            mapMarkers.HasPendingGoal = showPending && targetPending;
            if (showPending && targetPending)
                mapMarkers.PendingGoal = new MinimapMarkerGraphic.Pose2D { position = pos, yaw = yaw };
            mapMarkers.SetVerticesDirty();

            m_Targets.Clear();
            m_TargetNumbers.Clear();
            for (int i = 0; i < m_Flow.Count; i++)
            {
                FlowBrick brick = m_Flow.Bricks[i];
                if (brick.IsGoTo)
                {
                    if (MissionFlow.TryResolve(brick.TargetId, m_Resolver, out Vector2 target, out _))
                    {
                        m_Targets.Add(target);
                        m_TargetNumbers.Add(i + 1);
                    }
                }
                else if (brick.Kind == FlowBrickKind.ReturnToStart && hasStart)
                {
                    m_Targets.Add(startPosition);
                    m_TargetNumbers.Add(i + 1);
                }
            }
            m_Overlay.SetPath(hasStart, startPosition, m_Targets, m_TargetNumbers, -1);
            m_MarkersDirty = false;
        }

        void LateUpdate()
        {
            if (m_Visible && m_MarkersDirty) UpdateMapMarkers();
        }

        bool TryScreenToMap(PointerEventData eventData, out Vector2 map)
        {
            map = default;
            if (mapArea == null || !m_HasMapView) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapArea, eventData.position,
                    eventData.pressEventCamera, out Vector2 local))
                return false;
            bool inside = MinimapGeometry.LocalToNormalized(mapArea.rect, local, out Vector2 normalized);
            map = m_MapView.NormalizedToMap(normalized);
            return inside;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!m_Visible) return;
            if (m_Controller != null && (!InSetup() || m_Controller.IsStarting)) return;
            if (IsPanButton(eventData))
            {
                m_Panning = m_Expanded && !m_Picking && TryScreenToMap(eventData, out _);
                return;
            }
            if (eventData.button != PointerEventData.InputButton.Left || m_Panning) return;
            if (!TryScreenToMap(eventData, out Vector2 map)) return;
            if (!m_Expanded)
            {
                SetExpanded(true, map); // a click on the small map opens the big one around that point
                return;
            }
            if (!CanPick())
            {
                ShowNote("Select the Start card or a Go to (map) brick to pick on the map.");
                return;
            }
            m_Picking = true;
            m_PickStart = map;
            m_PickDrag = null;
            m_MarkersDirty = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (m_Panning)
            {
                if (IsPanButton(eventData)) PanBy(eventData);
                return;
            }
            if (!m_Picking) return;
            TryScreenToMap(eventData, out Vector2 map); // outside the map still gives a usable direction
            m_PickDrag = map;
            m_MarkersDirty = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (m_Panning && IsPanButton(eventData)) m_Panning = false;
            if (!m_Picking || eventData.button != PointerEventData.InputButton.Left) return;
            m_Picking = false;
            m_MarkersDirty = true;
            PickResult result = ResolvePick(out Vector2 pos, out float yaw);
            if (result == PickResult.Refused)
            {
                ShowError("no sidewalk within " + k_SnapDistance.ToString("0.#", CultureInfo.InvariantCulture) + " m — pick refused");
                return;
            }

            float yawDeg = yaw * Mathf.Rad2Deg;
            if (float.IsNaN(pos.x) || float.IsInfinity(pos.x) || float.IsNaN(pos.y) || float.IsInfinity(pos.y)
                || float.IsNaN(yawDeg) || float.IsInfinity(yawDeg))
            {
                ShowError("The picked pose is not valid.");
                return;
            }
            string id = MapLocationId.Format(pos, yawDeg);
            bool start = PickingStart;
            if (start) m_Flow.SetStart(id);
            else if (!m_Flow.SetTarget(m_Selected, id))
            {
                ShowError("The picked pose is not valid.");
                return;
            }
            if (result == PickResult.Snapped)
                ShowNote("snapped " + m_SnapDistance.ToString("0.0", CultureInfo.InvariantCulture)
                         + " m to an allowed zone");
            else if (result == PickResult.Unchecked)
                ShowNote("no zone data — pick not checked");
            else
                ShowError(string.Empty);

            if (start && m_Controller != null && InSetup() && !m_Controller.IsStarting)
                m_Controller.PreviewSpawn(m_Flow.StartId, m_Model.SeedValid ? m_Model.Seed : k_FallbackSeed);
            FlowEdited();
            if (collapseAfterPick) SetExpanded(false, default);
        }

        // Snaps the pending point with the minimap's zone grid and works out the heading: the drag direction, else
        // (start) towards the first target or (target) away from the start.
        PickResult ResolvePick(out Vector2 position, out float yaw)
        {
            position = m_PickStart;
            m_SnapDistance = 0f;
            PickResult result = PickResult.Unchecked;
            ZoneGrid zones = m_Minimap != null ? m_Minimap.Zones : null;
            if (zones != null && zones.IsValid)
            {
                if (!zones.TrySnap(m_PickStart, k_SnapDistance, k_FootprintRadius, out position, out m_SnapDistance))
                {
                    yaw = 0f;
                    return PickResult.Refused;
                }
                result = m_SnapDistance > 0.01f ? PickResult.Snapped : PickResult.Exact;
            }

            float metresPerUnit = mapArea != null && mapArea.rect.width > 0f ? m_MapView.size.x / mapArea.rect.width : 0f;
            float minDrag = k_MinDragUnits * metresPerUnit;
            // The heading and the min-drag test start at the pressed point, not at the snapped position.
            if (m_PickDrag.HasValue && (m_PickDrag.Value - m_PickStart).sqrMagnitude >= minDrag * minDrag)
                yaw = MinimapGeometry.GoalYaw(m_PickStart, m_PickDrag, null, minDrag);
            else if (PickingStart)
            {
                // Face the first target, if one is set.
                Vector2 to = Vector2.zero;
                for (int i = 0; i < m_Flow.Count; i++)
                {
                    if (m_Flow.Bricks[i].IsGoTo
                        && MissionFlow.TryResolve(m_Flow.Bricks[i].TargetId, m_Resolver, out Vector2 first, out _))
                    {
                        to = first - position;
                        break;
                    }
                }
                yaw = to.sqrMagnitude > 1e-6f ? Mathf.Atan2(to.y, to.x) : 0f;
            }
            else
            {
                Vector2? from = null;
                if (m_Flow.HasStart && MissionFlow.TryResolve(m_Flow.StartId, m_Resolver, out Vector2 start, out _))
                    from = start;
                yaw = MinimapGeometry.GoalYaw(position, null, from, minDrag);
            }
            return result;
        }

        void WarnAboutMissingReferences()
        {
            if (m_WarnedMissing) return;
            m_WarnedMissing = true;
            if (strip == null || scenarioDropdown == null || seedInput == null || startButton == null
                || freeDriveButton == null || hintText == null || errorText == null || rosText == null
                || policyDropdown == null)
                Debug.LogWarning("[MissionSetupPanel] Some UI references are not assigned; the overlay works partially.", this);
            if (overlayRoot != null && (overlayRoot == gameObject || transform.IsChildOf(overlayRoot.transform)))
                Debug.LogWarning("[MissionSetupPanel] overlayRoot contains this panel; hiding it would disable the panel and it could never reopen. Make overlayRoot a child.", this);
        }
    }
}
