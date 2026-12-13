using System.Diagnostics;
using DeliveryBot.Performance;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// HUD performance card: FPS, frame time, main/render thread time, physics time and process CPU load.
    /// Expanded by default; the header button and the toggle key collapse it to the header bar.
    /// Display only: no ROS, physics or SimRandom. Unwired references are skipped.
    /// Process CPU in the Editor is the whole Editor process, not just the sim.
    /// Built by the PerformancePanel prefab builder.
    /// </summary>
    public class PerformancePanel : MonoBehaviour
    {
        // Physics step marker, checked against ProfilerRecorderHandle.GetAvailable in Unity 6.3 (6000.3.26f1):
        // "Physics.Simulate" (category Physics) exists. "Physics.Processing" does not; "FixedUpdate.PhysicsFixedUpdate"
        // exists in the PlayerLoop category but also includes the FixedUpdate scripts.
        const string k_PhysicsMarker = "Physics.Simulate";
        const float k_TextInterval = 0.25f;   // s between text refreshes (4 Hz)
        const float k_CpuInterval = 0.5f;     // s between process CPU samples (2 Hz)
        const double k_Alpha = 0.1;           // weight of a new per-frame sample
        const double k_CpuAlpha = 0.5;
        const double k_NsToMs = 1e-6;

        [Header("Collapse")]
        public Key toggleKey = Key.F;
        public bool startCollapsed;
        public RectTransform root;
        public GameObject body;
        public Button collapseButton;
        public Text collapseLabel;
        public float expandedHeight = 150f;
        public float collapsedHeight = 28f;
        public string expandedLabel = "-";
        public string collapsedLabel = "+";

        [Header("Values")]
        public Text fpsText;
        public Text frameTimeText;
        public Text mainThreadText;
        public Text renderThreadText;
        public Text physicsText;
        public Text cpuText;

        SmoothedValue m_Frame, m_Main, m_Render, m_Physics, m_Cpu;
        ProfilerRecorder m_MainRecorder, m_RenderRecorder, m_PhysicsRecorder;
        Process m_Process;
        Stopwatch m_Clock;
        double m_LastCpuSeconds;
        double m_LastWallSeconds;
        float m_NextCpu;
        float m_NextText;
        bool m_Collapsed;
        bool m_CpuFailed;

        void Awake()
        {
            HudPanelUtil.HideSlotPlaceholder(transform);
            HudPanelUtil.EnsureEventSystem();
            if (collapseButton != null) collapseButton.onClick.AddListener(Toggle);
            m_Collapsed = startCollapsed;
            ApplyCollapsed();
        }

        void OnEnable()
        {
            m_MainRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            // Unity 6.3 has no "Render Thread" counter; the render-thread time comes from the frame timing counter
            // (category Render, filled by FrameTimingManager, which is active in the Editor).
            m_RenderRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Render Thread Frame Time");
            m_PhysicsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Physics, k_PhysicsMarker);
            m_Frame.Reset();
            m_Main.Reset();
            m_Render.Reset();
            m_Physics.Reset();
            m_Cpu.Reset();
            m_NextCpu = 0f;
            m_NextText = 0f;
            StartCpuSampling();
        }

        void OnDisable()
        {
            m_MainRecorder.Dispose();
            m_RenderRecorder.Dispose();
            m_PhysicsRecorder.Dispose();
            m_Process?.Dispose();
            m_Process = null;
        }

        void Update()
        {
            var keyboard = HudInput.KeyboardBlocked ? null : Keyboard.current;
            if (keyboard != null && keyboard[toggleKey].wasPressedThisFrame) Toggle();

            float dt = Time.unscaledDeltaTime;
            if (dt > 0f) m_Frame.Add(dt * 1000.0, k_Alpha);
            AddRecorder(ref m_Main, m_MainRecorder);
            AddRecorder(ref m_Render, m_RenderRecorder);
            AddPerCall(ref m_Physics, m_PhysicsRecorder);

            float now = Time.unscaledTime;
            if (now >= m_NextCpu)
            {
                m_NextCpu = now + k_CpuInterval;
                SampleCpu();
            }

            if (m_Collapsed || now < m_NextText) return;
            m_NextText = now + k_TextInterval;
            RefreshText();
        }

        public void Toggle()
        {
            m_Collapsed = !m_Collapsed;
            ApplyCollapsed();
            m_NextText = 0f;
        }

        void ApplyCollapsed()
        {
            if (body != null) body.SetActive(!m_Collapsed);
            if (root != null) root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, m_Collapsed ? collapsedHeight : expandedHeight);
            HudPanelUtil.SetText(collapseLabel, m_Collapsed ? collapsedLabel : expandedLabel);
        }

        // Frames without a physics step report 0, so only positive samples are averaged.
        static void AddRecorder(ref SmoothedValue value, ProfilerRecorder recorder)
        {
            if (!recorder.Valid) return;
            long ns = recorder.LastValue;
            if (ns > 0) value.Add(ns * k_NsToMs, k_Alpha);
        }

        /// <summary>Like AddRecorder, but divides the frame's total by the marker's call count, so a frame with two
        /// physics steps reports the time of one step. Frames without a step (count 0) are skipped.</summary>
        static void AddPerCall(ref SmoothedValue value, ProfilerRecorder recorder)
        {
            if (!recorder.Valid || recorder.Count == 0) return;
            var sample = recorder.GetSample(recorder.Count - 1);
            if (sample.Value > 0 && sample.Count > 0) value.Add(sample.Value * k_NsToMs / sample.Count, k_Alpha);
        }

        void StartCpuSampling()
        {
            m_CpuFailed = false;
            try
            {
                m_Process = Process.GetCurrentProcess();
                m_Clock = Stopwatch.StartNew();
                m_LastCpuSeconds = m_Process.TotalProcessorTime.TotalSeconds;
                m_LastWallSeconds = 0.0;
            }
            catch (System.Exception)
            {
                m_Process = null;
                m_CpuFailed = true;
            }
        }

        void SampleCpu()
        {
            if (m_Process == null || m_CpuFailed) return;
            try
            {
                m_Process.Refresh();
                double cpu = m_Process.TotalProcessorTime.TotalSeconds;
                double wall = m_Clock.Elapsed.TotalSeconds;
                if (PerformanceMetrics.TryComputeCpuPercent(cpu - m_LastCpuSeconds, wall - m_LastWallSeconds,
                        System.Environment.ProcessorCount, out double percent))
                {
                    m_Cpu.Add(percent, k_CpuAlpha);
                }
                m_LastCpuSeconds = cpu;
                m_LastWallSeconds = wall;
            }
            catch (System.Exception)
            {
                m_CpuFailed = true;
            }
        }

        void RefreshText()
        {
            bool hasFrame = m_Frame.HasValue && m_Frame.Value > 0.0;
            HudPanelUtil.SetText(fpsText, PerformanceFormat.Fps(hasFrame ? 1000.0 / m_Frame.Value : 0.0, hasFrame));
            HudPanelUtil.SetText(frameTimeText, PerformanceFormat.Milliseconds(m_Frame.Value, m_Frame.HasValue));
            HudPanelUtil.SetText(mainThreadText, PerformanceFormat.Milliseconds(m_Main.Value, m_Main.HasValue));
            HudPanelUtil.SetText(renderThreadText, PerformanceFormat.Milliseconds(m_Render.Value, m_Render.HasValue));
            HudPanelUtil.SetText(physicsText, PerformanceFormat.Milliseconds(m_Physics.Value, m_Physics.HasValue));
            HudPanelUtil.SetText(cpuText, PerformanceFormat.Percent(m_Cpu.Value, m_Cpu.HasValue));
        }
    }
}
