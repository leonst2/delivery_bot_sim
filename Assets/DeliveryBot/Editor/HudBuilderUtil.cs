using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot.Editor
{
    /// <summary>uGUI building blocks shared by the HUD panel prefab builders.</summary>
    internal static class HudBuilderUtil
    {
        // ---- Shared HUD style (one definition for all panel builders) ----

        /// <summary>Glass panel background (dark, translucent).</summary>
        public static readonly Color PanelColor = new Color(0.07f, 0.09f, 0.13f, 0.82f);
        /// <summary>Header bar background, slightly lighter than the panel.</summary>
        public static readonly Color HeaderColor = new Color(0.12f, 0.16f, 0.23f, 0.92f);
        /// <summary>Subtle panel border.</summary>
        public static readonly Color BorderColor = new Color(1f, 1f, 1f, 0.14f);
        /// <summary>Background of input fields and dropdowns.</summary>
        public static readonly Color ControlColor = new Color(0.12f, 0.17f, 0.25f, 0.95f);
        /// <summary>Opaque background of dropdown lists and modal windows.</summary>
        public static readonly Color WindowColor = new Color(0.08f, 0.11f, 0.17f, 0.97f);
        /// <summary>Dim backdrop behind maximized panels and modals.</summary>
        public static readonly Color BackdropColor = new Color(0f, 0f, 0f, 0.55f);
        public static readonly Color TextColor = Color.white;
        public static readonly Color DimTextColor = new Color(1f, 1f, 1f, 0.6f);
        /// <summary>The one accent colour; same as the active button colour.</summary>
        public static Color AccentColor => HudPanelUtil.ButtonActive;
        public static readonly Color WarningColor = new Color(1f, 0.78f, 0.25f, 1f);
        public static readonly Color ErrorColor = new Color(1f, 0.38f, 0.35f, 1f);
        /// <summary>Button colours; shared with the runtime highlight in <see cref="HudPanelUtil.HighlightButton"/>.</summary>
        public static Color ButtonActiveColor => HudPanelUtil.ButtonActive;
        public static Color ButtonIdleColor => HudPanelUtil.ButtonIdle;

        public const int FontSizeTitle = 14;   // header bar
        public const int FontSizeBody = 16;    // buttons, fields, captions
        public const int FontSizeSmall = 13;   // hints, feed titles
        public const float Padding = 8f;
        public const float HeaderHeight = 26f;
        public const float ButtonHeight = 28f;
        /// <summary>
        /// Sliced sprite scale: higher = smaller corner radius. UISprite.psd has a 10 px border at 200 px per unit, which the
        /// canvas (100 reference px per unit) shows as 10 / (2 * value) px, so 0.5 gives a 10 px corner on 1920x1080.
        /// </summary>
        public const float CornerPixelsPerUnit = 0.5f;

        static Sprite RoundedSprite() => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        static void ApplyRounded(Image image)
        {
            image.sprite = RoundedSprite();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = CornerPixelsPerUnit;
        }

        /// <summary>
        /// Styled panel: rounded translucent background with a subtle border. Plain Image + Outline, no custom component.
        /// The caller sets anchors and size; children are added as usual.
        /// </summary>
        public static RectTransform CreatePanel(Transform parent, string name)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            ApplyRounded(image);
            image.color = PanelColor;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = BorderColor;
            outline.effectDistance = new Vector2(1, -1);
            return rect;
        }

        /// <summary>
        /// Header bar of height <see cref="HeaderHeight"/> stretched along the top of <paramref name="panel"/>, with an
        /// upper-case title. Returns the title Text (child "Title" of the bar "Header").
        /// </summary>
        public static Text CreateHeader(RectTransform panel, string title)
        {
            var bar = CreateRect("Header", panel);
            Band(bar, true, HeaderHeight);
            // Inset by the panel's 1 px outline so the header's rounded top corners stay inside the panel's.
            bar.offsetMin = new Vector2(1, -HeaderHeight - 1);
            bar.offsetMax = new Vector2(-1, -1);
            var image = bar.gameObject.AddComponent<Image>();
            ApplyRounded(image);
            image.color = HeaderColor;
            image.raycastTarget = false;
            var text = CreateText(bar, "Title", title.ToUpperInvariant(), FontSizeTitle, TextAnchor.MiddleLeft);
            text.fontStyle = FontStyle.Bold;
            text.color = DimTextColor;
            Stretch(text.rectTransform, new Vector2(Padding, 0), new Vector2(-Padding, 0));
            return text;
        }

        /// <summary>Label with a key hint, e.g. <c>KeyLabel("Camera", "V")</c> gives "Camera (V)". Empty key gives the label alone.</summary>
        public static string KeyLabel(string label, string key) => string.IsNullOrEmpty(key) ? label : label + " (" + key + ")";

        /// <summary>Styled button (idle colour, the runtime <see cref="HudPanelUtil.HighlightButton"/> toggles active/idle). Same as CreateButton.</summary>
        public static Button CreateStyledButton(RectTransform parent, string name, string label, string keyHint = null)
            => CreateButton(parent, name, KeyLabel(label, keyHint));

        /// <summary>Sets a button to its active or idle colour at build time, matching the runtime highlight.</summary>
        public static void SetButtonActive(Button button, bool active) => HudPanelUtil.HighlightButton(button, active);

        public static Button CreateButton(RectTransform parent, string name, string label)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            ApplyRounded(image);
            image.color = ButtonIdleColor;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var text = CreateText(rect, "Label", label, FontSizeBody, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
            return button;
        }

        static readonly Color k_ControlColor = ControlColor;

        static DefaultControls.Resources BuiltinResources()
        {
            Sprite Load(string name) => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/" + name);
            return new DefaultControls.Resources
            {
                standard = Load("UISprite.psd"),
                background = Load("Background.psd"),
                inputField = Load("InputFieldBackground.psd"),
                knob = Load("Knob.psd"),
                checkmark = Load("Checkmark.psd"),
                dropdown = Load("DropdownArrow.psd"),
                mask = Load("UIMask.psd"),
            };
        }

        static void StyleTexts(GameObject root, int fontSize)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach (var text in root.GetComponentsInChildren<Text>(true))
            {
                text.font = font;
                text.fontSize = fontSize;
                text.color = TextColor;
            }
        }

        /// <summary>Legacy Dropdown with the built-in skin, styled for the dark HUD. No TMP.</summary>
        public static Dropdown CreateDropdown(RectTransform parent, string name)
        {
            var go = DefaultControls.CreateDropdown(BuiltinResources());
            go.name = name;
            go.transform.SetParent(parent, false);
            StyleTexts(go, FontSizeBody);
            var rootImage = go.GetComponent<Image>();
            ApplyRounded(rootImage);
            rootImage.color = k_ControlColor;
            var dropdown = go.GetComponent<Dropdown>();
            dropdown.captionText.alignment = TextAnchor.MiddleLeft;
            var template = (RectTransform)go.transform.Find("Template");
            ApplyRounded(template.GetComponent<Image>());
            template.GetComponent<Image>().color = new Color(WindowColor.r, WindowColor.g, WindowColor.b, 1f);
            foreach (var image in template.GetComponentsInChildren<Image>(true))
                if (image.gameObject.name == "Item Background") image.color = k_ControlColor;

            // The built-in template is 20 px per item with a 17 px label: 16 pt text is truncated away.
            const float itemHeight = 28f;
            template.sizeDelta = new Vector2(template.sizeDelta.x, itemHeight * 7f + 8f); // about 7 entries, then the scrollbar
            var content = (RectTransform)template.Find("Viewport/Content");
            content.sizeDelta = new Vector2(content.sizeDelta.x, itemHeight);
            var item = (RectTransform)content.Find("Item");
            item.sizeDelta = new Vector2(item.sizeDelta.x, itemHeight);
            var itemLabel = (RectTransform)item.Find("Item Label");
            itemLabel.offsetMin = new Vector2(20, 2);
            itemLabel.offsetMax = new Vector2(-10, -2);
            var label = itemLabel.GetComponent<Text>();
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = TextColor;
            var toggle = item.GetComponent<Toggle>();
            var colors = toggle.colors; // multiplied with the item background: dim at rest, bright on hover and for the selection
            var accentTint = Color.Lerp(Color.white, AccentColor, 0.5f);
            colors.normalColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = accentTint;
            colors.selectedColor = accentTint;
            toggle.colors = colors;
            return dropdown;
        }

        /// <summary>Legacy single-line InputField with the built-in skin, styled for the dark HUD. No TMP.</summary>
        public static InputField CreateInputField(RectTransform parent, string name, string placeholder)
        {
            var go = DefaultControls.CreateInputField(BuiltinResources());
            go.name = name;
            go.transform.SetParent(parent, false);
            StyleTexts(go, FontSizeBody);
            var rootImage = go.GetComponent<Image>();
            ApplyRounded(rootImage);
            rootImage.color = k_ControlColor;
            var input = go.GetComponent<InputField>();
            input.lineType = InputField.LineType.SingleLine;
            input.characterValidation = InputField.CharacterValidation.Integer; // the model validates the range
            input.characterLimit = 10;
            var ph = input.placeholder as Text;
            if (ph != null)
            {
                ph.text = placeholder;
                ph.fontStyle = FontStyle.Italic;
                ph.color = new Color(DimTextColor.r, DimTextColor.g, DimTextColor.b, 0.75f * DimTextColor.a);
            }
            return input;
        }

        public static Text CreateText(Transform parent, string name, string value, int fontSize, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.color = TextColor;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        public static void Band(RectTransform rect, bool top, float height)
        {
            rect.anchorMin = new Vector2(0, top ? 1 : 0);
            rect.anchorMax = new Vector2(1, top ? 1 : 0);
            rect.pivot = new Vector2(0.5f, top ? 1 : 0);
            rect.offsetMin = new Vector2(4, top ? -height : 0);
            rect.offsetMax = new Vector2(-4, top ? 0 : height);
        }
    }
}
