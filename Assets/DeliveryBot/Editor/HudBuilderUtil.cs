using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot.Editor
{
    /// <summary>uGUI building blocks shared by the HUD panel prefab builders.</summary>
    internal static class HudBuilderUtil
    {
        public static Button CreateButton(RectTransform parent, string name, string label)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(1, 1, 1, 0.15f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var text = CreateText(rect, "Label", label, 16, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
            return button;
        }

        static readonly Color k_ControlColor = new Color(0.12f, 0.17f, 0.25f, 0.95f);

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
                text.color = Color.white;
            }
        }

        /// <summary>Legacy Dropdown with the built-in skin, styled for the dark HUD. No TMP.</summary>
        public static Dropdown CreateDropdown(RectTransform parent, string name)
        {
            var go = DefaultControls.CreateDropdown(BuiltinResources());
            go.name = name;
            go.transform.SetParent(parent, false);
            StyleTexts(go, 16);
            go.GetComponent<Image>().color = k_ControlColor;
            var dropdown = go.GetComponent<Dropdown>();
            dropdown.captionText.alignment = TextAnchor.MiddleLeft;
            var template = (RectTransform)go.transform.Find("Template");
            template.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.17f, 1f);
            foreach (var image in template.GetComponentsInChildren<Image>(true))
                if (image.gameObject.name == "Item Background") image.color = k_ControlColor;
            return dropdown;
        }

        /// <summary>Legacy single-line InputField with the built-in skin, styled for the dark HUD. No TMP.</summary>
        public static InputField CreateInputField(RectTransform parent, string name, string placeholder)
        {
            var go = DefaultControls.CreateInputField(BuiltinResources());
            go.name = name;
            go.transform.SetParent(parent, false);
            StyleTexts(go, 16);
            go.GetComponent<Image>().color = k_ControlColor;
            var input = go.GetComponent<InputField>();
            input.lineType = InputField.LineType.SingleLine;
            input.characterValidation = InputField.CharacterValidation.Integer; // the model validates the range
            input.characterLimit = 10;
            var ph = input.placeholder as Text;
            if (ph != null)
            {
                ph.text = placeholder;
                ph.fontStyle = FontStyle.Italic;
                ph.color = new Color(1, 1, 1, 0.45f);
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
            text.color = Color.white;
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
