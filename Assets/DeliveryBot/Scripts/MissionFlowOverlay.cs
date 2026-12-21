using System.Collections.Generic;
using DeliveryBot.Minimap;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// The targets of a brick flow on a map: the start (green, "S"), the numbered targets in order, lines between them,
    /// the current target highlighted and finished ones dimmed. Create it as a child of a map rect that is stretched over
    /// the map (see <see cref="Create"/>); it maps points through <see cref="View"/> like
    /// <see cref="MinimapMarkerGraphic"/>. Discs and lines are one UI mesh (at most <see cref="MaxTargets"/> + 1 points,
    /// a few thousand vertices, far below the 65,000 vertex limit of one UI mesh), the numbers are pooled
    /// <see cref="Text"/> children. Nothing allocates per frame: the mesh and the labels are rebuilt only when the data or the
    /// view changed.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class MissionFlowOverlay : MaskableGraphic
    {
        /// <summary>Targets drawn at most (the flow limit is lower, this only bounds the pools).</summary>
        public const int MaxTargets = 32;

        const int k_CircleSegments = 20;

        [Header("Sizes (canvas units)")]
        public float markerRadius = 8f;
        public float currentRadiusScale = 1.4f;
        public float lineWidth = 1.5f;
        public int fontSize = 11;

        [Header("Colours")]
        public Color startColor = new Color(0.2f, 0.85f, 0.35f, 1f);
        public Color pendingColor = new Color(0.95f, 0.65f, 0.15f, 1f);
        public Color currentColor = new Color(1f, 0.25f, 0.2f, 1f);
        public Color doneColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
        public Color lineColor = new Color(1f, 1f, 1f, 0.5f);

        MinimapView m_View = new MinimapView(new Vector2(-50, -50), new Vector2(100, 100));
        readonly Vector2[] m_Targets = new Vector2[MaxTargets];
        readonly int[] m_TargetNumbers = new int[MaxTargets]; // label of each target (the brick number)
        int m_TargetCount;
        Vector2 m_Start;
        bool m_HasStart;
        int m_Current = -1;
        bool m_Dirty = true;
        Rect m_LayoutRect;
        readonly List<Text> m_Labels = new List<Text>();
        static readonly string[] s_Numbers = BuildNumbers();

        static string[] BuildNumbers()
        {
            var numbers = new string[MaxTargets + 1];
            for (int i = 0; i < numbers.Length; i++) numbers[i] = i.ToString();
            return numbers;
        }

        /// <summary>The map window the points are drawn in.</summary>
        public MinimapView View
        {
            get => m_View;
            set
            {
                if (m_View.min == value.min && m_View.size == value.size) return;
                m_View = value;
                m_Dirty = true;
            }
        }

        public int TargetCount => m_TargetCount;
        public int Current => m_Current;

        /// <summary>
        /// Creates an overlay as a child of <paramref name="mapRect"/>, stretched over it, that does not take clicks.
        /// </summary>
        public static MissionFlowOverlay Create(RectTransform mapRect)
        {
            var go = new GameObject("MissionFlowOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(MissionFlowOverlay));
            var rect = (RectTransform)go.transform;
            rect.SetParent(mapRect, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var overlay = go.GetComponent<MissionFlowOverlay>();
            overlay.raycastTarget = false;
            return overlay;
        }

        /// <summary>
        /// Sets what is drawn. <paramref name="current"/> is the index of the running target (-1 none; the count or more
        /// means all are finished): earlier targets are dimmed, the current one is highlighted. Copies the points.
        /// </summary>
        public void SetPath(bool hasStart, Vector2 start, IReadOnlyList<Vector2> targets, int current)
        {
            SetPath(hasStart, start, targets, null, current);
        }

        /// <summary>
        /// Like the overload without numbers, but each target is labelled with <paramref name="numbers"/>[i] (the
        /// brick number, so a target reads the same on every map). A null list, or a missing entry, numbers the targets 1, 2, ...
        /// </summary>
        public void SetPath(bool hasStart, Vector2 start, IReadOnlyList<Vector2> targets, IReadOnlyList<int> numbers,
            int current)
        {
            int count = targets == null ? 0 : Mathf.Min(targets.Count, MaxTargets);
            bool changed = hasStart != m_HasStart || (hasStart && start != m_Start) || count != m_TargetCount ||
                           current != m_Current;
            for (int i = 0; i < count; i++)
            {
                int number = numbers != null && i < numbers.Count ? numbers[i] : i + 1;
                if (m_Targets[i] != targets[i] || m_TargetNumbers[i] != number) changed = true;
                m_Targets[i] = targets[i];
                m_TargetNumbers[i] = number;
            }
            if (!changed) return;
            m_HasStart = hasStart;
            m_Start = start;
            m_TargetCount = count;
            m_Current = current;
            m_Dirty = true;
        }

        public void Clear()
        {
            if (!m_HasStart && m_TargetCount == 0) return;
            m_HasStart = false;
            m_TargetCount = 0;
            m_Current = -1;
            m_Dirty = true;
        }

        void LateUpdate()
        {
            if (!m_Dirty) return;
            m_Dirty = false;
            SetVerticesDirty();
            UpdateLabels();
        }

        Vector2 ToLocal(Vector2 map)
        {
            Vector2 n = m_View.MapToNormalized(map);
            return new Vector2(m_LayoutRect.xMin + n.x * m_LayoutRect.width, m_LayoutRect.yMin + n.y * m_LayoutRect.height);
        }

        float RadiusOf(int target) => target == m_Current ? markerRadius * currentRadiusScale : markerRadius;

        Color ColorOf(int target) => target == m_Current ? currentColor : target < m_Current ? doneColor : pendingColor;

        void UpdateLabels()
        {
            m_LayoutRect = GetPixelAdjustedRect();
            int needed = m_TargetCount + (m_HasStart ? 1 : 0);
            while (m_Labels.Count < needed) m_Labels.Add(CreateLabel());
            int slot = 0;
            if (m_HasStart) PlaceLabel(m_Labels[slot++], m_Start, "S");
            for (int i = 0; i < m_TargetCount; i++) PlaceLabel(m_Labels[slot++], m_Targets[i], NumberText(m_TargetNumbers[i]));
            for (; slot < m_Labels.Count; slot++)
                if (m_Labels[slot].gameObject.activeSelf) m_Labels[slot].gameObject.SetActive(false);
        }

        static string NumberText(int n)
        {
            return n >= 0 && n < s_Numbers.Length ? s_Numbers[n] : n.ToString();
        }

        void PlaceLabel(Text label, Vector2 map, string value)
        {
            if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
            HudPanelUtil.SetText(label, value);
            label.fontSize = fontSize;
            ((RectTransform)label.transform).anchoredPosition = ToLocal(map);
        }

        Text CreateLabel()
        {
            var go = new GameObject("Number", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            // Anchored at the overlay's pivot, so anchoredPosition equals the local point the mesh uses.
            rect.anchorMin = rect.anchorMax = ((RectTransform)transform).pivot;
            rect.sizeDelta = new Vector2(24f, 24f);
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.alignment = TextAnchor.MiddleCenter;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            m_Dirty = true;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            m_LayoutRect = GetPixelAdjustedRect();
            if (m_LayoutRect.width <= 0f || m_LayoutRect.height <= 0f) return;

            Color32 line = lineColor;
            Vector2 prev = default;
            bool hasPrev = false;
            if (m_HasStart)
            {
                prev = ToLocal(m_Start);
                hasPrev = true;
            }
            for (int i = 0; i < m_TargetCount; i++)
            {
                Vector2 p = ToLocal(m_Targets[i]);
                if (hasPrev) AddLine(vh, prev, p, lineWidth, line);
                prev = p;
                hasPrev = true;
            }

            if (m_HasStart) AddDisc(vh, ToLocal(m_Start), markerRadius, startColor);
            for (int i = 0; i < m_TargetCount; i++)
                AddDisc(vh, ToLocal(m_Targets[i]), RadiusOf(i), ColorOf(i));
        }

        static void AddDisc(VertexHelper vh, Vector2 centre, float radius, Color32 color)
        {
            int i0 = vh.currentVertCount;
            vh.AddVert(centre, color, Vector4.zero);
            for (int k = 0; k < k_CircleSegments; k++)
            {
                float a = k * 2f * Mathf.PI / k_CircleSegments;
                vh.AddVert(centre + radius * new Vector2(Mathf.Cos(a), Mathf.Sin(a)), color, Vector4.zero);
            }
            for (int k = 0; k < k_CircleSegments; k++)
                vh.AddTriangle(i0, i0 + 1 + k, i0 + 1 + (k + 1) % k_CircleSegments);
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
    }
}
