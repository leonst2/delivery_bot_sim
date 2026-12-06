using System.Collections.Generic;
using DeliveryBot.Locations;
using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// Behaviour of the mission setup overlay (#54). Lets the user pick spawn, goal, scenario and seed and start the
    /// mission through <see cref="MissionController"/>; it talks only to the controller. The rules (defaults, seed
    /// parsing, Start hint) live in <see cref="MissionSetupModel"/>. The overlay shows at Play start, whenever the
    /// controller returns to Setup and when a mission finished on its own (Reached/TimedOut, with a result line in the
    /// error text in a neutral colour), unless the user chose Free drive. <c>O</c> brings it back while in Setup or
    /// Finished. Start and a spawn change in Finished first call <see cref="MissionController.ReturnToSetup"/>. While it
    /// is visible it holds the <see cref="HudInput"/> gate so the keyboard doesn't drive the robot.
    /// <para>
    /// <see cref="overlayRoot"/> is the object that is shown/hidden (backdrop and window). It must be a child of the
    /// object carrying this component (or a different object), because a deactivated object can't run Update to be
    /// reopened. If it is not assigned, the direct children of this object are toggled instead.
    /// </para>
    /// </summary>
    public class MissionSetupPanel : MonoBehaviour
    {
        const float k_RefreshInterval = 0.25f;
        const uint k_FallbackSeed = 42;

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

        [Header("Texts")]
        [SerializeField] public Text rosText;
        [SerializeField] public Text hintText;
        [SerializeField] public Text errorText;

        static readonly Color k_ErrorColor = new Color(1f, 0.3f, 0.3f, 1f);
        static readonly Color k_InfoColor = new Color(0.8f, 0.9f, 1f, 1f);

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
            TryBindController();
            FillLists();
            if (seedInput != null) seedInput.SetTextWithoutNotify(m_Model.SeedText);
            if (InSetupOrFinished()) SetVisible(true);
            else SetVisible(false);
            Refresh();
        }

        void OnDisable()
        {
            WireControls(false);
            Unsubscribe();
            HudInput.Unblock(this);
            m_Visible = false;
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
                && InSetupOrFinished() && !m_Controller.IsStarting
                && (seedInput == null || !seedInput.isFocused))
            {
                if (m_Visible) { m_FreeDrive = true; SetVisible(false); }
                else { m_FreeDrive = false; SetVisible(true); }
            }

            if (Time.unscaledTime < m_NextRefresh) return;
            m_NextRefresh = Time.unscaledTime + k_RefreshInterval;
            DetectFailedStart();
            TryPreview();
            if (m_Visible) Refresh();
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
            if (state == MissionState.Finished)
            {
                // An abort goes straight on to Setup, so only a mission that ended on its own shows its result here.
                MissionResult result = m_Controller != null ? m_Controller.LastResult : null;
                if (result != null && result.Outcome != MissionOutcome.Aborted)
                {
                    ShowInfo(DescribeResult(result));
                    if (!m_FreeDrive) SetVisible(true);
                }
                return;
            }
            m_FreeDrive = false;
            ShowInfo(string.Empty);
            SetVisible(false);
        }

        bool InSetupOrFinished()
        {
            return m_Controller != null
                && (m_Controller.State == MissionState.Setup || m_Controller.State == MissionState.Finished);
        }

        static string DescribeResult(MissionResult result)
        {
            string outcome = result.Outcome == MissionOutcome.Reached ? "goal reached" : "timed out";
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Last mission: {0} - {1:0.0} s sim time, {2:0.00} m from the goal.",
                outcome, result.SimDuration, result.FinalDistanceToGoal);
        }

        // Finished -> Setup before a new mission or a spawn preview. False if the controller refuses.
        bool EnsureSetup()
        {
            if (m_Controller == null) return false;
            if (m_Controller.State == MissionState.Finished) return m_Controller.ReturnToSetup();
            return m_Controller.State == MissionState.Setup;
        }

        void ApplyVisibilityFromState()
        {
            SetVisible(InSetupOrFinished() && !m_FreeDrive);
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
            m_Model.SetScenarios(scenarios);

            if (m_Controller != null) m_Model.GoalTolerance = m_Controller.GoalTolerance;

            FillDropdown(spawnDropdown, m_Model.Spawns, m_Model.SpawnIndex);
            FillDropdown(goalDropdown, m_Model.Goals, m_Model.GoalIndex);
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

        void FillDropdown(Dropdown dropdown, IReadOnlyList<SetupLocation> items, int index)
        {
            if (dropdown == null) return;
            m_Names.Clear();
            for (int i = 0; i < items.Count; i++) m_Names.Add(items[i].Name);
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
            if (freeDriveButton != null)
            {
                freeDriveButton.onClick.RemoveListener(OnFreeDriveClicked);
                if (on) freeDriveButton.onClick.AddListener(OnFreeDriveClicked);
            }
        }

        void OnSpawnChanged(int index)
        {
            if (!m_Model.SelectSpawn(index)) return;
            if (m_Controller != null && m_Model.HasSpawn && EnsureSetup())
                m_Controller.PreviewSpawn(m_Model.Spawn.Id, m_Model.SeedValid ? m_Model.Seed : k_FallbackSeed);
            Refresh();
        }

        void OnGoalChanged(int index)
        {
            m_Model.SelectGoal(index);
            Refresh();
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
            if (!EnsureSetup())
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

        void OnFreeDriveClicked()
        {
            m_FreeDrive = true;
            SetVisible(false);
        }

        // ---- display ----

        bool CanStartNow()
        {
            return m_Model.CanStart && InSetupOrFinished() && !m_Controller.IsStarting;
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

        void ShowInfo(string message)
        {
            if (errorText == null) return;
            errorText.color = k_InfoColor;
            HudPanelUtil.SetText(errorText, message);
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
