using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class OsmDataTests
    {
        private const string Json = @"{ ""elements"": [
            { ""type"": ""way"", ""id"": 20, ""nodes"": [3, 2, 1], ""tags"": { ""highway"": ""residential"", ""check_date"": ""2026-05-01"", ""lanes"": 2 } },
            { ""type"": ""node"", ""id"": 2, ""lat"": 48.37, ""lon"": 10.9 },
            { ""type"": ""node"", ""id"": 1, ""lat"": 48.371, ""lon"": 10.901, ""tags"": { ""natural"": ""tree"" } },
            { ""type"": ""relation"", ""id"": 5, ""members"": [ { ""type"": ""way"", ""ref"": 20, ""role"": ""outer"" }, { ""type"": ""node"", ""ref"": 1 } ], ""tags"": { ""type"": ""multipolygon"" } },
            { ""type"": ""way"", ""id"": 10, ""nodes"": [1, 2] }
        ] }";

        [Test]
        public void Parse_SortsElementsByIdAndCountsTypes()
        {
            OsmData data = OsmData.Parse(Json);
            Assert.AreEqual(2, data.Nodes.Count);
            Assert.AreEqual(2, data.Ways.Count);
            Assert.AreEqual(1, data.Relations.Count);
            Assert.AreEqual(1, data.Nodes[0].Id);
            Assert.AreEqual(2, data.Nodes[1].Id);
            Assert.AreEqual(10, data.Ways[0].Id);
            Assert.AreEqual(20, data.Ways[1].Id);
        }

        [Test]
        public void Parse_ReadsNodeWayAndRelationFields()
        {
            OsmData data = OsmData.Parse(Json);
            Assert.IsTrue(data.TryGetNode(1, out OsmNode node));
            Assert.AreEqual(48.371, node.Lat, 1e-12);
            Assert.AreEqual(10.901, node.Lon, 1e-12);
            Assert.IsTrue(data.TryGetWay(20, out OsmWay way));
            CollectionAssert.AreEqual(new long[] { 3, 2, 1 }, way.NodeIds);
            Assert.IsTrue(data.TryGetRelation(5, out OsmRelation relation));
            Assert.AreEqual(2, relation.Members.Count);
            Assert.AreEqual(OsmType.Way, relation.Members[0].Type);
            Assert.AreEqual(20, relation.Members[0].Ref);
            Assert.AreEqual("outer", relation.Members[0].Role);
            Assert.AreEqual(OsmType.Node, relation.Members[1].Type);
            Assert.AreEqual(string.Empty, relation.Members[1].Role);
        }

        [Test]
        public void MissingTags_AreEmptyNotNull()
        {
            OsmData data = OsmData.Parse(Json);
            data.TryGetNode(2, out OsmNode node);
            data.TryGetWay(10, out OsmWay way);
            Assert.IsFalse(node.HasTags);
            Assert.IsFalse(way.HasTags);
            Assert.IsNotNull(node.Tags);
            Assert.AreEqual(0, way.Tags.Count);
            Assert.IsNull(node.Tag("highway"));
        }

        [Test]
        public void Tags_RoundTripStringsNumbersAndDateLikeValues()
        {
            OsmData data = OsmData.Parse(Json);
            data.TryGetWay(20, out OsmWay way);
            Assert.AreEqual("residential", way.Tag("highway"));
            Assert.AreEqual("2026-05-01", way.Tag("check_date"));
            Assert.AreEqual("2", way.Tag("lanes"));
        }

        [Test]
        public void TryGet_ReturnsFalseForUnknownIds()
        {
            OsmData data = OsmData.Parse(Json);
            Assert.IsFalse(data.TryGetNode(99, out _));
            Assert.IsFalse(data.TryGetWay(1, out _));
            Assert.IsFalse(data.TryGetRelation(20, out _));
        }

        [Test]
        public void Key_IsTypeSlashId()
        {
            OsmData data = OsmData.Parse(Json);
            data.TryGetNode(1, out OsmNode node);
            data.TryGetWay(20, out OsmWay way);
            data.TryGetRelation(5, out OsmRelation relation);
            Assert.AreEqual("node/1", node.Key);
            Assert.AreEqual("way/20", way.Key);
            Assert.AreEqual("relation/5", relation.Key);
            Assert.AreEqual("way/7", OsmData.Key(OsmType.Way, 7));
        }

        [Test]
        public void SameIdDifferentTypes_AreSeparateElements()
        {
            OsmData data = OsmData.Parse(@"{ ""elements"": [
                { ""type"": ""node"", ""id"": 1, ""lat"": 1, ""lon"": 2 },
                { ""type"": ""way"", ""id"": 1, ""nodes"": [1, 1] } ] }");
            Assert.AreEqual(1, data.Nodes.Count);
            Assert.AreEqual(1, data.Ways.Count);
        }

        [Test]
        public void IsClosed_NeedsFourIdsWithRepeatedFirst()
        {
            OsmData data = OsmData.Parse(@"{ ""elements"": [
                { ""type"": ""way"", ""id"": 1, ""nodes"": [1, 2, 3, 1] },
                { ""type"": ""way"", ""id"": 2, ""nodes"": [1, 2, 1] },
                { ""type"": ""way"", ""id"": 3, ""nodes"": [1, 2, 3] } ] }");
            data.TryGetWay(1, out OsmWay closed);
            data.TryGetWay(2, out OsmWay degenerate);
            data.TryGetWay(3, out OsmWay open);
            Assert.IsTrue(closed.IsClosed);
            Assert.IsFalse(degenerate.IsClosed);
            Assert.IsFalse(open.IsClosed);
        }

        [Test]
        public void Parse_UnknownElementTypeThrows()
        {
            Assert.Throws<System.FormatException>(() =>
                OsmData.Parse(@"{ ""elements"": [ { ""type"": ""area"", ""id"": 1 } ] }"));
        }

        [Test]
        public void AreaDefinition_ParsesBboxOriginAndCreatesProjection()
        {
            AreaDefinition area = AreaDefinition.Parse(@"{ ""city"": ""Augsburg"",
                ""bbox"": { ""south"": 48.36, ""west"": 10.89, ""north"": 48.37, ""east"": 10.9 },
                ""origin"": { ""lat"": 48.365, ""lon"": 10.895 } }");
            Assert.AreEqual("Augsburg", area.City);
            Assert.AreEqual(48.36, area.South, 1e-12);
            Assert.AreEqual(10.89, area.West, 1e-12);
            Assert.AreEqual(48.37, area.North, 1e-12);
            Assert.AreEqual(10.9, area.East, 1e-12);
            GeoProjection projection = area.CreateProjection();
            Assert.AreEqual(48.365, projection.OriginLat, 1e-12);
            Assert.AreEqual(10.895, projection.OriginLon, 1e-12);
            MapPoint origin = projection.ToMap(48.365, 10.895);
            Assert.AreEqual(0.0, origin.X, 1e-9);
            Assert.AreEqual(0.0, origin.Y, 1e-9);
        }

        [Test]
        public void AreaDefinition_MissingBboxThrows()
        {
            Assert.Throws<System.FormatException>(() =>
                AreaDefinition.Parse(@"{ ""city"": ""X"", ""origin"": { ""lat"": 1, ""lon"": 2 } }"));
        }
    }
}
