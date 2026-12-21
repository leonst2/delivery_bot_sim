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
                OsmData data = OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
                CityClassification classification = CityClassifier.ClassifyAll(data);
                return SurfaceGenerator.Generate(data, classification, projection, new ChunkGrid(Section));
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
    }
}
