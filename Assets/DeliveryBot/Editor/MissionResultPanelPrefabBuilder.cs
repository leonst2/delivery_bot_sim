using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static DeliveryBot.Editor.HudBuilderUtil;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > Delivery Bot > Build Mission Result Panel: generates UI/Panels/MissionResultPanel.prefab (issue #56). The
    /// panel goes into the HUD's OverlaySlot; Build Sim HUD nests it there automatically. The component sits on the root;
    /// the child Overlay (dimmed full-screen backdrop plus the centered window) is what the panel shows and hides.
    /// Change the layout here, not in the prefab.
    /// </summary>
    public static class MissionResultPanelPrefabBuilder
    {
        public const string PrefabPath = CameraPanelPrefabBuilder.PanelFolder + "/MissionResultPanel.prefab";
        const float k_WindowWidth = 1000f;
        const float k_WindowHeight = 760f;
        const float k_Padding = 3f * Padding;
        const float k_ColumnGap = 30f;
        const int k_HistoryRows = 5;
        const int k_LegRows = 8;
        const float k_BackdropAlpha = 0.7f;

        static readonly Color k_Dim = DimTextColor;
        [MenuItem("Tools/Delivery Bot/Build Mission Result Panel")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(CameraPanelPrefabBuilder.PanelFolder))
                AssetDatabase.CreateFolder("Assets/DeliveryBot/UI", "Panels");

            var root = new GameObject("MissionResultPanel", typeof(RectTransform));
            try
            {
                var rect = root.GetComponent<RectTransform>();
                Stretch(rect, Vector2.zero, Vector2.zero);
                var panel = root.AddComponent<MissionResultPanel>();

                // Overlay: child of the root, so the root keeps running Update while the overlay is hidden.
                var overlay = CreateRect("Overlay", rect);
                Stretch(overlay, Vector2.zero, Vector2.zero);
                var backdrop = overlay.gameObject.AddComponent<Image>();
                backdrop.color = new Color(BackdropColor.r, BackdropColor.g, BackdropColor.b, k_BackdropAlpha); // modal: darker than the HUD backdrop
                backdrop.raycastTarget = true;
                panel.overlayRoot = overlay.gameObject;

                var window = CreatePanel(overlay, "Window");
                window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
                window.sizeDelta = new Vector2(k_WindowWidth, k_WindowHeight);
                window.anchoredPosition = Vector2.zero;
                var windowImage = window.GetComponent<Image>();
                windowImage.color = WindowColor;
                windowImage.raycastTarget = true;

                // The header's title Text is the script-bound heading (the script overwrites it with the outcome label).
                panel.headingText = CreateHeader(window, "Mission result");

                panel.routeText = CreateText(window, "Route", "", FontSizeBody, TextAnchor.MiddleLeft);
                panel.routeText.color = k_Dim;
                Full(panel.routeText.rectTransform, 38, 28);

                // Left column: statistics.
                float half = (k_WindowWidth - 2 * k_Padding - k_ColumnGap) / 2f;
                panel.statsText = CreateText(window, "Stats", "", FontSizeBody, TextAnchor.UpperLeft);
                Wrap(panel.statsText);
                Column(panel.statsText.rectTransform, true, half, 80, 140);

                panel.optionalText = CreateText(window, "Optional", "", FontSizeSmall, TextAnchor.UpperLeft);
                panel.optionalText.color = k_Dim;
                Wrap(panel.optionalText);
                Column(panel.optionalText.rectTransform, true, half, 226, 96);

                panel.noStatsText = CreateText(window, "NoStats", "", FontSizeSmall, TextAnchor.UpperLeft);
                panel.noStatsText.color = WarningColor;
                Wrap(panel.noStatsText);
                Column(panel.noStatsText.rectTransform, true, half, 326, 40);

                // Right column: trace area (square, never distorted) with a caption.
                var caption = CreateText(window, "TraceCaption", "Route (map)", FontSizeSmall, TextAnchor.MiddleLeft);
                caption.color = k_Dim;
                Column(caption.rectTransform, false, half, 62, 18);

                var traceArea = CreateRect("TraceArea", window);
                Column(traceArea, false, half, 84, 280);

                var square = CreateRect("TraceSquare", traceArea);
                Stretch(square, Vector2.zero, Vector2.zero);
                var fitter = square.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = 1f;
                // Clips a backdrop that is larger than the route window.
                square.gameObject.AddComponent<RectMask2D>();

                var bg = CreateRect("TraceBackground", square);
                Stretch(bg, Vector2.zero, Vector2.zero);
                panel.traceBackground = bg.gameObject.AddComponent<RawImage>();
                panel.traceBackground.color = Color.white;
                panel.traceBackground.raycastTarget = false;

                var graphicRect = CreateRect("TraceGraphic", square);
                Stretch(graphicRect, Vector2.zero, Vector2.zero);
                graphicRect.gameObject.AddComponent<CanvasRenderer>();
                panel.traceGraphic = graphicRect.gameObject.AddComponent<MissionTraceGraphic>();
                panel.traceGraphic.raycastTarget = false;

                // Legs of a flow result (empty and blank for a single leg).
                panel.legsCaptionText = CreateText(window, "LegsCaption", "", FontSizeSmall, TextAnchor.MiddleLeft);
                panel.legsCaptionText.fontStyle = FontStyle.Bold;
                Full(panel.legsCaptionText.rectTransform, 376, 20);
                panel.legRows = new Text[k_LegRows];
                for (int i = 0; i < k_LegRows; i++)
                {
                    var row = CreateText(window, "LegRow" + (i + 1), "", FontSizeSmall, TextAnchor.MiddleLeft);
                    row.horizontalOverflow = HorizontalWrapMode.Overflow;
                    row.verticalOverflow = VerticalWrapMode.Truncate;
                    Full(row.rectTransform, 398 + i * 18, 18);
                    panel.legRows[i] = row;
                }

                // History.
                var historyCaption = CreateText(window, "HistoryCaption", "Last runs on this route", FontSizeSmall,
                    TextAnchor.MiddleLeft);
                historyCaption.fontStyle = FontStyle.Bold;
                Full(historyCaption.rectTransform, 548, 20);

                panel.historyRows = new Text[k_HistoryRows];
                for (int i = 0; i < k_HistoryRows; i++)
                {
                    var row = CreateText(window, "HistoryRow" + (i + 1), "", FontSizeSmall, TextAnchor.MiddleLeft);
                    row.horizontalOverflow = HorizontalWrapMode.Overflow;
                    row.verticalOverflow = VerticalWrapMode.Truncate;
                    Full(row.rectTransform, 570 + i * 21, 21);
                    panel.historyRows[i] = row;
                }

                panel.historyNoteText = CreateText(window, "HistoryNote", "", FontSizeSmall, TextAnchor.MiddleLeft);
                panel.historyNoteText.color = k_Dim;
                Full(panel.historyNoteText.rectTransform, 570, 24);

                // Buttons and footer.
                panel.newMissionButton = CreateStyledButton(window, "NewMissionButton", "New mission");
                panel.freeDriveButton = CreateStyledButton(window, "FreeDriveButton", "Free drive");
                SetButtonActive(panel.newMissionButton, true); // primary action in the accent colour
                SetButtonActive(panel.freeDriveButton, false);
                PlaceButton(panel.newMissionButton.GetComponent<RectTransform>(), true);
                PlaceButton(panel.freeDriveButton.GetComponent<RectTransform>(), false);

                var footer = CreateText(window, "Footer", "O: hide/show result - Esc: new mission", FontSizeSmall,
                    TextAnchor.MiddleLeft);
                footer.color = DimTextColor;
                var footerRect = footer.rectTransform;
                footerRect.anchorMin = Vector2.zero;
                footerRect.anchorMax = new Vector2(1, 0);
                footerRect.pivot = new Vector2(0.5f, 0);
                footerRect.offsetMin = new Vector2(k_Padding, 8);
                footerRect.offsetMax = new Vector2(-k_Padding, 28);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DeliveryBot] Built {PrefabPath}. Run Tools > Delivery Bot > Build Sim HUD to nest it in OverlaySlot.");
        }

        static void Wrap(Text text)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
        }

        /// <summary>Full window width band below the top edge.</summary>
        static void Full(RectTransform r, float top, float height)
        {
            r.anchorMin = new Vector2(0, 1);
            r.anchorMax = new Vector2(1, 1);
            r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(k_Padding, -top - height);
            r.offsetMax = new Vector2(-k_Padding, -top);
        }

        /// <summary>Left or right half column band below the top edge.</summary>
        static void Column(RectTransform r, bool left, float width, float top, float height)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(left ? 0f : 1f, 1f);
            float x = left ? k_Padding : -k_Padding;
            r.anchoredPosition = new Vector2(x, -top);
            r.sizeDelta = new Vector2(width, height);
        }

        static void PlaceButton(RectTransform r, bool left)
        {
            r.anchorMin = new Vector2(left ? 0f : 0.5f, 0);
            r.anchorMax = new Vector2(left ? 0.5f : 1f, 0);
            r.pivot = new Vector2(0.5f, 0);
            r.offsetMin = new Vector2(left ? k_Padding : Padding / 2f, 38);
            r.offsetMax = new Vector2(left ? -Padding / 2f : -k_Padding, 38 + 40f);
        }
    }
}
