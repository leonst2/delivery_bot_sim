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
            get { return OsmDirOf("augsburg"); }
        }

        private static string OsmDirOf(string map)
        {
            return Path.Combine(Application.dataPath, "City", "Osm", map);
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
            return RunPipeline(OsmDir);
        }

        private static List<string> RunPipeline(string osmDir)
        {
            AreaDefinition area = AreaDefinition.Parse(File.ReadAllText(Path.Combine(osmDir, "area.json")));
            GeoProjection projection = area.CreateProjection();
            MapPoint sw = projection.ToMap(area.South, area.West);
            MapPoint ne = projection.ToMap(area.North, area.East);
            var grid = new ChunkGrid(new MapRect(sw.X, sw.Y, ne.X, ne.Y));

            OsmData data = OsmData.Parse(File.ReadAllText(Path.Combine(osmDir, "snapshot.osm.json")));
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
            string overridesPath = Path.Combine(osmDir, "overrides.json");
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

        // ------------------------------------------------------------------ masked import (osm-polygon-area T18)

        // Rectangle areas must not change with the polygon mask work. These are SHA-256 hashes of the full dump (RunPipeline: classification,
        // surfaces, rails, obstacles, tram routes, with every vertex and index) of the committed snapshots. They were computed from the
        // generator sources of the session base (commit 2846f6ec, before osm-polygon-area) and equal the output at T18, so a rectangle
        // area stays byte-identical. If a later change alters the output on purpose, recompute them from the new generators.
        // Every decimal number is hashed rounded to 1 cm: Unity's Mono and the .NET runtime that computed the base values print and
        // round the same doubles with different digits and differ in the last digits of a few intersections (augsburg_large even beyond 1 cm in some place, so
        // that map is pinned by its piece, line and route counts only; the .NET dumps of base and head are byte-identical for all three maps).
        // augsburg_large takes about a minute in the Editor.
        private static readonly System.Text.RegularExpressions.Regex Decimal = new System.Text.RegularExpressions.Regex(@"-?\d+\.\d+(?:[eE][+-]?\d+)?");

        private static string NormalizeNumbers(string line)
        {
            return Decimal.Replace(line, m => ((long)System.Math.Round(double.Parse(m.Value, CultureInfo.InvariantCulture) * 1e2)).ToString(CultureInfo.InvariantCulture));
        }

        [TestCase("augsburg", 10975, 688, 90, 1111, 6, "4F3F63658BADF2130BDF12B10ADBE9AD001D6A68B336449D3DBDB981F7300BFA")]
        [TestCase("augsburg_koe", 10981, 689, 90, 1111, 6, "F0216E7C4AD4D0755AAC8DCF5879D005EA3DB5F95E2B99060D663507AA06B805")]
        [TestCase("augsburg_large", 81738, 4443, 536, 8934, 100, "")]
        public void RectangleMaps_KeepTheDumpOfTheSessionBase(string map, int lineCount, int surfaces, int rails, int obstacles, int routes, string sha)
        {
            Assert.IsFalse(AreaDefinition.Parse(File.ReadAllText(Path.Combine(OsmDirOf(map), "area.json"))).HasPolygon, map + " is a rectangle area");
            List<string> lines = RunPipeline(OsmDirOf(map));
            Assert.AreEqual(lineCount, lines.Count, map + " dump lines");
            Assert.AreEqual(surfaces, lines.Count(l => l.StartsWith("surface ") && !l.StartsWith("surface dropped=")), map + " surface pieces");
            Assert.AreEqual(rails, lines.Count(l => l.StartsWith("rail ")), map + " rail pieces");
            Assert.AreEqual(obstacles, lines.Count(l => l.StartsWith("obstacle ") && !l.StartsWith("obstacle dropped=")), map + " obstacle pieces");
            Assert.AreEqual("tram-routes=" + routes, lines.Single(l => l.StartsWith("tram-routes=")), map + " tram routes");
            if (sha.Length == 0) { return; }
            using (var h = System.Security.Cryptography.SHA256.Create())
            {
                string hash = System.BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines.Select(NormalizeNumbers))))).Replace("-", "");
                Assert.AreEqual(sha, hash, map + " dump hash");
            }
        }

        // L shape on the 2 x 2 chunk grid (0,0)-(100,100): bottom row and the west chunk of the top row. The north-east chunk is excluded.
        private static readonly double[][] LMask =
        {
            new[] { 0.0, 0.0 }, new[] { 100.0, 0.0 }, new[] { 100.0, 50.0 },
            new[] { 50.0, 50.0 }, new[] { 50.0, 100.0 }, new[] { 0.0, 100.0 },
        };

        private const string LStreetKey = "way/1000";

        private sealed class MaskedScene
        {
            public ChunkGrid Grid;
            public SurfaceResult Surfaces;
            public ObstacleResult Obstacles;
            public TramNetworkResult Tram;
            public List<string> Dump;
        }

        /// <summary>Builds OSM JSON from map-metre coordinates; way ids are chosen by the caller so the L street has a known key.</summary>
        private sealed class Osm
        {
            public readonly GeoProjection Projection = new GeoProjection(48.0, 10.0);
            private readonly List<string> parts = new List<string>();
            private long nextNode = 1;
            private long nextWay = 1001;

            public void Way(long id, string tags, params double[] xy)
            {
                Way(id, tags, false, xy);
            }

            private void Way(long id, string tags, bool close, double[] xy)
            {
                var ids = new List<long>();
                for (int i = 0; i + 1 < xy.Length; i += 2)
                {
                    Projection.ToLatLon(new MapPoint(xy[i], xy[i + 1]), out double lat, out double lon);
                    parts.Add("{\"type\":\"node\",\"id\":" + nextNode + ",\"lat\":" + D(lat) + ",\"lon\":" + D(lon) + "}");
                    ids.Add(nextNode++);
                }
                if (close) { ids.Add(ids[0]); }
                parts.Add("{\"type\":\"way\",\"id\":" + id + ",\"nodes\":[" + string.Join(",", ids) + "],\"tags\":{" + tags + "}}");
            }

            public void Line(string tags, params double[] xy) { Way(nextWay++, tags, xy); }

            public void Ring(string tags, params double[] xy)
            {
                Way(nextWay++, tags, true, xy);
            }

            public void Tree(double x, double y)
            {
                Projection.ToLatLon(new MapPoint(x, y), out double lat, out double lon);
                parts.Add("{\"type\":\"node\",\"id\":" + nextNode++ + ",\"lat\":" + D(lat) + ",\"lon\":" + D(lon) + ",\"tags\":{\"natural\":\"tree\"}}");
            }

            public OsmData Data() { return OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}"); }

            /// <summary>The area grid of the bbox (0,0)-(100,100), inset by 1e-5 m (the lat/lon round trip is not exact), with the polygon in map metres.</summary>
            public ChunkGrid Grid(double[][] polygon)
            {
                Projection.ToLatLon(new MapPoint(1e-5, 1e-5), out double south, out double west);
                Projection.ToLatLon(new MapPoint(100 - 1e-5, 100 - 1e-5), out double north, out double east);
                var sb = new System.Text.StringBuilder();
                sb.Append("{\"city\":\"t\",\"bbox\":{\"south\":").Append(D(south)).Append(",\"west\":").Append(D(west))
                    .Append(",\"north\":").Append(D(north)).Append(",\"east\":").Append(D(east)).Append("},\"origin\":{\"lat\":")
                    .Append(D(Projection.OriginLat)).Append(",\"lon\":").Append(D(Projection.OriginLon)).Append("}");
                if (polygon != null)
                {
                    sb.Append(",\"polygon\":[");
                    for (int i = 0; i < polygon.Length; i++)
                    {
                        Projection.ToLatLon(new MapPoint(polygon[i][0], polygon[i][1]), out double lat, out double lon);
                        sb.Append(i > 0 ? "," : "").Append("{\"lat\":").Append(D(lat)).Append(",\"lon\":").Append(D(lon)).Append("}");
                    }
                    sb.Append("]");
                }
                sb.Append("}");
                return ChunkGrid.FromArea(AreaDefinition.Parse(sb.ToString()), Projection);
            }
        }

        private static MaskedScene BuildMaskedScene()
        {
            var osm = new Osm();
            // A street that bends around the excluded north-east corner and touches neither it nor the border: it is not clipped.
            osm.Way(1000, "\"highway\":\"residential\",\"sidewalk\":\"both\"", 95, 25, 25, 25, 25, 95);
            osm.Line("\"highway\":\"residential\",\"sidewalk\":\"both\"", -10, 75, 110, 75);   // leaves the mask at x = 50, clipped
            osm.Line("\"highway\":\"residential\"", -10, 10, 110, 10);                          // clipped at both ends by the section
            osm.Ring("\"landuse\":\"grass\"", 30, 30, 70, 30, 70, 70, 30, 70);                  // straddles the staircase corner
            osm.Ring("\"building\":\"yes\",\"height\":\"8\"", 40, 60, 60, 60, 60, 80, 40, 80);  // crosses the x = 50 border
            osm.Line("\"barrier\":\"wall\"", 5, 40, 95, 40);
            osm.Line("\"railway\":\"tram\"", 80, -10, 80, 30, 20, 30, 20, 110);                 // a tram bending around the corner
            osm.Line("\"railway\":\"tram\"", 10, -10, 10, 110);
            osm.Tree(20, 90);
            osm.Tree(75, 75);                                                                    // in the excluded chunk

            ChunkGrid grid = osm.Grid(LMask);
            OsmData data = osm.Data();
            CityClassification classification = CityClassifier.ClassifyAll(data);
            SurfaceResult surfaces = SurfaceGenerator.Generate(data, classification, osm.Projection, grid);
            ObstacleResult obstacles = ObstacleGenerator.Generate(data, classification, osm.Projection, grid, surfaces);
            TramNetworkResult tram = TramNetwork.Build(data, classification, osm.Projection, grid.Section, TramOverrides.Parse(null, null), grid.Mask);

            var lines = new List<string>();
            lines.Add("grid included=" + grid.IncludedCount + " " + string.Join(" ", grid.IncludedChunks.Select(c => c.Name)));
            foreach (SurfacePiece p in surfaces.Pieces)
            {
                lines.Add("surface " + p.Kind + " " + p.Class + " " + p.OsmKey + " r" + p.Row + "c" + p.Col + " col=" + p.HasCollider
                    + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
                Walls(lines, p.SideWalls);
            }
            foreach (SurfacePiece p in surfaces.Rails)
            {
                lines.Add("rail " + p.Kind + " " + p.OsmKey + " r" + p.Row + "c" + p.Col);
                Mesh(lines, p.Mesh);
                Walls(lines, p.SideWalls);
            }
            lines.AddRange(surfaces.Problems.Select(s => "surface-problem " + s));
            lines.Add("surface dropped=" + surfaces.DroppedPolygons + " fallback=" + surfaces.FallbackPieces);
            foreach (ObstaclePiece p in obstacles.Pieces)
            {
                lines.Add("obstacle " + p.Kind + " " + p.OsmKey + " r" + p.Row + "c" + p.Col + " col=" + p.HasCollider + " z=" + D(p.BaseHeight) + ":" + D(p.TopHeight));
                Mesh(lines, p.Mesh);
                Walls(lines, p.SideWalls);
            }
            lines.AddRange(obstacles.Problems.Select(s => "obstacle-problem " + s));
            lines.AddRange(obstacles.Skipped.Select(s => "skipped " + s.Key + "=" + s.Value));
            lines.Add("tram-routes=" + tram.Routes.Count);
            lines.AddRange(tram.Problems.Select(s => "tram-problem " + s));
            lines.AddRange(TramRoute.ToJson(tram.Routes).Split('\n').Select(l => "tram-json " + l));
            return new MaskedScene { Grid = grid, Surfaces = surfaces, Obstacles = obstacles, Tram = tram, Dump = lines };
        }

        private static MaskedScene maskedA;
        private static MaskedScene maskedB;

        private static void RunMasked()
        {
            if (maskedA != null) { return; }
            maskedA = BuildMaskedScene();
            maskedB = BuildMaskedScene();
        }

        [Test]
        public void Masked_TwoRunsGiveIdenticalSurfacesObstaclesAndTrams()
        {
            RunMasked();
            Assert.AreEqual(3, maskedA.Grid.IncludedCount, "the L mask keeps three of four chunks");
            Assert.Greater(maskedA.Dump.Count(l => l.StartsWith("surface ")), 10);
            Assert.Greater(maskedA.Dump.Count(l => l.StartsWith("obstacle ")), 8);
            Assert.Greater(maskedA.Dump.Count(l => l.StartsWith("rail ")), 0);
            Assert.Greater(maskedA.Tram.Routes.Count, 0, "the tram network is part of the dump");
            Assert.Greater(maskedA.Dump.Count(l => l.StartsWith("obstacle mask-barrier ")), 0);
            Assert.AreEqual(maskedA.Dump.Count, maskedB.Dump.Count, "number of output lines");
            for (int i = 0; i < maskedA.Dump.Count; i++)
            {
                if (maskedA.Dump[i] != maskedB.Dump[i])
                {
                    Assert.Fail("line " + i + " differs:\n" + maskedA.Dump[i] + "\n" + maskedB.Dump[i]);
                }
            }
        }

        [Test]
        public void Masked_EveryMaskBarrierPieceHasAnIncludedChunk()
        {
            RunMasked();
            List<ObstaclePiece> barrier = maskedA.Obstacles.Pieces.Where(p => p.Kind == "mask-barrier").ToList();
            Assert.Greater(barrier.Count, 0);
            foreach (ObstaclePiece p in barrier)
            {
                Assert.IsTrue(maskedA.Grid.IsIncluded(p.Row, p.Col), "mask-barrier r" + p.Row + "c" + p.Col);
            }
        }

        [Test]
        public void Masked_EveryClippedPieceHasAnIncludedChunk_ExceptTheUnclippedLongStreet()
        {
            RunMasked();
            ChunkGrid grid = maskedA.Grid;
            int checkedPieces = 0;
            foreach (SurfacePiece p in maskedA.Surfaces.Pieces.Concat(maskedA.Surfaces.Rails).Where(q => q.OsmKey != LStreetKey))
            {
                Assert.IsTrue(grid.IsIncluded(p.Row, p.Col), "surface " + p.Kind + " " + p.OsmKey + " r" + p.Row + "c" + p.Col);
                checkedPieces++;
            }
            foreach (ObstaclePiece p in maskedA.Obstacles.Pieces)
            {
                Assert.IsTrue(grid.IsIncluded(p.Row, p.Col), "obstacle " + p.Kind + " " + p.OsmKey + " r" + p.Row + "c" + p.Col);
                checkedPieces++;
            }
            Assert.Greater(checkedPieces, 20);
            Assert.IsTrue(maskedA.Surfaces.Pieces.Any(p => p.Kind == "area"), "the clipped meadow");
            Assert.IsTrue(maskedA.Obstacles.Pieces.Any(p => p.Kind == "building"), "the clipped building");
        }

        [Test]
        public void Masked_TheUncutLongStreetAroundTheConcaveCorner_SitsInAnExcludedChunk_SoTheImporterMustRehomeIt()
        {
            RunMasked();
            // The street (95,25) -> (25,25) -> (25,95) hugs both arms of the L and lies wholly inside the mask, so nothing clips it. Its
            // bounds centre (60,60) is in the excluded north-east chunk, and the generator files the piece there. OsmCityImporter moves such
            // pieces to an included chunk (re-homing, fab9983d); without that the chunk of the piece would be missing from the city.
            List<SurfacePiece> street = maskedA.Surfaces.Pieces.Where(p => p.Kind == "street" && p.OsmKey == LStreetKey).ToList();
            Assert.AreEqual(1, street.Count, "one unclipped street piece");
            MapRect b = street[0].Bounds;
            Assert.AreEqual(60.0, b.CenterX, 2.0);
            Assert.AreEqual(60.0, b.CenterY, 2.0);
            Assert.IsFalse(maskedA.Grid.IsIncluded(street[0].Row, street[0].Col), "the generator leaves it in the excluded chunk");
            foreach (MapPoint v in street[0].Mesh.Vertices)
            {
                Assert.IsTrue(maskedA.Grid.Mask.IsIncludedAt(v.X, v.Y), "street vertex " + v.X + "," + v.Y + " lies inside the mask");
            }
        }

        [Test]
        public void Masked_ClippedMeadowKeepsTheAreaOfTheInputInsideTheMask()
        {
            var osm = new Osm();
            osm.Ring("\"landuse\":\"grass\"", 30, 30, 70, 30, 70, 70, 30, 70);
            osm.Ring("\"landuse\":\"grass\"", 5, 55, 45, 55, 45, 95, 5, 95);       // wholly inside the north-west arm
            ChunkGrid grid = osm.Grid(LMask);
            OsmData data = osm.Data();
            CityClassification classification = CityClassifier.ClassifyAll(data);
            SurfaceResult r = SurfaceGenerator.Generate(data, classification, osm.Projection, grid);
            var meadow = r.Pieces.Where(p => p.Kind == "area").ToList();
            double area = 0;
            foreach (SurfacePiece p in meadow)
            {
                for (int t = 0; t < p.Mesh.TriangleCount; t++)
                {
                    MapPoint a = p.Mesh.Vertices[p.Mesh.Indices[3 * t]], b = p.Mesh.Vertices[p.Mesh.Indices[3 * t + 1]], c = p.Mesh.Vertices[p.Mesh.Indices[3 * t + 2]];
                    area += 0.5 * ((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y));
                }
            }
            // first meadow: 40 x 20 in the south row plus 20 x 20 in the west chunk of the north row; second: 40 x 40
            Assert.AreEqual(40.0 * 20.0 + 20.0 * 20.0 + 40.0 * 40.0, area, 1e-2, "nothing is lost and nothing leaves the mask");
            Assert.AreEqual(1, r.Pieces.Select(p => p.Class).Where(c => c != CityClass.Ground).Distinct().Count(), "one surface class");
        }
    }
}
