using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static DeliveryBot.Editor.HudBuilderUtil;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Builds the hierarchy of a <see cref="FlowBrickStrip"/> (scroll area, hidden card template, the + button and its
    /// connector) and wires the strip and the template's <see cref="FlowBrickCard"/>. Used by the setup panel builder
    /// (editable strip) and the HUD builder (read-only look: no raycasts on the cards). No menu of its own.
    /// </summary>
    public static class FlowBrickStripBuilder
    {
        const float k_AccentWidth = 4f;
        const float k_SmallButton = 20f;

        /// <summary>
        /// Creates the strip as a child of <paramref name="parent"/>. The caller places the returned strip's rect
        /// (its height should be a little more than <paramref name="cardHeight"/>). With <paramref name="interactive"/> false
        /// nothing on the strip takes pointer events, so it can sit in the HUD.
        /// </summary>
        public static FlowBrickStrip Create(RectTransform parent, string name, float cardWidth, float cardHeight, float gap,
            bool interactive)
        {
            var root = CreateRect(name, parent);
            var strip = root.gameObject.AddComponent<FlowBrickStrip>();
            strip.cardWidth = cardWidth;
            strip.cardHeight = cardHeight;
            strip.gap = gap;

            var viewport = CreateRect("Viewport", root);
            Stretch(viewport, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>();
            if (interactive)
            {
                // Transparent, so a drag on the empty strip scrolls it.
                var hit = viewport.gameObject.AddComponent<Image>();
                hit.color = new Color(0f, 0f, 0f, 0f);
                hit.raycastTarget = true;
            }

            var content = CreateRect("Content", viewport);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(cardWidth, cardHeight);

            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.scrollSensitivity = 30f;

            var card = BuildCard(content, cardWidth, cardHeight, interactive);
            card.gameObject.SetActive(false);

            var addConnector = CreateRect("AddConnector", content);
            var connectorImage = addConnector.gameObject.AddComponent<Image>();
            connectorImage.color = new Color(1f, 1f, 1f, 0.45f);
            connectorImage.raycastTarget = false;
            addConnector.gameObject.SetActive(false);

            var add = CreateButton(content, "AddButton", "+");
            add.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
            add.gameObject.SetActive(false);
            if (!interactive) add.GetComponent<Image>().raycastTarget = false;

            strip.content = content;
            strip.cardTemplate = card;
            strip.addButton = add;
            strip.addConnector = connectorImage;
            strip.scroll = scroll;
            return strip;
        }

        static FlowBrickCard BuildCard(RectTransform content, float width, float height, bool interactive)
        {
            var rect = CreateRect("CardTemplate", content);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, height);

            var background = rect.gameObject.AddComponent<Image>();
            background.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = CornerPixelsPerUnit;
            background.color = new Color(1f, 1f, 1f, 0.10f);
            background.raycastTarget = interactive;
            var select = rect.gameObject.AddComponent<Button>();
            select.targetGraphic = background;
            select.interactable = interactive;
            select.transition = Selectable.Transition.None; // the strip sets the card colours itself

            var accentRect = CreateRect("Accent", rect);
            accentRect.anchorMin = Vector2.zero;
            accentRect.anchorMax = new Vector2(0f, 1f);
            accentRect.pivot = new Vector2(0f, 0.5f);
            accentRect.offsetMin = new Vector2(0f, 4f);
            accentRect.offsetMax = new Vector2(k_AccentWidth, -4f);
            var accent = accentRect.gameObject.AddComponent<Image>();
            accent.raycastTarget = false;

            var typeLabel = CreateText(rect, "TypeLabel", "Go to", FontSizeSmall, TextAnchor.MiddleLeft);
            typeLabel.fontStyle = FontStyle.Bold;
            typeLabel.verticalOverflow = VerticalWrapMode.Truncate;
            typeLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            var tr = typeLabel.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.offsetMin = new Vector2(k_AccentWidth + 6f, -26f);
            tr.offsetMax = new Vector2(-k_SmallButton - 6f, -4f);

            var targetLabel = CreateText(rect, "TargetLabel", "", FontSizeSmall, TextAnchor.MiddleLeft);
            targetLabel.color = DimTextColor;
            targetLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            var gr = targetLabel.rectTransform;
            gr.anchorMin = Vector2.zero;
            gr.anchorMax = new Vector2(1f, 0f);
            gr.pivot = new Vector2(0.5f, 0f);
            gr.offsetMin = new Vector2(k_AccentWidth + 6f, 4f);
            // The move buttons sit at the bottom right; the read-only strip has none, so the label may use the full width.
            gr.offsetMax = new Vector2(interactive ? -2f * k_SmallButton - 10f : -4f, 4f + k_SmallButton + 6f);

            var connectorRect = CreateRect("Connector", rect);
            connectorRect.anchorMin = connectorRect.anchorMax = new Vector2(0f, 0.5f);
            connectorRect.pivot = new Vector2(1f, 0.5f);
            connectorRect.sizeDelta = new Vector2(28f, 2f);
            var connector = connectorRect.gameObject.AddComponent<Image>();
            connector.color = new Color(1f, 1f, 1f, 0.45f);
            connector.raycastTarget = false;

            // Later children are drawn (and hit) on top of the select button.
            var remove = SmallButton(rect, "RemoveButton", "x", new Vector2(1f, 1f), new Vector2(-4f, -4f));
            var left = SmallButton(rect, "MoveLeftButton", "<", new Vector2(1f, 0f), new Vector2(-4f - k_SmallButton - 2f, 4f));
            var right = SmallButton(rect, "MoveRightButton", ">", new Vector2(1f, 0f), new Vector2(-4f, 4f));

            var card = rect.gameObject.AddComponent<FlowBrickCard>();
            var so = new SerializedObject(card);
            Set(so, "rect", rect);
            Set(so, "background", background);
            Set(so, "selectButton", select);
            Set(so, "accent", accent);
            Set(so, "typeLabel", typeLabel);
            Set(so, "targetLabel", targetLabel);
            Set(so, "removeButton", remove);
            Set(so, "moveLeftButton", left);
            Set(so, "moveRightButton", right);
            Set(so, "connector", connector);
            so.ApplyModifiedPropertiesWithoutUndo();
            return card;
        }

        static Button SmallButton(RectTransform card, string name, string label, Vector2 corner, Vector2 offset)
        {
            var button = CreateButton(card, name, label);
            var r = (RectTransform)button.transform;
            r.anchorMin = r.anchorMax = r.pivot = corner;
            r.sizeDelta = new Vector2(k_SmallButton, k_SmallButton);
            r.anchoredPosition = offset;
            var text = button.GetComponentInChildren<Text>();
            text.fontSize = FontSizeSmall;
            text.fontStyle = FontStyle.Bold;
            return button;
        }

        static void Set(SerializedObject so, string name, Object value)
        {
            var prop = so.FindProperty(name);
            if (prop == null)
                Debug.LogWarning($"[DeliveryBot] FlowBrickCard has no serialized field '{name}'; not wired.");
            else
                prop.objectReferenceValue = value;
        }
    }
}
