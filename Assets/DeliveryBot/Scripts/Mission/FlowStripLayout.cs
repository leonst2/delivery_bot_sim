using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Pure layout of the brick strip (horizontal cards left to right, like a job graph): card positions, the connector
    /// between two cards, the trailing add button and the scroll offset that keeps a card visible. Card 0 is the fixed
    /// Start card, card i + 1 is brick i. All values are canvas units from the left edge of the content.
    /// </summary>
    public static class FlowStripLayout
    {
        /// <summary>Number of cards for <paramref name="brickCount"/> bricks (the Start card comes first).</summary>
        public static int CardCount(int brickCount) => Mathf.Max(brickCount, 0) + 1;

        public static float CardLeft(int card, float cardWidth, float gap) => card * (cardWidth + gap);

        public static float CardRight(int card, float cardWidth, float gap) => CardLeft(card, cardWidth, gap) + cardWidth;

        /// <summary>X range of the connector that leads into <paramref name="card"/> (from the previous card's right edge).</summary>
        public static void ConnectorInto(int card, float cardWidth, float gap, out float fromX, out float toX)
        {
            fromX = card > 0 ? CardRight(card - 1, cardWidth, gap) : 0f;
            toX = CardLeft(card, cardWidth, gap);
        }

        /// <summary>Left edge of the add button, which sits after the last card.</summary>
        public static float AddButtonLeft(int brickCount, float cardWidth, float gap) =>
            CardLeft(CardCount(brickCount), cardWidth, gap);

        /// <summary>Total content width; with the add button when <paramref name="showAdd"/>.</summary>
        public static float ContentWidth(int brickCount, float cardWidth, float gap, float addWidth, bool showAdd)
        {
            int cards = CardCount(brickCount);
            float width = cards * cardWidth + (cards - 1) * gap;
            return showAdd ? width + gap + addWidth : width;
        }

        /// <summary>The add button is offered until the flow holds the maximum number of bricks.</summary>
        public static bool CanAdd(int brickCount) => brickCount < MissionFlow.MaxBricks;

        /// <summary>
        /// Scroll offset (content shifted left by this much) that shows <paramref name="card"/> completely, changing
        /// <paramref name="offset"/> as little as possible. Never beyond the content.
        /// </summary>
        public static float RevealOffset(int card, float cardWidth, float gap, float viewport, float contentWidth, float offset)
        {
            float left = CardLeft(card, cardWidth, gap);
            float right = left + cardWidth;
            if (left < offset) offset = left;
            else if (right > offset + viewport) offset = right - viewport;
            return Mathf.Clamp(offset, 0f, Mathf.Max(contentWidth - viewport, 0f));
        }
    }
}
