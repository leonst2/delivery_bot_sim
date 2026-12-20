using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class FlowStripLayoutTests
    {
        const float W = 100f;
        const float G = 20f;

        [Test]
        public void CardCount_AddsTheStartCard()
        {
            Assert.AreEqual(1, FlowStripLayout.CardCount(0));
            Assert.AreEqual(4, FlowStripLayout.CardCount(3));
            Assert.AreEqual(1, FlowStripLayout.CardCount(-2));
        }

        [Test]
        public void CardsRunLeftToRight()
        {
            Assert.AreEqual(0f, FlowStripLayout.CardLeft(0, W, G));
            Assert.AreEqual(120f, FlowStripLayout.CardLeft(1, W, G));
            Assert.AreEqual(340f, FlowStripLayout.CardRight(2, W, G));
        }

        [Test]
        public void Connector_SpansTheGapBetweenTwoCards()
        {
            FlowStripLayout.ConnectorInto(2, W, G, out float from, out float to);
            Assert.AreEqual(FlowStripLayout.CardRight(1, W, G), from);
            Assert.AreEqual(FlowStripLayout.CardLeft(2, W, G), to);
            Assert.AreEqual(G, to - from);
        }

        [Test]
        public void ContentWidth_CountsTheAddButtonOnlyWhenShown()
        {
            Assert.AreEqual(340f, FlowStripLayout.ContentWidth(2, W, G, 40f, false));
            Assert.AreEqual(400f, FlowStripLayout.ContentWidth(2, W, G, 40f, true));
            Assert.AreEqual(360f, FlowStripLayout.AddButtonLeft(2, W, G));
        }

        [Test]
        public void CanAdd_StopsAtTheBrickLimit()
        {
            Assert.IsTrue(FlowStripLayout.CanAdd(MissionFlow.MaxBricks - 1));
            Assert.IsFalse(FlowStripLayout.CanAdd(MissionFlow.MaxBricks));
        }

        [Test]
        public void RevealOffset_ScrollsMinimallyAndStaysInside()
        {
            float content = FlowStripLayout.ContentWidth(5, W, G, 40f, true);
            Assert.AreEqual(0f, FlowStripLayout.RevealOffset(0, W, G, 300f, content, 0f));
            // card 3 spans 360..460: needs the right edge in view
            Assert.AreEqual(160f, FlowStripLayout.RevealOffset(3, W, G, 300f, content, 0f));
            // already visible: unchanged
            Assert.AreEqual(160f, FlowStripLayout.RevealOffset(3, W, G, 300f, content, 160f));
            // card 1 spans 120..220, scrolled too far right: moves back to its left edge
            Assert.AreEqual(120f, FlowStripLayout.RevealOffset(1, W, G, 300f, content, 400f));
            // a short content never scrolls
            Assert.AreEqual(0f, FlowStripLayout.RevealOffset(1, W, G, 1000f, 340f, 50f));
        }
    }
}
