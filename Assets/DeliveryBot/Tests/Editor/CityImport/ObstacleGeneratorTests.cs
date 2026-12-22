using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class ObstacleGeneratorTests
    {
        private static readonly MapRect Section = new MapRect(0, 0, 100, 100);

        /// <summary>Builds an OSM snapshot from map coordinates (metres), so the tests state geometry directly.</summary>
        private sealed class Fixture
        {
            private readonly GeoProjection projection = new GeoProjection(48.0, 10.0);
            private readonly List<string> parts = new List<string>();
            private long next = 1;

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

            public ObstacleResult RunWithSurfaces(out SurfaceResult surfaces)
            {
                OsmData data = OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
                CityClassification classification = CityClassifier.ClassifyAll(data);
                var grid = new ChunkGrid(Section);
                surfaces = SurfaceGenerator.Generate(data, classification, projection, grid);
                return ObstacleGenerator.Generate(data, classification, projection, grid, surfaces);
            }

            public ObstacleResult Run(bool withSurfaces = false)
            {
                OsmData data = OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
                CityClassification classification = CityClassifier.ClassifyAll(data);
                var grid = new ChunkGrid(Section);
                SurfaceResult surfaces = withSurfaces ? SurfaceGenerator.Generate(data, classification, projection, grid) : null;
                return ObstacleGenerator.Generate(data, classification, projection, grid, surfaces);
            }
        }

        private static string[] T(params string[] tags) { return tags; }

        private static List<ObstaclePiece> Of(ObstacleResult r, string kind)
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

        private static readonly double[] Square = { 10, 10, 20, 10, 20, 20, 10, 20 };

        private static ObstaclePiece OneBuilding(params string[] tags)
        {
            var f = new Fixture();
            f.Polygon(tags, Square);
            ObstacleResult r = f.Run();
            Assert.AreEqual(1, r.Pieces.Count(p => p.Kind != "building-fill"));
            return r.Pieces.First(p => p.Kind != "building-fill");
        }

        // ------------------------------------------------------------------ building heights

        [TestCase("12", 12.0)]
        [TestCase("12 m", 12.0)]
        [TestCase("12.5", 12.5)]
        [TestCase("12,5 m", 12.5)]
        public void BuildingHeight_FromHeightTag(string tag, double expected)
        {
            ObstaclePiece b = OneBuilding("building", "yes", "height", tag);
            Assert.AreEqual(expected, b.TopHeight, 1e-9);
            Assert.AreEqual(0.0, b.BaseHeight);
            Assert.AreEqual("height", b.HeightSource);
            Assert.AreEqual("building", b.Kind);
            Assert.AreEqual(CityClass.Building, b.Class);
            Assert.IsTrue(b.HasCollider);
            Assert.IsFalse(b.HasUnderside);
        }

        [Test]
        public void BuildingHeight_FromLevelsTimesThree()
        {
            ObstaclePiece b = OneBuilding("building", "yes", "building:levels", "4");
            Assert.AreEqual(12.0, b.TopHeight, 1e-9);
            Assert.AreEqual("levels", b.HeightSource);
        }

        [Test]
        public void BuildingHeight_HeightWinsOverLevels()
        {
            ObstaclePiece b = OneBuilding("building", "yes", "building:levels", "4", "height", "7");
            Assert.AreEqual(7.0, b.TopHeight, 1e-9);
            Assert.AreEqual("height", b.HeightSource);
        }

        [Test]
        public void BuildingHeight_DefaultsToTenMetres()
        {
            ObstaclePiece b = OneBuilding("building", "yes");
            Assert.AreEqual(10.0, b.TopHeight, 1e-9);
            Assert.AreEqual("default", b.HeightSource);
            Assert.AreEqual(ObstacleRules.DefaultBuildingHeight, b.TopHeight);
        }

        [Test]
        public void BuildingHeight_UnparsableTagsFallBackToLevelsThenDefault()
        {
            Assert.AreEqual(6.0, OneBuilding("building", "yes", "height", "tall", "building:levels", "2").TopHeight, 1e-9);
            Assert.AreEqual(10.0, OneBuilding("building", "yes", "height", "tall", "building:levels", "many").TopHeight, 1e-9);
        }

        [Test]
        public void BuildingHeight_IsCapped()
        {
            Assert.AreEqual(300.0, OneBuilding("building", "yes", "height", "900").TopHeight, 1e-9);
            Assert.AreEqual(300.0, OneBuilding("building", "yes", "building:levels", "500").TopHeight, 1e-9);
        }

        [Test]
        public void BuildingWalls_UseTheBaseAndTopAndFaceOutwards()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes", "height", "8"), 10, 10, 10, 20, 20, 20, 20, 10);     // clockwise input
            ObstaclePiece b = Of(f.Run(), "building").Single();
            Assert.AreEqual(4, b.SideWalls.Count);
            Assert.AreEqual(100.0, MeshArea(b.Mesh), 1e-6, "top is counter-clockwise");
            foreach (SideWall w in b.SideWalls)
            {
                Assert.AreEqual(0.0, w.BottomZ);
                Assert.AreEqual(8.0, w.TopZ);
                Assert.IsFalse(InsideRect(Right(w), 10, 10, 20, 20), "outside is on the right of A to B");
            }
        }

        // ------------------------------------------------------------------ building base

        [Test]
        public void BuildingBase_FromMinHeight()
        {
            ObstaclePiece b = OneBuilding("building", "yes", "height", "12", "min_height", "4");
            Assert.AreEqual(4.0, b.BaseHeight, 1e-9);
            Assert.AreEqual(12.0, b.TopHeight, 1e-9);
            Assert.IsTrue(b.SideWalls.All(w => w.BottomZ == 4.0 && w.TopZ == 12.0));
        }

        [Test]
        public void BuildingBase_FromMinLevelTimesThree()
        {
            ObstaclePiece b = OneBuilding("building", "yes", "building:levels", "5", "building:min_level", "2");
            Assert.AreEqual(6.0, b.BaseHeight, 1e-9);
            Assert.AreEqual(15.0, b.TopHeight, 1e-9);
        }

        [Test]
        public void BuildingBase_MinHeightWinsOverMinLevel()
        {
            Assert.AreEqual(1.5, OneBuilding("building", "yes", "height", "9", "min_height", "1.5", "building:min_level", "2").BaseHeight, 1e-9);
        }

        [TestCase("12", "12")]
        [TestCase("15", "12")]
        public void BuildingBase_NotBelowTheHeightIsAProblemAndResetsToZero(string minHeight, string height)
        {
            var f = new Fixture();
            long way = f.Polygon(T("building", "yes", "height", height, "min_height", minHeight), Square);
            ObstacleResult r = f.Run();
            ObstaclePiece b = Of(r, "building").Single();
            Assert.AreEqual(0.0, b.BaseHeight);
            Assert.AreEqual(12.0, b.TopHeight, 1e-9);
            Assert.AreEqual(1, r.Problems.Count);
            StringAssert.Contains("way/" + way, r.Problems[0]);
        }

        // ------------------------------------------------------------------ roofs

        [TestCase("building", "roof")]
        public void Roof_IsASlabWithoutWallsAndWithUnderside(string key, string value)
        {
            ObstaclePiece roof = OneBuilding(key, value);
            Assert.AreEqual("building-roof", roof.Kind);
            Assert.AreEqual(0, roof.SideWalls.Count);
            Assert.IsTrue(roof.HasUnderside);
            Assert.IsTrue(roof.HasCollider);
            Assert.AreEqual(3.0, roof.BaseHeight, 1e-9);
            Assert.AreEqual(3.3, roof.TopHeight, 1e-9);
            Assert.AreEqual(100.0, MeshArea(roof.Mesh), 1e-6);
        }

        [Test]
        public void Roof_UsesMinHeightAsBase()
        {
            ObstaclePiece roof = OneBuilding("building", "roof", "min_height", "5");
            Assert.AreEqual(5.0, roof.BaseHeight, 1e-9);
            Assert.AreEqual(5.3, roof.TopHeight, 1e-9);
        }

        [Test]
        public void BuildingsAreNotUndersideOrWallFree()
        {
            ObstaclePiece b = OneBuilding("building", "yes");
            Assert.IsFalse(b.HasUnderside);
            Assert.AreEqual(4, b.SideWalls.Count);
        }

        // ------------------------------------------------------------------ building fill

        [Test]
        public void BuildingFill_SpansTheFootprintAsAThinColliderSlab()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes", "height", "12"), Square);
            ObstacleResult r = f.Run();
            ObstaclePiece fill = Of(r, "building-fill").Single();
            Assert.AreEqual(CityClass.Building, fill.Class);
            Assert.AreEqual(0.0, fill.BaseHeight, 1e-9);
            Assert.AreEqual(0.3, fill.TopHeight, 1e-9);
            Assert.IsTrue(fill.HasCollider);
            Assert.AreEqual(100.0, MeshArea(fill.Mesh), 1e-6);
            Assert.AreEqual(4, fill.SideWalls.Count);
            Assert.AreEqual(1, Of(r, "building").Count);
        }

        [Test]
        public void BuildingFill_KeepsCourtyardOpen()
        {
            var f = new Fixture();
            long outer = f.Polygon(T(), 10, 10, 50, 10, 50, 50, 10, 50);
            long inner = f.Polygon(T(), 20, 20, 40, 20, 40, 40, 20, 40);
            f.Multipolygon(T("building", "yes", "height", "9"), outer, inner);
            ObstaclePiece fill = Of(f.Run(), "building-fill").Single();
            Assert.AreEqual(1, fill.Polygon.Holes.Count);
            Assert.AreEqual(1600.0 - 400.0, MeshArea(fill.Mesh), 1e-6);
        }

        [Test]
        public void BuildingFill_IsAbsentForRoofsAndForBasesAboveTheBand()
        {
            var f = new Fixture();
            f.Polygon(T("building", "roof"), Square);
            f.Polygon(T("building", "yes", "height", "12", "min_height", "4"), 30, 10, 40, 10, 40, 20, 30, 20);
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, Of(r, "building-fill").Count);
            Assert.AreEqual(1, Of(r, "building-roof").Count);
            Assert.AreEqual(1, Of(r, "building").Count);
        }

        [Test]
        public void BuildingFill_NeverRisesAboveTheBuilding()
        {
            ObstaclePiece fill = Of(RunBuilding("height", "0.2"), "building-fill").Single();
            Assert.AreEqual(0.2, fill.TopHeight, 1e-9);
        }

        private static ObstacleResult RunBuilding(params string[] extra)
        {
            var tags = new List<string> { "building", "yes" };
            tags.AddRange(extra);
            var f = new Fixture();
            f.Polygon(tags.ToArray(), Square);
            return f.Run();
        }

        // ------------------------------------------------------------------ courtyards

        [Test]
        public void Courtyard_StaysOpenAndItsWallsFaceIntoTheCourtyard()
        {
            var f = new Fixture();
            long outer = f.Polygon(T(), 10, 10, 50, 10, 50, 50, 10, 50);
            long inner = f.Polygon(T(), 20, 20, 40, 20, 40, 40, 20, 40);
            f.Multipolygon(T("building", "yes", "height", "9"), outer, inner);
            ObstaclePiece b = Of(f.Run(), "building").Single();

            Assert.AreEqual(1600.0 - 400.0, MeshArea(b.Mesh), 1e-6);
            Assert.AreEqual(1, b.Polygon.Holes.Count);
            for (int t = 0; t < b.Mesh.TriangleCount; t++)
            {
                MapPoint a = b.Mesh.Vertices[b.Mesh.Indices[3 * t]];
                MapPoint p = b.Mesh.Vertices[b.Mesh.Indices[3 * t + 1]];
                MapPoint c = b.Mesh.Vertices[b.Mesh.Indices[3 * t + 2]];
                var centroid = new MapPoint((a.X + p.X + c.X) / 3, (a.Y + p.Y + c.Y) / 3);
                Assert.IsFalse(centroid.X > 20 && centroid.X < 40 && centroid.Y > 20 && centroid.Y < 40,
                    "triangle " + t + " covers the courtyard");
            }

            Assert.AreEqual(8, b.SideWalls.Count);
            int inward = 0, outward = 0;
            foreach (SideWall w in b.SideWalls)
            {
                Assert.AreEqual(9.0, w.TopZ);
                MapPoint mid = Mid(w);
                bool onHole = mid.X >= 20 - 1e-6 && mid.X <= 40 + 1e-6 && mid.Y >= 20 - 1e-6 && mid.Y <= 40 + 1e-6;
                if (onHole)
                {
                    Assert.IsTrue(InsideRect(Right(w), 20, 20, 40, 40), "hole wall faces into the courtyard");
                    inward++;
                }
                else
                {
                    Assert.IsFalse(InsideRect(Right(w), 10, 10, 50, 50), "outer wall faces out");
                    outward++;
                }
            }
            Assert.AreEqual(4, inward);
            Assert.AreEqual(4, outward);
        }

        private static MapPoint Mid(SideWall w) { return new MapPoint((w.A.X + w.B.X) / 2, (w.A.Y + w.B.Y) / 2); }

        /// <summary>A point 0.1 m to the right of the wall's middle (outside of the solid is on the right of A to B).</summary>
        private static MapPoint Right(SideWall w)
        {
            double dx = w.B.X - w.A.X, dy = w.B.Y - w.A.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            MapPoint m = Mid(w);
            return new MapPoint(m.X + 0.1 * dy / len, m.Y - 0.1 * dx / len);
        }

        private static bool InsideRect(MapPoint p, double minX, double minY, double maxX, double maxY)
        {
            return p.X > minX && p.X < maxX && p.Y > minY && p.Y < maxY;
        }

        // ------------------------------------------------------------------ building parts

        [Test]
        public void BuildingPart_WithoutBuildingTagIsSkipped()
        {
            var f = new Fixture();
            f.Polygon(T("building:part", "yes", "height", "20"), Square);
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(1, r.Skipped["building:part"]);
        }

        [Test]
        public void BuildingPart_WithBuildingTagIsBuilt()
        {
            ObstaclePiece b = OneBuilding("building", "yes", "building:part", "yes", "height", "20");
            Assert.AreEqual(20.0, b.TopHeight, 1e-9);
        }

        [Test]
        public void BuildingBridge_IsNotExtruded()
        {
            var f = new Fixture();
            f.Polygon(T("building", "bridge"), Square);
            Assert.AreEqual(0, f.Run().Pieces.Count);
        }

        // ------------------------------------------------------------------ cutting walls and bridge railings

        private static readonly string[] CuttingTramTags = T("railway", "tram");

        /// <summary>A street deck (y = 50) over a tram line and a footway inside a man_made bridge outline 35..65 x 40..60.</summary>
        private static ObstacleResult BuildCuttingObstacles(out SurfaceResult surfaces, bool withWater = false)
        {
            var f = new Fixture();
            if (withWater) { f.Polygon(T("natural", "water"), 60, -10, 80, -10, 80, 110, 60, 110); }
            f.Polygon(T("man_made", "bridge"), 35, 40, 65, 40, 65, 60, 35, 60);
            f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            f.Line(CuttingTramTags, 50, -10, 50, 110);
            f.Line(T("highway", "footway"), 42, -10, 42, 110);
            return f.RunWithSurfaces(out surfaces);
        }

        private static double DeckHalfWidth(SurfaceResult s)
        {
            return s.Pieces.First(p => p.Kind == "street" && p.IsBridge).Bounds.Height * 0.5;
        }

        [Test]
        public void CuttingWalls_StandOnTheOpenSidesAndNotUnderTheDeck()
        {
            ObstacleResult r = BuildCuttingObstacles(out SurfaceResult s);
            List<ObstaclePiece> walls = Of(r, "cutting-wall");
            Assert.Greater(walls.Count, 0, string.Join("; ", r.Problems));
            double half = DeckHalfWidth(s);

            // The two long open sides (y = 40 and y = 60) have wall along almost their whole length.
            foreach (double y in new[] { 40.0, 60.0 })
            {
                double[] xs = walls.SelectMany(w => w.Mesh.Vertices).Where(v => Math.Abs(v.Y - y) < 0.11).Select(v => v.X).ToArray();
                Assert.Greater(xs.Length, 0, "wall along y=" + y);
                Assert.Greater(xs.Max() - xs.Min(), 29.0, "wall along y=" + y);
            }
            // The short sides (x = 35, 65) are open next to the deck, not under it.
            foreach (ObstaclePiece w in walls)
            {
                foreach (MapPoint v in w.Mesh.Vertices)
                {
                    bool underDeck = Math.Abs(v.Y - 50.0) < half - 0.6 && v.X > 35.0 + 0.3 && v.X < 65.0 - 0.3;
                    Assert.IsFalse(underDeck, "wall vertex under the deck at " + v.X + "," + v.Y);
                }
            }
            // The deck's own lane at the portals has no wall at all.
            foreach (double x in new[] { 35.0, 65.0 })
            {
                Assert.IsFalse(walls.SelectMany(w => w.Mesh.Vertices).Any(v => Math.Abs(v.X - x) < 0.11 && Math.Abs(v.Y - 50.0) < half - 0.6),
                    "no wall in the deck lane at x=" + x);
            }
        }

        [Test]
        public void CuttingWalls_BaseAtTheFloorAndTopAboveTheObstacleBand()
        {
            ObstacleResult r = BuildCuttingObstacles(out SurfaceResult s);
            SurfacePiece floor = s.Pieces.First(p => p.Kind == "cutting-floor");
            List<ObstaclePiece> walls = Of(r, "cutting-wall");
            Assert.Greater(walls.Count, 0);
            foreach (ObstaclePiece w in walls)
            {
                Assert.AreEqual(CityClass.Barrier, w.Class);
                Assert.IsTrue(w.HasCollider);
                Assert.AreEqual(floor.BaseHeight, w.BaseHeight, 1e-9);
                Assert.AreEqual(-BridgeClearance.Rail, w.BaseHeight, 1e-9, "base is -depth");
                Assert.AreEqual(SurfaceHeights.Ground + ObstacleRules.CuttingWallHeight, w.TopHeight, 1e-9);
                Assert.AreEqual(1.0, w.TopHeight, 1e-9);
                Assert.Greater(w.TopHeight, 0.6, "reaches above the 0.08..0.6 m export band");
                Assert.Less(w.BaseHeight, 0.08);
                Assert.AreEqual(floor.OsmKey, w.OsmKey);
            }
        }

        [Test]
        public void CuttingWalls_AreThinStrips()
        {
            ObstacleResult r = BuildCuttingObstacles(out SurfaceResult s);
            foreach (ObstaclePiece w in Of(r, "cutting-wall"))
            {
                foreach (MapPoint v in w.Mesh.Vertices)
                {
                    double dx = Math.Min(Math.Abs(v.X - 35.0), Math.Abs(v.X - 65.0));
                    double dy = Math.Min(Math.Abs(v.Y - 40.0), Math.Abs(v.Y - 60.0));
                    Assert.LessOrEqual(Math.Min(dx, dy), ObstacleRules.CuttingWallThickness * 0.5 + 1e-6, "vertex off the outline: " + v.X + "," + v.Y);
                }
            }
        }

        [Test]
        public void BridgeRailings_FollowTheModelHeights()
        {
            ObstacleResult r = BuildCuttingObstacles(out SurfaceResult s);
            List<ObstaclePiece> rails = Of(r, "bridge-railing");
            Assert.AreEqual(s.Railings.Count, rails.Count, "one piece per railing");
            Assert.Greater(rails.Count, 0);
            foreach (ObstaclePiece p in rails)
            {
                Assert.AreEqual(SurfaceHeights.Street, p.BaseHeight, 1e-9);
                Assert.AreEqual(SurfaceHeights.Street + SurfaceHeights.RailingHeight, p.TopHeight, 1e-9);
                Assert.IsTrue(p.HasCollider);
            }
        }

        [Test]
        public void MapWithoutCutting_HasNoCuttingWall()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 110, 40, 110);
            f.Polygon(T("man_made", "bridge"), 30, 40, 70, 40, 70, 60, 30, 60);
            f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            ObstacleResult r = f.RunWithSurfaces(out SurfaceResult s);
            Assert.AreEqual(0, s.Pieces.Count(p => p.Kind == "cutting-floor"));
            Assert.AreEqual(0, Of(r, "cutting-wall").Count);
            Assert.Greater(Of(r, "bridge-railing").Count, 0, "canal bridge keeps its railings");
        }

        [Test]
        public void NoSurfaces_NoCuttingWall()
        {
            var f = new Fixture();
            f.Polygon(T("man_made", "bridge"), 35, 40, 65, 40, 65, 60, 35, 60);
            f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            Assert.AreEqual(0, Of(f.Run(), "cutting-wall").Count);
        }

        [Test]
        public void CuttingWalls_AreDeterministic()
        {
            ObstacleResult a = BuildCuttingObstacles(out SurfaceResult sa);
            ObstacleResult b = BuildCuttingObstacles(out SurfaceResult sb);
            List<ObstaclePiece> wa = Of(a, "cutting-wall"), wb = Of(b, "cutting-wall");
            Assert.AreEqual(wa.Count, wb.Count);
            for (int i = 0; i < wa.Count; i++)
            {
                CollectionAssert.AreEqual(wa[i].Mesh.Indices, wb[i].Mesh.Indices);
                Assert.AreEqual(wa[i].Mesh.Vertices.Count, wb[i].Mesh.Vertices.Count);
                for (int v = 0; v < wa[i].Mesh.Vertices.Count; v++)
                {
                    Assert.AreEqual(wa[i].Mesh.Vertices[v].X, wb[i].Mesh.Vertices[v].X);
                    Assert.AreEqual(wa[i].Mesh.Vertices[v].Y, wb[i].Mesh.Vertices[v].Y);
                }
            }
        }

        // ------------------------------------------------------------------ trees

        [Test]
        public void TreeNode_HasATrunkWithColliderAndACrownWithout()
        {
            var f = new Fixture();
            long id = f.Node(50, 50, "natural", "tree");
            ObstacleResult r = f.Run();
            Assert.AreEqual(2, r.Pieces.Count);

            ObstaclePiece trunk = Of(r, "tree-trunk").Single();
            Assert.AreEqual("node/" + id, trunk.OsmKey);
            Assert.AreEqual(CityClass.Vegetation, trunk.Class);
            Assert.IsTrue(trunk.HasCollider);
            Assert.AreEqual(0.0, trunk.BaseHeight);
            Assert.AreEqual(3.0, trunk.TopHeight);
            Assert.AreEqual(0.3, trunk.Bounds.Width, 1e-6);
            Assert.AreEqual(0.3, trunk.Bounds.Height, 1e-6);
            Assert.AreEqual(50.0, trunk.Bounds.CenterX, 1e-6);
            Assert.AreEqual(50.0, trunk.Bounds.CenterY, 1e-6);

            ObstaclePiece crown = Of(r, "tree-crown").Single();
            Assert.IsFalse(crown.HasCollider);
            Assert.AreEqual(3.0, crown.BaseHeight);
            Assert.AreEqual(7.0, crown.TopHeight);
            Assert.AreEqual(4.0, crown.Bounds.Width, 1e-6);
            Assert.AreEqual("node/" + id, crown.OsmKey);
        }

        [Test]
        public void TreeRow_PlantsTreesEveryEightMetresFromTheStart()
        {
            var f = new Fixture();
            f.Line(T("natural", "tree_row"), 10, 50, 45, 50);       // 35 m: trees at 0, 8, ... 32
            ObstacleResult r = f.Run();
            List<ObstaclePiece> trunks = Of(r, "tree-trunk");
            Assert.AreEqual(5, trunks.Count);
            Assert.AreEqual(5, Of(r, "tree-crown").Count);
            double[] expected = { 10, 18, 26, 34, 42 };
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], trunks[i].Bounds.CenterX, 1e-4, "tree " + i);
                Assert.AreEqual(50.0, trunks[i].Bounds.CenterY, 1e-4);
            }
        }

        [Test]
        public void TreeRow_IncludesAnEndPointOnAMultipleOfTheSpacing()
        {
            var f = new Fixture();
            f.Line(T("natural", "tree_row"), 10, 50, 50, 50);       // 40 m: 6 trees
            Assert.AreEqual(6, Of(f.Run(), "tree-trunk").Count);
        }

        [Test]
        public void ShrubsWoodsAndForestsMakeNothing()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "wood"), Square);
            f.Polygon(T("landuse", "forest"), 30, 30, 40, 30, 40, 40, 30, 40);
            f.Node(60, 60, "natural", "shrub");
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(3, r.Skipped.Values.Sum());
        }

        // ------------------------------------------------------------------ wall, fence, hedge

        private static ObstaclePiece OneLineBarrier(params string[] tags)
        {
            var f = new Fixture();
            f.Line(tags, 10, 50, 90, 50);
            ObstacleResult r = f.Run();
            Assert.AreEqual(1, r.Pieces.Count);
            return r.Pieces[0];
        }

        [TestCase("wall", "wall", 0.3, 1.5)]
        [TestCase("retaining_wall", "wall", 0.3, 1.5)]
        [TestCase("city_wall", "wall", 0.3, 1.5)]
        [TestCase("fence", "fence", 0.05, 1.2)]
        [TestCase("hedge", "hedge", 0.8, 1.2)]
        public void LineBarrier_ThicknessAndDefaultHeight(string barrier, string kind, double thickness, double height)
        {
            ObstaclePiece p = OneLineBarrier("barrier", barrier);
            Assert.AreEqual(kind, p.Kind);
            Assert.AreEqual(CityClass.Barrier, p.Class);
            Assert.AreEqual(thickness, p.Bounds.Height, 1e-6);
            Assert.AreEqual(0.0, p.BaseHeight);
            Assert.AreEqual(height, p.TopHeight, 1e-9);
            Assert.IsTrue(p.HasCollider);
            Assert.AreEqual(80.0 * thickness, MeshArea(p.Mesh), 1e-3);
        }

        [TestCase("3", 3.0)]
        [TestCase("2.5 m", 2.5)]
        [TestCase("50", 10.0)]
        [TestCase("0.01", 0.1)]
        public void LineBarrier_HeightTagIsClamped(string tag, double expected)
        {
            Assert.AreEqual(expected, OneLineBarrier("barrier", "wall", "height", tag).TopHeight, 1e-9);
            Assert.AreEqual(expected, OneLineBarrier("barrier", "fence", "height", tag).TopHeight, 1e-9);
        }

        [Test]
        public void LineBarrier_UnparsableHeightUsesTheDefault()
        {
            Assert.AreEqual(1.2, OneLineBarrier("barrier", "hedge", "height", "high").TopHeight, 1e-9);
        }

        [Test]
        public void KerbLinesAndKerbNodesAreSkipped()
        {
            var f = new Fixture();
            f.Line(T("barrier", "kerb"), 10, 50, 90, 50);
            f.Node(30, 30, "barrier", "kerb");
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(2, r.Skipped["barrier:kerb"]);
        }

        [Test]
        public void GatesAndLiftGates_NodesAndWays_AreSkippedAsPassable()
        {
            var f = new Fixture();
            f.Node(30, 30, "barrier", "gate");
            f.Node(40, 30, "barrier", "lift_gate");
            f.Line(T("barrier", "gate"), 10, 50, 20, 50);
            f.Line(T("barrier", "lift_gate"), 10, 60, 20, 60);
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(2, r.Skipped["barrier:gate"]);
            Assert.AreEqual(2, r.Skipped["barrier:lift_gate"]);
        }

        [Test]
        public void WallTaggedOnANode_IsSkipped()
        {
            var f = new Fixture();
            f.Node(30, 30, "barrier", "wall");
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(1, r.Skipped["barrier:wall:node"]);
        }

        [Test]
        public void BollardNode_IsASmallBox()
        {
            var f = new Fixture();
            f.Node(30, 30, "barrier", "bollard");
            ObstaclePiece p = f.Run().Pieces.Single();
            Assert.AreEqual("bollard", p.Kind);
            Assert.AreEqual(0.2, p.Bounds.Width, 1e-6);
            Assert.AreEqual(0.2, p.Bounds.Height, 1e-6);
            Assert.AreEqual(1.0, p.TopHeight);
            Assert.IsTrue(p.HasCollider);
            Assert.AreEqual(4, p.SideWalls.Count);
        }

        [Test]
        public void CycleBarrierNode_IsABarrierPost()
        {
            var f = new Fixture();
            f.Node(30, 30, "barrier", "cycle_barrier");
            ObstaclePiece p = f.Run().Pieces.Single();
            Assert.AreEqual("barrier-post", p.Kind);
            Assert.AreEqual(0.4, p.Bounds.Width, 1e-6);
            Assert.AreEqual(0.4, p.Bounds.Height, 1e-6);
            Assert.AreEqual(1.0, p.TopHeight);
            Assert.AreEqual(30.0, p.Bounds.CenterX, 1e-6);
        }

        // ------------------------------------------------------------------ furniture

        [TestCase("bench", "bench", 1.6, 0.6, 0.5)]
        [TestCase("waste_basket", "waste-basket", 0.4, 0.4, 0.9)]
        [TestCase("bicycle_parking", "bicycle-parking", 1.5, 0.6, 1.0)]
        [TestCase("vending_machine", "vending-machine", 1.0, 0.8, 1.8)]
        [TestCase("post_box", "post-box", 0.5, 0.5, 1.2)]
        public void FurnitureBox_Sizes(string amenity, string kind, double sx, double sy, double height)
        {
            var f = new Fixture();
            f.Node(30, 30, "amenity", amenity);
            ObstaclePiece p = f.Run().Pieces.Single();
            Assert.AreEqual(kind, p.Kind);
            Assert.AreEqual(CityClass.Furniture, p.Class);
            Assert.AreEqual(sx, p.Bounds.Width, 1e-6);
            Assert.AreEqual(sy, p.Bounds.Height, 1e-6);
            Assert.AreEqual(height, p.TopHeight, 1e-9);
            Assert.IsTrue(p.HasCollider);
        }

        [Test]
        public void StreetLamp_IsATallThinPole()
        {
            var f = new Fixture();
            f.Node(30, 30, "highway", "street_lamp");
            ObstaclePiece p = f.Run().Pieces.Single();
            Assert.AreEqual("street-lamp", p.Kind);
            Assert.AreEqual(0.2, p.Bounds.Width, 1e-6);
            Assert.AreEqual(5.0, p.TopHeight);
        }

        [Test]
        public void TrafficSignals_AreSkipped()
        {
            var f = new Fixture();
            f.Node(30, 30, "highway", "traffic_signals");
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(1, r.Skipped["furniture:traffic_signals"]);
        }

        [Test]
        public void FurnitureOnWays_IsSkipped()
        {
            var f = new Fixture();
            f.Polygon(T("amenity", "bench"), Square);
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(1, r.Skipped["furniture:way"]);
        }

        // ------------------------------------------------------------------ steps

        [Test]
        public void Steps_AreRaisedAboveTheObstacleBandThreshold()
        {
            var f = new Fixture();
            f.Line(T("highway", "steps", "width", "3"), 10, 50, 60, 50);
            ObstaclePiece p = f.Run().Pieces.Single();
            Assert.AreEqual("steps", p.Kind);
            Assert.AreEqual(CityClass.Steps, p.Class);
            Assert.AreEqual(0.3, p.TopHeight, 1e-9);
            Assert.Greater(p.TopHeight, ObstacleRules.ColliderMinTop);
            Assert.AreEqual(0.08, ObstacleRules.ColliderMinTop);
            Assert.IsTrue(p.HasCollider);
            Assert.AreEqual(3.0, p.Bounds.Height, 1e-6);
        }

        [Test]
        public void Steps_WithoutWidthUseTheSidewalkLineWidth()
        {
            var f = new Fixture();
            f.Line(T("highway", "steps"), 10, 50, 60, 50);
            Assert.AreEqual(SurfaceRules.SidewalkWidth, f.Run().Pieces.Single().Bounds.Height, 1e-6);
        }

        // ------------------------------------------------------------------ railings

        [Test]
        public void BridgeOverWater_GetsRailingPieces_FromTheSurfaceResult()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 110, 40, 110);
            long bridge = f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            ObstacleResult r = f.Run(true);
            List<ObstaclePiece> rails = Of(r, "bridge-railing");
            Assert.AreEqual(2, rails.Count);
            foreach (ObstaclePiece rail in rails)
            {
                Assert.AreEqual("way/" + bridge, rail.OsmKey);
                Assert.AreEqual(CityClass.Barrier, rail.Class);
                Assert.AreEqual(SurfaceHeights.Street, rail.BaseHeight, 1e-9);
                Assert.AreEqual(SurfaceHeights.Street + SurfaceHeights.RailingHeight, rail.TopHeight, 1e-9);
                Assert.IsTrue(rail.HasCollider);
                Assert.AreEqual(0.05, rail.Bounds.Height, 1e-6);
            }
        }

        [Test]
        public void NoRailings_WithoutASurfaceResult()
        {
            var f = new Fixture();
            f.Polygon(T("natural", "water"), 40, -10, 60, -10, 60, 110, 40, 110);
            f.Line(T("highway", "residential", "bridge", "yes"), -10, 50, 110, 50);
            Assert.AreEqual(0, Of(f.Run(false), "bridge-railing").Count);
        }

        // ------------------------------------------------------------------ collider rule

        [Test]
        public void ColliderRule_TopAboveBandAndNotACrown()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), Square);
            f.Polygon(T("building", "roof"), 30, 10, 40, 10, 40, 20, 30, 20);
            f.Node(50, 50, "natural", "tree");
            f.Line(T("barrier", "fence"), 10, 70, 90, 70);
            f.Line(T("barrier", "wall", "height", "0.01"), 10, 80, 90, 80);
            f.Node(60, 60, "amenity", "bench");
            f.Line(T("highway", "steps"), 10, 90, 60, 90);
            ObstacleResult r = f.Run();
            Assert.Greater(r.Pieces.Count, 6);
            foreach (ObstaclePiece p in r.Pieces)
            {
                Assert.AreEqual(p.Kind != "tree-crown" && p.TopHeight > ObstacleRules.ColliderMinTop, p.HasCollider, p.Kind);
            }
            Assert.IsFalse(Of(r, "tree-crown").Single().HasCollider);
        }

        // ------------------------------------------------------------------ clipping

        [Test]
        public void ElementsFullyOutsideTheSection_ProduceNothing()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), 200, 200, 210, 200, 210, 210, 200, 210);
            f.Node(300, 300, "natural", "tree");
            f.Node(-50, 50, "amenity", "bench");
            f.Line(T("barrier", "wall"), 200, 10, 300, 10);
            f.Line(T("natural", "tree_row"), 200, 50, 300, 50);
            f.Line(T("highway", "steps"), -300, 50, -200, 50);
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, r.Pieces.Count);
            Assert.AreEqual(0, r.Problems.Count);
            Assert.AreEqual(0, r.DroppedPolygons);
        }

        [Test]
        public void BuildingAcrossTheBorder_IsClippedWithoutABorderWall()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), 90, 10, 120, 10, 120, 30, 90, 30);
            ObstaclePiece b = Of(f.Run(), "building").Single();
            Assert.AreEqual(90.0, b.Bounds.MinX, 1e-6);
            Assert.AreEqual(100.0, b.Bounds.MaxX, 1e-6);
            Assert.AreEqual(10.0 * 20.0, MeshArea(b.Mesh), 1e-6);
            Assert.AreEqual(3, b.SideWalls.Count);
            foreach (SideWall w in b.SideWalls)
            {
                Assert.IsFalse(Math.Abs(w.A.X - 100) < 1e-6 && Math.Abs(w.B.X - 100) < 1e-6, "wall on the section border");
            }
        }

        [Test]
        public void LineBarrierAcrossTheBorder_IsClippedToTheSection()
        {
            var f = new Fixture();
            f.Line(T("barrier", "fence"), 50, 50, 200, 50);
            ObstaclePiece p = f.Run().Pieces.Single();
            Assert.AreEqual(100.0, p.Bounds.MaxX, 1e-6);
            Assert.AreEqual(50.0, p.Bounds.MinX, 0.1);
        }

        [Test]
        public void TreeRow_OnlyPlantsTreesNearTheSection()
        {
            var f = new Fixture();
            f.Line(T("natural", "tree_row"), 60, 50, 140, 50);      // 60, 68, 76, 84, 92, 100 stay; 108 ... are outside
            List<ObstaclePiece> trunks = Of(f.Run(), "tree-trunk");
            Assert.AreEqual(6, trunks.Count);
            Assert.AreEqual(100.0, trunks.Last().Bounds.MaxX, 1e-6, "the tree on the border is cut at it");
        }

        // ------------------------------------------------------------------ bad input

        [Test]
        public void MissingNode_DoesNotThrow()
        {
            var f = new Fixture();
            long a = f.Node(10, 10), b = f.Node(20, 10), c = f.Node(20, 20);
            f.Way(T("building", "yes"), a, b, c, 999999, a);                 // 999999 does not exist
            f.Way(T("barrier", "wall"), a, 888888);
            f.Way(T("natural", "tree_row"), 777777, 777778);
            f.Way(T("highway", "steps"), 666666);
            f.Multipolygon(T("building", "yes"), 555555);
            ObstacleResult r = null;
            Assert.DoesNotThrow(() => r = f.Run());
            foreach (ObstaclePiece p in r.Pieces) { Assert.IsTrue(p.Mesh.Success); }
        }

        [Test]
        public void DegenerateRing_DoesNotThrowAndMakesNoPiece()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), 10, 10, 20, 10, 30, 10);                 // collinear
            f.Polygon(T("building", "yes"), 40, 40, 40, 40, 40, 40);                 // one point
            f.Way(T("building", "yes"), new long[0]);
            f.Way(T("barrier", "wall"), new long[0]);
            ObstacleResult r = null;
            Assert.DoesNotThrow(() => r = f.Run());
            Assert.AreEqual(0, r.Pieces.Count);
        }

        [Test]
        public void Order_IsBuildingsVegetationBarriersFurnitureSteps()
        {
            var f = new Fixture();
            f.Line(T("highway", "steps"), 10, 90, 60, 90);
            f.Node(60, 60, "amenity", "bench");
            f.Line(T("barrier", "fence"), 10, 70, 90, 70);
            f.Node(50, 50, "natural", "tree");
            f.Polygon(T("building", "yes"), Square);
            string[] expected = { "building", "building-fill", "tree-trunk", "tree-crown", "fence", "bench", "steps" };
            CollectionAssert.AreEqual(expected, f.Run().Pieces.Select(p => p.Kind).ToArray());
        }

        // ------------------------------------------------------------------ overlaps (T17)

        private static double Area(ObstaclePiece p) { return CutSet.MeshArea(p.Mesh); }

        private static double BuildingOverlap(ObstacleResult r, ObstaclePiece p)
        {
            var cut = new CutSet();
            foreach (ObstaclePiece b in Of(r, "building-fill")) { cut.AddMesh(b.Mesh); }
            return cut.OverlapArea(p.Mesh);
        }

        [Test]
        public void Wall_IsCutWhereItEntersABuilding()
        {
            var alone = new Fixture();
            alone.Line(T("barrier", "wall"), 0, 15, 50, 15);
            double full = Area(Of(alone.Run(), "wall")[0]);

            var f = new Fixture();
            f.Polygon(T("building", "yes"), Square);
            f.Line(T("barrier", "wall"), 0, 15, 50, 15);
            ObstacleResult r = f.Run();
            ObstaclePiece wall = Of(r, "wall").Single();
            Assert.AreEqual(full - 0.3 * 10.0, Area(wall), 0.02, "ten metres of wall lie inside the building");
            Assert.Less(BuildingOverlap(r, wall), 1e-4);
            Assert.AreEqual(1, r.Skipped["overlap:wall-cut-by-building"]);
            foreach (SideWall w in wall.SideWalls)
            {
                bool midInside = w.A.X > 10.01 && w.A.X < 19.99 && w.B.X > 10.01 && w.B.X < 19.99;
                Assert.IsFalse(midInside, "no wall face inside the building");
            }
        }

        [Test]
        public void Hedge_InsideABuilding_IsRemoved()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), 10, 10, 40, 10, 40, 40, 10, 40);
            f.Line(T("barrier", "hedge"), 15, 25, 35, 25);
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, Of(r, "hedge").Count);
            Assert.AreEqual(1, r.Skipped["overlap:hedge-removed-by-building"]);
        }

        [Test]
        public void ElevatedBuilding_DoesNotCutBarriers()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes", "min_height", "4", "height", "10"), Square);
            f.Line(T("barrier", "wall"), 0, 15, 50, 15);
            ObstacleResult r = f.Run();
            Assert.AreEqual(0, Of(r, "building-fill").Count);
            Assert.IsFalse(r.Skipped.ContainsKey("overlap:wall-cut-by-building"));
        }

        [Test]
        public void PointObstacles_InsideABuilding_AreDropped()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), Square);
            f.Node(15, 15, "amenity", "bench");
            f.Node(15, 12, "highway", "street_lamp");
            f.Node(18, 18, "natural", "tree");
            f.Node(50, 50, "amenity", "bench");
            ObstacleResult r = f.Run();
            Assert.AreEqual(1, Of(r, "bench").Count, "only the bench outside stays");
            Assert.AreEqual(0, Of(r, "street-lamp").Count);
            Assert.AreEqual(0, Of(r, "tree-trunk").Count);
            Assert.AreEqual(0, Of(r, "tree-crown").Count, "the crown goes with its trunk");
            Assert.AreEqual(1, r.Skipped["overlap:bench-in-building"]);
            Assert.AreEqual(1, r.Skipped["overlap:street-lamp-in-building"]);
            Assert.AreEqual(1, r.Skipped["overlap:tree-in-building"]);
        }

        [Test]
        public void TreeCrown_IsShrunkClearOfABuildingWall()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), Square);
            f.Node(8.8, 15, "natural", "tree");           // 1.2 m from the wall at x = 10
            f.Node(50, 50, "natural", "tree");            // far away
            ObstacleResult r = f.Run();
            List<ObstaclePiece> crowns = Of(r, "tree-crown");
            Assert.AreEqual(2, crowns.Count);
            ObstaclePiece near = crowns.First(c => c.Bounds.CenterX < 20);
            ObstaclePiece far = crowns.First(c => c.Bounds.CenterX > 20);
            Assert.AreEqual(1.15, near.Bounds.Width * 0.5, 1e-6, "radius = distance minus 0.05 m");
            Assert.AreEqual(2.0, far.Bounds.Width * 0.5, 1e-6);
            Assert.AreEqual(1, r.Skipped["overlap:tree-crown-shrunk"]);
            Assert.AreEqual(2, Of(r, "tree-trunk").Count);
        }

        [Test]
        public void TreeCrown_ThatWouldBeTooSmall_IsRemovedButTheTrunkStays()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), Square);
            f.Node(9.5, 15, "natural", "tree");           // 0.5 m from the wall
            ObstacleResult r = f.Run();
            Assert.AreEqual(1, Of(r, "tree-trunk").Count);
            Assert.AreEqual(0, Of(r, "tree-crown").Count);
            Assert.AreEqual(1, r.Skipped["overlap:tree-crown-removed"]);
        }

        [Test]
        public void CrossingBarriers_HigherOneStaysWhole_LowerIsCut()
        {
            var alone = new Fixture();
            alone.Line(T("barrier", "wall"), 0, 50, 100, 50);
            double wallArea = Area(Of(alone.Run(), "wall")[0]);

            var f = new Fixture();
            f.Line(T("barrier", "hedge"), 50, 0, 50, 100);        // 1.2 m, created first
            f.Line(T("barrier", "wall"), 0, 50, 100, 50);         // 1.5 m: wins
            f.Line(T("highway", "steps"), 20, 40, 20, 60);        // 0.3 m: loses to the wall
            ObstacleResult r = f.Run();
            Assert.AreEqual(wallArea, Area(Of(r, "wall").Single()), 1e-9);
            ObstaclePiece hedge = Of(r, "hedge").Single();
            Assert.AreEqual(0.8 * 100 - 0.8 * 0.3, Area(hedge), 0.02, "the hedge loses the 0.8 x 0.3 m where the wall crosses it");
            ObstaclePiece steps = Of(r, "steps").Single();
            Assert.Less(steps.Mesh.Vertices.Count, 100);
            Assert.AreEqual(1, r.Skipped["overlap:hedge-cut-by-barrier"]);
            Assert.AreEqual(1, r.Skipped["overlap:steps-cut-by-barrier"]);
        }

        [Test]
        public void CrossingBarriersOfEqualHeight_KeepTheLowerOsmKey()
        {
            var f = new Fixture();
            long a = f.Line(T("barrier", "hedge"), 0, 50, 100, 50);
            long b = f.Line(T("barrier", "hedge"), 50, 0, 50, 100);
            ObstacleResult r = f.Run();
            string winner = string.CompareOrdinal("way/" + a, "way/" + b) < 0 ? "way/" + a : "way/" + b;
            ObstaclePiece kept = Of(r, "hedge").Single(p => p.OsmKey == winner);
            ObstaclePiece cut = Of(r, "hedge").Single(p => p.OsmKey != winner);
            Assert.AreEqual(0.8 * 100, Area(kept), 1e-6);
            Assert.Less(Area(cut), 0.8 * 100 - 0.5);
        }

        [Test]
        public void BuildingInsideBuilding_IsLeftAsIsAndCounted()
        {
            var f = new Fixture();
            f.Polygon(T("building", "yes"), 10, 10, 40, 10, 40, 40, 10, 40);
            f.Polygon(T("building", "yes"), 20, 20, 30, 20, 30, 30, 20, 30);
            ObstacleResult r = f.Run();
            Assert.AreEqual(2, Of(r, "building").Count);
            Assert.AreEqual(1, r.Skipped["overlap:building-in-building"]);
        }
    }
}
