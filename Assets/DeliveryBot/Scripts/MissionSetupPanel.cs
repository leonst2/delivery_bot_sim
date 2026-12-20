using System.Collections.Generic;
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
    /// Behaviour of the mission setup overlay (#54). Lets the user pick spawn, goal, scenario and seed and start the
    /// mission through <see cref="MissionController"/>; it talks only to the controller. The rules (defaults, seed
    /// parsing, Start hint) live in <see cref="MissionSetupModel"/>. The overlay shows at Play start and whenever the
    /// controller returns to Setup, unless the user chose Free drive. <c>O</c> brings it back while in Setup. It
    /// does not handle Finished: the result panel (<see cref="MissionResultPanel"/>) owns that state and its <c>O</c>
    /// key. While it is visible it holds the <see cref="HudInput"/> gate so the keyboard doesn't drive the robot.
    /// <para>
    /// <see cref="overlayRoot"/> is the object that is shown/hidden (backdrop and window). It must be a child of the
    /// object carrying this component (or a different object), because a deactivated object can't run Update to be
    /// reopened. If it is not assigned, the direct children of this object are toggled instead.
    /// </para>
    /// </summary>
    public class MissionSetupPanel : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        const float k_RefreshInterval = 0.25f;
        const uint k_FallbackSeed = 42;
        const float k_SnapDistance = 5f;      // m, how far a pick may move to reach an allowed zone
        const float k_FootprintRadius = 0.45f; // m, the robot's footprint for the zone check
        const float k_MinDragUnits = 8f;       // canvas units, shorter drags keep the default heading

        [Header("Overlay")]
        [SerializeField] public GameObject overlayRoot;
        [SerializeField] public Key openKey = Key.O;

        [Header("Controls")]
        [SerializeField] public Dropdown spawnDropdown;
        [SerializeField] public Dropdown goalDropdown;
        [SerializeField] public Dropdown scenarioDropdown;
        [SerializeField] public InputField seedInput;
        [SerializeField] public Button startButton;
        [SerializeField] public Button freeDriveButton;

        [Header("Map (set by the prefab builder)")]
        [Tooltip("Masked square that shows the minimap's full view.")]
        [SerializeField] public RectTransform mapArea;
        [Tooltip("The backdrop (zones or city render); also the click target.")]
        [SerializeField] public RawImage mapImage;
        [SerializeField] public MinimapMarkerGraphic mapMarkers;
        [SerializeField] public Button pickSpawnButton;
        [SerializeField] public Button pickGoalButton;

        [Header("Texts")]
        [SerializeField] public Text rosText;
        [SerializeField] public Text hintText;
        [SerializeField] public Text errorText;

        static readonly Color k_ErrorColor = new Color(1f, 0.3f, 0.3f, 1f);
        static readonly Color k_NoteColor = new Color(0.85f, 0.9f, 1f, 1f);

        enum PickResult { Exact, Snapped, Unchecked, Refused }

        readonly MissionSetupModel m_Model = new MissionSetupModel();
        readonly List<string> m_Names = new List<string>();
        MissionController m_Controller;
        MissionController m_SubscribedTo;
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
        bool m_PickSpawn = true;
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

        /// <summary>
        /// Raised when the selected spawn or goal, the overlay visibility or the free-drive flag changed. It can fire
        /// from inside <see cref="MissionController.StateChanged"/>, so handlers must only flag or read, never call
        /// the controller.
        /// </summary>
        public event System.Action SelectionChanged;

        /// <summary>The overlay is currently open.</summary>
        public bool IsOpen => m_Visible;
        /// <summary>The user chose free drive (the overlay stays closed in Setup).</summary>
        public bool IsFreeDrive => m_FreeDrive;
        public bool HasSelectedSpawn => m_Model.HasSpawn;
        public bool HasSelectedGoal => m_Model.HasGoal;
        /// <summary>Selected spawn (id, name, map x/y); default when none.</summary>
        public SetupLocation SelectedSpawn => m_Model.Spawn;
        /// <summary>Selected goal (id, name, map x/y); default when none.</summary>
        public SetupLocation SelectedGoal => m_Model.Goal;

        /// <summary>The selected spawn with its Unity pose, if a spawn is selected and the location is known.</summary>
        public bool TryGetSelectedSpawn(out SimLocation location)
        {
            return TryGetLocation(m_Model.HasSpawn, m_Model.Spawn.Id, LocationKind.Spawn, out location);
        }

        /// <summary>The selected goal with its Unity pose, if a goal is selected and the location is known.</summary>
        public bool TryGetSelectedGoal(out SimLocation location)
        {
            return TryGetLocation(m_Model.HasGoal, m_Model.Goal.Id, LocationKind.Goal, out location);
        }

        static bool TryGetLocation(bool has, string id, LocationKind kind, out SimLocation location)
        {
            location = default;
            var locations = SimLocations.Current;
            return has && locations != null && locations.TryResolve(id, kind, out location);
        }

        void NotifyIfChanged()
        {
            string spawn = m_Model.HasSpawn ? m_Model.Spawn.Id : null;
            string goal = m_Model.HasGoal ? m_Model.Goal.Id : null;
            if (spawn == m_NotifiedSpawn && goal == m_NotifiedGoal && m_Visible == m_NotifiedVisible
                && m_FreeDrive == m_NotifiedFreeDrive)
                return;
            m_NotifiedSpawn = spawn;
            m_NotifiedGoal = goal;
            m_NotifiedVisible = m_Visible;
            m_NotifiedFreeDrive = m_FreeDrive;
            SelectionChanged?.Invoke();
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
            HighlightPickButtons();
            TryBindController();
            FillLists();
            if (seedInput != null) seedInput.SetTextWithoutNotify(m_Model.SeedText);
            SetVisible(InSetup());
            Refresh();
        }

        void OnDisable()
        {
            WireControls(false);
            Unsubscribe();
            HudInput.Unblock(this);
            m_Visible = false;
            NotifyIfChanged();
        }

        void OnDestroy()
        {
            WireControls(false);
            Unsubscribe();
            HudInput.Unblock(this);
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
                && InSetup() && !m_Controller.IsStarting
                && (seedInput == null || !seedInput.isFocused))
            {
                if (m_Visible) { m_FreeDrive = true; SetVisible(false); }
                else { m_FreeDrive = false; SetVisible(true); }
            }

            if (Time.unscaledTime < m_NextRefresh) return;
            m_NextRefresh = Time.unscaledTime + k_RefreshInterval;
            DetectFailedStart();
            TryPreview();
            if (m_Visible)
            {
                SyncPickEntries();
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

        // ---- lists ----

        void FillLists()
        {
            var locations = SimLocations.Current;
            m_Model.SetSpawns(locations != null ? ToSetup(locations.Spawns) : null);
            m_Model.SetGoals(locations != null ? ToSetup(locations.Goals) : null);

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

            if (m_Controller != null) m_Model.GoalTolerance = m_Controller.GoalTolerance;

            FillPickDropdowns();
            if (scenarioDropdown != null)
            {
                scenarioDropdown.ClearOptions();
                scenarioDropdown.AddOptions(new List<string>(m_Model.Scenarios));
                scenarioDropdown.SetValueWithoutNotify(Mathf.Max(0, m_Model.ScenarioIndex));
                scenarioDropdown.RefreshShownValue();
            }
            m_Filled = true;
        }

        static List<SetupLocation> ToSetup(IReadOnlyList<SimLocation> source)
        {
            var list = new List<SetupLocation>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                SimLocation l = source[i];
                // Map frame x/y in metres: the same plane the controller measures the goal distance in.
                list.Add(new SetupLocation(l.id, l.displayName, new Vector2((float)l.mapX, (float)l.mapY)));
            }
            return list;
        }

        void FillPickDropdowns()
        {
            FillDropdown(spawnDropdown, m_Model.Spawns, m_Model.SpawnIndex, m_Model.IsMapSpawn ? m_Model.Spawn.Name : null);
            FillDropdown(goalDropdown, m_Model.Goals, m_Model.GoalIndex, m_Model.IsMapGoal ? m_Model.Goal.Name : null);
            m_MarkersDirty = true;
        }

        // A map pick is shown as one extra last entry; the entry goes away again once a named location is chosen.
        // Rebuilt on the refresh tick, never inside the dropdown's own callback.
        void SyncPickEntries()
        {
            if (!m_Filled) return;
            if (NeedsPickRebuild(spawnDropdown, m_Model.Spawns.Count, m_Model.IsMapSpawn)
                || NeedsPickRebuild(goalDropdown, m_Model.Goals.Count, m_Model.IsMapGoal))
                FillPickDropdowns();
        }

        static bool NeedsPickRebuild(Dropdown dropdown, int named, bool isMap)
        {
            return dropdown != null && dropdown.options.Count != named + (isMap ? 1 : 0);
        }

        void FillDropdown(Dropdown dropdown, IReadOnlyList<SetupLocation> items, int index, string mapPickName = null)
        {
            if (dropdown == null) return;
            m_Names.Clear();
            for (int i = 0; i < items.Count; i++) m_Names.Add(items[i].Name);
            if (mapPickName != null)
            {
                m_Names.Add("Map pick: " + mapPickName);
                index = items.Count;
            }
            dropdown.ClearOptions();
            dropdown.AddOptions(m_Names);
            dropdown.SetValueWithoutNotify(Mathf.Max(0, index));
            dropdown.RefreshShownValue();
        }

        // ---- visibility ----

        void SetVisible(bool visible)
        {
            bool wasVisible = m_Visible;
            if (visible)
            {
                if (!m_Visible && m_Filled) FillLists();
                if (seedInput != null) seedInput.SetTextWithoutNotify(m_Model.SeedText);
            }
            m_Visible = visible;
            if (!visible) m_Picking = false;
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

        // Puts the robot at the selected spawn, so it stands where the mission would start. If the sim isn't ready
        // yet (no robot at the very first frame), it retries once on the next refresh tick instead of spamming warnings.
        void TryPreview()
        {
            if (!m_PreviewPending) return;
            if (m_Controller == null || m_Controller.State != MissionState.Setup || m_Controller.IsStarting
                || !m_Model.HasSpawn)
            {
                m_PreviewPending = false;
                return;
            }
            if (m_Controller.PreviewSpawn(m_Model.Spawn.Id, m_Model.SeedValid ? m_Model.Seed : k_FallbackSeed))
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
            if (spawnDropdown != null)
            {
                spawnDropdown.onValueChanged.RemoveListener(OnSpawnChanged);
                if (on) spawnDropdown.onValueChanged.AddListener(OnSpawnChanged);
            }
            if (goalDropdown != null)
            {
                goalDropdown.onValueChanged.RemoveListener(OnGoalChanged);
                if (on) goalDropdown.onValueChanged.AddListener(OnGoalChanged);
            }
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
            if (startButton != null)
            {
                startButton.onClick.RemoveListener(OnStartClicked);
                if (on) startButton.onClick.AddListener(OnStartClicked);
            }
            if (pickSpawnButton != null)
            {
                pickSpawnButton.onClick.RemoveListener(OnPickSpawnClicked);
                if (on) pickSpawnButton.onClick.AddListener(OnPickSpawnClicked);
            }
            if (pickGoalButton != null)
            {
                pickGoalButton.onClick.RemoveListener(OnPickGoalClicked);
                if (on) pickGoalButton.onClick.AddListener(OnPickGoalClicked);
            }
            if (freeDriveButton != null)
            {
                freeDriveButton.onClick.RemoveListener(OnFreeDriveClicked);
                if (on) freeDriveButton.onClick.AddListener(OnFreeDriveClicked);
            }
        }

        void OnSpawnChanged(int index)
        {
            if (!m_Model.SelectSpawn(index)) return;
            if (m_Controller != null && m_Model.HasSpawn && InSetup())
                m_Controller.PreviewSpawn(m_Model.Spawn.Id, m_Model.SeedValid ? m_Model.Seed : k_FallbackSeed);
            m_MarkersDirty = true;
            Refresh();
            NotifyIfChanged();
        }

        void OnGoalChanged(int index)
        {
            m_Model.SelectGoal(index);
            m_MarkersDirty = true;
            Refresh();
            NotifyIfChanged();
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

        void OnStartClicked()
        {
            if (m_Controller == null || !CanStartNow()) return;
            ShowError(string.Empty);
            if (!InSetup())
            {
                ShowError("The mission could not be started.");
                return;
            }
            if (m_Controller.StartMission(m_Model.Spawn.Id, m_Model.Goal.Id, m_Model.Scenario, m_Model.Seed))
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

        void OnPickSpawnClicked() { SetPickKind(true); }

        void OnPickGoalClicked() { SetPickKind(false); }

        void SetPickKind(bool spawn)
        {
            m_PickSpawn = spawn;
            m_Picking = false;
            HighlightPickButtons();
            m_MarkersDirty = true;
        }

        void HighlightPickButtons()
        {
            HudPanelUtil.HighlightButton(pickSpawnButton, m_PickSpawn);
            HudPanelUtil.HighlightButton(pickGoalButton, !m_PickSpawn);
        }

        void OnFreeDriveClicked()
        {
            m_FreeDrive = true;
            SetVisible(false);
        }

        // ---- display ----

        bool CanStartNow()
        {
            return m_Model.CanStart && InSetup() && !m_Controller.IsStarting;
        }

        void Refresh()
        {
            if (startButton != null) startButton.interactable = CanStartNow();
            HudPanelUtil.SetText(hintText, m_Model.Hint);
            HudPanelUtil.SetText(rosText, RosBridgeStatus.IsConnected
                ? "ROS: connected"
                : "ROS: not connected - the mission still runs, but only the keyboard drives the robot");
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
            m_MarkersDirty = true;
        }

        void UpdateMapMarkers()
        {
            if (mapMarkers == null || !m_HasMapView) return;
            bool spawnPending = m_Picking && m_PickSpawn;
            bool goalPending = m_Picking && !m_PickSpawn;
            PickResult result = PickResult.Refused;
            Vector2 pos = default;
            float yaw = 0f;
            if (m_Picking) result = ResolvePick(out pos, out yaw);
            bool showPending = m_Picking && result != PickResult.Refused;

            if (showPending && spawnPending)
            {
                mapMarkers.HasMissionSpawn = true;
                mapMarkers.MissionSpawn = new MinimapMarkerGraphic.Pose2D { position = pos, yaw = yaw };
            }
            else if (m_Model.HasSpawn)
            {
                mapMarkers.HasMissionSpawn = true;
                float spawnYaw = TryGetSelectedSpawn(out SimLocation spawn) ? (float)spawn.mapYaw : 0f;
                mapMarkers.MissionSpawn = new MinimapMarkerGraphic.Pose2D { position = m_Model.Spawn.Position, yaw = spawnYaw };
            }
            else mapMarkers.HasMissionSpawn = false;

            mapMarkers.HasMissionGoal = m_Model.HasGoal;
            if (m_Model.HasGoal)
            {
                float goalYaw = TryGetSelectedGoal(out SimLocation goal) ? (float)goal.mapYaw : 0f;
                mapMarkers.MissionGoal = new MinimapMarkerGraphic.Pose2D { position = m_Model.Goal.Position, yaw = goalYaw };
            }
            mapMarkers.HasPendingGoal = showPending && goalPending;
            if (showPending && goalPending)
                mapMarkers.PendingGoal = new MinimapMarkerGraphic.Pose2D { position = pos, yaw = yaw };
            mapMarkers.SetVerticesDirty();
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
            if (!m_Visible || eventData.button != PointerEventData.InputButton.Left) return;
            if (m_Controller != null && (!InSetup() || m_Controller.IsStarting)) return;
            if (!TryScreenToMap(eventData, out Vector2 map)) return;
            m_Picking = true;
            m_PickStart = map;
            m_PickDrag = null;
            m_MarkersDirty = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!m_Picking) return;
            TryScreenToMap(eventData, out Vector2 map); // outside the map still gives a usable direction
            m_PickDrag = map;
            m_MarkersDirty = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!m_Picking || eventData.button != PointerEventData.InputButton.Left) return;
            m_Picking = false;
            m_MarkersDirty = true;
            PickResult result = ResolvePick(out Vector2 pos, out float yaw);
            if (result == PickResult.Refused)
            {
                ShowError("no sidewalk within " + k_SnapDistance.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " m — pick refused");
                return;
            }

            float yawDeg = yaw * Mathf.Rad2Deg;
            bool ok = m_PickSpawn ? m_Model.SetMapSpawn(pos, yawDeg) : m_Model.SetMapGoal(pos, yawDeg);
            if (!ok)
            {
                ShowError("The picked pose is not valid.");
                return;
            }
            if (result == PickResult.Snapped)
                ShowNote("snapped " + m_SnapDistance.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                         + " m to an allowed zone");
            else if (result == PickResult.Unchecked)
                ShowNote("no zone data — pick not checked");
            else
                ShowError(string.Empty);

            FillPickDropdowns();
            if (m_PickSpawn)
            {
                if (m_Controller != null && InSetup() && !m_Controller.IsStarting)
                    m_Controller.PreviewSpawn(m_Model.Spawn.Id, m_Model.SeedValid ? m_Model.Seed : k_FallbackSeed);
            }
            Refresh();
            NotifyIfChanged();
        }

        // Snaps the pending point with the minimap's zone grid and works out the heading: the drag direction, else
        // (spawn) towards the goal or (goal) from the spawn.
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
            else if (m_PickSpawn)
            {
                // Face the goal, if one is selected.
                Vector2 to = m_Model.HasGoal ? m_Model.Goal.Position - position : Vector2.zero;
                yaw = to.sqrMagnitude > 1e-6f ? Mathf.Atan2(to.y, to.x) : 0f;
            }
            else
                yaw = MinimapGeometry.GoalYaw(position, null, m_Model.HasSpawn ? m_Model.Spawn.Position : (Vector2?)null, minDrag);
            return result;
        }

        void WarnAboutMissingReferences()
        {
            if (m_WarnedMissing) return;
            m_WarnedMissing = true;
            if (spawnDropdown == null || goalDropdown == null || scenarioDropdown == null || seedInput == null
                || startButton == null || freeDriveButton == null || hintText == null || errorText == null
                || rosText == null)
                Debug.LogWarning("[MissionSetupPanel] Some UI references are not assigned; the overlay works partially.", this);
            if (overlayRoot != null && (overlayRoot == gameObject || transform.IsChildOf(overlayRoot.transform)))
                Debug.LogWarning("[MissionSetupPanel] overlayRoot contains this panel; hiding it would disable the panel and it could never reopen. Make overlayRoot a child.", this);
        }
    }
}
