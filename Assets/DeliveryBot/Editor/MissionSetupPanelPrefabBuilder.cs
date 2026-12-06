using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static DeliveryBot.Editor.HudBuilderUtil;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > Delivery Bot > Build Mission Setup Panel: generates UI/Panels/MissionSetupPanel.prefab (issue #54). The
    /// panel goes into the HUD's OverlaySlot; Build Sim HUD nests it there automatically. The component sits on the root;
    /// the child Overlay (dimmed full-screen backdrop plus the centered window) is what the panel shows and hides.
    /// Change the layout here, not in the prefab.
    /// </summary>
    public static class MissionSetupPanelPrefabBuilder
    {
        public const string PrefabPath = CameraPanelPrefabBuilder.PanelFolder + "/MissionSetupPanel.prefab";
        const float k_WindowWidth = 620f;
        const float k_WindowHeight = 520f;
        const float k_Padding = 24f;
        const float k_LabelWidth = 140f;
        const float k_RowHeight = 36f;

        [MenuItem("Tools/Delivery Bot/Build Mission Setup Panel")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(CameraPanelPrefabBuilder.PanelFolder))
                AssetDatabase.CreateFolder("Assets/DeliveryBot/UI", "Panels");

            var root = new GameObject("MissionSetupPanel", typeof(RectTransform));
            try
            {
                var rect = root.GetComponent<RectTransform>();
                Stretch(rect, Vector2.zero, Vector2.zero);
                var panel = root.AddComponent<MissionSetupPanel>();

                // Overlay: child of the root, so the root keeps running Update while the overlay is hidden.
                var overlay = CreateRect("Overlay", rect);
                Stretch(overlay, Vector2.zero, Vector2.zero);
                var backdrop = overlay.gameObject.AddComponent<Image>();
                backdrop.color = new Color(0f, 0f, 0f, 0.7f);
                backdrop.raycastTarget = true;
                panel.overlayRoot = overlay.gameObject;

                var window = CreateRect("Window", overlay);
                window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
                window.sizeDelta = new Vector2(k_WindowWidth, k_WindowHeight);
                window.anchoredPosition = Vector2.zero;
                var windowImage = window.gameObject.AddComponent<Image>();
                windowImage.color = new Color(0.025f, 0.04f, 0.07f, 1f);
                windowImage.raycastTarget = true;

                var title = CreateText(window, "Title", "New mission", 24, TextAnchor.MiddleLeft);
                title.fontStyle = FontStyle.Bold;
                Place(title.rectTransform, 20, 36);

                panel.spawnDropdown = DropdownRow(window, "Spawn", 72);
                panel.goalDropdown = DropdownRow(window, "Goal", 120);
                panel.scenarioDropdown = DropdownRow(window, "Scenario", 168);
                Label(window, "Seed", 216);
                panel.seedInput = CreateInputField(window, "SeedInput", "Seed (number)");
                PlaceControl(panel.seedInput.GetComponent<RectTransform>(), 216);

                panel.hintText = CreateText(window, "Hint", "", 14, TextAnchor.UpperLeft);
                panel.hintText.color = new Color(1, 1, 1, 0.75f);
                panel.hintText.horizontalOverflow = HorizontalWrapMode.Wrap;
                Place(panel.hintText.rectTransform, 268, 40);

                panel.errorText = CreateText(window, "Error", "", 14, TextAnchor.UpperLeft);
                panel.errorText.color = new Color(1f, 0.3f, 0.3f, 1f);
                panel.errorText.horizontalOverflow = HorizontalWrapMode.Wrap;
                Place(panel.errorText.rectTransform, 312, 40);

                panel.rosText = CreateText(window, "RosState", "", 14, TextAnchor.MiddleLeft);
                panel.rosText.color = new Color(1, 1, 1, 0.75f);
                Place(panel.rosText.rectTransform, 356, 24);

                panel.startButton = CreateButton(window, "StartButton", "Start");
                panel.freeDriveButton = CreateButton(window, "FreeDriveButton", "Free drive");
                PlaceButton(panel.startButton.GetComponent<RectTransform>(), true);
                PlaceButton(panel.freeDriveButton.GetComponent<RectTransform>(), false);

                var footer = CreateText(window, "Footer", "O: hide/show before a mission · Esc: abort a running mission", 12,
                    TextAnchor.MiddleLeft);
                footer.color = new Color(1, 1, 1, 0.5f);
                var footerRect = footer.rectTransform;
                footerRect.anchorMin = Vector2.zero;
                footerRect.anchorMax = new Vector2(1, 0);
                footerRect.pivot = new Vector2(0.5f, 0);
                footerRect.offsetMin = new Vector2(k_Padding, 10);
                footerRect.offsetMax = new Vector2(-k_Padding, 30);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DeliveryBot] Built {PrefabPath}. Run Tools > Delivery Bot > Build Sim HUD to nest it in OverlaySlot.");
        }

        static Dropdown DropdownRow(RectTransform window, string label, float top)
        {
            Label(window, label, top);
            var dropdown = CreateDropdown(window, label + "Dropdown");
            PlaceControl(dropdown.GetComponent<RectTransform>(), top);
            return dropdown;
        }

        static void Label(RectTransform window, string label, float top)
        {
            var text = CreateText(window, label + "Label", label, 16, TextAnchor.MiddleLeft);
            var r = text.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.offsetMin = new Vector2(k_Padding, -top - k_RowHeight);
            r.offsetMax = new Vector2(k_Padding + k_LabelWidth, -top);
        }

        static void PlaceControl(RectTransform r, float top)
        {
            r.anchorMin = new Vector2(0, 1);
            r.anchorMax = new Vector2(1, 1);
            r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(k_Padding + k_LabelWidth, -top - k_RowHeight);
            r.offsetMax = new Vector2(-k_Padding, -top);
        }

        static void Place(RectTransform r, float top, float height)
        {
            r.anchorMin = new Vector2(0, 1);
            r.anchorMax = new Vector2(1, 1);
            r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(k_Padding, -top - height);
            r.offsetMax = new Vector2(-k_Padding, -top);
        }

        static void PlaceButton(RectTransform r, bool left)
        {
            r.anchorMin = new Vector2(left ? 0f : 0.5f, 1);
            r.anchorMax = new Vector2(left ? 0.5f : 1f, 1);
            r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(left ? k_Padding : 6, -444);
            r.offsetMax = new Vector2(left ? -6 : -k_Padding, -400);
        }
    }
}
