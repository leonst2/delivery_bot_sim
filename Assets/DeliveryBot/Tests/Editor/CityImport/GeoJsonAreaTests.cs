using System.Globalization;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    /// <summary>GeoJSON area reading: accepted inputs, lon/lat order, errors and warnings.</summary>
    public class GeoJsonAreaTests
    {
        private const double West = 10.89730455771246;
        private const double South = 48.35765152070968;
        private const double East = 10.905677519162737;
        private const double North = 48.360250266915216;

        private static string N(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }

        private static string Ring(double w, double s, double e, double n)
        {
            return string.Format(CultureInfo.InvariantCulture, "[[{0},{1}],[{2},{1}],[{2},{3}],[{0},{3}],[{0},{1}]]",
                N(w), N(s), N(e), N(n));
        }

        private static string Polygon(double w, double s, double e, double n)
        {
            return "{\"type\":\"Polygon\",\"coordinates\":[" + Ring(w, s, e, n) + "]}";
        }

        private static string Collection(params string[] geometries)
        {
            var features = new System.Collections.Generic.List<string>();
            foreach (string g in geometries)
            {
                features.Add("{\"type\":\"Feature\",\"properties\":{},\"geometry\":" + g + "}");
            }
            return "{\"type\":\"FeatureCollection\",\"features\":[" + string.Join(",", features) + "]}";
        }

        [Test]
        public void GeojsonIoRectangle_GivesCommittedBboxAndOrigin()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Polygon(West, South, East, North)));
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(South, a.South);
            Assert.AreEqual(West, a.West);
            Assert.AreEqual(North, a.North);
            Assert.AreEqual(East, a.East);
            Assert.AreEqual(48.35895, a.OriginLat);
            Assert.AreEqual(10.90149, a.OriginLon);
            Assert.AreEqual(1, a.GeometryCount);
            Assert.AreEqual(0, a.Warnings.Count, string.Join("; ", a.Warnings));
            Assert.AreEqual(620.0, a.WidthMetres, 10.0);
            Assert.AreEqual(290.0, a.HeightMetres, 10.0);
        }

        [Test]
        public void AcceptedInputTypes_GiveTheSameBbox()
        {
            string polygon = Polygon(West, South, East, North);
            string[] inputs =
            {
                polygon,
                "{\"type\":\"Feature\",\"geometry\":" + polygon + "}",
                "{\"type\":\"GeometryCollection\",\"geometries\":[" + polygon + "]}",
                "{\"type\":\"MultiPolygon\",\"coordinates\":[" + "[" + Ring(West, South, East, North) + "]" + "]}",
                "{\"type\":\"LineString\",\"coordinates\":[[" + N(West) + "," + N(South) + "],[" + N(East) + "," + N(North) + "]]}",
                "{\"type\":\"MultiPoint\",\"coordinates\":[[" + N(West) + "," + N(South) + "],[" + N(East) + "," + N(North) + "]]}",
            };
            foreach (string input in inputs)
            {
                GeoJsonArea a = GeoJsonArea.Parse(input);
                Assert.IsTrue(a.IsValid, input + " -> " + string.Join("; ", a.Errors));
                Assert.AreEqual(South, a.South, input);
                Assert.AreEqual(West, a.West, input);
                Assert.AreEqual(North, a.North, input);
                Assert.AreEqual(East, a.East, input);
            }
        }

        [Test]
        public void UnclosedRectangleAndAltitude_AreAccepted()
        {
            const string unclosed =
                "{\"type\":\"Polygon\",\"coordinates\":[[[10,48,5],[10.01,48,5],[10.01,48.01,5],[10,48.01,5]]]}";
            GeoJsonArea a = GeoJsonArea.Parse(unclosed);
            Assert.IsTrue(a.IsValid);
            Assert.AreEqual(0, a.Warnings.Count);
            Assert.AreEqual(48.0, a.South);
            Assert.AreEqual(10.01, a.East);
        }

        [Test]
        public void CoordinateOrder_IsLonThenLat()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Polygon(10.0, 48.0, 10.5, 48.5));
            Assert.AreEqual(48.0, a.South);
            Assert.AreEqual(48.5, a.North);
            Assert.AreEqual(10.0, a.West);
            Assert.AreEqual(10.5, a.East);
        }

        [Test]
        public void LatLonSwapped_OutOfRangeLatitudeIsAnError()
        {
            // [lat, lon] read as [lon, lat]: the "latitude" 100 is out of range.
            GeoJsonArea a = GeoJsonArea.Parse("{\"type\":\"Polygon\",\"coordinates\":[[[48,100],[48.1,100],[48.1,100.1],[48,100.1]]]}");
            Assert.IsFalse(a.IsValid);
            Assert.AreEqual(1, a.Errors.Count);
            StringAssert.StartsWith("Coordinate out of range", a.Errors[0]);
            StringAssert.Contains("[lon, lat]", a.Errors[0]);
        }

        [Test]
        public void Errors_HaveTheirMessages()
        {
            Assert.AreEqual("The GeoJSON is empty.", GeoJsonArea.Parse("   ").Errors[0]);
            Assert.AreEqual("The GeoJSON is empty.", GeoJsonArea.Parse(null).Errors[0]);

            GeoJsonArea bad = GeoJsonArea.Parse("{not json");
            Assert.IsFalse(bad.IsValid);
            StringAssert.StartsWith("The file is not valid JSON: ", bad.Errors[0]);

            Assert.AreEqual("The GeoJSON has no coordinates.",
                GeoJsonArea.Parse("{\"type\":\"FeatureCollection\",\"features\":[]}").Errors[0]);
            Assert.AreEqual("The GeoJSON has no coordinates.", GeoJsonArea.Parse("[1,2]").Errors[0]);

            GeoJsonArea point = GeoJsonArea.Parse("{\"type\":\"Point\",\"coordinates\":[10,48]}");
            Assert.IsFalse(point.IsValid);
            Assert.AreEqual("The area has zero width or height.", point.Errors[0]);

            GeoJsonArea line = GeoJsonArea.Parse("{\"type\":\"LineString\",\"coordinates\":[[10,48],[10.1,48]]}");
            Assert.AreEqual("The area has zero width or height.", line.Errors[0]);

            Assert.IsFalse(GeoJsonArea.Parse("{\"type\":\"Point\",\"coordinates\":[200,48]}").IsValid);
            Assert.IsFalse(GeoJsonArea.Parse("{\"type\":\"Point\",\"coordinates\":[10,-91]}").IsValid);
        }

        [Test]
        public void SeveralGeometries_WarnAboutTheMerge()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(
                Polygon(10.000, 48.000, 10.002, 48.002), Polygon(10.003, 48.003, 10.005, 48.005)));
            Assert.IsTrue(a.IsValid);
            Assert.AreEqual(2, a.GeometryCount);
            Assert.AreEqual(1, a.Warnings.Count);
            Assert.AreEqual("2 geometries were merged into one bounding box.", a.Warnings[0]);
            Assert.AreEqual(48.0, a.South);
            Assert.AreEqual(48.005, a.North);
        }

        [Test]
        public void NonRectangularPolygon_Warns()
        {
            const string triangle = "{\"type\":\"Polygon\",\"coordinates\":[[[10,48],[10.002,48],[10.001,48.002],[10,48]]]}";
            GeoJsonArea a = GeoJsonArea.Parse(triangle);
            Assert.IsTrue(a.IsValid);
            Assert.AreEqual(1, a.Warnings.Count);
            Assert.AreEqual("A polygon is not an axis-aligned rectangle; its bounding box is used.", a.Warnings[0]);

            const string rotated =
                "{\"type\":\"Polygon\",\"coordinates\":[[[10.001,48],[10.002,48.001],[10.001,48.002],[10,48.001],[10.001,48]]]}";
            Assert.AreEqual(1, GeoJsonArea.Parse(rotated).Warnings.Count);

            const string withHole =
                "{\"type\":\"Polygon\",\"coordinates\":[" +
                "[[10,48],[10.01,48],[10.01,48.01],[10,48.01],[10,48]]," +
                "[[10.002,48.002],[10.004,48.002],[10.004,48.004],[10.002,48.004],[10.002,48.002]]]}";
            Assert.AreEqual(1, GeoJsonArea.Parse(withHole).Warnings.Count);
        }

        [Test]
        public void LongSide_Warns()
        {
            GeoJsonArea longArea = GeoJsonArea.Parse(Polygon(10.0, 48.0, 10.01, 48.02));
            Assert.IsTrue(longArea.IsValid);
            Assert.Greater(longArea.HeightMetres, GeoJsonArea.LongSideWarningMetres);
            Assert.AreEqual(1, longArea.Warnings.Count);
            StringAssert.Contains("longer than 1500 m", longArea.Warnings[0]);

            Assert.AreEqual(0, GeoJsonArea.Parse(Polygon(10.0, 48.0, 10.01, 48.01)).Warnings.Count);
        }
    }
}
