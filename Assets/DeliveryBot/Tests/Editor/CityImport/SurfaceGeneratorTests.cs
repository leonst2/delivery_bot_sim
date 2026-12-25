using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class SurfaceGeneratorTests
    {
        private static readonly MapRect Section = new MapRect(0, 0, 100, 100);

        /// <summary>Builds an OSM snapshot from map coordinates (metres), so the tests state geometry directly.</summary>
        private sealed class Fixture
        {
            private readonly GeoProjection projection = new GeoProjection(48.0, 10.0);
            private readonly List<string> parts = new List<string>();
            private long next = 1;

            public GeoProjection Projection { get { return projection; } }

            private static string F(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }

            private static string TagJson(string[] tags)
            {
                if (tags == null || tags.Length == 0) { return ""; }
                var sb = new StringBuilder(",\"tags\":{");
                for (int i = 0; i + 1 < tags.Length; i += 2)
                {
                    if (i > 0) { sb.Append(','); }
                    sb.Append('"').Append(tags[i]).Append("\":\"").Append(tags[i + 1]).Append('"');
                }
                return sb.Append('}').ToString();
            }

            public long Node(double x, double y, params string[] tags)
            {
                projection.ToLatLon(new MapPoint(x, y), out double lat, out double lon);
                long id = next++;
                parts.Add("{\"type\":\"node\",\"id\":" + id + ",\"lat\":" + F(lat) + ",\"lon\":" + F(lon) + TagJson(tags) + "}");
                return id;
            }

            public long Way(string[] tags, params long[] nodes)
            {
                long id = next++;
                parts.Add("{\"type\":\"way\",\"id\":" + id + ",\"nodes\":[" + string.Join(",", nodes) + "]" + TagJson(tags) + "}");
                return id;
            }

            public long Line(string[] tags, params double[] xy)
            {
                var ids = new List<long>();
                for (int i = 0; i + 1 < xy.Length; i += 2) { ids.Add(Node(xy[i], xy[i + 1])); }
                return Way(tags, ids.ToArray());
            }

            /// <summary>Closed way from the corner list (first node repeated at the end).</summary>
            public long Polygon(string[] tags, params double[] xy)
            {
                var ids = new List<long>();
                for (int i = 0; i + 1 < xy.Length; i += 2) { ids.Add(Node(xy[i], xy[i + 1])); }
                ids.Add(ids[0]);
                return Way(tags, ids.ToArray());
            }

            public long Multipolygon(string[] tags, long outer, params long[] inners)
            {
                long id = next++;
                var members = new List<string> { "{\"type\":\"way\",\"ref\":" + outer + ",\"role\":\"outer\"}" };
                foreach (long inner in inners) { members.Add("{\"type\":\"way\",\"ref\":" + inner + ",\"role\":\"inner\"}"); }
                var all = new List<string> { "type", "multipolygon" };
                all.AddRange(tags);
                parts.Add("{\"type\":\"relation\",\"id\":" + id + ",\"members\":[" + string.Join(",", members) + "]" + TagJson(all.ToArray()) + "}");
                return id;
            }

            public SurfaceResult Run()
            {
                return Run(null);
            }

            public SurfaceResult Run(BridgeOverrides bridgeOverrides)
            {
                return Run(new ChunkGrid(Section), bridgeOverrides);
            }

            public SurfaceResult Run(ChunkGrid grid, BridgeOverrides bridgeOverrides)
            {
                OsmData data = OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
                CityClassification classification = CityClassifier.ClassifyAll(data);
                return SurfaceGenerator.Generate(data, classification, projection, grid, bridgeOverrides);
            }

            /// <summary>
            /// The area grid for the bbox (0,0)-(100,100) (the test section) with an optional polygon in map metres. The bbox is inset
            /// by 1e-5 m, because the lat/lon round trip is not exact and a section edge at 100.0000000001 would add a chunk row.
            /// </summary>
            public ChunkGrid AreaGrid(double[][] polygon)
            {
                string R(double v) => v.ToString("R", CultureInfo.InvariantCulture);
                projection.ToLatLon(new MapPoint(1e-5, 1e-5), out double south, out double west);
                projection.ToLatLon(new MapPoint(100 - 1e-5, 100 - 1e-5), out double north, out double east);
                var sb = new StringBuilder();
                sb.Append("{\"city\":\"t\",\"bbox\":{\"south\":").Append(R(south)).Append(",\"west\":").Append(R(west))
                    .Append(",\"north\":").Append(R(north)).Append(",\"east\":").Append(R(east)).Append("},\"origin\":{\"lat\":")
                    .Append(R(projection.OriginLat)).Append(",\"lon\":").Append(R(projection.OriginLon)).Append("}");
                if (polygon != null)
                {
                    sb.Append(",\"polygon\":[");
                    for (int i = 0; i < polygon.Length; i++)
                    {
                        projection.ToLatLon(new MapPoint(polygon[i][0], polygon[i][1]), out double lat, out double lon);
                        sb.Append(i > 0 ? "," : "").Append("{\"lat\":").Append(R(lat)).Append(",\"lon\":").Append(R(lon)).Append("}");
                    }
                    sb.Append("]");
                }
                sb.Append("}");
                return ChunkGrid.FromArea(AreaDefinition.Parse(sb.ToString()), projection);
            }
        }

        private static string[] T(params string[] tags) { return tags; }

        private static List<SurfacePiece> Of(SurfaceResult r, string kind)
        {
            return r.Pieces.Where(p => p.Kind == kind).ToList();
        }

        private static double MeshArea(TriangleMesh m)
        {
            double sum = 0;
            for (int t = 0; t < m.TriangleCount; t++)
            {
                MapPoint a = m.Vertices[m.Indices[3 * t]], b = m.Vertices[m.Indices[3 * t + 1]], c = m.Vertices[m.Indices[3 * t + 2]];
                sum += 0.5 * ((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y));
            }
            return sum;
        }

        private static double Area(IEnumerable<SurfacePiece> pieces)
        {
            return pieces.Sum(p => MeshArea(p.Mesh));
        }

        // ------------------------------------------------------------------ street widths

        private static SurfacePiece OneStreet(params string[] tags)
        {
            var f = new Fixture();
            f.Line(tags, -10, 50, 110, 50);
            SurfaceResult r = f.Run();
            List<SurfacePiece> streets = Of(r, "street");
            Assert.AreEqual(1, streets.Count);
            return streets[0];
        }

        [Test]
        public void StreetWidth_FromWidthTag()
        {
            SurfacePiece s = OneStreet("highway", "residential", "width", "8");
            Assert.AreEqual(8.0, s.Bounds.Height, 1e-6);
            Assert.AreEqual(100.0, s.Bounds.Width, 1e-6);          // clipped to the section
            Assert.AreEqual(800.0, MeshArea(s.Mesh), 1e-6);
            Assert.AreEqual(CityClass.Street, s.Class);
            Assert.AreEqual(SurfaceHeights.Street, s.TopHeight);
        }

        [Test]
        public void StreetWidth_WidthTagWithCommaAndUnit()
        {
            Assert.AreEqual(5.5, OneStreet("highway", "residential", "width", "5,5 m").Bounds.Height, 1e-6);
        }

        [Test]
        public void StreetWidth_FromLanes()
        {
            Assert.AreEqual(12.0, OneStreet("highway", "residential", "lanes", "4").Bounds.Height, 1e-6);
        }

        [Test]
        public void StreetWidth_WidthWinsOverLanes()
        {
            Assert.AreEqual(7.0, OneStreet("highway", "residential", "lanes", "4", "width", "7").Bounds.Height, 1e-6);
        }

        [TestCase("residential", 6.0)]
        [TestCase("service", 4.0)]
        [TestCase("primary", 10.0)]
        [TestCase("living_street", 5.0)]
        [TestCase("tertiary", 7.0)]
        public void StreetWidth_FromClassDefaultTable(string highway, double expected)
        {
            Assert.AreEqual(expected, OneStreet("highway", highway).Bounds.Height, 1e-6);
            Assert.AreEqual(expected, SurfaceRules.StreetDefaults[highway]);
        }

        [Test]
        public void StreetWidth_IsClamped()
        {
            Assert.AreEqual(40.0, OneStreet("highway", "residential", "width", "100").Bounds.Height, 1e-6);
            Assert.AreEqual(1.5, OneStreet("highway", "residential", "width", "0.5").Bounds.Height, 1e-6);
            Assert.AreEqual(40.0, OneStreet("highway", "residential", "lanes", "30").Bounds.Height, 1e-6);
        }

        [Test]
        public void StreetWidth_UnknownValueGetsTheFallback()
        {
            Assert.AreEqual(SurfaceRules.StreetFallbackWidth, OneStreet("highway", "residential", "width", "wide").Bounds.Height, 1e-6);
        }

        // ------------------------------------------------------------------ sidewalks

        [Test]
        public void SidewalkBoth_GivesTwoRaisedStripsBesideTheStreet()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential", "sidewalk", "both"), -10, 50, 110, 50);
            SurfaceResult r = f.Run();
            List<SurfacePiece> strips = Of(r, "sidewalk-strip");
            Assert.AreEqual(2, strips.Count);
            Assert.AreEqual(1, strips.Count(s => s.Bounds.MinY > 50), "one strip left of the street");
            Assert.AreEqual(1, strips.Count(s => s.Bounds.MaxY < 50), "one strip right of the street");
            foreach (SurfacePiece s in strips)
            {
                Assert.AreEqual(SurfaceRules.SidewalkWidth, s.Bounds.Height, 1e-6);
                Assert.AreEqual(SurfaceHeights.SlabTop, s.TopHeight);
                Assert.AreEqual(0.0, s.BaseHeight);
                Assert.IsTrue(s.IsSlab);
                Assert.IsTrue(s.HasCollider);
                Assert.AreEqual(CityClass.Sidewalk, s.Class);
                // Street edge at 3 m; the 2 m strip is centred 1 m beyond it, so it starts right at the edge.
                double centre = System.Math.Abs(s.Bounds.CenterY - 50);
                Assert.AreEqual(3.0 + SurfaceRules.StripGap, centre, 1e-6);
            }
        }

        [Test]
        public void SlabTop_StaysBelowTheObstacleBand()
        {
            Assert.AreEqual(0.004, SurfaceHeights.SlabTop);
            Assert.Less(SurfaceHeights.SlabTop, 0.08);
            Assert.Greater(SurfaceHeights.SlabTop, SurfaceHeights.Crosswalk);
            Assert.Less(SurfaceHeights.SlabTop, SurfaceHeights.MinCurbHeight);
        }

        [Test]
        public void SidewalkSlab_IsLevelAndHasNoCurbWalls()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential", "sidewalk", "left"), -10, 50, 110, 50);
            SurfaceResult r = f.Run();
            SurfacePiece strip = Of(r, "sidewalk-strip").Single();
            Assert.AreEqual(SurfaceHeights.SlabTop, strip.TopHeight);
            Assert.AreEqual(0, strip.SideWalls.Count);
        }

        [Test]
        public void SidewalkLeftOnly_GivesOneStrip_SeparateAndNoGiveNone()
        {
            var f1 = new Fixture();
            f1.Line(T("highway", "residential", "sidewalk", "left"), -10, 50, 110, 50);
            Assert.AreEqual(1, Of(f1.Run(), "sidewalk-strip").Count);

            var f2 = new Fixture();
            f2.Line(T("highway", "residential", "sidewalk", "separate"), -10, 50, 110, 50);
            Assert.AreEqual(0, Of(f2.Run(), "sidewalk-strip").Count);

            var f3 = new Fixture();
            f3.Line(T("highway", "residential", "sidewalk:both", "no"), -10, 50, 110, 50);
            Assert.AreEqual(0, Of(f3.Run(), "sidewalk-strip").Count);

            var f4 = new Fixture();
            f4.Line(T("highway", "residential"), -10, 50, 110, 50);
            Assert.AreEqual(0, Of(f4.Run(), "sidewalk-strip").Count);

            var f5 = new Fixture();
            f5.Line(T("highway", "residential", "sidewalk:left", "yes", "sidewalk:right", "no"), -10, 50, 110, 50);
            List<SurfacePiece> one = Of(f5.Run(), "sidewalk-strip");
            Assert.AreEqual(1, one.Count);
            Assert.Greater(one[0].Bounds.MinY, 50);
        }

        [Test]
        public void MappedFootway_IsBufferedAsRaisedSidewalkLine()
        {
            var f = new Fixture();
            f.Line(T("highway", "footway", "width", "3"), -10, 20, 110, 20);
            SurfaceResult r = f.Run();
            SurfacePiece line = Of(r, "sidewalk-line").Single();
            Assert.AreEqual(3.0, line.Bounds.Height, 1e-6);
            Assert.AreEqual(SurfaceHeights.SlabTop, line.TopHeight);
        }

        // ------------------------------------------------------------------ crosswalks

        private static SurfacePiece CrossingNode(params string[] nodeTags)
        {
            var f = new Fixture();
            long a = f.Node(-10, 50);
            long c = f.Node(50, 50, nodeTags);
            long b = f.Node(110, 50);
            f.Way(T("highway", "residential"), a, c, b);
            SurfaceResult r = f.Run();
            return Of(r, "crossing-node").Single();
        }

        [Test]
        public void CrossingNode_GivesA3mStripAcrossTheStreet()
        {
            SurfacePiece c = CrossingNode("highway", "crossing", "crossing", "zebra");
            Assert.AreEqual(CityClass.Crosswalk, c.Class);
            Assert.AreEqual(SurfaceRules.CrosswalkWidth, c.Bounds.Width, 1e-6);       // along the street
            Assert.AreEqual(6.0, c.Bounds.Height, 1e-6);                               // across: the street width
            Assert.AreEqual(50.0, c.Bounds.CenterX, 1e-6);
            Assert.AreEqual(50.0, c.Bounds.CenterY, 1e-6);
            Assert.AreEqual(SurfaceHeights.Crosswalk, c.TopHeight);
            Assert.IsTrue(c.Mesh.Success);
        }

        [Test]
        public void CrossingNode_MarkedFlagFollowsTheMarkingsTag()
        {
            Assert.IsTrue(CrossingNode("highway", "crossing", "crossing:markings", "dashes").Marked);
            Assert.IsTrue(CrossingNode("highway", "crossing", "crossing:markings", "zebra").Marked);
            Assert.IsFalse(CrossingNode("highway", "crossing", "crossing:markings", "no").Marked);
            Assert.IsFalse(CrossingNode("highway", "crossing", "crossing", "unmarked").Marked);
        }

        [Test]
        public void CrossingNode_OnNoStreet_IsReportedAndSkipped()
        {
            var f = new Fixture();
            f.Node(50, 50, "highway", "crossing", "crossing", "zebra");
            SurfaceResult r = f.Run();
            Assert.AreEqual(0, Of(r, "crossing-node").Count);
            Assert.IsTrue(r.Problems.Any(p => p.Contains("crossing node")));
        }

        [Test]
        public void CrossingWay_IsBufferedWithMarkedFlag()
        {
            var f = new Fixture();
            f.Line(T("highway", "footway", "footway", "crossing", "crossing", "marked"), 50, 40, 50, 60);
            SurfaceResult r = f.Run();
            SurfacePiece c = Of(r, "crossing-way").Single();
            Assert.AreEqual(SurfaceRules.CrosswalkWidth, c.Bounds.Width, 1e-6);
            Assert.AreEqual(20.0, c.Bounds.Height, 1e-6);
            Assert.IsTrue(c.Marked);
            Assert.AreEqual(SurfaceHeights.Crosswalk, c.TopHeight);
        }

        // ------------------------------------------------------------------ water and ground

        [Test]
        public void GroundWithoutWater_IsOnePiecePerChunkCoveringTheSection()
        {
            SurfaceResult r = new Fixture().Run();
            List<SurfacePiece> ground = Of(r, "chunk-ground");
            Assert.AreEqual(4, ground.Count);
            Assert.AreEqual(10000.0, Area(ground), 1e-6);
            foreach (SurfacePiece g in ground)
            {
                Assert.AreEqual(2500.0, MeshArea(g.Mesh), 1e-6);
                Assert.AreEqual(SurfaceHeights.Ground, g.TopHeight);
                Assert.IsTrue(g.HasCollider);
            }
            Assert.AreEqual(4, ground.Select(g => g.Row * 10 + g.Col).Distinct().Count());
        }

        [Test]
        public void WaterPolygon_IsCutOutOfTheGround()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 20, 20, 40, 20, 40, 40, 20, 40);
            SurfaceResult r = f.Run();
            SurfacePiece water = Of(r, "water").Single();
            Assert.IsFalse(water.HasCollider);
            Assert.AreEqual(400.0, MeshArea(water.Mesh), 1e-6);
            Assert.AreEqual(SurfaceHeights.Water, water.TopHeight);

            List<SurfacePiece> ground = Of(r, "chunk-ground");
            Assert.AreEqual(10000.0, Area(ground) + MeshArea(water.Mesh), 1e-4);
            Assert.AreEqual(9600.0, Area(ground), 1e-4);
            foreach (SurfacePiece g in ground)
            {
                for (int t = 0; t < g.Mesh.TriangleCount; t++)
                {
                    MapPoint a = g.Mesh.Vertices[g.Mesh.Indices[3 * t]], b = g.Mesh.Vertices[g.Mesh.Indices[3 * t + 1]], c = g.Mesh.Vertices[g.Mesh.Indices[3 * t + 2]];
                    var centroid = new MapPoint((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3);
                    Assert.IsFalse(PolygonClip.PointInPolygon(centroid, water.Polygon.Outer), "ground triangle inside the water");
                }
            }
        }

        [Test]
        public void WaterCrossingTheSectionBorder_StillLeavesNoGroundInside()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 110, 40, 110);
            SurfaceResult r = f.Run();
            SurfacePiece water = Of(r, "water").Single();
            Assert.AreEqual(2000.0, MeshArea(water.Mesh), 1e-4);
            Assert.AreEqual(8000.0, Area(Of(r, "chunk-ground")), 1e-4);
        }

        [Test]
        public void WaterMultipolygonWithInnerRing_AddsAProblem()
        {
            var f = new Fixture();
            long outer = f.Polygon(T(), 20, 20, 60, 20, 60, 60, 20, 60);
            long inner = f.Polygon(T(), 30, 30, 40, 30, 40, 40, 30, 40);
            f.Multipolygon(T("natural", "water"), outer, inner);
            SurfaceResult r = f.Run();
            Assert.IsTrue(r.Problems.Any(p => p.Contains("inner ring")), string.Join("; ", r.Problems));
            Assert.AreEqual(1, Of(r, "water").Count);
        }

        [Test]
        public void Waterway_LineIsBufferedByItsDefaultWidth()
        {
            var f = new Fixture();
            f.Line(T("waterway", "stream"), -10, 80, 110, 80);
            SurfaceResult r = f.Run();
            SurfacePiece water = Of(r, "water").Single();
            Assert.AreEqual(3.0, water.Bounds.Height, 1e-6);
            Assert.AreEqual(9700.0, Area(Of(r, "chunk-ground")), 1e-3);
        }

        // ------------------------------------------------------------------ order, clipping, underground

        [Test]
        public void HeightOrder_IsRespected()
        {
            var f = new Fixture();
            f.Polygon(T("landuse", "grass"), 10, 10, 30, 10, 30, 30, 10, 30);
            long a = f.Node(-10, 50);
            long c = f.Node(70, 50, "highway", "crossing", "crossing", "zebra");
            long b = f.Node(110, 50);
            f.Way(T("highway", "residential", "sidewalk", "both"), a, c, b);
            SurfaceResult r = f.Run();

            double ground = Of(r, "chunk-ground").First().TopHeight;
            double area = Of(r, "area").First().TopHeight;
            double street = Of(r, "street").First().TopHeight;
            double crosswalk = Of(r, "crossing-node").First().TopHeight;
            double slab = Of(r, "sidewalk-strip").First().TopHeight;
            Assert.Less(ground, area);
            Assert.Less(area, street);
            Assert.Less(street, crosswalk);
            Assert.Less(crosswalk, slab);
            Assert.Less(SurfaceHeights.Water, SurfaceHeights.Ground);
            Assert.AreEqual(SurfaceHeights.Ground, ground);
            Assert.AreEqual(SurfaceHeights.Area, area);
            Assert.AreEqual(SurfaceHeights.Street, street);
            Assert.AreEqual(SurfaceHeights.Crosswalk, crosswalk);
            Assert.AreEqual(SurfaceHeights.SlabTop, slab);
        }

        [Test]
        public void FarAwayGeometry_IsClippedToTheSection()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential", "sidewalk", "both"), -5000, 50, 5000, 50);
            f.Line(T("highway", "residential"), -3000, -3000, 3000, 3000);
            f.Polygon(T("natural", "water"), -500, -500, 30, -500, 30, 30, -500, 30);
            SurfaceResult r = f.Run();
            Assert.Greater(r.Pieces.Count, 4);
            foreach (SurfacePiece p in r.Pieces)
            {
                Assert.GreaterOrEqual(p.Bounds.MinX, -1e-6, p.Kind);
                Assert.GreaterOrEqual(p.Bounds.MinY, -1e-6, p.Kind);
                Assert.LessOrEqual(p.Bounds.MaxX, 100 + 1e-6, p.Kind);
                Assert.LessOrEqual(p.Bounds.MaxY, 100 + 1e-6, p.Kind);
                foreach (MapPoint v in p.Mesh.Vertices)
                {
                    Assert.IsTrue(v.X >= -1e-6 && v.X <= 100 + 1e-6 && v.Y >= -1e-6 && v.Y <= 100 + 1e-6, p.Kind + " vertex outside the section");
                }
            }
        }

        [Test]
        public void GeometryEntirelyOutside_MakesNoPieces()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential", "sidewalk", "both"), 300, 300, 400, 300);
            f.Polygon(T("natural", "water"), 500, 500, 520, 500, 520, 520, 500, 520);
            SurfaceResult r = f.Run();
            Assert.AreEqual(0, Of(r, "street").Count);
            Assert.AreEqual(0, Of(r, "sidewalk-strip").Count);
            Assert.AreEqual(0, Of(r, "water").Count);
            Assert.AreEqual(4, r.Pieces.Count);       // only the chunk ground
        }

        [Test]
        public void UndergroundElements_MakeNothing()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential", "tunnel", "yes"), -10, 30, 110, 30);
            f.Line(T("highway", "residential", "layer", "-1"), -10, 40, 110, 40);
            f.Line(T("highway", "footway", "tunnel", "yes"), -10, 60, 110, 60);
            SurfaceResult r = f.Run();
            Assert.AreEqual(4, r.Pieces.Count, "only the ground is left");
        }

        // ------------------------------------------------------------------ bridges

        [Test]
        public void BridgeOverWater_GetsRailingsAlongTheWetStretch()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 110, 40, 110);
            f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            SurfaceResult r = f.Run();
            SurfacePiece deck = Of(r, "street").Single();
            Assert.IsTrue(deck.IsBridge);
            Assert.AreEqual(2, r.Railings.Count, "one railing per deck edge");
            foreach (RailingLine railing in r.Railings)
            {
                Assert.AreEqual(SurfaceHeights.Street, railing.DeckHeight);
                Assert.GreaterOrEqual(railing.Points.Count, 2);
                bool left = railing.Points[0].Y > 50;
                foreach (MapPoint p in railing.Points)
                {
                    Assert.AreEqual(left ? 53.0 : 47.0, p.Y, 1e-6);
                    Assert.GreaterOrEqual(p.X, 40 - 2.0 - 1e-6);
                    Assert.LessOrEqual(p.X, 60 + 2.0 + 1e-6);
                }
                Assert.LessOrEqual(railing.Points[0].X, 40 + 1e-6);
                Assert.GreaterOrEqual(railing.Points[railing.Points.Count - 1].X, 60 - 1e-6);
            }
        }

        [Test]
        public void StreetOverWaterWithoutBridge_OrBridgeOverLand_HasNoRailings()
        {
            var f1 = new Fixture();
            f1.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 110, 40, 110);
            f1.Line(T("highway", "residential"), -10, 50, 110, 50);
            Assert.AreEqual(0, f1.Run().Railings.Count);

            var f2 = new Fixture();
            f2.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 20, 40, 20);
            f2.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            Assert.AreEqual(0, f2.Run().Railings.Count);
        }

        // ------------------------------------------------------------------ cuttings (bridges over rails and streets)

        private const double CutDepth = BridgeClearance.Rail;

        private sealed class CuttingScene
        {
            public SurfaceResult Result;
            public long Outline, Deck, Tram, Footway, Street;
        }

        private static CuttingScene BuildCuttingScene(bool withWater = false)
        {
            var f = new Fixture();
            var scene = new CuttingScene();
            if (withWater) { f.Polygon(T("natural", "water"), 60, -10, 80, -10, 80, 110, 60, 110); }
            scene.Outline = f.Polygon(T("man_made", "bridge"), 35, 40, 65, 40, 65, 60, 35, 60);
            scene.Deck = f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            scene.Tram = f.Line(TramTags, 50, -10, 50, 110);
            scene.Footway = f.Line(T("highway", "footway"), 42, -10, 42, 110);
            scene.Street = f.Line(T("highway", "service", "width", "3"), 60, -10, 60, 110);
            scene.Result = f.Run();
            return scene;
        }

        private static string KeyOf(long wayId) { return "way/" + wayId.ToString(CultureInfo.InvariantCulture); }

        private static bool InsideOutline(SurfacePiece p)
        {
            return p.Bounds.MinY >= 40 - 1e-6 && p.Bounds.MaxY <= 60 + 1e-6;
        }

        private static bool OutsideOutline(SurfacePiece p)
        {
            return p.Bounds.MaxY <= 40 + 1e-6 || p.Bounds.MinY >= 60 - 1e-6;
        }

        private static List<SurfacePiece> OfWay(IEnumerable<SurfacePiece> pieces, string kind, long wayId)
        {
            return pieces.Where(p => p.Kind == kind && p.OsmKey == KeyOf(wayId)).ToList();
        }

        /// <summary>Every piece is lowered by CutDepth inside the outline and unchanged (outside top) beyond it, and none straddles an edge.</summary>
        private static void AssertLoweredInsideOnly(List<SurfacePiece> pieces, double flatTop, string what)
        {
            Assert.GreaterOrEqual(pieces.Count, 2, what);
            int inside = 0, outside = 0;
            foreach (SurfacePiece p in pieces)
            {
                if (InsideOutline(p))
                {
                    inside++;
                    Assert.AreEqual(flatTop - CutDepth, p.TopHeight, 1e-9, what + " inside");
                }
                else
                {
                    Assert.IsTrue(OutsideOutline(p), what + ": piece straddles the outline");
                    outside++;
                    Assert.AreEqual(flatTop, p.TopHeight, 1e-9, what + " outside");
                }
            }
            Assert.AreEqual(1, inside, what + ": one run inside");
            Assert.GreaterOrEqual(outside, 1, what + ": runs outside");
        }

        [Test]
        public void CuttingBridge_LowersRailBedFootpathAndStreetUnderTheDeck()
        {
            CuttingScene s = BuildCuttingScene();
            SurfaceResult r = s.Result;
            AssertLoweredInsideOnly(OfWay(r.Pieces, "tram", s.Tram), SurfaceHeights.TramBed, "tram bed");
            AssertLoweredInsideOnly(OfWay(r.Pieces, "sidewalk-line", s.Footway),
                OfWay(r.Pieces, "sidewalk-line", s.Footway).Max(p => p.TopHeight), "footpath");
            AssertLoweredInsideOnly(OfWay(r.Pieces, "street", s.Street), SurfaceHeights.Street, "street");
            foreach (SurfacePiece p in OfWay(r.Pieces, "street", s.Street).Concat(OfWay(r.Pieces, "tram", s.Tram)))
            {
                Assert.IsTrue(p.HasCollider);
            }
        }

        [Test]
        public void CuttingBridge_RailsUnderTheDeckAreLoweredToo()
        {
            CuttingScene s = BuildCuttingScene();
            List<SurfacePiece> rails = s.Result.Rails.Where(p => p.OsmKey == KeyOf(s.Tram)).ToList();
            Assert.GreaterOrEqual(rails.Count, 4, "two rails, split at both outline edges");
            AssertLoweredRails(rails, SurfaceHeights.TramBed + SurfaceRules.RailHeight);
        }

        private static void AssertLoweredRails(List<SurfacePiece> rails, double flatTop)
        {
            bool anyLowered = false, anyFlat = false;
            foreach (SurfacePiece rail in rails)
            {
                if (InsideOutline(rail))
                {
                    anyLowered = true;
                    Assert.AreEqual(flatTop - CutDepth, rail.TopHeight, 1e-9);
                }
                else
                {
                    Assert.IsTrue(OutsideOutline(rail), "rail straddles the outline");
                    anyFlat = true;
                    Assert.AreEqual(flatTop, rail.TopHeight, 1e-9);
                }
            }
            Assert.IsTrue(anyLowered && anyFlat);
        }

        [Test]
        public void CuttingBridge_DeckKeepsStreetHeightAndTheGroundHasAHole()
        {
            CuttingScene s = BuildCuttingScene();
            SurfaceResult r = s.Result;
            List<SurfacePiece> deck = OfWay(r.Pieces, "street", s.Deck);
            Assert.GreaterOrEqual(deck.Count, 1);
            foreach (SurfacePiece p in deck)
            {
                Assert.IsTrue(p.IsBridge);
                Assert.AreEqual(SurfaceHeights.Street, p.TopHeight, 1e-9);
            }
            SurfacePiece floor = Of(r, "cutting-floor").Single();
            Assert.AreEqual(CityClass.Ground, floor.Class);
            Assert.AreEqual(KeyOf(s.Outline), floor.OsmKey);
            Assert.AreEqual(SurfaceHeights.Ground - CutDepth, floor.TopHeight, 1e-9);
            Assert.AreEqual(SurfaceHeights.Ground - CutDepth, floor.BaseHeight, 1e-9);
            Assert.IsTrue(floor.HasCollider);
            Assert.AreEqual(35.0, floor.Bounds.MinX, 1e-6);
            Assert.AreEqual(65.0, floor.Bounds.MaxX, 1e-6);
            Assert.AreEqual(40.0, floor.Bounds.MinY, 1e-6);
            Assert.AreEqual(60.0, floor.Bounds.MaxY, 1e-6);
            Assert.LessOrEqual(MeshArea(floor.Mesh), 30.0 * 20.0 + 1e-6, "the floor is cut by the surfaces that outrank it");
            Assert.Greater(MeshArea(floor.Mesh), 0.0);
            Assert.AreEqual(100.0 * 100.0 - 30.0 * 20.0, Area(Of(r, "chunk-ground")), 1e-3, "outline is cut out of the chunk ground");
            Assert.IsFalse(r.Problems.Any(p => p.Contains("stays flat")), string.Join("; ", r.Problems));
        }

        [Test]
        public void CuttingBridge_RailingsRunAlongTheDeckInsideTheOutline()
        {
            CuttingScene s = BuildCuttingScene();
            SurfaceResult r = s.Result;
            double half = OfWay(r.Pieces, "street", s.Deck)[0].Bounds.Height * 0.5;
            Assert.AreEqual(2, r.Railings.Count, "one railing per deck edge");
            foreach (RailingLine railing in r.Railings)
            {
                Assert.AreEqual(SurfaceHeights.Street, railing.DeckHeight, 1e-9);
                bool left = railing.Points[0].Y > 50;
                foreach (MapPoint p in railing.Points)
                {
                    Assert.AreEqual(50.0 + (left ? half : -half), p.Y, 1e-6);
                    Assert.GreaterOrEqual(p.X, 35 - 2.0 - 1e-6);
                    Assert.LessOrEqual(p.X, 65 + 2.0 + 1e-6);
                }
                Assert.LessOrEqual(railing.Points[0].X, 35 + 1e-6);
                Assert.GreaterOrEqual(railing.Points[railing.Points.Count - 1].X, 65 - 1e-6);
            }
        }

        private static SurfaceResult RunDecks(params double[][] decks)
        {
            var f = new Fixture();
            f.Polygon(T("man_made", "bridge"), 35, 30, 65, 30, 65, 70, 35, 70);
            f.Line(TramTags, 50, -10, 50, 110);
            foreach (double[] d in decks)
            {
                f.Line(T("highway", "residential", "bridge", "yes", "width", "6"), d[0], d[1], d[2], d[3]);
            }
            return f.Run();
        }

        private static List<double> RailingYs(SurfaceResult r)
        {
            return r.Railings.Select(l => l.Points[0].Y).OrderBy(y => y).ToList();
        }

        [Test]
        public void CuttingBridge_AdjacentDecksGetRailingsOnlyOnTheirOuterEdges()
        {
            SurfaceResult r = RunDecks(new[] { -10.0, 47, 110, 47 }, new[] { -10.0, 53, 110, 53 });
            Assert.AreEqual(2, r.Railings.Count, "outer edges only");
            List<double> ys = RailingYs(r);
            Assert.AreEqual(44.0, ys[0], 1e-6);
            Assert.AreEqual(56.0, ys[1], 1e-6);
            foreach (RailingLine l in r.Railings)
            {
                foreach (MapPoint p in l.Points) { Assert.IsTrue(p.Y < 45 || p.Y > 55, "railing on a deck"); }
            }
        }

        [Test]
        public void CuttingBridge_SingleDeckKeepsBothRailings()
        {
            SurfaceResult r = RunDecks(new[] { -10.0, 50, 110, 50 });
            Assert.AreEqual(2, r.Railings.Count);
        }

        [Test]
        public void CuttingBridge_FanningDeckGetsNoRailingAcrossTheOtherDeck()
        {
            SurfaceResult r = RunDecks(new[] { -10.0, 50, 110, 50 }, new[] { 30.0, 50, 70, 62 });
            Assert.Greater(r.Railings.Count, 0);
            foreach (RailingLine l in r.Railings)
            {
                foreach (MapPoint p in l.Points)
                {
                    bool onMain = System.Math.Abs(p.Y - 50) < 3.0 - 0.1;
                    bool ownEdgeOfMain = System.Math.Abs(System.Math.Abs(p.Y - 50) - 3.0) < 1e-6;
                    Assert.IsTrue(!onMain || ownEdgeOfMain, "railing point (" + p.X + ", " + p.Y + ") lies on the main deck");
                }
            }
        }

        [Test]
        public void CuttingBridge_RailingsAreDeterministic()
        {
            SurfaceResult a = RunDecks(new[] { -10.0, 47, 110, 47 }, new[] { -10.0, 53, 110, 53 });
            SurfaceResult b = RunDecks(new[] { -10.0, 47, 110, 47 }, new[] { -10.0, 53, 110, 53 });
            Assert.AreEqual(a.Railings.Count, b.Railings.Count);
            for (int i = 0; i < a.Railings.Count; i++)
            {
                Assert.AreEqual(a.Railings[i].OsmKey, b.Railings[i].OsmKey);
                CollectionAssert.AreEqual(a.Railings[i].Points.Select(p => p.X), b.Railings[i].Points.Select(p => p.X));
                CollectionAssert.AreEqual(a.Railings[i].Points.Select(p => p.Y), b.Railings[i].Points.Select(p => p.Y));
            }
        }

        [Test]
        public void CuttingBridge_TramDeckKeepsItsBedAndRailsAtDeckHeight()
        {
            var f = new Fixture();
            f.Polygon(T("man_made", "bridge"), 35, 40, 65, 40, 65, 60, 35, 60);
            long deck = f.Line(new[] { "railway", "tram", "bridge", "yes" }, -10, 50, 110, 50);
            long street = f.Line(T("highway", "service", "width", "3"), 50, -10, 50, 110);
            SurfaceResult r = f.Run();
            Assert.AreEqual(1, Of(r, "cutting-floor").Count, string.Join("; ", r.Problems));
            double depth = BridgeClearance.Street;
            foreach (SurfacePiece bed in OfWay(r.Pieces, "tram", deck))
            {
                Assert.AreEqual(SurfaceHeights.TramBed, bed.TopHeight, 1e-9, "deck bed stays at deck height");
            }
            List<SurfacePiece> rails = r.Rails.Where(p => p.OsmKey == KeyOf(deck)).ToList();
            Assert.GreaterOrEqual(rails.Count, 2);
            foreach (SurfacePiece rail in rails)
            {
                Assert.AreEqual(SurfaceHeights.TramBed + SurfaceRules.RailHeight, rail.TopHeight, 1e-9, "deck rail strips are not lowered");
                Assert.AreEqual(SurfaceHeights.TramBed, rail.BaseHeight, 1e-9);
            }
            List<SurfacePiece> under = OfWay(r.Pieces, "street", street);
            Assert.IsTrue(under.Any(p => InsideOutline(p) && System.Math.Abs(p.TopHeight - (SurfaceHeights.Street - depth)) < 1e-9),
                "the street under the deck is lowered");
        }

        [Test]
        public void CuttingBridge_OutlineOverlappingWater_StaysFlatWithAProblem()
        {
            CuttingScene s = BuildCuttingScene(true);
            SurfaceResult r = s.Result;
            Assert.AreEqual(0, Of(r, "cutting-floor").Count);
            Assert.IsTrue(r.Problems.Any(p => p.Contains(KeyOf(s.Outline)) && p.Contains("overlaps water")), string.Join("; ", r.Problems));
            Assert.IsTrue(r.Problems.Any(p => p.Contains("stays flat")));
            foreach (SurfacePiece p in OfWay(r.Pieces, "tram", s.Tram)) { Assert.AreEqual(SurfaceHeights.TramBed, p.TopHeight, 1e-9); }
            foreach (SurfacePiece p in OfWay(r.Pieces, "street", s.Deck)) { Assert.AreEqual(SurfaceHeights.Street, p.TopHeight, 1e-9); }
            foreach (SurfacePiece p in r.Rails) { Assert.AreEqual(SurfaceHeights.TramBed + SurfaceRules.RailHeight, p.TopHeight, 1e-9); }
            Assert.AreEqual(100.0 * 100.0 - 20.0 * 100.0, Area(Of(r, "chunk-ground")), 1e-3, "only the water is cut out of the ground");
        }

        [Test]
        public void CanalBridgeWithOutline_HasNoCutting()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 110, 40, 110);
            f.Polygon(T("man_made", "bridge"), 35, 40, 65, 40, 65, 60, 35, 60);
            long deck = f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            SurfaceResult r = f.Run();
            Assert.AreEqual(0, Of(r, "cutting-floor").Count);
            Assert.IsFalse(r.Problems.Any(p => p.Contains("stays flat")));
            foreach (SurfacePiece p in OfWay(r.Pieces, "street", deck)) { Assert.AreEqual(SurfaceHeights.Street, p.TopHeight, 1e-9); }
            Assert.AreEqual(2, r.Railings.Count);
            foreach (RailingLine railing in r.Railings) { Assert.AreEqual(SurfaceHeights.Street, railing.DeckHeight, 1e-9); }
            Assert.AreEqual(100.0 * 100.0 - 20.0 * 100.0, Area(Of(r, "chunk-ground")), 1e-3);
        }

        [Test]
        public void CuttingOutput_IsDeterministic()
        {
            SurfaceResult a = BuildCuttingScene().Result;
            SurfaceResult b = BuildCuttingScene().Result;
            Assert.AreEqual(a.Pieces.Count, b.Pieces.Count);
            for (int i = 0; i < a.Pieces.Count; i++)
            {
                SurfacePiece p = a.Pieces[i], q = b.Pieces[i];
                Assert.AreEqual(p.Kind, q.Kind, "piece " + i);
                Assert.AreEqual(p.OsmKey, q.OsmKey, "piece " + i);
                Assert.AreEqual(p.BaseHeight, q.BaseHeight, "piece " + i);
                Assert.AreEqual(p.TopHeight, q.TopHeight, "piece " + i);
                CollectionAssert.AreEqual(p.Mesh.Indices, q.Mesh.Indices, "piece " + i);
                Assert.AreEqual(p.Mesh.Vertices.Count, q.Mesh.Vertices.Count);
                for (int v = 0; v < p.Mesh.Vertices.Count; v++)
                {
                    Assert.AreEqual(p.Mesh.Vertices[v].X, q.Mesh.Vertices[v].X);
                    Assert.AreEqual(p.Mesh.Vertices[v].Y, q.Mesh.Vertices[v].Y);
                }
            }
            Assert.AreEqual(a.Rails.Count, b.Rails.Count);
            for (int i = 0; i < a.Rails.Count; i++) { Assert.AreEqual(a.Rails[i].TopHeight, b.Rails[i].TopHeight); }
            CollectionAssert.AreEqual(a.Problems, b.Problems);
            Assert.AreEqual(a.Railings.Count, b.Railings.Count);
        }

        // ------------------------------------------------------------------ tram beds and rails

        private static readonly string[] TramTags = T("railway", "tram");

        private static SurfaceResult TramWay(params string[] extraTags)
        {
            var f = new Fixture();
            var tags = new List<string>(TramTags);
            tags.AddRange(extraTags);
            f.Line(tags.ToArray(), -10, 50, 110, 50);
            return f.Run();
        }

        [Test]
        public void TramWay_GivesA3mBedAtTramHeightWithCollider()
        {
            SurfaceResult r = TramWay();
            SurfacePiece bed = Of(r, "tram").Single();
            Assert.AreEqual(CityClass.Tram, bed.Class);
            Assert.AreEqual(SurfaceHeights.TramBed, bed.TopHeight);
            Assert.Greater(SurfaceHeights.TramBed, SurfaceHeights.Street);
            Assert.Less(SurfaceHeights.TramBed, SurfaceHeights.Crosswalk);
            Assert.IsTrue(bed.HasCollider);
            Assert.AreEqual(SurfaceRules.TramBedWidth, bed.Bounds.Height, 1e-6);
            Assert.AreEqual(100.0, bed.Bounds.Width, 1e-6);          // clipped to the section
            Assert.AreEqual(300.0, MeshArea(bed.Mesh), 1e-6);
        }

        [Test]
        public void TramBed_CutsTheStreetMeshButKeepsItsOutline()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), -10, 50, 110, 50);
            f.Line(TramTags, -10, 50, 110, 50);
            SurfaceResult r = f.Run();
            SurfacePiece street = Of(r, "street").Single();
            Assert.AreEqual(600.0 - 300.0, MeshArea(street.Mesh), 1e-6);
            Assert.AreEqual(6.0, street.Bounds.Height, 1e-6);
            Assert.AreEqual(6.0, street.Polygon.Outer.Max(p => p.Y) - street.Polygon.Outer.Min(p => p.Y), 1e-6);
            Assert.AreEqual(300.0, MeshArea(Of(r, "tram").Single().Mesh), 1e-6);
        }

        [Test]
        public void SidewalkLineOverTheTrack_CutsTheBedAndKeepsItsClass()
        {
            var f = new Fixture();
            f.Line(TramTags, -10, 50, 110, 50);
            f.Line(T("highway", "footway"), 50, 40, 50, 60);
            SurfaceResult r = f.Run();
            SurfacePiece walk = Of(r, "sidewalk-line").Single();
            Assert.AreEqual(CityClass.Sidewalk, walk.Class);
            Assert.AreEqual(300.0 - walk.Bounds.Width * SurfaceRules.TramBedWidth, MeshArea(Of(r, "tram").Single().Mesh), 1e-6);
        }

        [Test]
        public void MarkedCrosswalkOverTheTrack_CutsTheBedAndKeepsItsClass()
        {
            var f = new Fixture();
            f.Line(TramTags, -10, 50, 110, 50);
            f.Line(T("highway", "footway", "footway", "crossing", "crossing", "marked"), 50, 40, 50, 60);
            SurfaceResult r = f.Run();
            SurfacePiece c = Of(r, "crossing-way").Single();
            Assert.AreEqual(CityClass.Crosswalk, c.Class);
            Assert.AreEqual(300.0 - SurfaceRules.CrosswalkWidth * SurfaceRules.TramBedWidth, MeshArea(Of(r, "tram").Single().Mesh), 1e-6);
        }

        [Test]
        public void TrafficIslandOverTheTrack_CutsTheBedAndKeepsItsClass()
        {
            var f = new Fixture();
            f.Line(TramTags, -10, 50, 110, 50);
            f.Polygon(T("area:highway", "traffic_island"), 40, 48.5, 45, 48.5, 45, 51.5, 40, 51.5);
            SurfaceResult r = f.Run();
            Assert.AreEqual(CityClass.TrafficIsland, Of(r, "traffic-island").Single().Class);
            Assert.AreEqual(300.0 - 15.0, MeshArea(Of(r, "tram").Single().Mesh), 1e-6);
        }

        [Test]
        public void TramNodeAndTunnelWay_ProduceNothing()
        {
            var f = new Fixture();
            f.Node(50, 50, "railway", "tram_crossing");
            f.Line(new[] { "railway", "tram", "tunnel", "yes" }, -10, 70, 110, 70);
            SurfaceResult r = f.Run();
            Assert.AreEqual(0, Of(r, "tram").Count);
            Assert.AreEqual(0, r.Rails.Count);
            Assert.AreEqual(0, r.Count(CityClass.Tram));
        }

        [Test]
        public void Rails_AreVisualOnlyAndFarBelowTheObstacleBand()
        {
            SurfaceResult r = TramWay();
            Assert.AreEqual(2, r.Rails.Count);
            Assert.AreEqual(0, Of(r, "rail").Count, "rails are not in Pieces");
            foreach (SurfacePiece rail in r.Rails)
            {
                Assert.AreEqual("rail", rail.Kind);
                Assert.AreEqual(CityClass.Tram, rail.Class);
                Assert.IsFalse(rail.HasCollider);
                Assert.Less(rail.TopHeight, 0.08);
                Assert.AreEqual(SurfaceHeights.TramBed + SurfaceRules.RailHeight, rail.TopHeight, 1e-9);
                Assert.AreEqual(SurfaceRules.RailWidth, rail.Bounds.Height, 1e-6);
                Assert.Greater(rail.SideWalls.Count, 0);
                Assert.GreaterOrEqual(rail.Bounds.MinX, 0.0 - 1e-6);
                Assert.LessOrEqual(rail.Bounds.MaxX, 100.0 + 1e-6);
            }
        }

        [Test]
        public void RailSpacing_FollowsTheGaugeTagAndDefaultsTo1435()
        {
            double Spacing(SurfaceResult r)
            {
                List<double> ys = r.Rails.Select(p => p.Bounds.CenterY).OrderBy(y => y).ToList();
                Assert.AreEqual(50.0, 0.5 * (ys[0] + ys[1]), 1e-6);
                return ys[1] - ys[0];
            }
            Assert.AreEqual(1.435, Spacing(TramWay()), 1e-6);
            Assert.AreEqual(1.0, Spacing(TramWay("gauge", "1000")), 1e-6);
            Assert.AreEqual(1.435, Spacing(TramWay("gauge", "wide")), 1e-6);
        }

        [Test]
        public void TramOutput_IsDeterministic()
        {
            SurfaceResult a = TramWay();
            SurfaceResult b = TramWay();
            Assert.AreEqual(a.Rails.Count, b.Rails.Count);
            for (int i = 0; i < a.Rails.Count; i++)
            {
                CollectionAssert.AreEqual(a.Rails[i].Mesh.Indices, b.Rails[i].Mesh.Indices);
                Assert.AreEqual(a.Rails[i].Bounds.CenterY, b.Rails[i].Bounds.CenterY);
            }
        }

        // ------------------------------------------------------------------ determinism

        [Test]
        public void TwoRuns_GiveIdenticalPiecesIndicesAndKeys()
        {
            SurfaceResult a = BusyScene().Run();
            SurfaceResult b = BusyScene().Run();
            Assert.Greater(a.Pieces.Count, 10);
            Assert.AreEqual(a.Pieces.Count, b.Pieces.Count);
            for (int i = 0; i < a.Pieces.Count; i++)
            {
                SurfacePiece p = a.Pieces[i], q = b.Pieces[i];
                Assert.AreEqual(p.Kind, q.Kind, "piece " + i);
                Assert.AreEqual(p.OsmKey, q.OsmKey, "piece " + i);
                Assert.AreEqual(p.Row, q.Row);
                Assert.AreEqual(p.Col, q.Col);
                Assert.AreEqual(p.Marked, q.Marked);
                Assert.AreEqual(p.TopHeight, q.TopHeight);
                CollectionAssert.AreEqual(p.Mesh.Indices, q.Mesh.Indices, "piece " + i);
                Assert.AreEqual(p.Mesh.Vertices.Count, q.Mesh.Vertices.Count);
                for (int v = 0; v < p.Mesh.Vertices.Count; v++)
                {
                    Assert.AreEqual(p.Mesh.Vertices[v].X, q.Mesh.Vertices[v].X);
                    Assert.AreEqual(p.Mesh.Vertices[v].Y, q.Mesh.Vertices[v].Y);
                }
                Assert.AreEqual(p.SideWalls.Count, q.SideWalls.Count);
            }
            CollectionAssert.AreEqual(a.Problems, b.Problems);
            Assert.AreEqual(a.Railings.Count, b.Railings.Count);
        }

        private static Fixture BusyScene()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 40, 70, 60, 70, 60, 90, 40, 90);
            f.Polygon(T("landuse", "grass"), 10, 10, 30, 10, 30, 30, 10, 30);
            long a = f.Node(-10, 50);
            long c = f.Node(70, 50, "highway", "crossing", "crossing", "zebra");
            long b = f.Node(110, 50);
            f.Way(T("highway", "residential", "sidewalk", "both"), a, c, b);
            f.Line(T("highway", "service", "bridge", "yes"), 50, 60, 50, 110);
            f.Line(T("highway", "footway", "footway", "crossing", "crossing", "marked"), 20, 40, 20, 60);
            f.Line(T("highway", "footway"), 0, 5, 100, 8);
            return f;
        }

        // ------------------------------------------------------------------ buildings cut the surfaces (T17)

        private static double Area(SurfacePiece p) { return CutSet.MeshArea(p.Mesh); }

        [Test]
        public void Street_IsCutByABuildingFootprint()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), 0, 50, 100, 50);                 // 6 m wide, y 47..53
            f.Polygon(T("building", "yes"), 40, 45, 60, 45, 60, 60, 40, 60);
            SurfaceResult r = f.Run();
            SurfacePiece street = Of(r, "street").Single();
            Assert.AreEqual(100 * 6 - 20 * 6, Area(street), 1e-6);
            var cut = new CutSet();
            cut.Add(CutSet.FromPolygon(new MapPolygon(new List<MapPoint> {
                new MapPoint(40, 45), new MapPoint(60, 45), new MapPoint(60, 60), new MapPoint(40, 60) }), Section));
            Assert.Less(cut.OverlapArea(street.Mesh), 1e-4);
            Assert.IsTrue(r.Problems.Any(p => p.StartsWith("overlap: surfaces cut by building footprints")));
        }

        // ------------------------------------------------------------------ overlaps between surfaces (surface-overlap)

        [Test]
        public void Street_IsCutWhereAHigherFootwayLiesOnIt()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), -10, 50, 110, 50);                    // 6 m wide, y 47..53
            f.Line(T("highway", "footway", "surface", "sett", "width", "2"), 50, 0, 50, 100);
            SurfaceResult r = f.Run();
            SurfacePiece street = Of(r, "street").Single();
            SurfacePiece walk = Of(r, "sidewalk-line").Single();
            Assert.AreEqual(100 * 6 - 2 * 6, Area(street), 1e-6);
            Assert.AreEqual(2 * 100, Area(walk), 1e-6);                                // the higher piece stays whole
            Assert.AreEqual(SurfaceHeights.Street, street.TopHeight);
            Assert.AreEqual(SurfaceHeights.SlabTop, walk.TopHeight);
            Assert.IsTrue(r.Problems.Any(p => p.StartsWith("overlap: surfaces cut by higher or tied surfaces")));
        }

        [Test]
        public void Street_OutlineAndZoneAreaStayWhenTheMeshIsCut()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), -10, 50, 110, 50);
            f.Line(T("highway", "footway", "width", "2"), 50, 0, 50, 100);
            SurfacePiece street = Of(f.Run(), "street").Single();
            Assert.AreEqual(100 * 6, CutSet.Area(street.Polygon.Outer), 1e-6);
            Assert.Less(Area(street), 100 * 6);
        }

        [Test]
        public void EqualHeightStreetsOfDifferentSurface_DoNotOverlap()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), -10, 50, 110, 50);
            f.Line(T("highway", "residential", "surface", "sett"), 50, -10, 50, 110);
            SurfaceResult r = f.Run();
            List<SurfacePiece> streets = Of(r, "street");
            Assert.AreEqual(2, streets.Count);
            Assert.AreEqual(100 * 6 + 100 * 6 - 36, streets.Sum(Area), 1e-6);          // the crossing belongs to one of them only
            Assert.AreEqual(SurfaceHeights.Street, streets[0].TopHeight);
            Assert.AreEqual(SurfaceHeights.Street, streets[1].TopHeight);
        }

        [Test]
        public void EqualHeightStreetsOfTheSameSurface_StayWhole()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), -10, 50, 110, 50);
            f.Line(T("highway", "residential"), 50, -10, 50, 110);
            SurfaceResult r = f.Run();
            Assert.AreEqual(100 * 6 * 2, Of(r, "street").Sum(Area), 1e-6);
        }

        [Test]
        public void SurfaceFullyUnderAHigherOne_KeepsItsOutlineButNoMesh()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), -10, 50, 110, 50);                    // y 47..53
            f.Line(T("highway", "footway", "width", "12"), -10, 50, 110, 50);          // y 44..56
            SurfaceResult r = f.Run();
            SurfacePiece street = Of(r, "street").Single();
            Assert.AreEqual(0, street.Mesh.TriangleCount);
            Assert.Greater(CutSet.Area(street.Polygon.Outer), 100 * 6 - 1e-6);
        }

        [Test]
        public void Ground_StaysWholeUnderOtherSurfaces()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), -10, 50, 110, 50);
            f.Line(T("highway", "footway", "width", "12"), -10, 50, 110, 50);
            Assert.AreEqual(100.0 * 100.0, Of(f.Run(), "chunk-ground").Sum(Area), 1e-6);
        }

        [Test]
        public void Ground_StaysWholeUnderABuilding()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), 40, 40, 60, 40, 60, 60, 40, 60);
            SurfaceResult r = f.Run();
            Assert.AreEqual(100.0 * 100.0, Of(r, "chunk-ground").Sum(Area), 1e-6);
        }

        [Test]
        public void SurfaceFullyUnderABuilding_IsRemoved()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), 45, 50, 55, 50);
            f.Polygon(T("building", "yes"), 30, 30, 70, 30, 70, 70, 30, 70);
            SurfaceResult r = f.Run();
            Assert.AreEqual(0, Of(r, "street").Count);
        }

        [Test]
        public void SidewalkSlab_LosesTheAreaInsideTheBuilding()
        {
            var f = new Fixture();
            f.Polygon(T("highway", "pedestrian", "area", "yes"), 10, 40, 90, 40, 90, 60, 10, 60);
            f.Polygon(T("building", "yes"), 40, 30, 60, 30, 60, 50, 40, 50);
            SurfaceResult r = f.Run();
            SurfacePiece slab = Of(r, "sidewalk-area").Single();
            Assert.AreEqual(80 * 20 - 20 * 10, Area(slab), 1e-6);
            Assert.AreEqual(0, slab.SideWalls.Count);
        }

        [Test]
        public void Courtyard_StaysOpen()
        {
            var f = new Fixture();
            f.Polygon(T("landuse", "meadow"), 10, 10, 90, 10, 90, 90, 10, 90);
            long outer = f.Polygon(T(), 20, 20, 80, 20, 80, 80, 20, 80);
            long inner = f.Polygon(T(), 40, 40, 60, 40, 60, 60, 40, 60);
            f.Multipolygon(T("building", "yes"), outer, inner);
            SurfaceResult r = f.Run();
            double meadow = Of(r, "area").Sum(Area);
            Assert.AreEqual(80 * 80 - 60 * 60 + 20 * 20, meadow, 1e-6, "the meadow stays in the courtyard");
        }

        [Test]
        public void ElevatedBuilding_DoesNotCutSurfaces()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential"), 0, 50, 100, 50);
            f.Polygon(T("building", "yes", "min_height", "4", "height", "10"), 40, 45, 60, 45, 60, 60, 40, 60);
            Assert.AreEqual(100 * 6, Area(Of(f.Run(), "street").Single()), 1e-6);
        }

        // ------------------------------------------------------------------ raised bridges and ramps (T10)

        private const double Rise = 1.5;
        private const double RampLength = Rise / BridgeClearance.MaxRampSlope;      // 25 m
        private const double DeckTop = SurfaceHeights.Street + Rise;

        private sealed class RaisedScene
        {
            public SurfaceResult Result;
            public long West, Deck, East, Cross;
        }

        private static BridgeOverrides Raise(params long[] decks)
        {
            var overrides = new BridgeOverrides();
            foreach (long deck in decks) { overrides.Set(deck, new BridgeOverride(BridgeMode.Raised, Rise)); }
            return overrides;
        }

        /// <summary>Deck from x = 40 to 60 at y = 50, approach ways 50 m west and 50 m east; optional street (tram) under the deck.</summary>
        private static Fixture RaisedFixture(out RaisedScene scene, bool reverseWest = false, bool withCrossing = false,
            double westStart = -10, double eastEnd = 110)
        {
            var f = new Fixture();
            scene = new RaisedScene();
            long a0 = f.Node(westStart, 50), a1 = f.Node(40, 50), d1 = f.Node(60, 50), b1 = f.Node(eastEnd, 50);
            scene.West = reverseWest ? f.Way(T("highway", "residential"), a1, a0) : f.Way(T("highway", "residential"), a0, a1);
            scene.Deck = f.Way(T("highway", "residential", "bridge", "yes"), a1, d1);
            scene.East = f.Way(T("highway", "residential"), d1, b1);
            if (withCrossing) { scene.Cross = f.Line(TramTags, 50, -10, 50, 110); }
            return f;
        }

        private static List<SurfacePiece> Ramps(SurfaceResult r) { return r.Pieces.Where(p => p.Slope != null).ToList(); }

        private static void AssertSlopeAtMost(SlopeProfile profile, string what)
        {
            for (int i = 0; i + 1 < profile.Points.Count; i++)
            {
                double ds = LineBuffer.Distance(profile.Points[i], profile.Points[i + 1]);
                double dh = System.Math.Abs(profile.Heights[i + 1] - profile.Heights[i]);
                Assert.LessOrEqual(dh / ds, BridgeClearance.MaxRampSlope + 1e-6, what + " segment " + i);
            }
        }

        private static void AssertStaysFlat(SurfaceResult r, string reasonPart)
        {
            Assert.IsTrue(r.Problems.Any(x => x.Contains("bridge stays flat") && x.Contains(reasonPart)),
                "problem '" + reasonPart + "' in: " + string.Join(" | ", r.Problems));
            Assert.AreEqual(0, Ramps(r).Count, "no sloped pieces");
            foreach (SurfacePiece p in r.Pieces)
            {
                Assert.Less(p.TopHeight, SurfaceHeights.Street + 0.5, p.Kind + " " + p.OsmKey + " is not raised");
            }
        }

        [Test]
        public void RaisedBridge_DeckIsLiftedAndRampsStayWithinTheSlopeLimit()
        {
            Fixture f = RaisedFixture(out RaisedScene s);
            SurfaceResult r = f.Run(Raise(s.Deck));
            List<SurfacePiece> deck = OfWay(r.Pieces, "street", s.Deck);
            Assert.GreaterOrEqual(deck.Count, 1);
            foreach (SurfacePiece p in deck)
            {
                Assert.IsTrue(p.IsBridge);
                Assert.IsNull(p.Slope);
                Assert.AreEqual(DeckTop, p.TopHeight, 1e-9);
            }
            List<SurfacePiece> ramps = Ramps(r);
            Assert.AreEqual(2, ramps.Count, "one ramp per bridge end");
            foreach (SurfacePiece ramp in ramps)
            {
                Assert.IsFalse(ramp.IsBridge, "a ramp is no bridge piece");
                Assert.IsTrue(ramp.OsmKey == KeyOf(s.West) || ramp.OsmKey == KeyOf(s.East));
                AssertSlopeAtMost(ramp.Slope, ramp.OsmKey);
                Assert.AreEqual(DeckTop, ramp.Slope.Heights[0], 1e-9, "starts at the deck top");
                Assert.AreEqual(SurfaceHeights.Street, ramp.Slope.Heights[ramp.Slope.Heights.Count - 1], 1e-9, "ends at street level");
                Assert.AreEqual(DeckTop, ramp.TopHeight, 1e-9, "TopHeight is the highest point");
                double length = 0;
                for (int i = 0; i + 1 < ramp.Slope.Points.Count; i++) { length += LineBuffer.Distance(ramp.Slope.Points[i], ramp.Slope.Points[i + 1]); }
                Assert.AreEqual(RampLength, length, 1e-3);
            }
        }

        [Test]
        public void RaisedBridge_HeightIsContinuousAtTheDeckEndAndTheSplitPoint()
        {
            Fixture f = RaisedFixture(out RaisedScene s);
            SurfaceResult r = f.Run(Raise(s.Deck));
            double deckTop = OfWay(r.Pieces, "street", s.Deck).Max(p => p.TopHeight);
            foreach (long approach in new[] { s.West, s.East })
            {
                List<SurfacePiece> pieces = OfWay(r.Pieces, "street", approach);
                SurfacePiece ramp = pieces.Single(p => p.Slope != null);
                List<SurfacePiece> grade = pieces.Where(p => p.Slope == null).ToList();
                Assert.AreEqual(deckTop, ramp.Slope.Heights[0], 1e-9, "ramp starts at the deck piece top");
                Assert.GreaterOrEqual(grade.Count, 1, "remainder at grade");
                foreach (SurfacePiece g in grade)
                {
                    Assert.AreEqual(SurfaceHeights.Street, g.TopHeight, 1e-9);
                    Assert.IsFalse(g.IsBridge);
                }
                // The split point is the ramp's last profile point and the first point of the remainder: 25 m from the deck end.
                MapPoint split = ramp.Slope.Points[ramp.Slope.Points.Count - 1];
                double expectedX = approach == s.West ? 40 - RampLength : 60 + RampLength;
                Assert.AreEqual(expectedX, split.X, 1e-3);
                Assert.AreEqual(50, split.Y, 1e-3);
                double gradeEdge = approach == s.West ? grade.Max(g => g.Bounds.MaxX) : grade.Min(g => g.Bounds.MinX);
                Assert.AreEqual(expectedX, gradeEdge, 3.5, "remainder starts at the split point (within the end cap)");
            }
        }

        [Test]
        public void RaisedBridge_ReversedApproachWayGivesTheSameRamp()
        {
            Fixture f1 = RaisedFixture(out RaisedScene s1);
            Fixture f2 = RaisedFixture(out RaisedScene s2, reverseWest: true);
            SurfaceResult a = f1.Run(Raise(s1.Deck));
            SurfaceResult b = f2.Run(Raise(s2.Deck));
            SurfacePiece ra = OfWay(a.Pieces, "street", s1.West).Single(p => p.Slope != null);
            SurfacePiece rb = OfWay(b.Pieces, "street", s2.West).Single(p => p.Slope != null);
            Assert.AreEqual(ra.Slope.Heights.Count, rb.Slope.Heights.Count);
            for (int i = 0; i < ra.Slope.Heights.Count; i++)
            {
                Assert.AreEqual(ra.Slope.Heights[i], rb.Slope.Heights[i], 1e-9);
                Assert.AreEqual(ra.Slope.Points[i].X, rb.Slope.Points[i].X, 1e-6);
            }
            Assert.AreEqual(DeckTop, rb.Slope.Heights[0], 1e-9);
        }

        [Test]
        public void RaisedBridge_RampContinuesAcrossAnUntouchedNodeIntoTheNextWay()
        {
            var f = new Fixture();
            long q0 = f.Node(-20, 50), q1 = f.Node(25, 50), a1 = f.Node(40, 50), d1 = f.Node(60, 50), b1 = f.Node(110, 50);
            long second = f.Way(T("highway", "residential"), q0, q1);
            long first = f.Way(T("highway", "residential"), q1, a1);
            long deck = f.Way(T("highway", "residential", "bridge", "yes"), a1, d1);
            long east = f.Way(T("highway", "residential"), d1, b1);
            SurfaceResult r = f.Run(Raise(deck));
            Assert.IsFalse(r.Problems.Any(x => x.Contains("bridge stays flat")), string.Join(" | ", r.Problems));
            SurfacePiece rampFirst = OfWay(r.Pieces, "street", first).Single(p => p.Slope != null);
            SurfacePiece rampSecond = OfWay(r.Pieces, "street", second).Single(p => p.Slope != null);
            AssertSlopeAtMost(rampFirst.Slope, "first way");
            AssertSlopeAtMost(rampSecond.Slope, "second way");
            double heightAtJoin = SurfaceHeights.Street + Rise - 15.0 * BridgeClearance.MaxRampSlope;
            Assert.AreEqual(DeckTop, rampFirst.Slope.Heights[0], 1e-9);
            Assert.AreEqual(heightAtJoin, rampFirst.Slope.Heights[rampFirst.Slope.Heights.Count - 1], 1e-9);
            Assert.AreEqual(heightAtJoin, rampSecond.Slope.Heights[0], 1e-9, "continuous across the node");
            Assert.AreEqual(SurfaceHeights.Street, rampSecond.Slope.Heights[rampSecond.Slope.Heights.Count - 1], 1e-9);
            Assert.AreEqual(10.0, rampSecond.Slope.Points[0].X - rampSecond.Slope.Points[rampSecond.Slope.Points.Count - 1].X, 1e-3, "10 m of ramp left on the second way");
            Assert.GreaterOrEqual(OfWay(r.Pieces, "street", second).Count(p => p.Slope == null), 1, "grade remainder on the second way");
            Assert.AreEqual(0, OfWay(r.Pieces, "street", first).Count(p => p.Slope == null), "the first way is ramp only");
        }

        [Test]
        public void RaisedBridge_ShortApproachToADeadEnd_StaysFlat()
        {
            var f = new Fixture();
            long a0 = f.Node(30, 50), a1 = f.Node(40, 50), d1 = f.Node(60, 50), b1 = f.Node(110, 50);
            f.Way(T("highway", "residential"), a0, a1);
            long deck = f.Way(T("highway", "residential", "bridge", "yes"), a1, d1);
            f.Way(T("highway", "residential"), d1, b1);
            SurfaceResult r = f.Run(Raise(deck));
            AssertStaysFlat(r, "dead end");
            Assert.IsTrue(r.Problems.Any(x => x.Contains("raised deck needs a ramp of 25.0 m")), string.Join(" | ", r.Problems));
            foreach (SurfacePiece p in OfWay(r.Pieces, "street", deck)) { Assert.AreEqual(SurfaceHeights.Street, p.TopHeight, 1e-9); }
        }

        [Test]
        public void RaisedBridge_ShortApproachToAJunction_StaysFlat()
        {
            var f = new Fixture();
            long a0 = f.Node(-10, 50), j = f.Node(30, 50), a1 = f.Node(40, 50), d1 = f.Node(60, 50), b1 = f.Node(110, 50);
            f.Way(T("highway", "residential"), a0, j, a1);
            f.Way(T("highway", "residential"), f.Node(30, 0), j, f.Node(30, 100));
            long deck = f.Way(T("highway", "residential", "bridge", "yes"), a1, d1);
            f.Way(T("highway", "residential"), d1, b1);
            AssertStaysFlat(f.Run(Raise(deck)), "junction");
        }

        [Test]
        public void RaisedBridge_JunctionAtTheNodeBetweenTwoApproachWays_StaysFlat()
        {
            var f = new Fixture();
            long q0 = f.Node(-20, 50), q1 = f.Node(25, 50), a1 = f.Node(40, 50), d1 = f.Node(60, 50), b1 = f.Node(110, 50);
            f.Way(T("highway", "residential"), q0, q1);
            f.Way(T("highway", "residential"), q1, a1);
            f.Way(T("highway", "service"), q1, f.Node(25, 90));      // a side street at the join: a junction, stays at grade
            long deck = f.Way(T("highway", "residential", "bridge", "yes"), a1, d1);
            f.Way(T("highway", "residential"), d1, b1);
            AssertStaysFlat(f.Run(Raise(deck)), "junction at node " + q1);
        }

        [Test]
        public void RaisedBridge_JunctionBeyondTheRamp_DoesNotStopIt()
        {
            var f = new Fixture();
            long a0 = f.Node(-10, 50), j = f.Node(5, 50), a1 = f.Node(40, 50), d1 = f.Node(60, 50), b1 = f.Node(110, 50);
            f.Way(T("highway", "residential"), a0, j, a1);       // the junction is 35 m from the bridge, beyond the 25 m ramp
            f.Way(T("highway", "residential"), f.Node(5, 0), j, f.Node(5, 100));
            long deck = f.Way(T("highway", "residential", "bridge", "yes"), a1, d1);
            f.Way(T("highway", "residential"), d1, b1);
            SurfaceResult r = f.Run(Raise(deck));
            Assert.IsFalse(r.Problems.Any(x => x.Contains("bridge stays flat")), string.Join(" | ", r.Problems));
            Assert.AreEqual(2, Ramps(r).Count);
        }

        [Test]
        public void RaisedBridge_WithoutAnApproachWay_StaysFlat()
        {
            var f = new Fixture();
            long deck = f.Line(T("highway", "residential", "bridge", "yes"), 40, 50, 60, 50);
            SurfaceResult r = f.Run(Raise(deck));
            AssertStaysFlat(r, "no street or footway approach");
        }

        [Test]
        public void RaisedBridge_ApproachSharedWithAnotherRamp_StaysFlat()
        {
            var f = new Fixture();
            long n0 = f.Node(-30, 50), n1 = f.Node(0, 50), n2 = f.Node(10, 50), n3 = f.Node(40, 50), n4 = f.Node(50, 50), n5 = f.Node(120, 50);
            f.Way(T("highway", "residential"), n0, n1);
            long deck1 = f.Way(T("highway", "residential", "bridge", "yes"), n1, n2);
            long middle = f.Way(T("highway", "residential"), n2, n3);
            long deck2 = f.Way(T("highway", "residential", "bridge", "yes"), n3, n4);
            f.Way(T("highway", "residential"), n4, n5);
            SurfaceResult r = f.Run(Raise(deck1, deck2));
            Assert.IsTrue(r.Problems.Any(x => x.Contains("already belongs to another ramp") && x.Contains("bridge stays flat")),
                string.Join(" | ", r.Problems));
            foreach (SurfacePiece p in OfWay(r.Pieces, "street", deck2)) { Assert.AreEqual(SurfaceHeights.Street, p.TopHeight, 1e-9, "second bridge flat"); }
            foreach (SurfacePiece p in OfWay(r.Pieces, "street", deck1)) { Assert.AreEqual(DeckTop, p.TopHeight, 1e-9, "first bridge raised"); }
            Assert.AreEqual(1, OfWay(r.Pieces, "street", middle).Count(p => p.Slope != null));
        }

        [Test]
        public void RaisedBridge_DeckCutsTheStreetBelowAndWinsTheZoneRaster()
        {
            Fixture f = RaisedFixture(out RaisedScene s, withCrossing: true);
            SurfaceResult r = f.Run(Raise(s.Deck));
            SurfacePiece deck = OfWay(r.Pieces, "street", s.Deck).Single();
            Assert.AreEqual(DeckTop, deck.TopHeight, 1e-9);

            List<SurfacePiece> below = r.Pieces.Where(p => p.OsmKey == KeyOf(s.Cross) && p.Kind == "tram").ToList();
            Assert.GreaterOrEqual(below.Count, 1);
            double covered = 0;
            foreach (SurfacePiece p in below)
            {
                Assert.AreEqual(SurfaceHeights.TramBed, p.TopHeight, 1e-9, "the bed below is not lowered (raised, no cutting)");
                for (int i = 0; i + 2 < p.Mesh.Indices.Count; i += 3)
                {
                    MapPoint a = p.Mesh.Vertices[p.Mesh.Indices[i]], b = p.Mesh.Vertices[p.Mesh.Indices[i + 1]], c = p.Mesh.Vertices[p.Mesh.Indices[i + 2]];
                    var centroid = new MapPoint((a.X + b.X + c.X) / 3.0, (a.Y + b.Y + c.Y) / 3.0);
                    Assert.IsFalse(PolygonClip.PointInPolygon(centroid, deck.Polygon.Outer), "no triangle of the bed under the deck");
                    covered += 1;
                }
            }
            Assert.Greater(covered, 0, "the bed still exists beyond the deck");
            Assert.IsTrue(below.Any(p => p.Mesh.Vertices.Any(v => v.Y < 47.5)) && below.Any(p => p.Mesh.Vertices.Any(v => v.Y > 52.5)), "bed on both sides of the deck");

            var window = new ZoneWindow(0, 0, 1.0, 100, 100);
            byte[] cells = ZoneRasterizer.Rasterize(r.Pieces, null, window);
            byte deckZone = ZoneCode.FromPiece(deck);
            byte bedZone = ZoneCode.FromPiece(below[0]);
            Assert.AreNotEqual(deckZone, bedZone);
            Assert.AreEqual(deckZone, cells[49 * 100 + 49], "the deck wins over the bed under it");
            Assert.AreEqual(bedZone, cells[20 * 100 + 49], "the bed away from the deck keeps its zone");
        }

        [Test]
        public void RaisedBridge_RailingsRunAlongTheDeckAtTheDeckTopNotOnTheRamps()
        {
            Fixture f = RaisedFixture(out RaisedScene s);
            SurfaceResult r = f.Run(Raise(s.Deck));
            Assert.GreaterOrEqual(r.Railings.Count, 2);
            foreach (RailingLine line in r.Railings)
            {
                Assert.AreEqual(KeyOf(s.Deck), line.OsmKey);
                Assert.AreEqual(DeckTop, line.DeckHeight, 1e-9);
            }
        }

        [Test]
        public void RaisedBridge_OutputIsDeterministic_AndNullEqualsEmptyOverrides()
        {
            Fixture f1 = RaisedFixture(out RaisedScene s1, withCrossing: true);
            string a = Dump(f1.Run(Raise(s1.Deck)));
            string b = Dump(RaisedFixture(out RaisedScene s2, withCrossing: true).Run(Raise(s2.Deck)));
            Assert.AreEqual(a, b);
            Assert.IsTrue(a.Contains("slope "), "dump has ramps");

            string withNull = Dump(RaisedFixture(out _, withCrossing: true).Run(null));
            string withEmpty = Dump(RaisedFixture(out _, withCrossing: true).Run(new BridgeOverrides()));
            Assert.AreEqual(withNull, withEmpty);
            Assert.IsFalse(withNull.Contains("slope "));
        }

        [Test]
        public void NoRaisedOverride_LeavesTheOutputOfTheOldFourArgumentCallUnchanged()
        {
            string plain = Dump(CuttingFixtureResult(null));
            string empty = Dump(CuttingFixtureResult(new BridgeOverrides()));
            Assert.AreEqual(plain, empty);
        }

        private static SurfaceResult CuttingFixtureResult(BridgeOverrides overrides)
        {
            var f = new Fixture();
            f.Polygon(T("man_made", "bridge"), 35, 40, 65, 40, 65, 60, 35, 60);
            f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            f.Line(TramTags, 50, -10, 50, 110);
            return f.Run(overrides);
        }

        private static string Dump(SurfaceResult r)
        {
            var sb = new StringBuilder();
            foreach (string problem in r.Problems) { sb.Append("problem ").Append(problem).Append('\n'); }
            foreach (SurfacePiece p in r.Pieces)
            {
                sb.Append(p.Kind).Append(' ').Append(p.OsmKey).Append(' ').Append(p.Class).Append(" z=")
                    .Append(p.BaseHeight.ToString("R", CultureInfo.InvariantCulture)).Append(':')
                    .Append(p.TopHeight.ToString("R", CultureInfo.InvariantCulture)).Append(" bridge=").Append(p.IsBridge).Append('\n');
                sb.Append(" V");
                foreach (MapPoint v in p.Mesh.Vertices)
                {
                    sb.Append(' ').Append(v.X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(v.Y.ToString("R", CultureInfo.InvariantCulture));
                }
                sb.Append("\n I ").Append(string.Join(" ", p.Mesh.Indices)).Append('\n');
                foreach (SideWall w in p.SideWalls)
                {
                    sb.Append(" W ").Append(w.A.X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(w.A.Y.ToString("R", CultureInfo.InvariantCulture))
                        .Append('>').Append(w.B.X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(w.B.Y.ToString("R", CultureInfo.InvariantCulture))
                        .Append('@').Append(w.BottomZ.ToString("R", CultureInfo.InvariantCulture)).Append(':').Append(w.TopZ.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
                }
                if (p.Slope != null)
                {
                    sb.Append(" slope");
                    for (int i = 0; i < p.Slope.Points.Count; i++)
                    {
                        sb.Append(' ').Append(p.Slope.Points[i].X.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                            .Append(p.Slope.Points[i].Y.ToString("R", CultureInfo.InvariantCulture)).Append('@')
                            .Append(p.Slope.Heights[i].ToString("R", CultureInfo.InvariantCulture));
                    }
                    sb.Append('\n');
                }
            }
            foreach (RailingLine line in r.Railings)
            {
                sb.Append("railing ").Append(line.OsmKey).Append(" z=").Append(line.DeckHeight.ToString("R", CultureInfo.InvariantCulture));
                foreach (MapPoint v in line.Points)
                {
                    sb.Append(' ').Append(v.X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(v.Y.ToString("R", CultureInfo.InvariantCulture));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ area mask (osm-polygon-area T10)

        // L shape on the 2 x 2 chunk grid: the bottom row and the west chunk of the top row. Rects: (0,0)-(100,50) and (0,50)-(50,100).
        private static readonly double[][] MaskL =
        {
            new[] { 0.0, 0.0 }, new[] { 100.0, 0.0 }, new[] { 100.0, 50.0 },
            new[] { 50.0, 50.0 }, new[] { 50.0, 100.0 }, new[] { 0.0, 100.0 },
        };

        // West half: both west chunks.
        private static readonly double[][] MaskWest =
        {
            new[] { 0.0, 0.0 }, new[] { 50.0, 0.0 }, new[] { 50.0, 100.0 }, new[] { 0.0, 100.0 },
        };

        private static readonly double[][] MaskAll =
        {
            new[] { 0.0, 0.0 }, new[] { 100.0, 0.0 }, new[] { 100.0, 100.0 }, new[] { 0.0, 100.0 },
        };

        private const double MaskTol = 1e-4;

        private static bool InMask(ChunkGrid grid, MapPoint p)
        {
            foreach (MapRect r in grid.Mask.Rects)
            {
                if (p.X >= r.MinX - MaskTol && p.X <= r.MaxX + MaskTol && p.Y >= r.MinY - MaskTol && p.Y <= r.MaxY + MaskTol) { return true; }
            }
            return false;
        }

        private static IEnumerable<SurfacePiece> AllPieces(SurfaceResult r) { return r.Pieces.Concat(r.Rails); }

        private static bool OnLine(SideWall w, bool vertical, double v)
        {
            return vertical ? System.Math.Abs(w.A.X - v) < 1e-4 && System.Math.Abs(w.B.X - v) < 1e-4
                            : System.Math.Abs(w.A.Y - v) < 1e-4 && System.Math.Abs(w.B.Y - v) < 1e-4;
        }

        /// <summary>A scene with every surface family: streets, sidewalks, a crossing, meadow, water, tram, a building.</summary>
        private static Fixture RichScene()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential", "sidewalk", "both"), -10, 75, 110, 75);
            f.Line(T("highway", "residential", "sidewalk", "both"), -10, 25, 110, 25);
            f.Line(T("highway", "residential", "sidewalk", "both"), 70, -10, 70, 110);
            f.Polygon(T("landuse", "grass"), 30, 30, 80, 30, 80, 80, 30, 80);
            f.Polygon(T("natural", "water"), 55, 55, 95, 55, 95, 95, 55, 95);
            f.Polygon(T("natural", "water"), 8, 8, 20, 8, 20, 20, 8, 20);
            f.Polygon(T("building", "yes"), 5, 55, 20, 55, 20, 70, 5, 70);
            f.Line(TramTags, 40, -10, 40, 110);
            return f;
        }

        [Test]
        public void Mask_AreaGridFixtureHasTheTwoByTwoGridAndTheMask()
        {
            ChunkGrid grid = new Fixture().AreaGrid(MaskL);
            Assert.AreEqual(2, grid.Rows);
            Assert.AreEqual(2, grid.Cols);
            Assert.AreEqual(3, grid.IncludedCount);
            Assert.AreEqual(2, grid.Mask.Rects.Count);
        }

        [Test]
        public void Mask_GroundExistsOnlyInIncludedChunks()
        {
            var f = new Fixture();
            SurfaceResult r = f.Run(f.AreaGrid(MaskL), null);
            List<SurfacePiece> ground = Of(r, "chunk-ground");
            CollectionAssert.AreEquivalent(new[] { 0, 1, 10 }, ground.Select(g => g.Row * 10 + g.Col).ToList());
            Assert.AreEqual(7500.0, Area(ground), 1e-2);
            Assert.IsEmpty(r.Problems);
        }

        [Test]
        public void Mask_NoPieceHasAVertexOutsideTheMask()
        {
            Fixture f = RichScene();
            ChunkGrid grid = f.AreaGrid(MaskL);
            SurfaceResult r = f.Run(grid, null);
            Assert.Greater(r.Pieces.Count, 8);
            Assert.Greater(r.Rails.Count, 0);
            foreach (SurfacePiece p in AllPieces(r))
            {
                string what = p.Kind + " " + p.OsmKey;
                foreach (MapPoint v in p.Mesh.Vertices) { Assert.IsTrue(InMask(grid, v), what + " mesh vertex " + v.X + "," + v.Y); }
                foreach (MapPoint v in p.Polygon.Outer) { Assert.IsTrue(InMask(grid, v), what + " outline vertex " + v.X + "," + v.Y); }
                foreach (SideWall w in p.SideWalls)
                {
                    Assert.IsTrue(InMask(grid, w.A) && InMask(grid, w.B), what + " wall");
                }
            }
        }

        [Test]
        public void Mask_StreetCrossingTheEdgeEndsAtTheBorderAndHasNoEndWall()
        {
            var f = new Fixture();
            f.Line(T("highway", "residential", "width", "6"), -10, 75, 110, 75);   // only x 0..50 lies in the mask
            ChunkGrid grid = f.AreaGrid(MaskL);
            SurfacePiece street = Of(f.Run(grid, null), "street").Single();
            Assert.AreEqual(0.0, street.Bounds.MinX, MaskTol);
            Assert.AreEqual(50.0, street.Bounds.MaxX, MaskTol);
            Assert.AreEqual(72.0, street.Bounds.MinY, MaskTol);
            Assert.AreEqual(78.0, street.Bounds.MaxY, MaskTol);
            Assert.AreEqual(50.0 * 6.0, MeshArea(street.Mesh), 1e-2);
            foreach (SideWall w in street.SideWalls) { Assert.IsFalse(OnLine(w, true, 50.0), "wall on the mask edge"); }
        }

        [Test]
        public void Mask_TramRailsCrossingTheEdgeKeepOnlyTheirLongSideWalls()
        {
            var f = new Fixture();
            f.Line(TramTags, -10, 75, 110, 75);
            ChunkGrid grid = f.AreaGrid(MaskL);
            SurfaceResult r = f.Run(grid, null);
            Assert.AreEqual(2, r.Rails.Count);
            foreach (SurfacePiece rail in r.Rails)
            {
                Assert.AreEqual(50.0, rail.Bounds.MaxX, MaskTol, "ends at the border");
                Assert.AreEqual(0.0, rail.Bounds.MinX, MaskTol);
                Assert.Greater(rail.SideWalls.Count, 0);
                foreach (SideWall w in rail.SideWalls)
                {
                    Assert.IsFalse(OnLine(w, true, 50.0), "wall on the mask edge");
                    Assert.AreEqual(w.A.Y, w.B.Y, 1e-6, "only the long edges (along the rail) have walls");
                }
            }
        }

        [Test]
        public void Mask_PolygonAtAStaircaseCorner_GivesSeamlessPiecesWithTheIntersectionArea()
        {
            var f = new Fixture();
            f.Polygon(T("landuse", "grass"), 30, 30, 70, 30, 70, 70, 30, 70);
            ChunkGrid grid = f.AreaGrid(MaskL);
            List<SurfacePiece> meadow = Of(f.Run(grid, null), "area");
            Assert.AreEqual(2, meadow.Count, "one piece per mask rectangle");
            Assert.AreEqual(40.0 * 20.0 + 20.0 * 20.0, Area(meadow), 1e-2);
            MapRect a = meadow[0].Bounds, b = meadow[1].Bounds;
            Assert.IsTrue(a.Expand(-1e-3).Intersects(b.Expand(-1e-3)) == false, "pieces do not overlap");
        }

        [Test]
        public void Mask_RailAcrossASeamAtTheCorner_HasNoWallsOnTheSeamOrTheBorder()
        {
            var f = new Fixture();
            f.Line(TramTags, 20, 60, 60, 40);       // crosses the seam at y = 50 and x = 50 is a border
            ChunkGrid grid = f.AreaGrid(MaskL);
            SurfaceResult r = f.Run(grid, null);
            Assert.Greater(r.Rails.Count, 0);
            foreach (SurfacePiece rail in r.Rails)
            {
                foreach (SideWall w in rail.SideWalls)
                {
                    Assert.IsFalse(OnLine(w, false, 50.0), "wall on the seam");
                    Assert.IsFalse(OnLine(w, true, 50.0), "wall on the border");
                }
            }
        }

        private static List<SurfacePiece> MaskedMeadow(double[] outer, double[] hole, out SurfaceResult result)
        {
            var f = new Fixture();
            long o = f.Polygon(T(), outer);
            long i = f.Polygon(T(), hole);
            f.Multipolygon(T("landuse", "grass"), o, i);
            result = f.Run(f.AreaGrid(MaskL), null);
            return Of(result, "area");
        }

        private static readonly double[] BigOuter = { 10, 10, 90, 10, 90, 90, 10, 90 };

        [Test]
        public void Mask_HoleInsideOnePieceIsKept()
        {
            List<SurfacePiece> meadow = MaskedMeadow(BigOuter, new double[] { 20, 20, 30, 20, 30, 30, 20, 30 }, out SurfaceResult r);
            Assert.AreEqual(2, meadow.Count);
            Assert.AreEqual(1, meadow.Sum(p => p.Polygon.Holes.Count));
            Assert.AreEqual(80.0 * 40.0 + 40.0 * 40.0 - 100.0, Area(meadow), 1e-2);
            Assert.IsFalse(r.Problems.Any(x => x.Contains("hole")), string.Join("; ", r.Problems));
        }

        [Test]
        public void Mask_HoleCrossingTheBorderIsDroppedWithAProblem()
        {
            List<SurfacePiece> meadow = MaskedMeadow(BigOuter, new double[] { 70, 40, 80, 40, 80, 60, 70, 60 }, out SurfaceResult r);
            Assert.AreEqual(0, meadow.Sum(p => p.Polygon.Holes.Count));
            Assert.IsTrue(r.Problems.Any(x => x.Contains("hole") && x.Contains("dropped")), string.Join("; ", r.Problems));
        }

        [Test]
        public void Mask_HoleStraddlingASeamInsideTheMask_IsDroppedWithAProblem()
        {
            // Known limitation: a hole across a seam between two mask rectangles is not split, so it is dropped.
            List<SurfacePiece> meadow = MaskedMeadow(BigOuter, new double[] { 30, 40, 40, 40, 40, 60, 30, 60 }, out SurfaceResult r);
            Assert.AreEqual(0, meadow.Sum(p => p.Polygon.Holes.Count));
            Assert.IsTrue(r.Problems.Any(x => x.Contains("hole") && x.Contains("dropped")), string.Join("; ", r.Problems));
        }

        [Test]
        public void Mask_HoleOutsideTheMaskIsIgnoredSilently()
        {
            List<SurfacePiece> meadow = MaskedMeadow(BigOuter, new double[] { 70, 70, 80, 70, 80, 80, 70, 80 }, out SurfaceResult r);
            Assert.AreEqual(2, meadow.Count);
            Assert.AreEqual(0, meadow.Sum(p => p.Polygon.Holes.Count));
            Assert.AreEqual(80.0 * 40.0 + 40.0 * 40.0, Area(meadow), 1e-2);
            Assert.IsFalse(r.Problems.Any(x => x.Contains("hole")), string.Join("; ", r.Problems));
        }

        [Test]
        public void Mask_RampCutByTheBorder_KeepsItsHeightProfile()
        {
            // Deck x 25..45, east ramp x 45..70 at y = 25; the mask ends at x = 50.
            var f = new Fixture();
            long a0 = f.Node(-10, 25), a1 = f.Node(25, 25), d1 = f.Node(45, 25), b1 = f.Node(110, 25);
            f.Way(T("highway", "residential"), a0, a1);
            long deck = f.Way(T("highway", "residential", "bridge", "yes"), a1, d1);
            long east = f.Way(T("highway", "residential"), d1, b1);
            BridgeOverrides overrides = Raise(deck);
            SurfaceResult plain = f.Run(f.AreaGrid(null), overrides);
            SurfaceResult masked = f.Run(f.AreaGrid(MaskWest), overrides);

            SurfacePiece full = Ramps(plain).Single(p => p.OsmKey == KeyOf(east));
            SurfacePiece cut = Ramps(masked).Single(p => p.OsmKey == KeyOf(east));
            Assert.AreEqual(full.Slope.Points.Count, cut.Slope.Points.Count);
            for (int i = 0; i < full.Slope.Points.Count; i++)
            {
                Assert.AreEqual(full.Slope.Points[i].X, cut.Slope.Points[i].X, 1e-9);
                Assert.AreEqual(full.Slope.Heights[i], cut.Slope.Heights[i], 1e-9);
            }
            Assert.AreEqual(50.0, cut.Bounds.MaxX, MaskTol);
            Assert.Less(MeshArea(cut.Mesh), MeshArea(full.Mesh));
            Assert.AreEqual(DeckTop, cut.TopHeight, 1e-9);
            foreach (SideWall w in cut.SideWalls)
            {
                Assert.IsFalse(OnLine(w, true, 50.0), "wall on the mask edge");
            }
        }

        [Test]
        public void Mask_BridgeOverWaterOutsideTheMask_HasNoRailing()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 60, -10, 80, -10, 80, 110, 60, 110);
            f.Line(T("highway", "residential", "bridge", "yes"), -10, 25, 110, 25);
            Assert.AreEqual(2, f.Run(f.AreaGrid(null), null).Railings.Count, "control: the unmasked scene has railings");
            SurfaceResult r = f.Run(f.AreaGrid(MaskWest), null);
            Assert.AreEqual(0, r.Railings.Count);
        }

        [Test]
        public void Mask_WholeBboxPolygonGivesTheUnmaskedOutput()
        {
            Fixture f = RichScene();
            ChunkGrid none = f.AreaGrid(null);
            ChunkGrid all = f.AreaGrid(MaskAll);
            Assert.IsNull(none.Mask);
            Assert.AreEqual(4, all.IncludedCount);
            Assert.AreEqual(Dump(f.Run(none, null)), Dump(f.Run(all, null)));
        }

        [Test]
        public void Mask_OutputIsDeterministic()
        {
            string a = Dump(RichScene().Run(RichSceneGrid(), null));
            string b = Dump(RichScene().Run(RichSceneGrid(), null));
            Assert.AreEqual(a, b);
            Assert.IsNotEmpty(a);
        }

        private static ChunkGrid RichSceneGrid() { return new Fixture().AreaGrid(MaskL); }
    }
}
