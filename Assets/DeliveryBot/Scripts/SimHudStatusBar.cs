using System.Collections.Generic;
using DeliveryBot.Hud;
using RosMessageTypes.DeliveryBotInterfaces;
using RosMessageTypes.Diagnostic;
using RosMessageTypes.Std;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot
{
    public class SimHudStatusBar : MonoBehaviour
    {
        const string k_GridStepTopic = "/grid_step/state";
        const string k_SafetyPlaceholder = "Safety: waiting for /safety/state";
        const string k_HealthPlaceholder = "Stack: waiting for /health";
        const string k_SafetyTopic = "/safety/state";
        const string k_HealthTopic = "/health";
        const string k_HealthStale = "Stack: no /health";

        // Same palette as the LiDAR panel's stop zone.
        static readonly Color s_Ok = new Color(0.3f, 0.9f, 0.4f, 1f);
        static readonly Color s_Warn = new Color(1f, 0.75f, 0.2f, 1f);
        static readonly Color s_Error = new Color(1f, 0.2f, 0.2f, 1f);

        [SerializeField] Text m_ConnectionText;
        [SerializeField] Text m_GridStepText;
        [SerializeField] Text m_SafetyText;
        [SerializeField] Text m_HealthText;

        ROSConnection m_Ros;
        Color m_SafetyNeutral = Color.white;
        Color m_HealthNeutral = Color.white;
        readonly List<HealthEntry> m_Entries = new List<HealthEntry>();
        string m_SafetyRaw;
        string m_HealthSummary;
        HealthClass m_HealthClass;
        double m_LastHealthTime;
        bool m_HealthSeen;
        bool m_HealthIsStale;
        int m_ConnectionShown = -1; // -1 unset, 0 disconnected, 1 connected
        bool? m_GridFailedShown;

        public void SetStatusTextReferences(Text connection, Text gridStep, Text safety, Text health)
        {
            m_ConnectionText = connection;
            m_GridStepText = gridStep;
            m_SafetyText = safety;
            m_HealthText = health;
        }

        void Start()
        {
            m_Ros = ROSConnection.GetOrCreateInstance();
            m_Ros.Subscribe<GridStepStateMsg>(k_GridStepTopic, OnGridStepState);
            m_Ros.Subscribe<StringMsg>(k_SafetyTopic, OnSafetyState);
            m_Ros.Subscribe<DiagnosticArrayMsg>(k_HealthTopic, OnHealth);
            if (m_SafetyText != null) m_SafetyNeutral = m_SafetyText.color;
            if (m_HealthText != null) m_HealthNeutral = m_HealthText.color;

            // Waiting for the first message: yellow until a state arrives.
            if (m_GridStepText != null) m_GridStepText.color = s_Warn;
            if (m_SafetyText != null) m_SafetyText.color = s_Warn;
            if (m_HealthText != null) m_HealthText.color = s_Warn;
        }

        void Update()
        {
            int connected = RosBridgeStatus.IsConnected ? 1 : 0;
            if (connected != m_ConnectionShown)
            {
                m_ConnectionShown = connected;
                m_ConnectionText.text = connected == 1 ? "ROS: Connected" : "ROS: Disconnected";
                m_ConnectionText.color = connected == 1 ? s_Ok : s_Error;
            }

            if (m_HealthSeen && !m_HealthIsStale
                && StackHealth.IsStale(m_LastHealthTime, Time.realtimeSinceStartupAsDouble))
            {
                m_HealthIsStale = true;
                m_HealthText.text = k_HealthStale;
                m_HealthText.color = s_Error;
            }
        }

        void OnSafetyState(StringMsg message)
        {
            string raw = message.data ?? string.Empty;
            if (raw == m_SafetyRaw) return;
            m_SafetyRaw = raw;
            string text = SafetyState.Format(raw, k_SafetyPlaceholder);
            m_SafetyText.text = text;
            if (ReferenceEquals(text, k_SafetyPlaceholder))
            {
                m_SafetyText.color = s_Warn;
                return;
            }
            switch (SafetyState.Classify(raw))
            {
                case SafetyClass.Ok: m_SafetyText.color = s_Ok; break;
                case SafetyClass.Slow: m_SafetyText.color = s_Warn; break;
                case SafetyClass.Stop: m_SafetyText.color = s_Error; break;
                default: m_SafetyText.color = m_SafetyNeutral; break;
            }
        }

        void OnHealth(DiagnosticArrayMsg message)
        {
            m_LastHealthTime = Time.realtimeSinceStartupAsDouble;
            m_HealthSeen = true;

            m_Entries.Clear();
            var status = message.status;
            if (status != null)
            {
                for (int i = 0; i < status.Length; i++)
                    m_Entries.Add(new HealthEntry(status[i].level, status[i].name, status[i].message));
            }

            string summary = StackHealth.Summarize(m_Entries, out HealthClass severity);
            if (!m_HealthIsStale && summary == m_HealthSummary && severity == m_HealthClass) return;
            m_HealthIsStale = false;
            m_HealthSummary = summary;
            m_HealthClass = severity;
            m_HealthText.text = "Stack: " + summary;
            switch (severity)
            {
                case HealthClass.Ok: m_HealthText.color = s_Ok; break;
                case HealthClass.Warn: m_HealthText.color = s_Warn; break;
                case HealthClass.Error: m_HealthText.color = s_Error; break;
                default: m_HealthText.color = m_HealthNeutral; break;
            }
        }

        void OnGridStepState(GridStepStateMsg message)
        {
            string stateName = string.IsNullOrEmpty(message.state_name)
                ? "UNKNOWN"
                : message.state_name;
            m_GridStepText.text = string.Format(
                "Grid: {0} | Step {1} | Replans {2} | Yields {3}",
                stateName,
                message.step_index,
                message.replans,
                message.yields);

            bool failed = message.state == GridStepStateMsg.FAILED;
            if (m_GridFailedShown != failed)
            {
                m_GridFailedShown = failed;
                m_GridStepText.color = failed ? s_Error : s_Ok;
            }
        }
    }
}
