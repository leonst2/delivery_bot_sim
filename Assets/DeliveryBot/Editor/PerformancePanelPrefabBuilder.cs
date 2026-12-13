using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static DeliveryBot.Editor.HudBuilderUtil;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > Delivery Bot > Build Performance Panel: generates UI/Panels/PerformancePanel.prefab. The card has its own
    /// panel background, so the HUD's PerformanceSlot needs none and nothing is left behind when it is collapsed.
    /// Change the layout here, not in the prefab.
    /// </summary>
    public static class PerformancePanelPrefabBuilder
    {
        public const string PrefabPath = CameraPanelPrefabBuilder.PanelFolder + "/PerformancePanel.prefab";

        /// <summary>Card width in reference pixels (1920x1080).</summary>
        public const float CardWidth = 240f;
        const float k_Padding = Padding;
        const float k_BodyTop = HeaderHeight + 4f;
        const float k_FpsRowHeight = 28f;
        const float k_RowHeight = 20f;
        const float k_RowCount = 4;
        const float k_BottomPad = 8f;
        const float k_ButtonSize = 20f;

        /// <summary>Height with the body shown (header plus body).</summary>
        public const float ExpandedHeight = k_BodyTop + k_FpsRowHeight + 2f + k_RowCount * k_RowHeight + k_BottomPad;
        /// <summary>Height with only the header shown.</summary>
        public const float CollapsedHeight = HeaderHeight + 2f;

        [MenuItem("Tools/Delivery Bot/Build Performance Panel")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(CameraPanelPrefabBuilder.PanelFolder))
                AssetDatabase.CreateFolder("Assets/DeliveryBot/UI", "Panels");

            // CreatePanel needs a parent; the card becomes the prefab root once detached.
            var temp = new GameObject("Temp", typeof(RectTransform));
            GameObject root = null;
            try
            {
                var rect = CreatePanel(temp.transform, "PerformancePanel");
                rect.SetParent(null, false);
                root = rect.gameObject;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
                rect.sizeDelta = new Vector2(CardWidth, ExpandedHeight);
                rect.anchoredPosition = Vector2.zero;

                var panel = root.AddComponent<PerformancePanel>();
                panel.toggleKey = Key.F;
                panel.startCollapsed = false;
                panel.root = rect;
                panel.expandedHeight = ExpandedHeight;
                panel.collapsedHeight = CollapsedHeight;
                panel.expandedLabel = "-";
                panel.collapsedLabel = "+";

                // Header: title with the key hint, collapse button on the right.
                var title = CreateHeader(rect, KeyLabel("Performance", "F"));
                var header = title.transform.parent as RectTransform;
                var button = CreateStyledButton(header, "CollapseButton", "-");
                var br = (RectTransform)button.transform;
                br.anchorMin = br.anchorMax = br.pivot = new Vector2(1, 0.5f);
                br.sizeDelta = new Vector2(k_ButtonSize, k_ButtonSize);
                br.anchoredPosition = new Vector2(-4, 0);
                panel.collapseButton = button;
                panel.collapseLabel = button.GetComponentInChildren<Text>();
                panel.collapseLabel.fontSize = FontSizeBody;
                panel.collapseLabel.fontStyle = FontStyle.Bold;

                // Body: shown or hidden as one object.
                var body = CreateRect("Body", rect);
                body.anchorMin = Vector2.zero;
                body.anchorMax = Vector2.one;
                body.offsetMin = new Vector2(k_Padding, k_BottomPad);
                body.offsetMax = new Vector2(-k_Padding, -k_BodyTop);
                panel.body = body.gameObject;

                // Prominent FPS line: value on the left, frame time on the right.
                var fpsRow = CreateRect("FpsRow", body);
                RowRect(fpsRow, 0f, k_FpsRowHeight);
                panel.fpsText = CreateText(fpsRow, "Fps", "", FontSizeBody + 6, TextAnchor.MiddleLeft);
                panel.fpsText.fontStyle = FontStyle.Bold;
                Stretch(panel.fpsText.rectTransform, Vector2.zero, Vector2.zero);
                panel.frameTimeText = CreateText(fpsRow, "FrameTime", "", FontSizeBody, TextAnchor.MiddleRight);
                panel.frameTimeText.color = DimTextColor;
                Stretch(panel.frameTimeText.rectTransform, Vector2.zero, Vector2.zero);

                float y = k_FpsRowHeight + 2f;
                panel.mainThreadText = LabelRow(body, "MainRow", "Main", ref y);
                panel.renderThreadText = LabelRow(body, "RenderRow", "Render", ref y);
                panel.physicsText = LabelRow(body, "PhysicsRow", "Physics (per step)", ref y);
                panel.cpuText = LabelRow(body, "CpuRow", "CPU (process)", ref y);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                Object.DestroyImmediate(temp);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DeliveryBot] Built {PrefabPath}. Nest it in the HUD's PerformanceSlot.");
        }

        static void RowRect(RectTransform row, float top, float height)
        {
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = new Vector2(1, 1);
            row.pivot = new Vector2(0.5f, 1);
            row.offsetMin = new Vector2(0, -top - height);
            row.offsetMax = new Vector2(0, -top);
        }

        // Dim label on the left, right-aligned value; returns the value Text.
        static Text LabelRow(RectTransform body, string name, string label, ref float y)
        {
            var row = CreateRect(name, body);
            RowRect(row, y, k_RowHeight);
            y += k_RowHeight;
            var l = CreateText(row, "Label", label, FontSizeSmall, TextAnchor.MiddleLeft);
            l.color = DimTextColor;
            Stretch(l.rectTransform, Vector2.zero, Vector2.zero);
            var v = CreateText(row, "Value", "", FontSizeBody, TextAnchor.MiddleRight);
            Stretch(v.rectTransform, Vector2.zero, Vector2.zero);
            return v;
        }
    }
}
