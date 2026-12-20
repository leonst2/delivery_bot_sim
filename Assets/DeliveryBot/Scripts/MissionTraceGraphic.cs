using System.Collections.Generic;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>One flow target of a result trace: map position and the leg status ("succeeded", "failed", "skipped", ...).</summary>
    public struct TraceTarget
    {
        public Vector2 position;
        public string status;

        /// <summary>Label of the target (the brick number); 0 numbers it by its order.</summary>
        public int number;

        public TraceTarget(Vector2 position, string status, int number = 0)
        {
            this.position = position;
            this.status = status;
            this.number = number;
        }
    }

    /// <summary>
    /// Draws a finished mission's trace into its own rect: the straight start-goal line (dashed, faint), the driven
    /// polyline, a start marker (square) and a goal marker (diamond). One UI mesh, rebuilt only when data is set.
    /// <para>
    /// With several targets (a flow, see <see cref="SetTrace(MissionResult, Vector2, IReadOnlyList{TraceTarget}, bool, Vector2, Vector2)"/>)
    /// the start-goal line is replaced by dashed connectors start -> 1 -> 2 ... coloured by the leg status and a
    /// diamond per target. The numbers (S, 1..n) come from a <see cref="MissionFlowOverlay"/> child that is created
    /// on first use and only draws numbers (its discs and lines are transparent), so this graphic stays one mesh.
    /// The numbers need a map window; without one they are hidden.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class MissionTraceGraphic : MaskableGraphic
    {
        [Header("Style (canvas units)")]
        public float trajectoryWidth = 3f;
        public float straightLineWidth = 1.5f;
        public float markerSize = 12f;
        [Tooltip("Margin around the content when no map window is given, as a fraction of the larger content extent.")]
        public float fitMargin = 0.08f;
        public float dashLength = 8f;
        public float dashGap = 6f;

        public Color trajectoryColor = new Color(0.2f, 0.85f, 1f, 1f);
        public Color straightLineColor = new Color(1f, 1f, 1f, 0.4f);
        public Color startColor = new Color(0.3f, 1f, 0.4f, 1f);
        public Color goalColor = new Color(1f, 0.8f, 0.15f, 1f);
        public Color succeededColor = new Color(0.3f, 1f, 0.4f, 0.9f);
        public Color failedColor = new Color(1f, 0.3f, 0.25f, 0.9f);
        public Color skippedColor = new Color(0.6f, 0.6f, 0.6f, 0.8f);

        // The trajectory is thinned before drawing (#121): one UI mesh holds at most 65,000 vertices, a segment takes 4.
        const float k_MinSpacing = 1f; // canvas units
        const int k_MaxPoints = 12001;

        MissionResult m_Result;
        Vector2[] m_Local = System.Array.Empty<Vector2>();   // reused: the trajectory in canvas units
        Vector2[] m_Thinned = System.Array.Empty<Vector2>(); // reused: the thinned trajectory
        Vector2 m_Goal;
        bool m_HasWindow;
        Vector2 m_WindowMin;
        Vector2 m_WindowSize;
        readonly List<TraceTarget> m_Targets = new List<TraceTarget>(); // flow targets (copied); empty = classic look
        readonly List<Vector2> m_TargetPositions = new List<Vector2>(MissionFlowOverlay.MaxTargets);
        readonly List<int> m_TargetNumbers = new List<int>(MissionFlowOverlay.MaxTargets);
        MissionFlowOverlay m_Numbers;

        /// <summary>
        /// Sets the data. <paramref name="goal"/> is the goal's map x/y. With <paramref name="hasWindow"/> the map
        /// window (min corner and size in m) is used; otherwise the content is fitted to this graphic's rect.
        /// </summary>
        public void SetTrace(MissionResult result, Vector2 goal, bool hasWindow = false,
            Vector2 windowMin = default, Vector2 windowSize = default)
        {
            m_Result = result;
            m_Goal = goal;
            m_HasWindow = hasWindow;
            m_WindowMin = windowMin;
            m_WindowSize = windowSize;
            m_Targets.Clear();
            RefreshNumbers();
            SetVerticesDirty();
        }

        /// <summary>
        /// Sets the data of a flow result. <paramref name="targets"/> are the leg targets in order (copied). With more
        /// than one target the connectors and numbered markers are drawn (without a window a square one is derived); with one or none the classic start-goal look
        /// is used (<paramref name="goal"/>, or the single target when <paramref name="targets"/> has one).
        /// </summary>
        public void SetTrace(MissionResult result, Vector2 goal, IReadOnlyList<TraceTarget> targets,
            bool hasWindow = false, Vector2 windowMin = default, Vector2 windowSize = default)
        {
            m_Result = result;
            m_HasWindow = hasWindow;
            m_WindowMin = windowMin;
            m_WindowSize = windowSize;
            m_Targets.Clear();
            if (targets != null)
            {
                int n = Mathf.Min(targets.Count, MissionFlowOverlay.MaxTargets);
                for (int i = 0; i < n; i++) m_Targets.Add(targets[i]);
            }
            m_Goal = m_Targets.Count == 1 ? m_Targets[0].position : goal;
            if (Multi && !m_HasWindow)
            {
                // No window given: use a square one around the route (assumes a roughly square rect).
                m_TargetPositions.Clear();
                for (int i = 0; i < m_Targets.Count; i++) m_TargetPositions.Add(m_Targets[i].position);
                MissionTraceGeometry.SquareWindow(result != null ? result.trajectory : null, m_TargetPositions,
                    fitMargin, 1f, out Vector2 min, out float side);
                m_HasWindow = true;
                m_WindowMin = min;
                m_WindowSize = new Vector2(side, side);
            }
            RefreshNumbers();
            SetVerticesDirty();
        }

        bool Multi => m_Targets.Count > 1;

        // The numbers overlay: created lazily, hidden unless several targets and a window are set.
        void RefreshNumbers()
        {
            if (!(Multi && m_HasWindow && m_Result != null))
            {
                if (m_Numbers != null) m_Numbers.Clear();
                return;
            }
            if (m_Numbers == null)
            {
                m_Numbers = MissionFlowOverlay.Create(rectTransform);
                Color none = new Color(0f, 0f, 0f, 0f);
                m_Numbers.startColor = none;
                m_Numbers.pendingColor = none;
                m_Numbers.currentColor = none;
                m_Numbers.doneColor = none;
                m_Numbers.lineColor = none;
            }
            m_TargetPositions.Clear();
            m_TargetNumbers.Clear();
            for (int i = 0; i < m_Targets.Count; i++)
            {
                m_TargetPositions.Add(m_Targets[i].position);
                m_TargetNumbers.Add(m_Targets[i].number > 0 ? m_Targets[i].number : i + 1);
            }
            m_Numbers.View = new MinimapView(m_WindowMin, m_WindowSize);
            bool hasStart = m_Result.trajectory != null && m_Result.trajectory.Count > 0;
            Vector2 start = hasStart ? new Vector2(m_Result.trajectory[0].x, m_Result.trajectory[0].y) : Vector2.zero;
            m_Numbers.SetPath(hasStart, start, m_TargetPositions, m_TargetNumbers, -1);
        }

        /// <summary>Clears the drawing.</summary>
        public void Clear()
        {
            m_Result = null;
            m_Targets.Clear();
            if (m_Numbers != null) m_Numbers.Clear();
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (m_Result == null) return;
            Rect rect = GetPixelAdjustedRect();
            if (!(rect.width > 0f) || !(rect.height > 0f)) return;

            bool multi = Multi;
            TraceLayout layout;
            if (m_HasWindow)
            {
                layout = MissionTraceGeometry.MapToWindow(m_Result.trajectory, m_Goal,
                    m_WindowMin.x, m_WindowMin.y, m_WindowSize.x, m_WindowSize.y);
            }
            else
            {
                layout = MissionTraceGeometry.FitToContent(m_Result.trajectory, m_Goal, fitMargin, rect.width / rect.height);
            }

            Vector2 start = ToUi(layout.start, rect);
            Vector2 goal = ToUi(layout.goal, rect);

            if (!multi) AddDashedLine(vh, start, goal, straightLineWidth, straightLineColor);

            if (layout.points != null && layout.points.Count > 1)
            {
                int count = layout.points.Count;
                if (m_Local.Length < count) m_Local = new Vector2[Mathf.NextPowerOfTwo(count)];
                for (int i = 0; i < count; i++) m_Local[i] = ToUi(layout.points[i], rect);
                int n = PolylineThinning.Thin(m_Local, count, k_MinSpacing, k_MaxPoints, ref m_Thinned);
                for (int i = 1; i < n; i++)
                    AddLine(vh, m_Thinned[i - 1], m_Thinned[i], trajectoryWidth, trajectoryColor);
            }

            AddQuad(vh, start, markerSize, startColor);
            if (!multi)
            {
                AddDiamond(vh, goal, markerSize * 1.3f, goalColor);
                return;
            }

            // Flow: connectors start -> 1 -> 2 ... and a diamond per target, coloured by the leg status.
            Vector2 prev = start;
            for (int i = 0; i < m_Targets.Count; i++)
            {
                Vector2 p = ToUi(MissionTraceGeometry.ToNormalized(m_Targets[i].position, m_WindowMin, m_WindowSize), rect);
                Color c = StatusColor(m_Targets[i].status);
                AddDashedLine(vh, prev, p, straightLineWidth * 1.5f, c);
                AddDiamond(vh, p, markerSize * 1.3f, c);
                prev = p;
            }
        }

        Color StatusColor(string status)
        {
            switch (status)
            {
                case "succeeded": return succeededColor;
                case "failed": return failedColor;
                case "skipped":
                case "cancelled": return skippedColor;
                default: return straightLineColor;
            }
        }

        static Vector2 ToUi(Vector2 n, Rect rect)
        {
            return new Vector2(rect.xMin + n.x * rect.width, rect.yMin + n.y * rect.height);
        }

        void AddDashedLine(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 color)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            float dash = Mathf.Max(dashLength, 1f);
            float period = dash + Mathf.Max(dashGap, 0f);
            Vector2 dir = d / len;
            for (float t = 0f; t < len; t += period)
                AddLine(vh, a + dir * t, a + dir * Mathf.Min(t + dash, len), width, color);
        }

        static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 color)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector2 n = new Vector2(-d.y, d.x) * (0.5f * width / len);
            int i = vh.currentVertCount;
            vh.AddVert(a - n, color, Vector4.zero);
            vh.AddVert(a + n, color, Vector4.zero);
            vh.AddVert(b + n, color, Vector4.zero);
            vh.AddVert(b - n, color, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }

        static void AddQuad(VertexHelper vh, Vector2 c, float size, Color32 color)
        {
            float h = 0.5f * size;
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(c.x - h, c.y - h), color, Vector4.zero);
            vh.AddVert(new Vector3(c.x - h, c.y + h), color, Vector4.zero);
            vh.AddVert(new Vector3(c.x + h, c.y + h), color, Vector4.zero);
            vh.AddVert(new Vector3(c.x + h, c.y - h), color, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }

        static void AddDiamond(VertexHelper vh, Vector2 c, float size, Color32 color)
        {
            float h = 0.5f * size;
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(c.x - h, c.y), color, Vector4.zero);
            vh.AddVert(new Vector3(c.x, c.y + h), color, Vector4.zero);
            vh.AddVert(new Vector3(c.x + h, c.y), color, Vector4.zero);
            vh.AddVert(new Vector3(c.x, c.y - h), color, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
