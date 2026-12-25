using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CityImport.Tests
{
    /// <summary>Area folder text and files: name validation, area.json format, overwrite behaviour.</summary>
    public class AreaFolderWriterTests
    {
        private const string AugsburgGeoJson =
            "{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"properties\":{},\"geometry\":" +
            "{\"type\":\"Polygon\",\"coordinates\":[[[10.89730455771246,48.35765152070968],[10.905677519162737,48.35765152070968]," +
            "[10.905677519162737,48.360250266915216],[10.89730455771246,48.360250266915216],[10.89730455771246,48.35765152070968]]]}}]}";

        // L-shaped ring (lon, lat): 12-15 decimals, negative latitude, integer-valued longitude 10.
        private const string LShapeGeoJson =
            "{\"type\":\"Feature\",\"properties\":{},\"geometry\":{\"type\":\"Polygon\",\"coordinates\":[[" +
            "[10,-33.123456789012],[10.001234567890123,-33.123456789012],[10.001234567890123,-33.122123456789012]," +
            "[10.00061234567891,-33.122123456789012],[10.00061234567891,-33.1215],[10,-33.1215],[10,-33.123456789012]]]}}";

        private string _temp;

        [SetUp]
        public void SetUp()
        {
            _temp = Path.Combine(Path.GetTempPath(), "area_folder_writer_" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (_temp != null && Directory.Exists(_temp))
            {
                Directory.Delete(_temp, true);
            }
        }

        [TestCase("augsburg")]
        [TestCase("a")]
        [TestCase("city_2")]
        [TestCase("a1_b2")]
        public void ValidateName_AcceptsGoodNames(string name)
        {
            Assert.IsNull(AreaFolderWriter.ValidateName(name));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("Augsburg")]
        [TestCase("1city")]
        [TestCase("_city")]
        [TestCase("my city")]
        [TestCase("my-city")]
        [TestCase("stadt\u00e4")]
        [TestCase("augsburg\n")]
        [TestCase("augsburg ")]
        [TestCase("../x")]
        public void ValidateName_RejectsBadNames(string name)
        {
            Assert.IsNotNull(AreaFolderWriter.ValidateName(name), "'" + name + "'");
        }

        [Test]
        public void ValidateName_Messages()
        {
            Assert.AreEqual("The map name is empty.", AreaFolderWriter.ValidateName(""));
            StringAssert.StartsWith("The map name must be lowercase", AreaFolderWriter.ValidateName("Bad"));
        }

        [Test]
        public void BuildAreaJson_ForAugsburgBbox_EqualsCommittedFile()
        {
            string committed = File.ReadAllText(Path.Combine(Application.dataPath, "City", "Osm", "augsburg", "area.json"));
            string description = "Augsburg city centre section (about 620 x 290 m), drawn in geojson.io";
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            Assert.IsTrue(area.IsValid);
            Assert.AreEqual(committed, AreaFolderWriter.BuildAreaJson("augsburg", description, area));
        }

        [Test]
        public void BuildAreaJson_PolygonArea_RoundTripsThroughAreaDefinition()
        {
            GeoJsonArea area = GeoJsonArea.Parse(LShapeGeoJson);
            Assert.IsTrue(area.IsValid);
            Assert.IsTrue(area.HasPolygon);
            Assert.AreEqual(6, area.Polygon.Count);
            AreaDefinition parsed = AreaDefinition.Parse(AreaFolderWriter.BuildAreaJson("l_shape", "d", area));
            Assert.IsTrue(parsed.HasPolygon);
            Assert.AreEqual(area.Polygon.Count, parsed.Polygon.Count);
            for (int i = 0; i < area.Polygon.Count; i++)
            {
                Assert.AreEqual(area.Polygon[i].Lat, parsed.Polygon[i].Lat, "lat " + i);
                Assert.AreEqual(area.Polygon[i].Lon, parsed.Polygon[i].Lon, "lon " + i);
            }
            Assert.AreEqual(10.0, parsed.Polygon[0].Lon);
            Assert.Less(parsed.Polygon[0].Lat, 0.0);
        }

        [Test]
        public void BuildAreaJson_PolygonArea_KeyOrderLinesAndDeterminism()
        {
            GeoJsonArea area = GeoJsonArea.Parse(LShapeGeoJson);
            string text = AreaFolderWriter.BuildAreaJson("l_shape", "d", area);
            int origin = text.IndexOf("\"origin\"", StringComparison.Ordinal);
            int polygon = text.IndexOf("\"polygon\"", StringComparison.Ordinal);
            int query = text.IndexOf("\"query\"", StringComparison.Ordinal);
            Assert.Greater(origin, 0);
            Assert.Greater(polygon, origin);
            Assert.Greater(query, polygon);
            Assert.AreEqual(area.Polygon.Count, text.Split('\n').Count(l => l.Contains("\"lat\"") && l.Contains("\"lon\"") && l.Contains("{")));
            Assert.IsFalse(text.Contains("\r"));
            Assert.AreEqual(text, AreaFolderWriter.BuildAreaJson("l_shape", "d", area));
        }

        [Test]
        public void BuildAreaJson_RectangleArea_HasNoPolygonKey()
        {
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            Assert.IsFalse(area.HasPolygon);
            string text = AreaFolderWriter.BuildAreaJson("augsburg", "d", area);
            Assert.IsFalse(text.Contains("polygon"));
            Assert.IsFalse(AreaDefinition.Parse(text).HasPolygon);
        }

        [Test]
        public void BuildAreaJson_OnlyDescriptionDiffers_WhenDescriptionChanges()
        {
            string committed = File.ReadAllText(Path.Combine(Application.dataPath, "City", "Osm", "augsburg", "area.json"));
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            string text = AreaFolderWriter.BuildAreaJson("augsburg", AreaFolderWriter.DefaultDescription(area), area);
            string[] a = committed.Split('\n');
            string[] b = text.Split('\n');
            Assert.AreEqual(a.Length, b.Length);
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i].TrimStart().StartsWith("\"description\""))
                {
                    continue;
                }
                Assert.AreEqual(a[i], b[i], "line " + (i + 1));
            }
            StringAssert.Contains("\"description\": \"Area imported from GeoJSON (about ", text);
        }

        [Test]
        public void BuildAreaJson_EscapesDescription_AndEndsWithNewline()
        {
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            string text = AreaFolderWriter.BuildAreaJson("x", "say \"hi\"\\", area);
            StringAssert.Contains("\"description\": \"say \\\"hi\\\"\\\\\"", text);
            Assert.IsTrue(text.EndsWith("}\n"));
            Assert.IsFalse(text.Contains("\r"));
            StringAssert.Contains("\"query\": \"query.overpassql\"", text);
        }

        [Test]
        public void BuildAreaJson_RejectsBadInput()
        {
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            Assert.Throws<ArgumentException>(() => AreaFolderWriter.BuildAreaJson("Bad Name", "d", area));
            Assert.Throws<ArgumentException>(() => AreaFolderWriter.BuildAreaJson("ok", "d", null));
            Assert.Throws<ArgumentException>(() => AreaFolderWriter.BuildAreaJson("ok", "d", GeoJsonArea.Parse("")));
        }

        [Test]
        public void DefaultDescription_UsesWholeMetres()
        {
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            string d = AreaFolderWriter.DefaultDescription(area);
            StringAssert.StartsWith("Area imported from GeoJSON (about ", d);
            StringAssert.EndsWith(" m)", d);
        }

        [Test]
        public void BuildOverridesJson_IsEmptyObject()
        {
            Assert.AreEqual("{}\n", AreaFolderWriter.BuildOverridesJson());
        }

        [Test]
        public void Write_CreatesFiles_AndKeepsExistingOverrides()
        {
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            string folder = Path.Combine(_temp, "map_a");
            Assert.IsFalse(AreaFolderWriter.AreaExists(folder));

            AreaFolderWriter.Write(folder, "map_a", "first", area, "query one");
            Assert.IsTrue(AreaFolderWriter.AreaExists(folder));
            Assert.AreEqual("{}\n", File.ReadAllText(Path.Combine(folder, AreaFolderWriter.OverridesFileName)));
            Assert.AreEqual("query one", File.ReadAllText(Path.Combine(folder, AreaFolderWriter.QueryFileName)));
            byte[] bytes = File.ReadAllBytes(Path.Combine(folder, AreaFolderWriter.AreaFileName));
            Assert.AreNotEqual(0xEF, bytes[0], "no BOM");
            StringAssert.Contains("\"description\": \"first\"", File.ReadAllText(Path.Combine(folder, AreaFolderWriter.AreaFileName)));

            string overridesPath = Path.Combine(folder, AreaFolderWriter.OverridesFileName);
            File.WriteAllText(overridesPath, "{\"keep\": true}\n");

            AreaFolderWriter.Write(folder, "map_a", "second", area, "query two");
            Assert.AreEqual("{\"keep\": true}\n", File.ReadAllText(overridesPath));
            Assert.AreEqual("query two", File.ReadAllText(Path.Combine(folder, AreaFolderWriter.QueryFileName)));
            StringAssert.Contains("\"description\": \"second\"", File.ReadAllText(Path.Combine(folder, AreaFolderWriter.AreaFileName)));
        }

        [Test]
        public void Write_RejectsEmptyTemplate_AndWritesNothing()
        {
            GeoJsonArea area = GeoJsonArea.Parse(AugsburgGeoJson);
            string folder = Path.Combine(_temp, "map_b");
            Assert.Throws<ArgumentException>(() => AreaFolderWriter.Write(folder, "map_b", "d", area, ""));
            Assert.IsFalse(Directory.Exists(folder));
        }
    }
}
