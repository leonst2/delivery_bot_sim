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
        const float k_WindowHeight = 460f;
        const float k_Padding = 3f * Padding;
        const float k_LabelWidth = 140f;
        const float k_RowHeight = 36f;
        const float k_RowPitch = 48f;
        const float k_FirstRow = HeaderHeight + 2f * Padding;
        const float k_ButtonsTop = 372f;
        const float k_ModalButtonHeight = 40f;
        const float k_BackdropAlpha = 0.7f;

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

                CreateHeader(window, "New mission");

                panel.spawnDropdown = DropdownRow(window, "Spawn", k_FirstRow);
                panel.goalDropdown = DropdownRow(window, "Goal", k_FirstRow + k_RowPitch);
                panel.scenarioDropdown = DropdownRow(window, "Scenario", k_FirstRow + 2 * k_RowPitch);
                float seedTop = k_FirstRow + 3 * k_RowPitch;
                Label(window, "Seed", seedTop);
                panel.seedInput = CreateInputField(window, "SeedInput", "Seed (number)");
                PlaceControl(panel.seedInput.GetComponent<RectTransform>(), seedTop);

                panel.hintText = CreateText(window, "Hint", "", FontSizeSmall, TextAnchor.UpperLeft);
                panel.hintText.color = DimTextColor;
                panel.hintText.horizontalOverflow = HorizontalWrapMode.Wrap;
                Place(panel.hintText.rectTransform, 240, 40);

                panel.errorText = CreateText(window, "Error", "", FontSizeSmall, TextAnchor.UpperLeft);
                panel.errorText.color = ErrorColor;
                panel.errorText.horizontalOverflow = HorizontalWrapMode.Wrap;
                Place(panel.errorText.rectTransform, 284, 40);

                panel.rosText = CreateText(window, "RosState", "", FontSizeSmall, TextAnchor.MiddleLeft);
                panel.rosText.color = DimTextColor;
                Place(panel.rosText.rectTransform, 328, 24);

                // Button row: primary action in the accent colour, secondary in the idle style.
                panel.startButton = CreateStyledButton(window, "StartButton", "Start");
                panel.freeDriveButton = CreateStyledButton(window, "FreeDriveButton", "Free drive");
                SetButtonActive(panel.startButton, true);
                SetButtonActive(panel.freeDriveButton, false);
                PlaceButton(panel.startButton.GetComponent<RectTransform>(), true);
                PlaceButton(panel.freeDriveButton.GetComponent<RectTransform>(), false);

                var footer = CreateText(window, "Footer", "O: hide/show before a mission · Esc: abort a running mission",
                    FontSizeSmall, TextAnchor.MiddleLeft);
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

        static Dropdown DropdownRow(RectTransform window, string label, float top)
        {
            Label(window, label, top);
            var dropdown = CreateDropdown(window, label + "Dropdown");
            PlaceControl(dropdown.GetComponent<RectTransform>(), top);
            // Inset the item list so the square item backgrounds stay inside the template's rounded corners.
            var viewport = (RectTransform)dropdown.template.Find("Viewport");
            viewport.offsetMin += new Vector2(4, 4);
            viewport.offsetMax += new Vector2(0, -4);
            return dropdown;
        }

        static void Label(RectTransform window, string label, float top)
        {
            var text = CreateText(window, label + "Label", label, FontSizeBody, TextAnchor.MiddleLeft);
            text.color = DimTextColor;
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
            r.offsetMin = new Vector2(left ? k_Padding : Padding / 2f, -k_ButtonsTop - k_ModalButtonHeight);
            r.offsetMax = new Vector2(left ? -Padding / 2f : -k_Padding, -k_ButtonsTop);
        }
    }
}
