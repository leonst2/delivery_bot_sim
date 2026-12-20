using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// The references of one brick card of a <see cref="FlowBrickStrip"/>: a background that is also the select button,
    /// a status accent stripe, the type and target labels, remove and move buttons and the connector line that leads into
    /// the card from the previous one. The strip clones one hidden template and sets the content; the card holds no logic
    /// besides applying what it is told.
    /// </summary>
    public class FlowBrickCard : MonoBehaviour
    {
        [SerializeField] RectTransform rect;
        [SerializeField] Image background;
        [SerializeField] Button selectButton;
        [SerializeField] Image accent;
        [SerializeField] Text typeLabel;
        [SerializeField] Text targetLabel;
        [SerializeField] Button removeButton;
        [SerializeField] Button moveLeftButton;
        [SerializeField] Button moveRightButton;
        [SerializeField] Image connector;

        public RectTransform Rect => rect != null ? rect : (rect = (RectTransform)transform);
        public Button SelectButton => selectButton;
        public Button RemoveButton => removeButton;
        public Button MoveLeftButton => moveLeftButton;
        public Button MoveRightButton => moveRightButton;
        public Image Connector => connector;

        /// <summary>Card index in its strip (0 is the Start card); set by the strip.</summary>
        public int Index { get; set; }

        public void SetContent(string type, string target)
        {
            HudPanelUtil.SetText(typeLabel, type);
            HudPanelUtil.SetText(targetLabel, target);
        }

        public void SetColors(Color backgroundColor, Color accentColor, Color connectorColor)
        {
            if (background != null) background.color = backgroundColor;
            if (accent != null) accent.color = accentColor;
            if (connector != null) connector.color = connectorColor;
        }

        /// <summary>Shows the edit buttons: remove and the two move buttons, each only when it can act.</summary>
        public void SetEditing(bool canRemove, bool canMoveLeft, bool canMoveRight)
        {
            SetActive(removeButton, canRemove);
            SetActive(moveLeftButton, canMoveLeft);
            SetActive(moveRightButton, canMoveRight);
        }

        public void SetConnectorVisible(bool visible)
        {
            if (connector != null && connector.gameObject.activeSelf != visible) connector.gameObject.SetActive(visible);
        }

        static void SetActive(Button button, bool active)
        {
            if (button != null && button.gameObject.activeSelf != active) button.gameObject.SetActive(active);
        }
    }
}
