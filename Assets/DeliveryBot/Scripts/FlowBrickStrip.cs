using System;
using System.Collections.Generic;
using System.Globalization;
using DeliveryBot.Mission;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryBot
{
    /// <summary>
    /// The brick flow as a horizontal job graph (like the GitHub Actions workflow view): the fixed Start card, one card
    /// per brick and a trailing <c>+</c> button, joined by connector lines. A card shows the brick type and target, a
    /// status accent (pending, active, succeeded, failed, skipped, cancelled) from the latest <see cref="MissionStateDoc"/>,
    /// a highlight for the selected card and one for the running step. In read-only mode (the HUD) there is no add,
    /// remove, move or select.
    /// <para>
    /// The strip never edits the flow: it raises events and the owner changes the <see cref="MissionFlow"/> and calls
    /// <see cref="Refresh"/>. Cards are cloned once from the hidden <see cref="cardTemplate"/> and pooled; the layout is
    /// rebuilt only when something changed (dirty flag), so a running flow costs nothing per frame. Layout maths is in
    /// <see cref="FlowStripLayout"/>. The hierarchy is created by <c>FlowBrickStripBuilder</c>.
    /// </para>
    /// </summary>
    public class FlowBrickStrip : MonoBehaviour
    {
        [Header("Hierarchy")]
        [Tooltip("Content of the scroll area; cards and the add button are children, anchored top left.")]
        public RectTransform content;
        [Tooltip("Hidden template, cloned for every card. Kept inactive.")]
        public FlowBrickCard cardTemplate;
        public Button addButton;
        [Tooltip("Optional line from the last card to the add button.")]
        public Image addConnector;
        [Tooltip("Optional; the selected and the running card are scrolled into view.")]
        public ScrollRect scroll;

        [Header("Layout (canvas units)")]
        public float cardWidth = 150f;
        public float cardHeight = 64f;
        public float gap = 28f;
        public float addWidth = 40f;
        public float connectorThickness = 2f;

        [Header("Colours")]
        public Color cardColor = new Color(1f, 1f, 1f, 0.10f);
        public Color selectedColor = new Color(0.20f, 0.52f, 0.92f, 0.40f);
        public Color currentColor = new Color(0.20f, 0.52f, 0.92f, 0.22f);
        public Color connectorColor = new Color(1f, 1f, 1f, 0.45f);
        public Color unknownAccent = new Color(0.55f, 0.60f, 0.70f, 0.6f);
        public Color pendingAccent = new Color(0.55f, 0.60f, 0.70f, 1f);
        public Color activeAccent = new Color(0.25f, 0.60f, 1f, 1f);
        public Color succeededAccent = new Color(0.25f, 0.80f, 0.40f, 1f);
        public Color failedAccent = new Color(0.95f, 0.30f, 0.25f, 1f);
        public Color skippedAccent = new Color(0.80f, 0.75f, 0.30f, 1f);
        public Color cancelledAccent = new Color(0.95f, 0.60f, 0.20f, 1f);

        /// <summary>A card was clicked (editor only): the brick index, -1 for the Start card.</summary>
        public event Action<int> BrickSelected;

        /// <summary>The remove button of a brick was clicked.</summary>
        public event Action<int> RemoveRequested;

        /// <summary>A move button was clicked: brick index and direction (-1 left, +1 right).</summary>
        public event Action<int, int> MoveRequested;

        /// <summary>The <c>+</c> button was clicked.</summary>
        public event Action AddRequested;

        /// <summary>Display text of a target id. Default: map ids as coordinates, other ids as they are.</summary>
        public Func<string, string> TargetLabeler = DefaultTargetLabel;

        MissionFlow m_Flow;
        bool m_ReadOnly;
        int m_SelectedBrick = NoSelection;
        int m_Current = -1;
        bool m_HasDoc;
        readonly FlowStepStatus[] m_Status = new FlowStepStatus[MissionFlow.MaxBricks];
        readonly List<FlowBrickCard> m_Cards = new List<FlowBrickCard>();
        bool m_Dirty = true;
        bool m_Reveal;

        const int NoSelection = -2;

        /// <summary>True: no add, remove, move or select (the HUD).</summary>
        public bool ReadOnly
        {
            get => m_ReadOnly;
            set
            {
                if (m_ReadOnly == value) return;
                m_ReadOnly = value;
                m_Dirty = true;
            }
        }

        /// <summary>Selected brick index, -1 for the Start card, -2 (none) otherwise.</summary>
        public int SelectedBrick => m_SelectedBrick;

        /// <summary>Number of cards in the pool that are in use.</summary>
        public int CardCount => m_Flow == null ? 0 : FlowStripLayout.CardCount(m_Flow.Count);

        public FlowBrickCard CardAt(int card) => card >= 0 && card < m_Cards.Count ? m_Cards[card] : null;

        void Awake()
        {
            if (cardTemplate != null) cardTemplate.gameObject.SetActive(false);
            if (addButton != null) addButton.onClick.AddListener(OnAddClicked);
        }

        void OnDestroy()
        {
            if (addButton != null) addButton.onClick.RemoveListener(OnAddClicked);
        }

        /// <summary>Shows <paramref name="flow"/> (referenced, not copied); call <see cref="Refresh"/> after it changed.</summary>
        public void Bind(MissionFlow flow)
        {
            m_Flow = flow;
            m_Dirty = true;
        }

        /// <summary>The flow was edited: rebuild the cards on the next frame.</summary>
        public void Refresh() => m_Dirty = true;

        /// <summary>Selects a card: brick index, -1 for the Start card, -2 for none.</summary>
        public void Select(int brick)
        {
            if (m_SelectedBrick == brick) return;
            m_SelectedBrick = brick;
            m_Reveal = true;
            m_Dirty = true;
        }

        /// <summary>Marks the per-step status and the running step from a <c>/mission/state</c> document; null clears it.</summary>
        public void SetState(MissionStateDoc doc)
        {
            bool changed = false;
            bool hasDoc = doc != null && doc.steps != null;
            int current = hasDoc && doc.IsRunning ? doc.current : -1;
            if (hasDoc != m_HasDoc)
            {
                m_HasDoc = hasDoc;
                changed = true;
            }
            for (int i = 0; i < m_Status.Length; i++)
            {
                FlowStepStatus status = hasDoc && i < doc.steps.Length && doc.steps[i] != null
                    ? doc.steps[i].Status
                    : FlowStepStatus.Unknown;
                if (m_Status[i] == status) continue;
                m_Status[i] = status;
                changed = true;
            }
            if (current != m_Current)
            {
                m_Current = current;
                m_Reveal = true;
                changed = true;
            }
            if (changed) m_Dirty = true;
        }

        void LateUpdate()
        {
            if (m_Dirty) Rebuild();
        }

        // ---------------------------------------------------------------- layout

        void Rebuild()
        {
            m_Dirty = false;
            if (content == null || cardTemplate == null) return;
            int bricks = m_Flow == null ? 0 : m_Flow.Count;
            int cards = m_Flow == null ? 0 : FlowStripLayout.CardCount(bricks);
            while (m_Cards.Count < cards) m_Cards.Add(CreateCard(m_Cards.Count));

            for (int c = 0; c < m_Cards.Count; c++)
            {
                FlowBrickCard card = m_Cards[c];
                bool used = c < cards;
                if (card.gameObject.activeSelf != used) card.gameObject.SetActive(used);
                if (used) ApplyCard(card, c, bricks);
            }

            bool showAdd = !m_ReadOnly && m_Flow != null && FlowStripLayout.CanAdd(bricks);
            if (addButton != null)
            {
                if (addButton.gameObject.activeSelf != showAdd) addButton.gameObject.SetActive(showAdd);
                if (showAdd)
                {
                    var rt = (RectTransform)addButton.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 0.5f);
                    rt.sizeDelta = new Vector2(addWidth, addWidth);
                    rt.anchoredPosition = new Vector2(FlowStripLayout.AddButtonLeft(bricks, cardWidth, gap), -0.5f * cardHeight);
                }
            }
            if (addConnector != null)
            {
                if (addConnector.gameObject.activeSelf != showAdd) addConnector.gameObject.SetActive(showAdd);
                if (showAdd)
                {
                    addConnector.color = connectorColor;
                    var rt = addConnector.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 0.5f);
                    FlowStripLayout.ConnectorInto(cards, cardWidth, gap, out float fromX, out float toX);
                    rt.sizeDelta = new Vector2(toX - fromX, connectorThickness);
                    rt.anchoredPosition = new Vector2(fromX, -0.5f * cardHeight);
                }
            }

            float width = m_Flow == null ? 0f : FlowStripLayout.ContentWidth(bricks, cardWidth, gap, addWidth, showAdd);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, cardHeight);
            if (m_Reveal && RevealCard()) m_Reveal = false;
        }

        /// <summary>Scrolls the card into view; false when the viewport has no width yet (retry on the next rebuild).</summary>
        bool RevealCard()
        {
            if (scroll == null || scroll.viewport == null || m_Flow == null) return true;
            int target = m_Current >= 0 ? m_Current + 1 : m_SelectedBrick >= -1 ? m_SelectedBrick + 1 : -1;
            if (target < 0 || target >= FlowStripLayout.CardCount(m_Flow.Count)) return true;
            if (scroll.viewport.rect.width <= 0f) return false;
            float contentWidth = content.rect.width;
            float offset = FlowStripLayout.RevealOffset(target, cardWidth, gap, scroll.viewport.rect.width, contentWidth,
                -content.anchoredPosition.x);
            content.anchoredPosition = new Vector2(-offset, content.anchoredPosition.y);
            return true;
        }

        FlowBrickCard CreateCard(int index)
        {
            FlowBrickCard card = Instantiate(cardTemplate, content);
            card.name = index == 0 ? "StartCard" : "BrickCard" + index;
            card.Index = index;
            if (card.SelectButton != null) card.SelectButton.onClick.AddListener(() => OnCardClicked(card));
            if (card.RemoveButton != null) card.RemoveButton.onClick.AddListener(() => OnRemoveClicked(card));
            if (card.MoveLeftButton != null) card.MoveLeftButton.onClick.AddListener(() => OnMoveClicked(card, -1));
            if (card.MoveRightButton != null) card.MoveRightButton.onClick.AddListener(() => OnMoveClicked(card, 1));
            return card;
        }

        void ApplyCard(FlowBrickCard card, int c, int bricks)
        {
            var rt = card.Rect;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(cardWidth, cardHeight);
            rt.anchoredPosition = new Vector2(FlowStripLayout.CardLeft(c, cardWidth, gap), 0f);

            int brick = c - 1;
            FlowStepStatus status;
            string type;
            string target;
            if (brick < 0)
            {
                type = "Start";
                target = m_Flow.HasStart ? TargetLabeler(m_Flow.StartId) : "click the map";
                status = m_HasDoc ? FlowStepStatus.Succeeded : FlowStepStatus.Unknown;
            }
            else
            {
                FlowBrick b = m_Flow.Bricks[brick];
                status = m_Status[brick];
                switch (b.Kind)
                {
                    case FlowBrickKind.Wait:
                        type = "Wait";
                        target = string.Format(CultureInfo.InvariantCulture, "{0:0.#} s", b.Seconds);
                        break;
                    case FlowBrickKind.ReturnToStart:
                        type = "Return to start";
                        target = string.Empty;
                        break;
                    case FlowBrickKind.GoToLocation:
                        type = "Go to";
                        target = b.TargetId.Length > 0 ? TargetLabeler(b.TargetId) : "choose a location";
                        break;
                    default:
                        type = "Go to (map)";
                        target = b.TargetId.Length > 0 ? TargetLabeler(b.TargetId) : "click the map";
                        break;
                }
            }
            card.SetContent(type, target);

            bool running = m_Current >= 0 && brick == m_Current;
            Color back = !m_ReadOnly && brick == m_SelectedBrick ? selectedColor : running ? currentColor : cardColor;
            card.SetColors(back, AccentOf(status), connectorColor);
            card.SetConnectorVisible(c > 0);
            if (c > 0)
            {
                var cr = card.Connector.rectTransform;
                cr.anchorMin = cr.anchorMax = new Vector2(0f, 0.5f);
                cr.pivot = new Vector2(1f, 0.5f);
                FlowStripLayout.ConnectorInto(c, cardWidth, gap, out float fromX, out float toX);
                cr.sizeDelta = new Vector2(toX - fromX, connectorThickness);
                cr.anchoredPosition = Vector2.zero;
            }
            card.SetEditing(!m_ReadOnly && brick >= 0, !m_ReadOnly && brick > 0, !m_ReadOnly && brick >= 0 && brick < bricks - 1);
            if (card.SelectButton != null && card.SelectButton.interactable == m_ReadOnly)
                card.SelectButton.interactable = !m_ReadOnly;
        }

        Color AccentOf(FlowStepStatus status)
        {
            switch (status)
            {
                case FlowStepStatus.Pending: return pendingAccent;
                case FlowStepStatus.Active: return activeAccent;
                case FlowStepStatus.Succeeded: return succeededAccent;
                case FlowStepStatus.Failed: return failedAccent;
                case FlowStepStatus.Skipped: return skippedAccent;
                case FlowStepStatus.Cancelled: return cancelledAccent;
                default: return unknownAccent;
            }
        }

        // ---------------------------------------------------------------- input

        void OnCardClicked(FlowBrickCard card)
        {
            if (m_ReadOnly) return;
            Select(card.Index - 1);
            BrickSelected?.Invoke(card.Index - 1);
        }

        void OnRemoveClicked(FlowBrickCard card)
        {
            if (!m_ReadOnly && card.Index > 0) RemoveRequested?.Invoke(card.Index - 1);
        }

        void OnMoveClicked(FlowBrickCard card, int direction)
        {
            if (!m_ReadOnly && card.Index > 0) MoveRequested?.Invoke(card.Index - 1, direction);
        }

        void OnAddClicked()
        {
            if (!m_ReadOnly) AddRequested?.Invoke();
        }

        static string DefaultTargetLabel(string id)
        {
            if (MapLocationId.IsMapId(id) && MapLocationId.TryParse(id, out Vector2 position, out _))
                return string.Format(CultureInfo.InvariantCulture, "({0:0.#}, {1:0.#})", position.x, position.y);
            return id;
        }
    }
}
