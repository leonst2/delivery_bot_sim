using DeliveryBot.Locations;
using DeliveryBot.Mission;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// The running flow in the HUD (delivery_bot_core#22): a read-only <see cref="FlowBrickStrip"/> that shows the
    /// bricks of the flow the <see cref="MissionController"/> is running, the current brick highlighted and every brick's
    /// status from the latest <c>/mission/state</c> document. It is shown only while a flow with several bricks runs
    /// (a one-brick flow is the old spawn to goal mission and needs no strip). It never reads the keyboard and its
    /// graphics take no pointer events. <see cref="panelRoot"/> is a child that is shown and hidden, so this component
    /// keeps running while the strip is hidden.
    /// </summary>
    public class MissionFlowHud : MonoBehaviour
    {
        const float k_FindInterval = 0.5f;

        [SerializeField] public FlowBrickStrip strip;
        [Tooltip("The shown/hidden panel; a child of this object.")]
        [SerializeField] public GameObject panelRoot;

        MissionController m_Controller;
        MissionFlow m_Bound;
        float m_NextFind;

        /// <summary>The strip is currently shown.</summary>
        public bool IsShown => panelRoot != null && panelRoot.activeSelf;

        void Awake()
        {
            if (strip != null)
            {
                strip.ReadOnly = true;
                strip.TargetLabeler = TargetLabel;
            }
            SetShown(false);
        }

        void Update()
        {
            if (m_Controller == null)
            {
                if (Time.unscaledTime < m_NextFind) return;
                m_NextFind = Time.unscaledTime + k_FindInterval;
                m_Controller = FindFirstObjectByType<MissionController>();
                if (m_Controller == null) return;
            }

            MissionFlow flow = m_Controller.IsFlowRunning && m_Controller.HasRequest ? m_Controller.CurrentRequest.Flow : null;
            bool show = flow != null && flow.Count > 1;
            if (show)
            {
                if (flow != m_Bound)
                {
                    m_Bound = flow;
                    if (strip != null) strip.Bind(flow);
                }
                if (strip != null) strip.SetState(m_Controller.FlowDoc);
            }
            else if (m_Bound != null)
            {
                m_Bound = null;
                if (strip != null)
                {
                    strip.SetState(null);
                    strip.Bind(null);
                }
            }
            SetShown(show);
        }

        void SetShown(bool shown)
        {
            if (panelRoot != null && panelRoot.activeSelf != shown) panelRoot.SetActive(shown);
        }

        static string TargetLabel(string id)
        {
            if (MapLocationId.IsMapId(id) && MapLocationId.TryParse(id, out Vector2 position, out _))
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:0.#}, {1:0.#})", position.x, position.y);
            var locations = SimLocations.Current;
            return locations != null && locations.TryGet(id, out SimLocation location) ? location.displayName : id;
        }
    }
}
