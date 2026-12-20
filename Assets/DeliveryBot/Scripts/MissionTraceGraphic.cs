using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// Draws a finished mission's trace into its own rect: the straight start-goal line (dashed, faint), the driven
    /// polyline, a start marker (square) and a goal marker (diamond). One UI mesh, rebuilt only when data is set.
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
            SetVerticesDirty();
        }

        /// <summary>Clears the drawing.</summary>
        public void Clear()
        {
            m_Result = null;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (m_Result == null) return;
            Rect rect = GetPixelAdjustedRect();
            if (!(rect.width > 0f) || !(rect.height > 0f)) return;

            TraceLayout layout = m_HasWindow
                ? MissionTraceGeometry.MapToWindow(m_Result.trajectory, m_Goal,
                    m_WindowMin.x, m_WindowMin.y, m_WindowSize.x, m_WindowSize.y)
                : MissionTraceGeometry.FitToContent(m_Result.trajectory, m_Goal, fitMargin, rect.width / rect.height);

            Vector2 start = ToUi(layout.start, rect);
            Vector2 goal = ToUi(layout.goal, rect);

            AddDashedLine(vh, start, goal, straightLineWidth, straightLineColor);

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
            AddDiamond(vh, goal, markerSize * 1.3f, goalColor);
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
