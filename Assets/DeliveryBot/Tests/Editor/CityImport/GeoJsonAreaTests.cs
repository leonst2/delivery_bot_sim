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

        private const string Pentagon =
            "{\"type\":\"Polygon\",\"coordinates\":[[[10,48],[10.004,48],[10.005,48.002],[10.002,48.004],[10,48.003],[10,48]]]}";

        private static string Circle(double lon, double lat, double radiusMetres, int vertices)
        {
            double dLat = radiusMetres / 111320.0;
            double dLon = radiusMetres / (111320.0 * System.Math.Cos(lat * System.Math.PI / 180.0));
            var pts = new System.Collections.Generic.List<string>();
            for (int i = 0; i <= vertices; i++)
            {
                double t = 2.0 * System.Math.PI * (i % vertices) / vertices;
                pts.Add("[" + N(lon + dLon * System.Math.Cos(t)) + "," + N(lat + dLat * System.Math.Sin(t)) + "]");
            }
            return "{\"type\":\"Polygon\",\"coordinates\":[[" + string.Join(",", pts) + "]]}";
        }

        [Test]
        public void SeveralRectangles_AreRejected()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(
                Polygon(10.000, 48.000, 10.002, 48.002), Polygon(10.003, 48.003, 10.005, 48.005)));
            Assert.IsFalse(a.IsValid);
            Assert.AreEqual(2, a.GeometryCount);
            Assert.AreEqual(1, a.Errors.Count);
            Assert.AreEqual("The GeoJSON has 2 separate polygons; draw one polygon (or one rectangle) for the area.", a.Errors[0]);
            Assert.IsFalse(a.HasPolygon);
        }

        [Test]
        public void NonRectangularPolygon_IsKeptWithoutWarning()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Pentagon);
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(0, a.Warnings.Count, string.Join("; ", a.Warnings));
            Assert.IsTrue(a.HasPolygon);
            Assert.AreEqual(5, a.Polygon.Count, "closing vertex dropped");
            Assert.AreEqual(48.0, a.Polygon[0].Lat);
            Assert.AreEqual(10.0, a.Polygon[0].Lon);
            Assert.AreEqual(48.0, a.Polygon[1].Lat);
            Assert.AreEqual(10.004, a.Polygon[1].Lon);
            Assert.AreEqual(48.003, a.Polygon[4].Lat);
            Assert.AreEqual(10.0, a.Polygon[4].Lon);
            Assert.AreEqual(48.0, a.South);
            Assert.AreEqual(48.004, a.North);
            Assert.AreEqual(10.0, a.West);
            Assert.AreEqual(10.005, a.East);
            Assert.AreEqual(48.002, a.OriginLat);
            Assert.AreEqual(10.0025, a.OriginLon);
        }

        [Test]
        public void UnclosedNonRectangularPolygon_KeepsAllVertices()
        {
            GeoJsonArea a = GeoJsonArea.Parse("{\"type\":\"Polygon\",\"coordinates\":[[[10,48],[10.002,48],[10.001,48.002]]]}");
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(3, a.Polygon.Count);
        }

        [Test]
        public void RotatedSquare_IsAPolygon()
        {
            GeoJsonArea a = GeoJsonArea.Parse(
                "{\"type\":\"Polygon\",\"coordinates\":[[[10.001,48],[10.002,48.001],[10.001,48.002],[10,48.001],[10.001,48]]]}");
            Assert.IsTrue(a.IsValid);
            Assert.AreEqual(0, a.Warnings.Count);
            Assert.AreEqual(4, a.Polygon.Count);
        }

        [Test]
        public void Rectangle_HasNoPolygon()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Polygon(West, South, East, North)));
            Assert.IsTrue(a.IsValid);
            Assert.IsFalse(a.HasPolygon);
            Assert.AreEqual(0, a.Polygon.Count);
        }

        [Test]
        public void TinyStrayFeature_IsIgnoredWithWarning()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Pentagon, Circle(10.01, 48.0, 1.0, 12)));
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(2, a.GeometryCount);
            Assert.AreEqual(1, a.Warnings.Count);
            StringAssert.StartsWith("1 tiny feature(s)", a.Warnings[0]);
            Assert.IsTrue(a.HasPolygon);
            Assert.AreEqual(10.005, a.East, "bbox not enlarged by the stray feature");
        }

        [Test]
        public void PolygonPlus100VertexCircle_IgnoresTheCircle()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Pentagon, Circle(10.01, 48.0, 1.0, 100)));
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(1, a.Warnings.Count, string.Join("; ", a.Warnings));
            StringAssert.Contains("1 tiny feature(s)", a.Warnings[0]);
            Assert.AreEqual(5, a.Polygon.Count);
            Assert.AreEqual(10.0, a.West);
            Assert.AreEqual(10.005, a.East);
            Assert.AreEqual(48.0, a.South);
            Assert.AreEqual(48.004, a.North);
            Assert.AreEqual(48.002, a.OriginLat);
        }

        [Test]
        public void TinyCircleNextToRectangle_RectangleStaysARectangle()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Polygon(West, South, East, North), Circle(11.0, 48.0, 1.0, 20)));
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.IsFalse(a.HasPolygon);
            Assert.AreEqual(East, a.East);
            Assert.AreEqual(1, a.Warnings.Count);
        }

        [Test]
        public void TwoRealPolygons_AreRejected()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Pentagon,
                "{\"type\":\"Polygon\",\"coordinates\":[[[10.02,48],[10.024,48],[10.025,48.002],[10.02,48]]]}"));
            Assert.IsFalse(a.IsValid);
            Assert.AreEqual("The GeoJSON has 2 separate polygons; draw one polygon (or one rectangle) for the area.", a.Errors[0]);
            Assert.AreEqual(0, a.Polygon.Count);
        }

        [Test]
        public void OnlyTinyPolygons_AreRejected()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Circle(10.0, 48.0, 1.0, 12), Circle(10.001, 48.0, 1.0, 12)));
            Assert.IsFalse(a.IsValid);
            Assert.AreEqual("The GeoJSON has 2 separate polygons; draw one polygon (or one rectangle) for the area.", a.Errors[0]);

            GeoJsonArea three = GeoJsonArea.Parse(Collection(
                Circle(10.0, 48.0, 1.0, 12), Circle(10.001, 48.0, 1.0, 12), Circle(10.002, 48.0, 1.0, 12)));
            Assert.IsFalse(three.IsValid);
            StringAssert.Contains("3 separate polygons", three.Errors[0]);
        }

        [Test]
        public void PolygonWithHole_UsesOuterRingAndWarns()
        {
            const string withHole =
                "{\"type\":\"Polygon\",\"coordinates\":[" +
                "[[10,48],[10.01,48],[10.012,48.005],[10.01,48.01],[10,48.01],[10,48]]," +
                "[[10.002,48.002],[10.004,48.002],[10.004,48.004],[10.002,48.004],[10.002,48.002]]]}";
            GeoJsonArea a = GeoJsonArea.Parse(withHole);
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(5, a.Polygon.Count);
            Assert.AreEqual(1, a.Warnings.Count);
            Assert.AreEqual("The polygon has holes; they are ignored (the outer ring is used).", a.Warnings[0]);
            Assert.AreEqual(10.012, a.East);
        }

        [Test]
        public void NonPolygonFeatures_NextToAPolygonAreIgnored()
        {
            const string line = "{\"type\":\"LineString\",\"coordinates\":[[9.9,47.9],[10.1,48.1]]}";
            GeoJsonArea a = GeoJsonArea.Parse(Collection(Pentagon, line));
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(1, a.Warnings.Count);
            Assert.AreEqual("1 non-polygon feature(s) next to the polygon were ignored.", a.Warnings[0]);
            Assert.AreEqual(5, a.Polygon.Count);
            Assert.AreEqual(10.0, a.West);
            Assert.AreEqual(10.005, a.East);

            GeoJsonArea p = GeoJsonArea.Parse(Collection(Pentagon, "{\"type\":\"Point\",\"coordinates\":[10.5,48.5]}"));
            Assert.IsTrue(p.IsValid);
            Assert.AreEqual(1, p.Warnings.Count);
            StringAssert.StartsWith("1 tiny feature(s)", p.Warnings[0]);
            Assert.AreEqual(10.005, p.East);
        }

        [Test]
        public void MultiPolygon_WithOneRealPart_KeepsThatPart()
        {
            string tiny = Circle(10.01, 48.0, 1.0, 8).Replace("{\"type\":\"Polygon\",\"coordinates\":", "").TrimEnd('}');
            string real = "[[[10,48],[10.004,48],[10.005,48.002],[10.002,48.004],[10,48.003],[10,48]]]";
            GeoJsonArea a = GeoJsonArea.Parse("{\"type\":\"MultiPolygon\",\"coordinates\":[" + real + "," + tiny + "]}");
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(5, a.Polygon.Count);
            Assert.AreEqual(1, a.Warnings.Count);
            StringAssert.StartsWith("1 tiny feature(s)", a.Warnings[0]);
            Assert.AreEqual(10.005, a.East);
        }

        [Test]
        public void MultiPolygon_WithTwoRealParts_IsRejected()
        {
            const string multi =
                "{\"type\":\"MultiPolygon\",\"coordinates\":[" +
                "[[[10,48],[10.004,48],[10.005,48.002],[10,48]]]," +
                "[[[10.02,48],[10.024,48],[10.025,48.002],[10.02,48]]]]}";
            GeoJsonArea a = GeoJsonArea.Parse(multi);
            Assert.IsFalse(a.IsValid);
            StringAssert.Contains("2 separate polygons", a.Errors[0]);
        }

        [Test]
        public void DegeneratePolygons_AreRejected()
        {
            string[] rings =
            {
                "[[10,48],[10.001,48.001],[10.002,48.002],[10,48]]",             // collinear
                "[[10,48],[10.002,48.002],[10,48]]",                               // 2 distinct points
                "[[10,48],[10,48],[10,48],[10,48],[10,48]]",                       // repeated point
                "[[10,48],[10.000001,48],[10.000001,48.000001],[10,48]]",          // area under 1 m2
            };
            for (int i = 0; i < rings.Length; i++)
            {
                GeoJsonArea a = GeoJsonArea.Parse("{\"type\":\"Polygon\",\"coordinates\":[" + rings[i] + "]}");
                Assert.IsFalse(a.IsValid, rings[i]);
                Assert.AreEqual("The polygon needs at least 3 distinct corners and an area.", a.Errors[0], rings[i]);
                Assert.AreEqual(0, a.Polygon.Count, rings[i]);
                Assert.IsFalse(a.HasPolygon, rings[i]);
            }
        }

        [Test]
        public void RepeatedVertexWithRealArea_IsAPolygon()
        {
            GeoJsonArea a = GeoJsonArea.Parse(
                "{\"type\":\"Polygon\",\"coordinates\":[[[10,48],[10.002,48.002],[10.002,48.002],[10,48.002],[10,48]]]}");
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.IsTrue(a.HasPolygon);
            Assert.AreEqual(4, a.Polygon.Count);
        }

        [Test]
        public void SeveralNonPolygonGeometries_AreMergedIntoOneBbox()
        {
            const string a1 = "{\"type\":\"LineString\",\"coordinates\":[[10,48],[10.001,48]]}";
            const string a2 = "{\"type\":\"LineString\",\"coordinates\":[[10.002,48.001],[10.003,48.001]]}";
            foreach (string input in new[] { Collection(a1, a2), "{\"type\":\"GeometryCollection\",\"geometries\":[" + a1 + "," + a2 + "]}" })
            {
                GeoJsonArea a = GeoJsonArea.Parse(input);
                Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
                Assert.AreEqual(2, a.GeometryCount);
                Assert.AreEqual(1, a.Warnings.Count, string.Join("; ", a.Warnings));
                Assert.AreEqual("2 geometries were merged into one bounding box.", a.Warnings[0]);
                Assert.AreEqual(48.0, a.South);
                Assert.AreEqual(48.001, a.North);
                Assert.AreEqual(10.0, a.West);
                Assert.AreEqual(10.003, a.East);
                Assert.IsFalse(a.HasPolygon);
            }
        }

        [Test]
        public void StrayThreshold_9mIsIgnored_11mIsKeptAsNonPolygon()
        {
            // North-south lines: the bounding box diagonal equals the length.
            string Line(double metres) =>
                "{\"type\":\"LineString\",\"coordinates\":[[10.001,48.001],[10.001," + N(48.001 + metres / 111320.0) + "]]}";

            GeoJsonArea nine = GeoJsonArea.Parse(Collection(Pentagon, Line(9.0)));
            Assert.IsTrue(nine.IsValid);
            Assert.AreEqual(1, nine.Warnings.Count);
            StringAssert.StartsWith("1 tiny feature(s)", nine.Warnings[0]);

            GeoJsonArea eleven = GeoJsonArea.Parse(Collection(Pentagon, Line(11.0)));
            Assert.IsTrue(eleven.IsValid);
            Assert.AreEqual(1, eleven.Warnings.Count);
            Assert.AreEqual("1 non-polygon feature(s) next to the polygon were ignored.", eleven.Warnings[0]);
        }

        [Test]
        public void LoneTinyPolygon_IsValidWithoutWarnings()
        {
            GeoJsonArea a = GeoJsonArea.Parse(Circle(10.0, 48.0, 1.0, 12));
            Assert.IsTrue(a.IsValid, string.Join("; ", a.Errors));
            Assert.AreEqual(0, a.Warnings.Count, string.Join("; ", a.Warnings));
            Assert.IsTrue(a.HasPolygon);
        }

        [Test]
        public void Parse_IsDeterministic()
        {
            string input = Collection(Pentagon, Circle(10.01, 48.0, 1.0, 100));
            GeoJsonArea a = GeoJsonArea.Parse(input);
            GeoJsonArea b = GeoJsonArea.Parse(input);
            Assert.AreEqual(a.Polygon.Count, b.Polygon.Count);
            for (int i = 0; i < a.Polygon.Count; i++)
            {
                Assert.AreEqual(a.Polygon[i].Lat, b.Polygon[i].Lat);
                Assert.AreEqual(a.Polygon[i].Lon, b.Polygon[i].Lon);
            }
            Assert.AreEqual(a.South, b.South);
            Assert.AreEqual(a.North, b.North);
            Assert.AreEqual(a.West, b.West);
            Assert.AreEqual(a.East, b.East);
            Assert.AreEqual(a.OriginLat, b.OriginLat);
            Assert.AreEqual(a.OriginLon, b.OriginLon);
            CollectionAssert.AreEqual(a.Warnings, b.Warnings);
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
