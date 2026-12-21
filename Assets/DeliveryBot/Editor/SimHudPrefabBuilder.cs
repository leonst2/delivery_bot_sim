using DeliveryBot;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryBot.Editor
{
    static class SimHudPrefabBuilder
    {
        const string k_UiFolder = "Assets/DeliveryBot/UI";
        const string k_PrefabPath = k_UiFolder + "/SimHUD.prefab";
        const string k_MenuItem = "Tools/Delivery Bot/Build Sim HUD";

        [MenuItem(k_MenuItem)]
        static void BuildSimHud()
        {
            EnsureUiFolder();

            var root = new GameObject(
                "SimHUD",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));

            GameObject prefab;
            try
            {
                ConfigureCanvas(root);
                var lidarSlot = CreatePanelSlot(root.transform, "LidarSlot", "LiDAR panel slot",
                    new Vector2(0.02f, 0.56f), new Vector2(0.27f, 0.96f));
                NestPanel(lidarSlot, LidarPanelPrefabBuilder.PrefabPath);
                var minimapSlot = CreatePanelSlot(root.transform, "MinimapSlot", "Minimap panel slot",
                    new Vector2(0.02f, 0.10f), new Vector2(0.27f, 0.50f));
                NestPanel(minimapSlot, MinimapPanelPrefabBuilder.PrefabPath);
                var cameraSlot = CreatePanelSlot(root.transform, "CameraSlot", "Camera panel slot",
                    new Vector2(0.76f, 0.10f), new Vector2(0.99f, 0.96f));
                NestPanel(cameraSlot, CameraPanelPrefabBuilder.PrefabPath);
                var performanceSlot = CreatePerformanceSlot(root.transform);
                NestPanel(performanceSlot, PerformancePanelPrefabBuilder.PrefabPath, false);
                var flowSlot = CreateFlowHudSlot(root.transform);
                NestPanel(flowSlot, MissionFlowHudPrefabBuilder.PrefabPath);
                CreateStatusBar(root.transform);
                var overlaySlot = CreateOverlaySlot(root.transform);
                NestPanel(overlaySlot, MissionSetupPanelPrefabBuilder.PrefabPath);
                NestPanel(overlaySlot, MissionResultPanelPrefabBuilder.PrefabPath);
                prefab = PrefabUtility.SaveAsPrefabAsset(root, k_PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            if (prefab == null)
                throw new System.InvalidOperationException("Failed to save the SimHUD prefab.");

            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
                throw new System.InvalidOperationException("Open a saved scene before building the SimHUD.");

            if (!HasSimHudInstance(scene))
                PrefabUtility.InstantiatePrefab(prefab, scene);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new System.InvalidOperationException("Failed to save the active scene with the SimHUD.");

            AssetDatabase.SaveAssets();
            Debug.Log("Built Assets/DeliveryBot/UI/SimHUD.prefab and added it to the active scene.");
        }

        static void EnsureUiFolder()
        {
            if (!AssetDatabase.IsValidFolder(k_UiFolder))
                AssetDatabase.CreateFolder("Assets/DeliveryBot", "UI");
        }

        static void ConfigureCanvas(GameObject root)
        {
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }

        static RectTransform CreatePanelSlot(
            Transform parent,
            string name,
            string placeholder,
            Vector2 anchorMin,
            Vector2 anchorMax)
        {
            var slot = HudBuilderUtil.CreatePanel(parent, name);
            slot.anchorMin = anchorMin;
            slot.anchorMax = anchorMax;
            slot.offsetMin = new Vector2(10, 10);
            slot.offsetMax = new Vector2(-10, -10);
            slot.GetComponent<Image>().raycastTarget = false;

            var label = HudBuilderUtil.CreateText(slot, "SlotPlaceholder", placeholder,
                HudBuilderUtil.FontSizeBody, TextAnchor.MiddleCenter);
            label.color = HudBuilderUtil.DimTextColor;
            HudBuilderUtil.Stretch(label.rectTransform, new Vector2(16, 16), new Vector2(-16, -16));

            return slot;
        }

        /// <summary>
        /// Full-screen slot for modal panels. It is the last child and has its own nested Canvas that overrides
        /// sorting above the HUD (20), so it draws over everything, including the maximized minimap, and its
        /// GraphicRaycaster lets the panel's backdrop block clicks below. The slot has no graphic of its own
        /// (no background, no placeholder), so it neither shows nor blocks anything while the overlay is hidden.
        /// The nested canvas inherits the HUD canvas scaling, so it needs no CanvasScaler.
        /// </summary>
        static RectTransform CreateOverlaySlot(Transform parent)
        {
            var slot = new GameObject("OverlaySlot", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            slot.transform.SetParent(parent, false);

            var canvas = slot.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 30;

            var rect = slot.GetComponent<RectTransform>();
            HudBuilderUtil.Stretch(rect, Vector2.zero, Vector2.zero);
            return rect;
        }

        /// <summary>
        /// Slot for the performance card: no background, placeholder or canvas. It is anchored to the top of the free
        /// centre area at the camera slot's anchor edge (x 0.76, top y 0.96), pivot top-right. The camera slot's
        /// visible left edge is inset 10 px from that anchor, so x offset 0 leaves a 10 px gap between card and
        /// camera column; the top is offset -10 px to line up with the camera slot's top inset. The slot has the
        /// card's expanded size and the card keeps its own top-right anchoring, so collapsing shrinks it upward.
        /// Clearance (canvas width W = sqrt(aspect * 1920 * 1080) at match 0.5): the card's left edge 0.76 W - 240 is
        /// at 0.635 W (16:9), 0.628 W (16:10) and 0.651 W (21:9), well right of LidarSlot's right edge at 0.27 W.
        /// </summary>
        static RectTransform CreatePerformanceSlot(Transform parent)
        {
            var slot = new GameObject("PerformanceSlot", typeof(RectTransform));
            slot.transform.SetParent(parent, false);

            var rect = slot.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.76f, 0.96f);
            rect.pivot = new Vector2(1, 1);
            rect.sizeDelta = new Vector2(PerformancePanelPrefabBuilder.CardWidth, PerformancePanelPrefabBuilder.ExpandedHeight);
            rect.anchoredPosition = new Vector2(0f, -10f);
            return rect;
        }

        /// <summary>
        /// Slot for the running flow strip: top centre, between the LiDAR slot (right edge x 0.27) and the performance
        /// card (left edge at about x 0.63), narrow so the 3D view stays free. No background, placeholder or canvas.
        /// </summary>
        static RectTransform CreateFlowHudSlot(Transform parent)
        {
            var slot = HudBuilderUtil.CreateRect("FlowHudSlot", parent);
            slot.anchorMin = new Vector2(0.29f, 0.885f);
            slot.anchorMax = new Vector2(0.60f, 0.96f);
            slot.offsetMin = Vector2.zero;
            slot.offsetMax = Vector2.zero;
            return slot;
        }

        /// <summary>
        /// Puts a panel prefab into its slot as a nested prefab instance, so rebuilding the HUD keeps the panel.
        /// Panels that don't exist yet are skipped and the slot keeps its placeholder. With stretch false the panel
        /// keeps the anchoring and size from its own prefab.
        /// </summary>
        static void NestPanel(RectTransform slot, string panelPrefabPath, bool stretch = true)
        {
            var panelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(panelPrefabPath);
            if (panelPrefab == null)
                return;

            var panel = (GameObject)PrefabUtility.InstantiatePrefab(panelPrefab, slot);
            if (!stretch)
                return;

            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        static void CreateStatusBar(Transform parent)
        {
            var statusBar = HudBuilderUtil.CreateRect("StatusBar", parent);
            statusBar.anchorMin = new Vector2(0, 0);
            statusBar.anchorMax = new Vector2(1, 0.075f);
            statusBar.offsetMin = Vector2.zero;
            statusBar.offsetMax = Vector2.zero;

            var background = statusBar.gameObject.AddComponent<Image>();
            background.color = HudBuilderUtil.HeaderColor;
            background.raycastTarget = false;

            var connection = CreateStatusText(statusBar, "ConnectionStatus", "ROS: Disconnected", 0);
            var gridStep = CreateStatusText(statusBar, "GridStepStatus",
                "Grid: waiting for /grid_step/state", 1);
            var safety = CreateStatusText(statusBar, "SafetyStatus",
                "Safety: waiting for /safety/state", 2);
            var health = CreateStatusText(statusBar, "HealthStatus", "Stack: waiting for /health", 3);

            var status = statusBar.gameObject.AddComponent<SimHudStatusBar>();
            status.SetStatusTextReferences(connection, gridStep, safety, health);
        }

        static Text CreateStatusText(RectTransform parent, string name, string text, int segment)
        {
            var label = HudBuilderUtil.CreateText(parent, name, text, HudBuilderUtil.FontSizeBody,
                TextAnchor.MiddleLeft);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            float minX = segment / 4f;
            float maxX = (segment + 1) / 4f;
            label.rectTransform.anchorMin = new Vector2(minX, 0);
            label.rectTransform.anchorMax = new Vector2(maxX, 1);
            label.rectTransform.offsetMin = new Vector2(14, 4);
            label.rectTransform.offsetMax = new Vector2(-8, -4);
            return label;
        }

        static bool HasSimHudInstance(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "SimHUD")
                    return true;
            }

            return false;
        }
    }
}
