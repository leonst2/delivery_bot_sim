using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class ZoneCodeTests
    {
        [Test]
        public void GroundClassesMapToACode()
        {
            Assert.AreEqual(ZoneCode.Street, ZoneCode.FromClass(CityClass.Street, false, false));
            Assert.AreEqual(ZoneCode.Sidewalk, ZoneCode.FromClass(CityClass.Sidewalk, false, false));
            Assert.AreEqual(ZoneCode.BridgeSidewalk, ZoneCode.FromClass(CityClass.Sidewalk, false, true));
            Assert.AreEqual(ZoneCode.CrosswalkMarked, ZoneCode.FromClass(CityClass.Crosswalk, true, false));
            Assert.AreEqual(ZoneCode.CrosswalkUnmarked, ZoneCode.FromClass(CityClass.Crosswalk, false, false));
            Assert.AreEqual(ZoneCode.TrafficIsland, ZoneCode.FromClass(CityClass.TrafficIsland, false, false));
            Assert.AreEqual(ZoneCode.Tram, ZoneCode.FromClass(CityClass.Tram, false, false));
            Assert.AreEqual(ZoneCode.Meadow, ZoneCode.FromClass(CityClass.Meadow, false, false));
            Assert.AreEqual(ZoneCode.Water, ZoneCode.FromClass(CityClass.Water, false, false));
            Assert.AreEqual(ZoneCode.Ground, ZoneCode.FromClass(CityClass.Ground, false, false));
            Assert.AreEqual(ZoneCode.Street, ZoneCode.FromClass(CityClass.Street, false, true));
        }

        [Test]
        public void CodesAreUniqueNonZeroBytes()
        {
            Assert.AreEqual(ZoneCode.All.Length, ZoneCode.All.Distinct().Count());
            foreach (byte code in ZoneCode.All) { Assert.Greater(code, 0); }
            Assert.AreEqual(0, ZoneCode.NoData);
        }

        [Test]
        public void DefaultAllowedSetIsExact()
        {
            var allowed = ZoneCode.All.Where(ZoneCode.IsAllowed).OrderBy(c => c).ToArray();
            CollectionAssert.AreEqual(
                new[] { ZoneCode.Sidewalk, ZoneCode.CrosswalkMarked, ZoneCode.TrafficIsland, ZoneCode.BridgeSidewalk }.OrderBy(c => c).ToArray(),
                allowed);
            Assert.IsFalse(ZoneCode.IsAllowed(ZoneCode.CrosswalkUnmarked));
            Assert.IsFalse(ZoneCode.IsAllowed(ZoneCode.Ground));
            Assert.IsFalse(ZoneCode.IsAllowed(ZoneCode.NoData));
        }

        [Test]
        public void ClassPriorityIsTotal()
        {
            var seen = new HashSet<int>();
            foreach (byte code in ZoneCode.All) { Assert.IsTrue(seen.Add(ZoneCode.ClassPriority(code)), "tie at code " + code); }
            Assert.Greater(ZoneCode.ClassPriority(ZoneCode.CrosswalkMarked), ZoneCode.ClassPriority(ZoneCode.Street));
        }

        [Test]
        public void DownsamplePriorityRanksAllowedCodesDistinctly()
        {
            var ranks = ZoneCode.DefaultAllowed.Select(ZoneCode.DownsamplePriority).ToArray();
            Assert.AreEqual(ranks.Length, ranks.Distinct().Count());
            foreach (int r in ranks) { Assert.Greater(r, 0); }
        }
    }
}
