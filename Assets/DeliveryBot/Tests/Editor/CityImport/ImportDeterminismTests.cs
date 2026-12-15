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
        public void TwoRuns_GiveTheSameClassificationCounts()
        {
            List<string> a = first.Where(l => l.StartsWith("count ") || l.StartsWith("crosswalks ")).ToList();
            List<string> b = second.Where(l => l.StartsWith("count ") || l.StartsWith("crosswalks ")).ToList();
            Assert.Greater(a.Count, 5);
            CollectionAssert.AreEqual(a, b);
        }
    }
}
