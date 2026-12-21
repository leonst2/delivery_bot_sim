using NUnit.Framework;

namespace DeliveryBot.Hud.Tests
{
    public class SafetyStateTests
    {
        [TestCase("FORWARDING", SafetyClass.Ok)]
        [TestCase("SLOWING", SafetyClass.Slow)]
        [TestCase("STOPPED_LATCHED", SafetyClass.Stop)]
        [TestCase("WATCHDOG_STOP", SafetyClass.Stop)]
        [TestCase("BLOCKED", SafetyClass.Stop)]
        [TestCase("NO_SCAN", SafetyClass.Stop)]
        public void Classify_KnownStates(string raw, SafetyClass expected)
        {
            Assert.AreEqual(expected, SafetyState.Classify(raw));
        }

        [TestCase("slowing", SafetyClass.Slow)]
        [TestCase("  Forwarding  ", SafetyClass.Ok)]
        [TestCase("BLOCKED: obstacle at 0.4 m", SafetyClass.Stop)]
        [TestCase(" no_scan : stale scan", SafetyClass.Stop)]
        public void Classify_IgnoresCaseWhitespaceAndDetail(string raw, SafetyClass expected)
        {
            Assert.AreEqual(expected, SafetyState.Classify(raw));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("SOMETHING_NEW")]
        [TestCase(": detail only")]
        public void Classify_UnknownOrEmpty(string raw)
        {
            Assert.AreEqual(SafetyClass.Unknown, SafetyState.Classify(raw));
        }

        [Test]
        public void Parse_SplitsAtFirstColon()
        {
            SafetyState.Parse(" slowing : obstacle: 0.8 m ", out string name, out string detail);
            Assert.AreEqual("SLOWING", name);
            Assert.AreEqual("obstacle: 0.8 m", detail);
        }

        [Test]
        public void Parse_Null_IsEmpty()
        {
            SafetyState.Parse(null, out string name, out string detail);
            Assert.AreEqual(string.Empty, name);
            Assert.AreEqual(string.Empty, detail);
        }

        [Test]
        public void Format_NameOnly_AndWithDetail()
        {
            Assert.AreEqual("Safety: FORWARDING", SafetyState.Format("forwarding", "ph"));
            Assert.AreEqual("Safety: BLOCKED (wall)", SafetyState.Format("BLOCKED: wall", "ph"));
        }

        [Test]
        public void Format_Empty_ReturnsPlaceholder()
        {
            Assert.AreEqual("ph", SafetyState.Format(null, "ph"));
            Assert.AreEqual("ph", SafetyState.Format("  ", "ph"));
        }
    }
}
