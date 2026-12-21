using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class TramSettingsTests
    {
        [Test]
        public void Off_IsDisabledWithDefaultHeadway()
        {
            TramSettings off = TramSettings.Off;
            Assert.IsFalse(off.Enabled);
            Assert.AreEqual(120, off.HeadwaySeconds);
            Assert.AreEqual("Off", off.Label);
        }

        [Test]
        public void Headways_AreSixtyOneTwentyThreeHundred()
        {
            CollectionAssert.AreEqual(new[] { 60, 120, 300 }, TramSettings.Headways);
        }

        [TestCase(60, 60)]
        [TestCase(120, 120)]
        [TestCase(300, 300)]
        [TestCase(0, 120)]
        [TestCase(-5, 120)]
        [TestCase(90, 120)]
        [TestCase(301, 120)]
        public void ValidateHeadway_KeepsChoicesAndFallsBack(int input, int expected)
        {
            Assert.AreEqual(expected, TramSettings.ValidateHeadway(input));
            Assert.AreEqual(expected, new TramSettings(true, input).HeadwaySeconds);
        }

        [TestCase(60, "Every 1 min")]
        [TestCase(120, "Every 2 min")]
        [TestCase(300, "Every 5 min")]
        [TestCase(7, "Every 2 min")]
        public void HeadwayLabel_IsReadable(int seconds, string label)
        {
            Assert.AreEqual(label, TramSettings.HeadwayLabel(seconds));
        }

        [Test]
        public void Label_ShowsHeadwayWhenOn()
        {
            Assert.AreEqual("Every 1 min", new TramSettings(true, 60).Label);
        }

        [Test]
        public void IndexOfHeadway_FallsBackToDefaultIndex()
        {
            Assert.AreEqual(0, TramSettings.IndexOfHeadway(60));
            Assert.AreEqual(2, TramSettings.IndexOfHeadway(300));
            Assert.AreEqual(1, TramSettings.IndexOfHeadway(77));
        }

        [Test]
        public void Equality_IgnoresAnInvalidHeadwayValue()
        {
            Assert.AreEqual(new TramSettings(true, 120), new TramSettings(true, 77));
            Assert.AreNotEqual(new TramSettings(true, 120), new TramSettings(false, 120));
            Assert.AreNotEqual(new TramSettings(true, 60), new TramSettings(true, 120));
        }
    }
}
