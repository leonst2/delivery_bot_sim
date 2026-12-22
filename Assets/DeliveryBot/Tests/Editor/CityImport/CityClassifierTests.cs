using System.Collections.Generic;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class CityClassifierTests
    {
        private static Dictionary<string, string> Tags(params string[] kv)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < kv.Length; i += 2) { d[kv[i]] = kv[i + 1]; }
            return d;
        }

        private static Classification Way(params string[] kv)
        {
            return CityClassifier.Classify(OsmType.Way, Tags(kv));
        }

        private static Classification Node(params string[] kv)
        {
            return CityClassifier.Classify(OsmType.Node, Tags(kv));
        }

        [Test]
        public void StreetWithSeparateSidewalk_IsStreet()
        {
            Assert.AreEqual(CityClass.Street, Way("highway", "residential", "sidewalk", "separate").Class);
            Assert.AreEqual(CityClass.Street, Way("highway", "secondary", "lanes", "2").Class);
            Assert.AreEqual(CityClass.Street, Way("highway", "service").Class);
            Assert.AreEqual(CityClass.Street, Way("highway", "cycleway").Class);
        }

        [Test]
        public void Footways_AreSidewalk()
        {
            Assert.AreEqual(CityClass.Sidewalk, Way("highway", "footway", "footway", "sidewalk").Class);
            Assert.AreEqual(CityClass.Sidewalk, Way("highway", "pedestrian").Class);
            Assert.AreEqual(CityClass.Sidewalk, Way("highway", "path").Class);
        }

        [Test]
        public void DashedTrafficSignalCrossingNode_IsMarkedCrosswalk()
        {
            Classification c = Node("highway", "crossing", "crossing", "traffic_signals", "crossing:markings", "dashed");
            Assert.AreEqual(CityClass.Crosswalk, c.Class);
            Assert.IsTrue(c.Marked);
        }

        [Test]
        public void UnmarkedCrossingWithMarkingsNo_IsUnmarkedCrosswalk()
        {
            Classification c = Node("highway", "crossing", "crossing", "unmarked", "crossing:markings", "no");
            Assert.AreEqual(CityClass.Crosswalk, c.Class);
            Assert.IsFalse(c.Marked);
            // Explicit markings=no beats a marked-looking crossing value.
            Assert.IsFalse(Node("highway", "crossing", "crossing", "traffic_signals", "crossing:markings", "no").Marked);
        }

        [Test]
        public void CrossingMarking_FallsBackToCrossingValue()
        {
            Assert.IsTrue(Node("highway", "crossing", "crossing", "zebra").Marked);
            Assert.IsTrue(Node("highway", "crossing", "crossing", "marked").Marked);
            Assert.IsFalse(Node("highway", "crossing", "crossing", "unmarked").Marked);
            Assert.IsFalse(Node("highway", "crossing").Marked);
        }

        [Test]
        public void FootwayCrossingWay_IsCrosswalkNotSidewalk()
        {
            Classification c = Way("highway", "footway", "footway", "crossing", "crossing", "marked");
            Assert.AreEqual(CityClass.Crosswalk, c.Class);
            Assert.IsTrue(c.Marked);
        }

        [Test]
        public void TrafficIsland_Tram_Steps()
        {
            Assert.AreEqual(CityClass.TrafficIsland, Way("area:highway", "traffic_island").Class);
            Assert.AreEqual(CityClass.Tram, Way("railway", "tram").Class);
            Assert.AreEqual(CityClass.Steps, Way("highway", "steps").Class);
        }

        [Test]
        public void GreenWaterAndVegetation()
        {
            Assert.AreEqual(CityClass.Meadow, Way("landuse", "grass").Class);
            Assert.AreEqual(CityClass.Meadow, Way("leisure", "park").Class);
            Assert.AreEqual(CityClass.Water, Way("waterway", "stream").Class);
            Assert.AreEqual(CityClass.Vegetation, Node("natural", "tree").Class);
        }

        [Test]
        public void BuildingsBarriersFurniture()
        {
            Assert.AreEqual(CityClass.Building, Way("building", "yes").Class);
            Assert.AreEqual(CityClass.Building, Way("building:part", "yes").Class);
            Assert.AreEqual(CityClass.Barrier, Way("barrier", "fence").Class);
            Assert.AreEqual(CityClass.Barrier, Node("barrier", "kerb", "kerb", "lowered").Class);
            Assert.AreEqual(CityClass.Furniture, Node("amenity", "bench").Class);
        }

        [Test]
        public void Underground_IsIgnored()
        {
            Assert.AreEqual(CityClass.Ignored, Way("highway", "residential", "tunnel", "yes").Class);
            Assert.AreEqual(CityClass.Ignored, Way("waterway", "stream", "tunnel", "culvert").Class);
            Assert.AreEqual(CityClass.Ignored, Way("highway", "footway", "layer", "-1").Class);
            Assert.AreEqual(CityClass.Ignored, Way("building", "yes", "location", "underground").Class);
            Assert.AreEqual("underground", Way("highway", "service", "tunnel", "yes").Rule);
        }

        [Test]
        public void BuildingPassageAndNonNegativeLayer_AreKept()
        {
            Assert.AreEqual(CityClass.Sidewalk, Way("highway", "footway", "tunnel", "building_passage").Class);
            Assert.AreEqual(CityClass.Street, Way("highway", "service", "tunnel", "no").Class);
            Assert.AreEqual(CityClass.Street, Way("highway", "service", "layer", "1").Class);
            Assert.AreEqual(CityClass.Street, Way("highway", "service", "layer", "bogus").Class);
        }

        [Test]
        public void UnknownTags_AreUnclassified()
        {
            Assert.AreEqual(CityClass.Unclassified, Way("foo", "bar").Class);
        }

        [Test]
        public void ParseOverrides_AcceptsClassNamesAndCrosswalkVariants()
        {
            var problems = new List<string>();
            Dictionary<string, Classification> o = CityClassifier.ParseOverrides(@"{
                ""_comment"": ""ignored"",
                ""way/1"": ""Sidewalk"",
                ""node/2"": ""crosswalk"",
                ""node/3"": ""crosswalk_unmarked"" }", problems);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(3, o.Count);
            Assert.AreEqual(CityClass.Sidewalk, o["way/1"].Class);
            Assert.AreEqual("override", o["way/1"].Rule);
            Assert.IsTrue(o["node/2"].Marked);
            Assert.AreEqual(CityClass.Crosswalk, o["node/3"].Class);
            Assert.IsFalse(o["node/3"].Marked);
        }

        [Test]
        public void ParseOverrides_InvalidNamesAreReported()
        {
            var problems = new List<string>();
            Dictionary<string, Classification> o = CityClassifier.ParseOverrides(@"{
                ""way/1"": ""5"", ""way/2"": ""Foo"", ""bad/3"": ""Street"", ""way/4"": ""Street"" }", problems);
            Assert.AreEqual(3, problems.Count);
            Assert.AreEqual(1, o.Count);
            Assert.IsTrue(o.ContainsKey("way/4"));
        }

        [Test]
        public void ParseOverrides_SkipsTramsSection()
        {
            var problems = new List<string>();
            Dictionary<string, Classification> o = CityClassifier.ParseOverrides(@"{
                ""way/1"": ""Sidewalk"", ""trams"": { ""way/2"": ""exclude"" } }", problems);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(1, o.Count);
        }

        [Test]
        public void ParseOverrides_SkipsBridgesSectionAndKeepsClassOverrides()
        {
            var problems = new List<string>();
            Dictionary<string, Classification> o = CityClassifier.ParseOverrides(@"{
                ""way/1"": ""Sidewalk"", ""bridges"": { ""way/2"": { ""cutting"": true } }, ""way/3"": ""Street"" }", problems);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(2, o.Count);
            Assert.AreEqual(CityClass.Sidewalk, o["way/1"].Class);
            Assert.AreEqual(CityClass.Street, o["way/3"].Class);
            Assert.IsFalse(o.ContainsKey("bridges"));
        }

        [Test]
        public void ParseOverrides_UnknownKeysAreStillReportedNextToBridges()
        {
            var problems = new List<string>();
            Dictionary<string, Classification> o = CityClassifier.ParseOverrides(@"{
                ""bridges"": { }, ""bridgez"": { ""way/2"": 1 }, ""way/1"": ""Street"" }", problems);
            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual(1, o.Count);
        }

        private const string Snapshot = @"{ ""elements"": [
            { ""type"": ""node"", ""id"": 1, ""lat"": 48.0, ""lon"": 10.0 },
            { ""type"": ""node"", ""id"": 2, ""lat"": 48.0, ""lon"": 10.0, ""tags"": { ""highway"": ""crossing"", ""crossing"": ""traffic_signals"", ""crossing:markings"": ""dashed"" } },
            { ""type"": ""node"", ""id"": 3, ""lat"": 48.0, ""lon"": 10.0, ""tags"": { ""highway"": ""crossing"", ""crossing"": ""unmarked"", ""crossing:markings"": ""no"" } },
            { ""type"": ""node"", ""id"": 4, ""lat"": 48.0, ""lon"": 10.0, ""tags"": { ""mystery"": ""thing"", ""name"": ""Zork"" } },
            { ""type"": ""way"", ""id"": 10, ""nodes"": [1, 2], ""tags"": { ""highway"": ""residential"", ""sidewalk"": ""separate"" } },
            { ""type"": ""way"", ""id"": 11, ""nodes"": [1, 2], ""tags"": { ""highway"": ""footway"", ""tunnel"": ""yes"" } },
            { ""type"": ""way"", ""id"": 12, ""nodes"": [1, 2] },
            { ""type"": ""relation"", ""id"": 20, ""members"": [], ""tags"": { ""type"": ""multipolygon"", ""building"": ""yes"" } }
        ] }";

        [Test]
        public void ClassifyAll_CountsSkipsUntaggedAndListsUnclassified()
        {
            CityClassification r = CityClassifier.ClassifyAll(OsmData.Parse(Snapshot));
            Assert.AreEqual(1, r.Count(CityClass.Street));
            Assert.AreEqual(1, r.Count(CityClass.Ignored));       // tunnel footway
            Assert.AreEqual(2, r.Count(CityClass.Crosswalk));
            Assert.AreEqual(1, r.MarkedCrosswalks);
            Assert.AreEqual(1, r.UnmarkedCrosswalks);
            Assert.AreEqual(1, r.Count(CityClass.Building));
            Assert.AreEqual(1, r.Count(CityClass.Unclassified));
            Assert.AreEqual(1, r.Unclassified.Count);
            StringAssert.StartsWith("node/4:", r.Unclassified[0]);
            StringAssert.Contains("mystery=thing", r.Unclassified[0]);
            // node/1 (no tags) and way/12 (no tags) are not classified at all.
            Assert.AreEqual(6, r.Elements.Count);
            foreach (ClassifiedElement e in r.Elements)
            {
                Assert.IsTrue(e.Element.HasTags);
            }
            StringAssert.Contains("node/4", r.FormatSummary());
        }

        [Test]
        public void ClassifyAll_OverrideWinsIncludingOverUndergroundAndOverRules()
        {
            var problems = new List<string>();
            Dictionary<string, Classification> overrides = CityClassifier.ParseOverrides(
                @"{ ""way/11"": ""Sidewalk"", ""way/10"": ""Sidewalk"", ""node/4"": ""Furniture"", ""node/3"": ""crosswalk"" }", problems);
            CityClassification r = CityClassifier.ClassifyAll(OsmData.Parse(Snapshot), overrides);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(2, r.Count(CityClass.Sidewalk));
            Assert.AreEqual(0, r.Count(CityClass.Street));
            Assert.AreEqual(0, r.Count(CityClass.Ignored));
            Assert.AreEqual(0, r.Count(CityClass.Unclassified));
            Assert.AreEqual(0, r.Unclassified.Count);
            Assert.AreEqual(1, r.Count(CityClass.Furniture));
            Assert.AreEqual(2, r.MarkedCrosswalks);
            Assert.AreEqual(0, r.UnmarkedCrosswalks);
        }

        [Test]
        public void ClassifyAll_OverrideForUnknownElementIsReported()
        {
            var overrides = CityClassifier.ParseOverrides(@"{ ""way/999"": ""Street"" }", null);
            CityClassification r = CityClassifier.ClassifyAll(OsmData.Parse(Snapshot), overrides);
            Assert.AreEqual(1, r.Problems.Count);
            StringAssert.Contains("way/999", r.Problems[0]);
        }

        [Test]
        public void ClassifyAll_TwiceGivesIdenticalOutput()
        {
            OsmData data = OsmData.Parse(Snapshot);
            var overrides = CityClassifier.ParseOverrides(@"{ ""way/10"": ""Sidewalk"" }", null);
            CityClassification a = CityClassifier.ClassifyAll(data, overrides);
            CityClassification b = CityClassifier.ClassifyAll(data, overrides);
            Assert.AreEqual(a.FormatSummary(), b.FormatSummary());
            Assert.AreEqual(a.Elements.Count, b.Elements.Count);
            for (int i = 0; i < a.Elements.Count; i++)
            {
                Assert.AreEqual(a.Elements[i].Element.Key, b.Elements[i].Element.Key);
                Assert.AreEqual(a.Elements[i].Result.Class, b.Elements[i].Result.Class);
                Assert.AreEqual(a.Elements[i].Result.Marked, b.Elements[i].Result.Marked);
            }
        }
    }
}
