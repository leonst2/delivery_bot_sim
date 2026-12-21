using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DeliveryBot.Hud.Tests
{
    public class StackHealthTests
    {
        static HealthEntry E(int level, string name) => new HealthEntry(level, name, "");

        static string Sum(out HealthClass sev, params HealthEntry[] entries) => StackHealth.Summarize(entries, out sev);

        [Test]
        public void Empty_IsNoNodes()
        {
            Assert.AreEqual("no nodes", StackHealth.Summarize(new HealthEntry[0], out var sev));
            Assert.AreEqual(HealthClass.Unknown, sev);
            Assert.AreEqual("no nodes", StackHealth.Summarize(null, out sev));
            Assert.AreEqual(HealthClass.Unknown, sev);
        }

        [Test]
        public void AllOk_ShowsCount()
        {
            Assert.AreEqual("OK (3 nodes)", Sum(out var sev, E(0, "a"), E(0, "b"), E(0, "c")));
            Assert.AreEqual(HealthClass.Ok, sev);
            Assert.AreEqual("OK (1 node)", Sum(out _, E(0, "a")));
        }

        [Test]
        public void Error_ListsNodes_Sorted()
        {
            Assert.AreEqual("ERROR: costmap, executive", Sum(out var sev, E(2, "executive"), E(0, "x"), E(2, "costmap")));
            Assert.AreEqual(HealthClass.Error, sev);
        }

        [Test]
        public void Names_SortOrdinal_NotCultureAware()
        {
            // Culture-aware sorting would give "a, B".
            Assert.AreEqual("ERROR: B, a", Sum(out _, E(2, "a"), E(2, "B")));
        }

        [Test]
        public void Warn_OnlyIsWarnClass()
        {
            Assert.AreEqual("WARN: a", Sum(out var sev, E(1, "a"), E(0, "b")));
            Assert.AreEqual(HealthClass.Warn, sev);
        }

        [Test]
        public void Order_ErrorBeforeStaleBeforeWarn()
        {
            string text = Sum(out var sev, E(1, "w"), E(3, "s"), E(2, "e"));
            Assert.AreEqual("ERROR: e | STALE: s | WARN: w", text);
            Assert.AreEqual(HealthClass.Error, sev);
        }

        [Test]
        public void Stale_IsErrorClass()
        {
            Assert.AreEqual("STALE: s", Sum(out var sev, E(3, "s")));
            Assert.AreEqual(HealthClass.Error, sev);
        }

        [Test]
        public void Deterministic_IndependentOfInputOrder()
        {
            var list = new List<HealthEntry> { E(2, "d"), E(1, "a"), E(2, "b"), E(3, "c"), E(1, "z") };
            string expected = StackHealth.Summarize(list, out _);
            list.Reverse();
            Assert.AreEqual(expected, StackHealth.Summarize(list, out _));
        }

        [Test]
        public void LongList_IsTruncatedWithMore()
        {
            var entries = Enumerable.Range(0, 7).Select(i => E(2, "n" + i)).ToArray();
            Assert.AreEqual("ERROR: n0, n1, n2, n3 +3 more", Sum(out _, entries));
        }

        [Test]
        public void Truncation_SpansLevels()
        {
            string text = Sum(out _, E(2, "e1"), E(2, "e2"), E(2, "e3"), E(3, "s1"), E(1, "w1"));
            Assert.AreEqual("ERROR: e1, e2, e3 | STALE: s1 +1 more", text);
        }

        [TestCase(-1)]
        [TestCase(4)]
        [TestCase(200)]
        public void OutOfRangeLevel_CountsAsError(int level)
        {
            Assert.AreEqual("ERROR: x", Sum(out var sev, E(level, "x")));
            Assert.AreEqual(HealthClass.Error, sev);
        }

        [Test]
        public void EmptyName_ShowsQuestionMark()
        {
            Assert.AreEqual("WARN: ?", Sum(out _, E(1, null)));
        }

        [Test]
        public void IsStale_Boundary()
        {
            Assert.IsFalse(StackHealth.IsStale(10.0, 10.0, 5.0));
            Assert.IsFalse(StackHealth.IsStale(10.0, 15.0, 5.0));
            Assert.IsTrue(StackHealth.IsStale(10.0, 15.001, 5.0));
        }

        [Test]
        public void IsStale_UsesDefaultTimeout()
        {
            Assert.IsFalse(StackHealth.IsStale(0.0, StackHealth.DefaultTimeoutSeconds));
            Assert.IsTrue(StackHealth.IsStale(0.0, StackHealth.DefaultTimeoutSeconds + 0.1));
        }
    }
}
