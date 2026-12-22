using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CityImport.Tests
{
    /// <summary>
    /// The pure import pipeline (parse, classify, surfaces, obstacles) run twice on the committed Augsburg snapshot gives
    /// identical output, down to every vertex and index.
    /// </summary>
    public class ImportDeterminismTests
    {
        private static string OsmDir
        {
            get { return Path.Combine(Application.dataPath, "City", "Osm", "augsburg"); }
        }

        private static string D(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }

        private static void Mesh(List<string> lines, TriangleMesh m)
        {
            lines.Add("  mesh ok=" + m.Success + " v=" + m.Vertices.Count + " i=" + m.Indices.Count);
            lines.Add("  V " + string.Join(" ", m.Vertices.Select(v => D(v.X) + "," + D(v.Y))));
            lines.Add("  I " + string.Join(" ", m.Indices));
        }

        private static void Walls(List<string> lines, List<SideWall> walls)
        {
            lines.Add("  W " + string.Join(" ", walls.Select(w =>
                D(w.A.X) + "," + D(w.A.Y) + ">" + D(w.B.X) + "," + D(w.B.Y) + "@" + D(w.BottomZ) + ":" + D(w.TopZ))));
        }

        /// <summary>Runs the whole pipeline and returns one line per fact, in output order.</summary>
        private static List<string> RunPipeline()
        {
            AreaDefinition area = AreaDefinition.Parse(File.ReadAllText(Path.Combine(OsmDir, "area.json")));
            GeoProjection projection = area.CreateProjection();
            MapPoint sw = projection.ToMap(area.South, area.West);
            MapPoint ne = projection.ToMap(area.North, area.East);
            var grid = new ChunkGrid(new MapRect(sw.X, sw.Y, ne.X, ne.Y));

            OsmData data = OsmData.Parse(File.ReadAllText(Path.Combine(OsmDir, "snapshot.osm.json")));
            CityClassification classification = CityClassifier.ClassifyAll(data);
            SurfaceResult surfaces = SurfaceGenerator.Generate(data, classification, projection, grid);
            ObstacleResult obstacles = ObstacleGenerator.Generate(data, classification, projection, grid, surfaces);

            var lines = new List<string>();
            foreach (KeyValuePair<CityClass, int> c in classification.Counts.OrderBy(k => (int)k.Key))
            {
                lines.Add("count " + c.Key + "=" + c.Value);
            }
            lines.Add("crosswalks marked=" + classification.MarkedCrosswalks + " unmarked=" + classification.UnmarkedCrosswalks);
            lines.AddRange(classification.Unclassified.Select(u => "unclassified " + u));
            foreach (ClassifiedElement e in classification.Elements)
            {
                lines.Add("class " + e.Element.Key + " " + e.Result.Class);
            }

            foreach (SurfacePiece p in surfaces.Pieces)
            {
                lines.Add("surface " + p.Kind + " " + p.Class + " " + p.OsmKey + " r" + p.Row + "c" + p.Col + " " + p.Surface
                    + " m=" + p.Marked + " b=" + p.IsBridge + " col=" + p.HasCollider + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
                Walls(lines, p.SideWalls);
            }
            foreach (RailingLine r in surfaces.Railings)
            {
                lines.Add("railing " + r.OsmKey + " z=" + D(r.DeckHeight) + " " + string.Join(" ", r.Points.Select(v => D(v.X) + "," + D(v.Y))));
            }
            foreach (SurfacePiece p in surfaces.Rails)
            {
                lines.Add("rail " + p.Kind + " " + p.Class + " " + p.OsmKey + " r" + p.Row + "c" + p.Col
                    + " col=" + p.HasCollider + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
                Walls(lines, p.SideWalls);
            }
            lines.AddRange(surfaces.Problems.Select(s => "surface-problem " + s));
            lines.Add("surface dropped=" + surfaces.DroppedPolygons + " fallback=" + surfaces.FallbackPieces);

            foreach (ObstaclePiece p in obstacles.Pieces)
            {
                lines.Add("obstacle " + p.Kind + " " + p.Class + " " + p.OsmKey + " r" + p.Row + "c" + p.Col + " h=" + p.HeightSource
                    + " col=" + p.HasCollider + " u=" + p.HasUnderside + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
                Walls(lines, p.SideWalls);
            }
            lines.AddRange(obstacles.Problems.Select(s => "obstacle-problem " + s));
            string overridesPath = Path.Combine(OsmDir, "overrides.json");
            TramOverrides tramOverrides = TramOverrides.Parse(File.Exists(overridesPath) ? File.ReadAllText(overridesPath) : null, null);
            TramNetworkResult tram = TramNetwork.Build(data, classification, projection, grid.Section, tramOverrides);
            lines.Add("tram-routes=" + tram.Routes.Count);
            lines.AddRange(tram.Problems.Select(s => "tram-problem " + s));
            lines.AddRange(TramRoute.ToJson(tram.Routes).Split('\n').Select(l => "tram-json " + l));
            lines.AddRange(obstacles.Skipped.Select(s => "skipped " + s.Key + "=" + s.Value));
            lines.Add("obstacle dropped=" + obstacles.DroppedPolygons);
            return lines;
        }

        private static List<string> first;
        private static List<string> second;

        [OneTimeSetUp]
        public void RunTwice()
        {
            first = RunPipeline();
            second = RunPipeline();
        }

        [Test]
        public void SnapshotAndAreaExist()
        {
            Assert.IsTrue(File.Exists(Path.Combine(OsmDir, "snapshot.osm.json")));
            Assert.IsTrue(File.Exists(Path.Combine(OsmDir, "area.json")));
        }

        [Test]
        public void Pipeline_IsNotEmpty()
        {
            Assert.Greater(first.Count(l => l.StartsWith("surface ")), 100);
            Assert.Greater(first.Count(l => l.StartsWith("obstacle ")), 100);
            Assert.Greater(first.Count(l => l.StartsWith("class ")), 1000);
        }

        [Test]
        public void TwoRuns_GiveIdenticalVerticesIndicesOrderKeysAndProblems()
        {
            Assert.AreEqual(first.Count, second.Count, "number of output lines");
            for (int i = 0; i < first.Count; i++)
            {
                if (first[i] != second[i])
                {
                    Assert.Fail("line " + i + " differs:\n" + first[i] + "\n" + second[i]);
                }
            }
        }

        [Test]
        public void TramNetworkAndRails_AreInTheDumpAndPrintTheRouteCount()
        {
            Assert.Greater(first.Count(l => l.StartsWith("rail ")), 0, "rails of the snapshot");
            string routes = first.Single(l => l.StartsWith("tram-routes="));
            Assert.AreEqual(routes, second.Single(l => l.StartsWith("tram-routes=")));
            TestContext.WriteLine(routes);
            TestContext.WriteLine("tram problems: " + first.Count(l => l.StartsWith("tram-problem ")));
        }

        [Test]
        public void TwoRuns_GiveTheSameClassificationCounts()
        {
            List<string> a = first.Where(l => l.StartsWith("count ") || l.StartsWith("crosswalks ")).ToList();
            List<string> b = second.Where(l => l.StartsWith("count ") || l.StartsWith("crosswalks ")).ToList();
            Assert.Greater(a.Count, 5);
            CollectionAssert.AreEqual(a, b);
        }

        // ------------------------------------------------------------------ cutting pieces in the dump

        private static string CuttingDump()
        {
            var projection = new GeoProjection(48.0, 10.0);
            var parts = new List<string>();
            long next = 1;
            System.Func<double, double, long> node = (x, y) =>
            {
                projection.ToLatLon(new MapPoint(x, y), out double lat, out double lon);
                parts.Add("{\"type\":\"node\",\"id\":" + next + ",\"lat\":" + D(lat) + ",\"lon\":" + D(lon) + "}");
                return next++;
            };
            System.Action<string, double[], bool> way = (tags, xy, close) =>
            {
                var ids = new List<long>();
                for (int i = 0; i + 1 < xy.Length; i += 2) { ids.Add(node(xy[i], xy[i + 1])); }
                if (close) { ids.Add(ids[0]); }
                parts.Add("{\"type\":\"way\",\"id\":" + next++ + ",\"nodes\":[" + string.Join(",", ids) + "],\"tags\":{" + tags + "}}");
            };
            way("\"man_made\":\"bridge\"", new double[] { 35, 40, 65, 40, 65, 60, 35, 60 }, true);
            way("\"highway\":\"residential\",\"bridge\":\"yes\"", new double[] { -10, 50, 110, 50 }, false);
            way("\"railway\":\"tram\"", new double[] { 50, -10, 50, 110 }, false);
            way("\"highway\":\"footway\"", new double[] { 42, -10, 42, 110 }, false);

            OsmData data = OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
            CityClassification classification = CityClassifier.ClassifyAll(data);
            var grid = new ChunkGrid(new MapRect(0, 0, 100, 100));
            SurfaceResult surfaces = SurfaceGenerator.Generate(data, classification, projection, grid);
            ObstacleResult obstacles = ObstacleGenerator.Generate(data, classification, projection, grid, surfaces);
            var lines = new List<string>();
            foreach (SurfacePiece p in surfaces.Pieces.Where(p => p.Kind == "cutting-floor"))
            {
                lines.Add("surface " + p.Kind + " " + p.OsmKey + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
            }
            foreach (RailingLine r in surfaces.Railings)
            {
                lines.Add("railing " + r.OsmKey + " z=" + D(r.DeckHeight) + " " + string.Join(" ", r.Points.Select(v => D(v.X) + "," + D(v.Y))));
            }
            foreach (ObstaclePiece p in obstacles.Pieces.Where(p => p.Kind == "cutting-wall" || p.Kind == "bridge-railing"))
            {
                lines.Add("obstacle " + p.Kind + " " + p.OsmKey + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
            }
            return string.Join("\n", lines);
        }

        [Test]
        public void CuttingPieces_AreInTheDumpAndTwoRunsAreIdentical()
        {
            string a = CuttingDump();
            string b = CuttingDump();
            Assert.IsTrue(a.Contains("obstacle cutting-wall "), "cutting walls in the dump");
            Assert.IsTrue(a.Contains("surface cutting-floor "), "cutting floor in the dump");
            Assert.IsTrue(a.Contains("obstacle bridge-railing "), "railings in the dump");
            Assert.AreEqual(a, b);
        }

        // ------------------------------------------------------------------ raised bridge pieces in the dump

        private static string RaisedDump()
        {
            var projection = new GeoProjection(48.0, 10.0);
            var parts = new List<string>();
            long next = 1;
            System.Func<double, double, long> node = (x, y) =>
            {
                projection.ToLatLon(new MapPoint(x, y), out double lat, out double lon);
                parts.Add("{\"type\":\"node\",\"id\":" + next + ",\"lat\":" + D(lat) + ",\"lon\":" + D(lon) + "}");
                return next++;
            };
            System.Func<string, long[], long> way = (tags, ids) =>
            {
                long id = next++;
                parts.Add("{\"type\":\"way\",\"id\":" + id + ",\"nodes\":[" + string.Join(",", ids) + "],\"tags\":{" + tags + "}}");
                return id;
            };
            long a0 = node(-10, 50), a1 = node(40, 50), d1 = node(60, 50), b1 = node(110, 50);
            way("\"highway\":\"residential\"", new[] { a0, a1 });
            long deck = way("\"highway\":\"residential\",\"bridge\":\"yes\"", new[] { a1, d1 });
            way("\"highway\":\"residential\"", new[] { d1, b1 });
            long c0 = node(50, -10), c1 = node(50, 110);
            way("\"railway\":\"tram\"", new[] { c0, c1 });

            var overrides = new BridgeOverrides();
            overrides.Set(deck, new BridgeOverride(BridgeMode.Raised, 1.5));
            OsmData data = OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
            CityClassification classification = CityClassifier.ClassifyAll(data);
            var grid = new ChunkGrid(new MapRect(0, 0, 100, 100));
            SurfaceResult surfaces = SurfaceGenerator.Generate(data, classification, projection, grid, overrides);
            ObstacleResult obstacles = ObstacleGenerator.Generate(data, classification, projection, grid, surfaces);
            var lines = new List<string>();
            lines.AddRange(surfaces.Problems.Select(x => "problem " + x));
            foreach (SurfacePiece p in surfaces.Pieces.Where(p => p.Kind == "street" || p.Kind == "tram"))
            {
                lines.Add("surface " + p.Kind + " " + p.OsmKey + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight) + " bridge=" + p.IsBridge);
                if (p.Slope != null)
                {
                    lines.Add("  slope " + string.Join(" ", p.Slope.Points.Select((v, i) => D(v.X) + "," + D(v.Y) + "@" + D(p.Slope.Heights[i]))));
                }
                Mesh(lines, p.Mesh);
                Walls(lines, p.SideWalls);
            }
            foreach (RailingLine r in surfaces.Railings)
            {
                lines.Add("railing " + r.OsmKey + " z=" + D(r.DeckHeight) + " " + string.Join(" ", r.Points.Select(v => D(v.X) + "," + D(v.Y))));
            }
            foreach (ObstaclePiece p in obstacles.Pieces.Where(p => p.Kind == "bridge-railing"))
            {
                lines.Add("obstacle " + p.Kind + " " + p.OsmKey + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
            }
            return string.Join("\n", lines);
        }

        [Test]
        public void RaisedBridge_RampsAndDeckAreInTheDumpAndTwoRunsAreIdentical()
        {
            string a = RaisedDump();
            string b = RaisedDump();
            Assert.IsTrue(a.Contains("  slope "), "ramp profiles in the dump");
            Assert.IsTrue(a.Contains("bridge=True"), "deck piece in the dump");
            Assert.IsTrue(a.Contains("railing way/"), "deck railings in the dump");
            Assert.IsFalse(a.Contains("bridge stays flat"), "the raised bridge is built");
            Assert.AreEqual(a, b);
        }

        [Test]
        public void AugsburgDump_ListsCuttingPiecesConsistentlyBetweenRuns()
        {
            Assert.AreEqual(first.Count(l => l.StartsWith("obstacle cutting-wall ")), second.Count(l => l.StartsWith("obstacle cutting-wall ")));
            Assert.AreEqual(first.Count(l => l.StartsWith("surface cutting-floor ")), second.Count(l => l.StartsWith("surface cutting-floor ")));
            TestContext.WriteLine("augsburg cutting-floor=" + first.Count(l => l.StartsWith("surface cutting-floor "))
                + " cutting-wall=" + first.Count(l => l.StartsWith("obstacle cutting-wall ")));
        }

        // ------------------------------------------------------------------ overlap census (T17)

        private static SurfaceResult censusSurfaces;
        private static ObstacleResult censusObstacles;

        private static void RunCensusPipeline()
        {
            if (censusSurfaces != null) { return; }
            AreaDefinition area = AreaDefinition.Parse(File.ReadAllText(Path.Combine(OsmDir, "area.json")));
            GeoProjection projection = area.CreateProjection();
            MapPoint sw = projection.ToMap(area.South, area.West);
            MapPoint ne = projection.ToMap(area.North, area.East);
            var grid = new ChunkGrid(new MapRect(sw.X, sw.Y, ne.X, ne.Y));
            OsmData data = OsmData.Parse(File.ReadAllText(Path.Combine(OsmDir, "snapshot.osm.json")));
            CityClassification classification = CityClassifier.ClassifyAll(data);
            censusSurfaces = SurfaceGenerator.Generate(data, classification, projection, grid);
            censusObstacles = ObstacleGenerator.Generate(data, classification, projection, grid, censusSurfaces);
        }

        [Test]
        public void Census_NoSurfaceLiesUnderABuilding()
        {
            RunCensusPipeline();
            var buildings = new CutSet();
            foreach (ObstaclePiece p in censusObstacles.Pieces.Where(p => p.Kind == "building-fill")) { buildings.AddMesh(p.Mesh); }
            Assert.Greater(buildings.Count, 100);
            double total = 0;
            string worst = null;
            double worstArea = 0;
            foreach (SurfacePiece p in censusSurfaces.Pieces)
            {
                if (p.Kind == "chunk-ground" || p.Kind == "water") { continue; }
                double a = buildings.OverlapArea(p.Mesh);
                total += a;
                if (a > worstArea) { worstArea = a; worst = p.OsmKey; }
            }
            Assert.Less(total, 1.0, "surface area under buildings in m2; worst piece " + worst + " " + worstArea);
        }

        /// <summary>Penetration depth of two convex counter-clockwise triangles (separating axis, 0 if they do not overlap).</summary>
        private static double Depth(MapPoint[] a, MapPoint[] b)
        {
            double depth = double.MaxValue;
            for (int pass = 0; pass < 2; pass++)
            {
                MapPoint[] t = pass == 0 ? a : b;
                for (int e = 0; e < 3; e++)
                {
                    MapPoint p = t[e], q = t[(e + 1) % 3];
                    double nx = q.Y - p.Y, ny = p.X - q.X;
                    double len = System.Math.Sqrt(nx * nx + ny * ny);
                    if (len < 1e-12) { return 0; }
                    nx /= len;
                    ny /= len;
                    double aMin = double.MaxValue, aMax = double.MinValue, bMin = double.MaxValue, bMax = double.MinValue;
                    foreach (MapPoint v in a) { double d = v.X * nx + v.Y * ny; aMin = System.Math.Min(aMin, d); aMax = System.Math.Max(aMax, d); }
                    foreach (MapPoint v in b) { double d = v.X * nx + v.Y * ny; bMin = System.Math.Min(bMin, d); bMax = System.Math.Max(bMax, d); }
                    double overlap = System.Math.Min(aMax, bMax) - System.Math.Max(aMin, bMin);
                    if (overlap <= 0) { return 0; }
                    depth = System.Math.Min(depth, overlap);
                }
            }
            return depth;
        }

        private static List<MapPoint[]> Triangles(TriangleMesh m)
        {
            var result = new List<MapPoint[]>();
            for (int i = 0; i + 2 < m.Indices.Count; i += 3)
            {
                MapPoint[] t = { m.Vertices[m.Indices[i]], m.Vertices[m.Indices[i + 1]], m.Vertices[m.Indices[i + 2]] };
                double area = (t[1].X - t[0].X) * (t[2].Y - t[0].Y) - (t[1].Y - t[0].Y) * (t[2].X - t[0].X);
                if (area < 0) { t = new[] { t[0], t[2], t[1] }; }
                result.Add(t);
            }
            return result;
        }

        private static bool IsLine(string kind) { return kind == "wall" || kind == "fence" || kind == "hedge" || kind == "steps"; }

        private static bool IsPoint(string kind)
        {
            return kind == "tree-trunk" || kind == "bollard" || kind == "barrier-post" || kind == "bench" || kind == "waste-basket"
                || kind == "bicycle-parking" || kind == "vending-machine" || kind == "post-box" || kind == "street-lamp";
        }

        [Test]
        public void Census_NoCollidersOverlapMoreThanTenCentimetres_ExceptBuildingsInBuildings()
        {
            RunCensusPipeline();
            var items = censusObstacles.Pieces.Where(p => p.HasCollider && (p.Kind == "building" || IsLine(p.Kind) || IsPoint(p.Kind))).ToList();
            var tris = items.Select(p => Triangles(p.Mesh)).ToList();
            var failures = new List<string>();
            for (int i = 0; i < items.Count; i++)
            {
                for (int j = i + 1; j < items.Count; j++)
                {
                    ObstaclePiece a = items[i], b = items[j];
                    bool relevant = (IsLine(a.Kind) && (IsLine(b.Kind) || b.Kind == "building"))
                        || (IsLine(b.Kind) && a.Kind == "building")
                        || (IsPoint(a.Kind) && b.Kind == "building") || (IsPoint(b.Kind) && a.Kind == "building");
                    if (!relevant || !a.Bounds.Intersects(b.Bounds)) { continue; }
                    double depth = 0;
                    foreach (MapPoint[] ta in tris[i])
                    {
                        MapRect ra = PolygonClip.Bounds(ta);
                        foreach (MapPoint[] tb in tris[j])
                        {
                            if (ra.Intersects(PolygonClip.Bounds(tb))) { depth = System.Math.Max(depth, Depth(ta, tb)); }
                        }
                    }
                    if (depth > 0.1) { failures.Add(a.Kind + " " + a.OsmKey + " in " + b.Kind + " " + b.OsmKey + " depth " + D(depth)); }
                }
            }
            Assert.AreEqual(0, failures.Count, string.Join("\n", failures.Take(20)));
            int buildingPairs;
            censusObstacles.Skipped.TryGetValue("overlap:building-in-building", out buildingPairs);
            UnityEngine.Debug.Log("census: building-in-building pairs (left as is) = " + buildingPairs);
        }
    }
}
