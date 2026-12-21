using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static DeliveryBot.Editor.HudBuilderUtil;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > Delivery Bot > Build Mission Setup Panel: generates UI/Panels/MissionSetupPanel.prefab, the brick flow
    /// editor (issue #54, rebuilt for delivery_bot_core#22). The panel goes into the HUD's OverlaySlot; Build Sim HUD
    /// nests it there automatically. The component sits on the root; the child Overlay (dimmed full-screen backdrop plus
    /// the centered window) is what the panel shows and hides. Layout: the map on the left, the flow settings on its
    /// right (policy, scenario, seed, the editor of the selected brick, the brick palette), the brick strip below and
    /// the texts and the Start and Free drive buttons at the bottom. Change the layout here, not in the prefab.
    /// </summary>
    public static class MissionSetupPanelPrefabBuilder
    {
        public const string PrefabPath = CameraPanelPrefabBuilder.PanelFolder + "/MissionSetupPanel.prefab";
        const float k_WindowWidth = 1000f;
        const float k_WindowHeight = 640f;
        const float k_Margin = 8f;
        const float k_MapTop = HeaderHeight + 8f;
        const float k_MapSize = 400f;            // square: the map view is square, a rectangle would distort it
        const float k_ColLeft = k_Margin + k_MapSize + 16f;
        const float k_ColWidth = k_WindowWidth - k_ColLeft - k_Margin;
        const float k_LabelWidth = 130f;
        const float k_RowHeight = 36f;
        const float k_RowPitch = 48f;
        const float k_StripTop = k_MapTop + k_MapSize + 8f;
        const float k_StripCardWidth = 176f;
        const float k_StripCardHeight = 64f;
        const float k_StripGap = 28f;
        const float k_StripHeight = k_StripCardHeight + 4f;
        const float k_TextsTop = k_StripTop + k_StripHeight + 8f;
        const float k_ButtonWidth = 180f;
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

                BuildMap(window, panel);
                BuildSettings(window, panel);

                // Strip under the map, full width.
                panel.strip = FlowBrickStripBuilder.Create(window, "FlowStrip", k_StripCardWidth, k_StripCardHeight, k_StripGap, true);
                PlaceTopLeft(panel.strip.GetComponent<RectTransform>(), k_Margin, k_StripTop, k_WindowWidth - 2f * k_Margin, k_StripHeight);

                BuildPalette(window, panel);
                BuildBottom(window, panel);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DeliveryBot] Built {PrefabPath}. Run Tools > Delivery Bot > Build Sim HUD to nest it in OverlaySlot.");
        }

        // Left: a masked square map (click target RawImage + marker overlay; the flow overlay is added at runtime).
        static void BuildMap(RectTransform window, MissionSetupPanel panel)
        {
            var area = CreateRect("MapArea", window);
            PlaceTopLeft(area, k_Margin, k_MapTop, k_MapSize, k_MapSize);
            area.gameObject.AddComponent<RectMask2D>();

            var image = CreateRect("MapImage", area);
            Stretch(image, Vector2.zero, Vector2.zero);
            var raw = image.gameObject.AddComponent<RawImage>();
            raw.color = BackdropColor;
            raw.raycastTarget = true;

            var markers = CreateRect("Markers", area);
            Stretch(markers, Vector2.zero, Vector2.zero);
            var graphic = markers.gameObject.AddComponent<MinimapMarkerGraphic>();
            graphic.raycastTarget = false;

            panel.mapArea = area;
            panel.mapImage = raw;
            panel.mapMarkers = graphic;

            // Expanded map: the buttons and the hint are children of the map (they move and clip with it), the dim
            // backdrop is a hidden child of the window that the panel sizes to the canvas when it expands.
            panel.expandBackdrop = CreateMapBackdrop(window);
            panel.expandButton = CreateMapCornerButton(area, "ExpandButton", "+");
            panel.expandCloseButton = CreateMapCornerButton(area, "CollapseButton", "X");
            panel.expandCloseButton.gameObject.SetActive(false);
            var hint = CreateText(area, "ExpandHint", "Click the map to enlarge", FontSizeSmall, TextAnchor.LowerLeft);
            hint.color = DimTextColor;
            hint.raycastTarget = false;
            var hintRect = hint.rectTransform;
            hintRect.anchorMin = Vector2.zero;
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0f, 0f);
            hintRect.offsetMin = new Vector2(6f, 4f);
            hintRect.offsetMax = new Vector2(-6f, 24f);
            panel.expandHint = hint.gameObject;
        }

        static Button CreateMapBackdrop(RectTransform window)
        {
            var rect = CreateRect("ExpandBackdrop", window);
            Stretch(rect, Vector2.zero, Vector2.zero);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.6f);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = image;
            rect.gameObject.SetActive(false);
            return button;
        }

        static Button CreateMapCornerButton(RectTransform area, string name, string label)
        {
            var button = CreateStyledButton(area, name, label);
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-6f, -6f);
            rect.sizeDelta = new Vector2(32f, 32f);
            return button;
        }

        // Right column: mode text, failure policy (+ retries), scenario, seed, trams and the editor row of the selected brick.
        static void BuildSettings(RectTransform window, MissionSetupPanel panel)
        {
            float top = k_MapTop;
            panel.modeText = CreateText(window, "Mode", "", FontSizeBody, TextAnchor.UpperLeft);
            panel.modeText.horizontalOverflow = HorizontalWrapMode.Wrap;
            panel.modeText.color = new Color(0.85f, 0.9f, 1f, 1f);
            PlaceTopLeft(panel.modeText.rectTransform, k_ColLeft, top, k_ColWidth, 44f);
            top += 52f;

            // On failure: policy dropdown and, for Retry, the retries field on the same row.
            RowLabel(window, "On failure", k_ColLeft, top);
            float dropdownWidth = 190f;
            panel.policyDropdown = CreateDropdown(window, "PolicyDropdown");
            InsetList(panel.policyDropdown);
            PlaceTopLeft(panel.policyDropdown.GetComponent<RectTransform>(), k_ColLeft + k_LabelWidth + 6f, top, dropdownWidth, k_RowHeight);
            var retriesRow = CreateRect("RetriesRow", window);
            float retriesLeft = k_ColLeft + k_LabelWidth + 6f + dropdownWidth + 12f;
            PlaceTopLeft(retriesRow, retriesLeft, top, k_ColLeft + k_ColWidth - retriesLeft, k_RowHeight);
            RowLabel(retriesRow, "Retries", 0f, 0f, 80f);
            panel.retriesInput = CreateInputField(retriesRow, "RetriesInput", "1-5");
            panel.retriesInput.characterLimit = 1;
            PlaceTopLeft(panel.retriesInput.GetComponent<RectTransform>(), 84f, 0f, 70f, k_RowHeight);
            panel.retriesRow = retriesRow.gameObject;
            top += k_RowPitch;

            RowLabel(window, "Scenario", k_ColLeft, top);
            panel.scenarioDropdown = CreateDropdown(window, "ScenarioDropdown");
            InsetList(panel.scenarioDropdown);
            PlaceTopLeft(panel.scenarioDropdown.GetComponent<RectTransform>(), k_ColLeft + k_LabelWidth + 6f, top,
                k_ColWidth - k_LabelWidth - 6f, k_RowHeight);
            top += k_RowPitch;

            RowLabel(window, "Seed", k_ColLeft, top);
            panel.seedInput = CreateInputField(window, "SeedInput", "Seed (number)");
            PlaceTopLeft(panel.seedInput.GetComponent<RectTransform>(), k_ColLeft + k_LabelWidth + 6f, top,
                k_ColWidth - k_LabelWidth - 6f, k_RowHeight);
            top += k_RowPitch;

            // Trams: on/off button (label flips) and the interval dropdown, disabled while off.
            RowLabel(window, "Trams", k_ColLeft, top);
            panel.tramsToggleButton = CreateStyledButton(window, "TramsToggle", "Trams: off");
            float tramButtonWidth = 110f;
            PlaceTopLeft(panel.tramsToggleButton.GetComponent<RectTransform>(), k_ColLeft + k_LabelWidth + 6f, top,
                tramButtonWidth, k_RowHeight);
            panel.tramIntervalDropdown = CreateDropdown(window, "TramIntervalDropdown");
            InsetList(panel.tramIntervalDropdown);
            float tramDropdownLeft = k_ColLeft + k_LabelWidth + 6f + tramButtonWidth + 8f;
            PlaceTopLeft(panel.tramIntervalDropdown.GetComponent<RectTransform>(), tramDropdownLeft, top,
                k_ColLeft + k_ColWidth - tramDropdownLeft, k_RowHeight);
            top += k_RowPitch;

            // Editor rows of the selected brick; only one is shown at a time, both sit at the same place.
            var locationRow = CreateRect("LocationRow", window);
            PlaceTopLeft(locationRow, k_ColLeft, top, k_ColWidth, k_RowHeight);
            RowLabel(locationRow, "Location", 0f, 0f);
            panel.locationDropdown = CreateDropdown(locationRow, "LocationDropdown");
            InsetList(panel.locationDropdown);
            PlaceTopLeft(panel.locationDropdown.GetComponent<RectTransform>(), k_LabelWidth + 6f, 0f,
                k_ColWidth - k_LabelWidth - 6f, k_RowHeight);
            panel.locationRow = locationRow.gameObject;

            var waitRow = CreateRect("WaitRow", window);
            PlaceTopLeft(waitRow, k_ColLeft, top, k_ColWidth, k_RowHeight);
            RowLabel(waitRow, "Wait (s)", 0f, 0f);
            panel.waitInput = CreateInputField(waitRow, "WaitInput", "seconds");
            panel.waitInput.characterValidation = InputField.CharacterValidation.Decimal;
            panel.waitInput.characterLimit = 7;
            PlaceTopLeft(panel.waitInput.GetComponent<RectTransform>(), k_LabelWidth + 6f, 0f, 160f, k_RowHeight);
            panel.waitRow = waitRow.gameObject;
        }

        // The palette of brick types, opened by the + button of the strip. Inactive until then; later sibling, so it
        // draws over the settings.
        static void BuildPalette(RectTransform window, MissionSetupPanel panel)
        {
            var palette = CreatePanel(window, "Palette");
            float height = 24f + 2f * (k_RowHeight + 6f) + 8f;
            PlaceTopLeft(palette, k_ColLeft, k_StripTop - height - 4f, k_ColWidth, height);
            palette.GetComponent<Image>().color = HeaderColor;
            var title = CreateText(palette, "Title", "Add brick", FontSizeSmall, TextAnchor.MiddleLeft);
            title.color = DimTextColor;
            PlaceTopLeft(title.rectTransform, 8f, 2f, 200f, 20f);

            float buttonWidth = (k_ColWidth - 3f * 8f) / 2f;
            panel.addGoToMapButton = PaletteButton(palette, "AddGoToMap", "Go to (map)", 0, 0, buttonWidth);
            panel.addGoToLocationButton = PaletteButton(palette, "AddGoToLocation", "Go to (location)", 1, 0, buttonWidth);
            panel.addWaitButton = PaletteButton(palette, "AddWait", "Wait", 0, 1, buttonWidth);
            panel.addReturnButton = PaletteButton(palette, "AddReturn", "Return to start", 1, 1, buttonWidth);
            panel.paletteRoot = palette.gameObject;
            palette.gameObject.SetActive(false);
        }

        static Button PaletteButton(RectTransform palette, string name, string label, int column, int row, float width)
        {
            var button = CreateStyledButton(palette, name, label);
            PlaceTopLeft(button.GetComponent<RectTransform>(), 8f + column * (width + 8f), 24f + row * (k_RowHeight + 6f),
                width, k_RowHeight);
            return button;
        }

        // Bottom: hint, error and ROS texts on the left, Start and Free drive on the right, footer.
        static void BuildBottom(RectTransform window, MissionSetupPanel panel)
        {
            float textsWidth = k_WindowWidth - 3f * k_Margin - 2f * k_ButtonWidth - 8f;
            panel.hintText = CreateText(window, "Hint", "", FontSizeSmall, TextAnchor.UpperLeft);
            panel.hintText.color = DimTextColor;
            panel.hintText.horizontalOverflow = HorizontalWrapMode.Wrap;
            PlaceTopLeft(panel.hintText.rectTransform, k_Margin, k_TextsTop, textsWidth, 36f);

            panel.errorText = CreateText(window, "Error", "", FontSizeSmall, TextAnchor.UpperLeft);
            panel.errorText.color = ErrorColor;
            panel.errorText.horizontalOverflow = HorizontalWrapMode.Wrap;
            PlaceTopLeft(panel.errorText.rectTransform, k_Margin, k_TextsTop + 38f, textsWidth, 36f);

            panel.rosText = CreateText(window, "RosState", "", FontSizeSmall, TextAnchor.MiddleLeft);
            panel.rosText.color = DimTextColor;
            PlaceTopLeft(panel.rosText.rectTransform, k_Margin, k_TextsTop + 76f, textsWidth, 18f);

            // Primary action in the accent colour, secondary in the idle style.
            panel.startButton = CreateStyledButton(window, "StartButton", "Start");
            panel.freeDriveButton = CreateStyledButton(window, "FreeDriveButton", "Free drive");
            SetButtonActive(panel.startButton, true);
            SetButtonActive(panel.freeDriveButton, false);
            float buttonsLeft = k_WindowWidth - k_Margin - 2f * k_ButtonWidth - 8f;
            PlaceTopLeft(panel.startButton.GetComponent<RectTransform>(), buttonsLeft, k_TextsTop, k_ButtonWidth, k_ModalButtonHeight);
            PlaceTopLeft(panel.freeDriveButton.GetComponent<RectTransform>(), buttonsLeft + k_ButtonWidth + 8f, k_TextsTop,
                k_ButtonWidth, k_ModalButtonHeight);

            var footer = CreateText(window, "Footer", "O: hide/show before a mission · Esc: abort a running mission",
                FontSizeSmall, TextAnchor.MiddleLeft);
            footer.color = DimTextColor;
            var footerRect = footer.rectTransform;
            footerRect.anchorMin = Vector2.zero;
            footerRect.anchorMax = new Vector2(1, 0);
            footerRect.pivot = new Vector2(0.5f, 0);
            footerRect.offsetMin = new Vector2(k_Margin, 6);
            footerRect.offsetMax = new Vector2(-k_Margin, 26);
        }

        static void PlaceTopLeft(RectTransform r, float left, float top, float width, float height)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.offsetMin = new Vector2(left, -top - height);
            r.offsetMax = new Vector2(left + width, -top);
        }

        // Inset the item list so the square item backgrounds stay inside the template's rounded corners.
        static void InsetList(Dropdown dropdown)
        {
            var viewport = (RectTransform)dropdown.template.Find("Viewport");
            viewport.offsetMin += new Vector2(4, 4);
            viewport.offsetMax += new Vector2(0, -4);
        }

        static void RowLabel(RectTransform parent, string label, float left, float top, float width = k_LabelWidth)
        {
            var text = CreateText(parent, label + "Label", label, FontSizeBody, TextAnchor.MiddleLeft);
            text.color = DimTextColor;
            PlaceTopLeft(text.rectTransform, left, top, width, k_RowHeight);
        }
    }
}
