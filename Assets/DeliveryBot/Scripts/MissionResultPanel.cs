using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DeliveryBot.Locations;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// Result summary overlay (#56). Shows after a mission ended on its own (Reached/TimedOut): outcome, route,
    /// statistics, the driven trace over the minimap picture and the last runs of the same spawn -> goal pair.
    /// Aborted missions never show it. The state event only sets a pending flag; the content is filled and shown on
    /// the next Update, because the controller is still inside its finishing guard in the event handler.
    /// <para>
    /// <see cref="overlayRoot"/> must be a child of the object carrying this component, so Update keeps running while
    /// the overlay is hidden. While visible the panel holds the <see cref="HudInput"/> gate. <c>O</c> toggles the panel
    /// while the state is Finished (the panel's own gate does not stop it); Esc acts like New mission.
    /// History rows: one Text per entry in <see cref="historyRows"/> (oldest first, the current run is prefixed with
    /// "&gt; " and coloured); unused rows are cleared. <see cref="historyNoteText"/> shows a note when there are no rows.
    /// </para>
    /// </summary>
    public class MissionResultPanel : MonoBehaviour
    {
        const int k_HistoryCount = 5;
        const float k_RebindInterval = 0.25f;

        [Header("Overlay")]
        [SerializeField] public GameObject overlayRoot;
        [SerializeField] public Key openKey = Key.O;

        [Header("Buttons")]
        [SerializeField] public Button newMissionButton;
        [SerializeField] public Button freeDriveButton;

        [Header("Texts")]
        [SerializeField] public Text headingText;
        [SerializeField] public Text routeText;
        [SerializeField] public Text statsText;
        [SerializeField] public Text optionalText;
        [SerializeField] public Text noStatsText;

        [Header("Trace")]
        [SerializeField] public MissionTraceGraphic traceGraphic;
        [SerializeField] public RawImage traceBackground;

        /// <summary>Margin around the route in the trace window, as a fraction of the route extent.</summary>
        [SerializeField] public float traceMargin = 0.15f;

        /// <summary>Smallest side of the trace window in m (one map chunk).</summary>
        [SerializeField] public float traceMinSide = (float)DeliveryBot.CityImport.ChunkGrid.ChunkSize;

        [Header("Legs (flow results)")]
        [SerializeField] public Text legsCaptionText;
        [SerializeField] public Text[] legRows;

        [Header("History")]
        [SerializeField] public Text[] historyRows;
        [SerializeField] public Text historyNoteText;

        static readonly Color k_NormalRow = new Color(0.85f, 0.9f, 1f, 1f);
        static readonly Color k_FailedRow = new Color(1f, 0.5f, 0.45f, 1f);
        static readonly Color k_SkippedRow = new Color(0.6f, 0.6f, 0.65f, 1f);
        static readonly Color k_CurrentRow = new Color(1f, 0.85f, 0.2f, 1f);

        MissionController m_Controller;
        MissionController m_SubscribedTo;
        bool m_Visible;
        bool m_ShowPending;
        bool m_Dismissed;
        bool m_WarnedMissing;
        float m_NextRebind;
        bool m_HistoryBaseKnown;
        float m_HistoryBase;
        float m_LegBase;
        float m_AppliedShift;
        readonly List<TraceTarget> m_TraceTargets = new List<TraceTarget>();
        readonly List<Vector2> m_TargetPositions = new List<Vector2>();

        void OnEnable()
        {
            HudPanelUtil.EnsureEventSystem();
            WireControls(true);
            TryBindController();
        }

        void Start()
        {
            WarnAboutMissingReferences();
            TryBindController();
            SetVisible(false);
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
                if (Time.unscaledTime < m_NextRebind) return;
                m_NextRebind = Time.unscaledTime + k_RebindInterval;
                TryBindController();
                if (m_Controller == null) return;
            }

            if (m_Controller.State != MissionState.Finished)
            {
                m_ShowPending = false;
                if (m_Visible) SetVisible(false);
                return;
            }

            MissionResult result = m_Controller.LastResult;
            bool showable = result != null && result.Outcome != MissionOutcome.Aborted;

            if (m_ShowPending)
            {
                m_ShowPending = false;
                if (showable && !m_Dismissed) Show(result);
                return;
            }

            if (!showable) return;

            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard[openKey].wasPressedThisFrame)
            {
                if (m_Visible) { m_Dismissed = true; SetVisible(false); }
                else { m_Dismissed = false; Show(result); }
            }
            else if (m_Visible && keyboard[Key.Escape].wasPressedThisFrame)
            {
                NewMission();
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

        // Only flags: no controller calls here (its finishing guard is still set).
        void OnStateChanged(MissionState state)
        {
            if (state == MissionState.Finished)
            {
                MissionResult result = m_Controller != null ? m_Controller.LastResult : null;
                m_Dismissed = false;
                m_ShowPending = result != null && result.Outcome != MissionOutcome.Aborted;
            }
            else
            {
                m_ShowPending = false;
                m_Dismissed = false;
            }
        }

        // ---- content ----

        void Show(MissionResult result)
        {
            try
            {
                Fill(result);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MissionResultPanel] Could not fill the panel: " + e.Message, this);
            }
            SetVisible(true);
        }

        void Fill(MissionResult r)
        {
            HudPanelUtil.SetText(headingText, MissionResultFormatter.OutcomeLabel(r));
            HudPanelUtil.SetText(routeText, MissionResultFormatter.Route(r));

            var sb = new StringBuilder();
            sb.Append("Sim time: ").Append(MissionResultFormatter.SimDuration(r));
            sb.Append("\nDriven distance: ").Append(MissionResultFormatter.DrivenDistance(r));
            sb.Append("\nPath efficiency: ").Append(MissionResultFormatter.PathEfficiency(r));
            sb.Append("\nAvg speed: ").Append(MissionResultFormatter.AverageSpeed(r));
            sb.Append("\nMax speed: ").Append(MissionResultFormatter.MaxSpeed(r));
            sb.Append("\nCollisions: ").Append(MissionResultFormatter.Collisions(r));
            sb.Append("\n").Append(MissionResultFormatter.ZoneLine(r));
            sb.Append("\n").Append(MissionResultFormatter.TramsLine(r));
            HudPanelUtil.SetText(statsText, sb.ToString());

            string note = MissionResultFormatter.NoStatsNote(r);
            HudPanelUtil.SetText(noStatsText, note ?? string.Empty);
            if (note != null)
            {
                HudPanelUtil.SetText(optionalText, string.Empty);
            }
            else
            {
                HudPanelUtil.SetText(optionalText, MissionResultFormatter.ClearanceBlock(r)
                    + "\n" + MissionResultFormatter.GridBlock(r)
                    + "\n" + MissionResultFormatter.LocalizationBlock(r)
                    + "\n" + MissionResultFormatter.ZoneBlock(r));
            }

            FillLegs(r);
            FillTrace(r);
            FillHistory(r);
        }

        // ---- legs ----

        void FillLegs(MissionResult r)
        {
            int count = r != null && r.legs != null ? r.legs.Count : 0;
            HudPanelUtil.SetText(legsCaptionText, count > 0 ? "Legs" : string.Empty);
            ShiftHistory(count > 0);
            if (legRows == null) return;
            for (int i = 0; i < legRows.Length; i++)
            {
                Text row = legRows[i];
                if (row == null) continue;
                if (i >= count)
                {
                    HudPanelUtil.SetText(row, string.Empty);
                    continue;
                }
                if (i == legRows.Length - 1 && count > legRows.Length)
                {
                    row.color = k_NormalRow;
                    HudPanelUtil.SetText(row, "... +" + (count - i) + " more legs");
                    continue;
                }
                MissionLeg leg = r.legs[i];
                row.color = leg != null && leg.status == "failed" ? k_FailedRow
                    : leg != null && (leg.status == "skipped" || leg.status == "cancelled") ? k_SkippedRow : k_NormalRow;
                HudPanelUtil.SetText(row, MissionResultFormatter.LegRow(leg));
            }
        }

        // Without legs the history block moves up into the space of the leg block (the classic layout).
        void ShiftHistory(bool hasLegs)
        {
            if (legRows == null || legRows.Length == 0 || historyRows == null || historyRows.Length == 0) return;
            if (!m_HistoryBaseKnown)
            {
                m_HistoryBaseKnown = true;
                m_HistoryBase = historyRows[0] != null ? historyRows[0].rectTransform.anchoredPosition.y : 0f;
                Text firstLeg = legRows[0];
                m_LegBase = firstLeg != null ? firstLeg.rectTransform.anchoredPosition.y : m_HistoryBase;
            }
            // The leg block's rows sit above the history rows; the history moves up by its height when empty.
            float shift = hasLegs ? 0f : m_LegBase - m_HistoryBase;
            if (Mathf.Approximately(shift, m_AppliedShift)) return;
            float delta = shift - m_AppliedShift;
            m_AppliedShift = shift;
            for (int i = 0; i < historyRows.Length; i++) MoveUp(historyRows[i], delta);
            MoveUp(historyNoteText, delta);
            if (historyRows[0] != null)
            {
                Transform caption = historyRows[0].transform.parent != null
                    ? historyRows[0].transform.parent.Find("HistoryCaption") : null;
                if (caption != null) MoveUp(caption.GetComponent<Text>(), delta);
            }
        }

        static void MoveUp(Text t, float delta)
        {
            if (t == null) return;
            RectTransform r = t.rectTransform;
            r.anchoredPosition += new Vector2(0f, delta);
        }

        // Fills m_TraceTargets with the leg targets in order (legs without a position are left out).
        void CollectTargets(MissionResult r)
        {
            m_TraceTargets.Clear();
            if (r == null || r.legs == null) return;
            for (int i = 0; i < r.legs.Count; i++)
            {
                MissionLeg leg = r.legs[i];
                if (leg == null || leg.type == "wait") continue;
                if (TryLegPosition(r, leg, out Vector2 pos))
                    m_TraceTargets.Add(new TraceTarget(pos, leg.status, leg.index + 1));
            }
        }

        static bool TryLegPosition(MissionResult r, MissionLeg leg, out Vector2 pos)
        {
            pos = default;
            if (leg.has_target)
            {
                pos = new Vector2(leg.target_x, leg.target_y);
                return true;
            }
            if (!string.IsNullOrEmpty(leg.target_id))
            {
                if (MapLocationId.TryParse(leg.target_id, out Vector2 mapPos, out _))
                {
                    pos = mapPos;
                    return true;
                }
                if (SimLocations.Current != null
                    && SimLocations.Current.TryResolve(leg.target_id, LocationKind.Goal, out SimLocation loc))
                {
                    pos = new Vector2((float)loc.mapX, (float)loc.mapY);
                    return true;
                }
            }
            if (leg.type == "return_to_start" && r.trajectory != null && r.trajectory.Count > 0)
            {
                pos = new Vector2(r.trajectory[0].x, r.trajectory[0].y);
                return true;
            }
            return false;
        }

        void FillTrace(MissionResult r)
        {
            Vector2 goal = Vector2.zero;
            if (SimLocations.Current != null && r != null && !string.IsNullOrEmpty(r.GoalId)
                && SimLocations.Current.TryResolve(r.GoalId, LocationKind.Goal, out SimLocation loc))
                goal = new Vector2((float)loc.mapX, (float)loc.mapY);

            CollectTargets(r);
            bool flow = m_TraceTargets.Count > 0;
            if (flow) goal = m_TraceTargets[m_TraceTargets.Count - 1].position;

            Vector2 bMin = default, bSize = default;
            Texture texture = null;
            MinimapPanel minimap = FindFirstObjectByType<MinimapPanel>();
            bool hasBackdrop = minimap != null && minimap.TryGetBackdrop(out texture, out bMin, out bSize)
                && bSize.x > 0f && bSize.y > 0f;

            // Square window around the route; the backdrop is placed inside it by its map bounds (no distortion).
            Vector2 wMin = default;
            float side = 0f;
            bool hasResult = r != null;
            if (hasResult)
            {
                m_TargetPositions.Clear();
                if (flow)
                    for (int i = 0; i < m_TraceTargets.Count; i++) m_TargetPositions.Add(m_TraceTargets[i].position);
                else
                    m_TargetPositions.Add(goal);
                MissionTraceGeometry.SquareWindow(r.trajectory, m_TargetPositions, traceMargin, traceMinSide,
                    out wMin, out side);
            }

            if (traceBackground != null)
            {
                bool show = hasBackdrop && hasResult;
                traceBackground.texture = show ? texture : null;
                traceBackground.gameObject.SetActive(show);
                if (show)
                {
                    RectTransform rt = traceBackground.rectTransform;
                    rt.anchorMin = (bMin - wMin) / side;
                    rt.anchorMax = (bMin + bSize - wMin) / side;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                }
            }
            if (traceGraphic != null)
            {
                if (!hasResult) traceGraphic.Clear();
                else if (flow) traceGraphic.SetTrace(r, goal, m_TraceTargets, true, wMin, new Vector2(side, side));
                else traceGraphic.SetTrace(r, goal, true, wMin, new Vector2(side, side));
            }
        }

        void FillHistory(MissionResult current)
        {
            string text = null;
            try
            {
                string path = MissionStatsRecorder.JsonlPath;
                if (File.Exists(path)) text = File.ReadAllText(path);
            }
            catch (Exception)
            {
                text = null;
            }

            List<MissionHistoryEntry> entries = null;
            if (current != null)
            {
                try
                {
                    entries = !string.IsNullOrEmpty(current.flow_signature)
                        ? MissionHistory.LoadFlow(text, current.flow_signature, current, k_HistoryCount)
                        : MissionHistory.Load(text, current.SpawnId, current.GoalId, current, k_HistoryCount);
                }
                catch (Exception)
                {
                    entries = null;
                }
            }
            int count = entries != null ? entries.Count : 0;

            if (historyRows != null)
            {
                for (int i = 0; i < historyRows.Length; i++)
                {
                    Text row = historyRows[i];
                    if (row == null) continue;
                    if (i < count)
                    {
                        MissionHistoryEntry e = entries[i];
                        row.color = e.IsCurrent ? k_CurrentRow : k_NormalRow;
                        HudPanelUtil.SetText(row, (e.IsCurrent ? "> " : "  ") + MissionResultFormatter.HistoryRow(e.Result));
                    }
                    else
                    {
                        HudPanelUtil.SetText(row, string.Empty);
                    }
                }
            }

            string note = string.Empty;
            if (count == 0)
                note = string.IsNullOrEmpty(text) ? "No history found" : "No earlier runs for this route or flow";
            HudPanelUtil.SetText(historyNoteText, note);
        }

        // ---- visibility ----

        void SetVisible(bool visible)
        {
            m_Visible = visible;
            if (overlayRoot != null)
            {
                if (overlayRoot != gameObject) overlayRoot.SetActive(visible);
            }
            else
            {
                for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(visible);
            }

            if (visible) HudInput.Block(this);
            else HudInput.Unblock(this);
        }

        // ---- UI events ----

        void WireControls(bool on)
        {
            if (newMissionButton != null)
            {
                newMissionButton.onClick.RemoveListener(NewMission);
                if (on) newMissionButton.onClick.AddListener(NewMission);
            }
            if (freeDriveButton != null)
            {
                freeDriveButton.onClick.RemoveListener(OnFreeDriveClicked);
                if (on) freeDriveButton.onClick.AddListener(OnFreeDriveClicked);
            }
        }

        void NewMission()
        {
            m_ShowPending = false;
            SetVisible(false);
            if (m_Controller != null && m_Controller.State == MissionState.Finished)
                m_Controller.ReturnToSetup();
        }

        void OnFreeDriveClicked()
        {
            if (m_Controller != null) m_Controller.StartFreeDrive(); // the trams chosen in the setup overlay
            m_Dismissed = true;
            SetVisible(false);
        }

        void WarnAboutMissingReferences()
        {
            if (m_WarnedMissing) return;
            m_WarnedMissing = true;
            if (newMissionButton == null || freeDriveButton == null || headingText == null || routeText == null
                || statsText == null || traceGraphic == null)
                Debug.LogWarning("[MissionResultPanel] Some UI references are not assigned; the panel works partially.", this);
            if (overlayRoot != null && (overlayRoot == gameObject || transform.IsChildOf(overlayRoot.transform)))
                Debug.LogWarning("[MissionResultPanel] overlayRoot contains this panel; hiding it would disable the panel and it could never reopen. Make overlayRoot a child.", this);
        }
    }
}
