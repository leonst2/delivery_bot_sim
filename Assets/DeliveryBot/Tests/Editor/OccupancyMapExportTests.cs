using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeliveryBot.CityImport;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.MapExport.Tests
{
    /// <summary>
    /// Frame and content checks for the occupancy map export. Expected cells are worked out by hand from
    /// the FLU convention (map x = Unity +Z, map y = Unity −X), independently of the exporter code.
    ///
    /// Test world: a 10 × 10 m ground slab centred on the origin (top at Unity Y = 0), exported for the map
    /// area x, y ∈ [−5, 5] at 0.05 m → 200 × 200 cells, origin [−5, −5]. Map cell (col, row) covers
    /// x ∈ [−5 + 0.05·col, …), y ∈ [−5 + 0.05·row, …). PGM pixel (px, py) = (col, 199 − row).
    /// Everything sits far from the city so the open scene doesn't interfere: the world is shifted by
    /// Offset in Unity and the map area accordingly.
    /// </summary>
    public class OccupancyMapExportTests
    {
        // Unity offset (x = −500 → map y = +500, z = 1000 → map x = +1000). Whole metres, so cell edges stay exact.
        static readonly Vector3 Offset = new Vector3(-500f, 0f, 1000f);
        const double MapOffsetX = 1000.0, MapOffsetY = 500.0;
        const int N = 200;

        readonly List<GameObject> m_Objects = new List<GameObject>();
        RasterSettings m_Settings;
        MapRect m_Area;

        [SetUp]
        public void SetUp()
        {
            m_Settings = new RasterSettings();
            m_Area = new MapRect(MapOffsetX - 5, MapOffsetY - 5, MapOffsetX + 5, MapOffsetY + 5);
            Box("Ground", new Vector3(0f, -0.05f, 0f), new Vector3(10f, 0.1f, 10f));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in m_Objects) Object.DestroyImmediate(go);
            m_Objects.Clear();
        }

        GameObject Box(string name, Vector3 center, Vector3 size, int layer = 0)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "MapExportTest_" + name;
            go.layer = layer;
            go.transform.position = center + Offset;
            go.transform.localScale = size;
            m_Objects.Add(go);
            return go;
        }

        OccupancyGrid Rasterize()
        {
            var grid = OccupancyMapRasterizer.Rasterize(m_Settings, m_Area);
            Assert.AreEqual(N, grid.Width);
            Assert.AreEqual(N, grid.Height);
            return grid;
        }

        [Test]
        public void BuildingCorner_AppearsAtExpectedPixel()
        {
            // Building: Unity x ∈ [−3, 1], z ∈ [2, 4], 3 m high.
            // In the map: x = Unity z ∈ [2, 4], y = −Unity x ∈ [−1, 3].
            Box("Building", new Vector3(-1f, 1.5f, 3f), new Vector3(4f, 3f, 2f));
            var grid = Rasterize();

            // Corner at Unity (1, 0, 2) → map (2, −1) → the cell just inside is col (2+5)/0.05 = 140, row (−1+5)/0.05 = 80.
            Assert.AreEqual(OccupancyGrid.Occupied, grid[140, 80], "cell inside the corner");
            Assert.AreEqual(OccupancyGrid.Free, grid[139, 80], "left of the corner (x < 2)");
            Assert.AreEqual(OccupancyGrid.Free, grid[140, 79], "below the corner (y < −1)");
            Assert.AreEqual(OccupancyGrid.Free, grid[139, 79], "diagonal");

            // Opposite corner at Unity (−3, 0, 4) → map (4, 3) → last occupied cell col 179, row 159.
            Assert.AreEqual(OccupancyGrid.Occupied, grid[179, 159]);
            Assert.AreEqual(OccupancyGrid.Free, grid[180, 159]);
            Assert.AreEqual(OccupancyGrid.Free, grid[179, 160]);

            // Exactly 40 × 80 cells occupied, nothing else.
            Assert.AreEqual(40 * 80, grid.Count(OccupancyGrid.Occupied));

            // The same corner in the written PGM: pixel (140, 199 − 80) = (140, 119), image row 0 at the top.
            byte[] pixels = OccupancyGrid.ReadPgmPixels(grid.ToPgm(), out int w, out int h);
            Assert.AreEqual(N, w);
            Assert.AreEqual(N, h);
            Assert.AreEqual(OccupancyGrid.Occupied, pixels[119 * w + 140]);
            Assert.AreEqual(OccupancyGrid.Free, pixels[119 * w + 139]);
            Assert.AreEqual(OccupancyGrid.Free, pixels[120 * w + 140]);
        }

        [Test]
        public void Yaml_OriginIsLowerLeftCornerInMapFrame()
        {
            var grid = Rasterize();
            string yaml = grid.ToYaml("map.pgm");
            StringAssert.Contains("image: map.pgm\n", yaml);
            StringAssert.Contains("resolution: 0.05\n", yaml);
            StringAssert.Contains("origin: [995.0, 495.0, 0.0]\n", yaml);
            StringAssert.Contains("negate: 0\n", yaml);
            StringAssert.Contains("occupied_thresh: 0.65\n", yaml);
            StringAssert.Contains("free_thresh: 0.1\n", yaml);
        }

        [Test]
        public void MapOrigin_IsUnityWorldOrigin()
        {
            var atOrigin = OccupancyMapRasterizer.ToMap(Vector3.zero);
            Assert.AreEqual(0f, atOrigin.x);
            Assert.AreEqual(0f, atOrigin.y);

            // Unity forward (+Z) is map +x, Unity left (−X) is map +y.
            var forward = OccupancyMapRasterizer.ToMap(new Vector3(0f, 0f, 2f));
            var left = OccupancyMapRasterizer.ToMap(new Vector3(-3f, 0f, 0f));
            Assert.AreEqual(2f, forward.x); Assert.AreEqual(0f, forward.y);
            Assert.AreEqual(0f, left.x); Assert.AreEqual(3f, left.y);

            var grid = OccupancyMapRasterizer.CreateGrid(new MapRect(-50, -50, 50, 50), 0.05);
            Assert.AreEqual(2000, grid.Width);
            Assert.AreEqual(-50.0, grid.OriginX, 1e-9);
            Assert.IsTrue(grid.TryGetCell(0.0, 0.0, out int col, out int row));
            Assert.AreEqual(1000, col);
            Assert.AreEqual(1000, row);
        }

        [Test]
        public void LowWallBelowLidar_IsOccupied_CurbIsFree()
        {
            // 0.3 m wall (below the LiDAR plane at 0.515 m): Unity x ∈ [0, 0.5], z ∈ [−2, −1] → map x ∈ [−2, −1], y ∈ [−0.5, 0].
            Box("LowWall", new Vector3(0.25f, 0.15f, -1.5f), new Vector3(0.5f, 0.3f, 1f));
            // 0.05 m curb: Unity x ∈ [−4, −2], z ∈ [−4, −2] → map x ∈ [−4, −2], y ∈ [2, 4].
            Box("Curb", new Vector3(-3f, 0.025f, -3f), new Vector3(2f, 0.05f, 2f));
            var grid = Rasterize();

            Assert.AreEqual(OccupancyGrid.Occupied, grid[70, 95], "low wall (map −1.5, −0.25)");
            Assert.AreEqual(20 * 10, grid.Count(OccupancyGrid.Occupied), "only the wall is occupied");
            Assert.AreEqual(OccupancyGrid.Free, grid[40, 160], "curb top (map −3, 3) is drivable");
        }

        [Test]
        public void DynamicLayer_IsNeverInMap()
        {
            int dynamic = LayerMask.NameToLayer(RasterSettings.DynamicLayer);
            if (dynamic < 0) Assert.Ignore("Layer 'Dynamic' is missing (Tools > Delivery Bot > Setup > Apply project settings).");
            int robot = LayerMask.NameToLayer(RasterSettings.RobotLayer);

            Box("Cyclist", new Vector3(0f, 0.9f, 0f), new Vector3(0.6f, 1.8f, 1.8f), dynamic);
            if (robot >= 0) Box("Robot", new Vector3(2f, 0.3f, 2f), new Vector3(0.6f, 0.6f, 0.6f), robot);
            var grid = Rasterize();

            Assert.AreEqual(0, grid.Count(OccupancyGrid.Occupied));
        }

        [Test]
        public void OutsideGround_IsUnknown()
        {
            m_Area = new MapRect(MapOffsetX - 6, MapOffsetY - 5, MapOffsetX + 5, MapOffsetY + 5);
            var grid = OccupancyMapRasterizer.Rasterize(m_Settings, m_Area);
            Assert.AreEqual(220, grid.Width);
            // Column 0..19 lies at map x ∈ [−6, −5): no ground below.
            Assert.AreEqual(OccupancyGrid.Unknown, grid[0, 100]);
            Assert.AreEqual(OccupancyGrid.Unknown, grid[19, 100]);
            Assert.AreEqual(OccupancyGrid.Free, grid[20, 100]);
        }

        [Test]
        public void Tiles_KeepGlobalCellAlignment()
        {
            var grid = OccupancyMapRasterizer.CreateGrid(new MapRect(-50, -50, 50, 50), 0.05);
            var tile = grid.Crop(400, 800, 400, 400);
            Assert.AreEqual(-30.0, tile.OriginX, 1e-9);
            Assert.AreEqual(-10.0, tile.OriginY, 1e-9);

            string dir = Path.Combine(Path.GetTempPath(), "dbot_map_export_test");
            tile.Save(dir, "tile");
            Assert.IsTrue(File.Exists(Path.Combine(dir, "tile.pgm")));
            StringAssert.Contains("origin: [-30.0, -10.0, 0.0]", File.ReadAllText(Path.Combine(dir, "tile.yaml")));
            Directory.Delete(dir, true);
        }

        // ---------------------------------------------------------------- downsample and chunked export

        [Test]
        public void Downsample_OccupiedWins_ThenUnknown_ThenFree()
        {
            // 10 x 5 cells, factor 5 → two blocks.
            var g = new OccupancyGrid(10, 5, 0.05, 0, 0, OccupancyGrid.Free);
            g[1, 1] = OccupancyGrid.Unknown;
            g[2, 2] = OccupancyGrid.Occupied; // block 0: occupied and unknown → occupied
            g[7, 3] = OccupancyGrid.Unknown;  // block 1: unknown only
            var d = g.Downsample(5);
            Assert.AreEqual(2, d.Width);
            Assert.AreEqual(1, d.Height);
            Assert.AreEqual(0.25, d.Resolution, 1e-12);
            Assert.AreEqual(OccupancyGrid.Occupied, d[0, 0]);
            Assert.AreEqual(OccupancyGrid.Unknown, d[1, 0]);

            var allFree = new OccupancyGrid(5, 5, 0.05, 10, -5, OccupancyGrid.Free).Downsample(5);
            Assert.AreEqual(OccupancyGrid.Free, allFree[0, 0]);
            Assert.AreEqual(2, allFree.CellOffsetX);
            Assert.AreEqual(-1, allFree.CellOffsetY);
        }

        [Test]
        public void Downsample_PartialBlocks_AreUnknownUnlessOccupied()
        {
            var g = new OccupancyGrid(7, 6, 0.05, 0, 0, OccupancyGrid.Free);
            g[6, 0] = OccupancyGrid.Occupied; // in the partial column block, bottom block row
            var d = g.Downsample(5);
            Assert.AreEqual(2, d.Width);
            Assert.AreEqual(2, d.Height);
            Assert.AreEqual(OccupancyGrid.Free, d[0, 0], "full block of free cells");
            Assert.AreEqual(OccupancyGrid.Occupied, d[1, 0], "partial block with an occupied cell");
            Assert.AreEqual(OccupancyGrid.Unknown, d[0, 1], "partial block (1 row) without occupied");
            Assert.AreEqual(OccupancyGrid.Unknown, d[1, 1], "partial corner block");
        }

        static string ChunkedDir(string name) => Path.Combine(Path.GetTempPath(), "dbot_chunked_export_" + name);

        // Section map x [990, 1110], y [490, 510] → rows 2 (r00 = y 450..500), cols 4 (c00 = x 950..1000).
        // The ground (map x, y ∈ [995, 1005] x [495, 505]) touches r00..r01 x c00..c01; c02, c03 stay empty.
        static ChunkGrid TestGrid() => new ChunkGrid(new DeliveryBot.CityImport.MapRect(990, 490, 1110, 510));

        ChunkedExportResult ExportChunked(string dir, bool skipEmpty = true)
        {
            // Building: map x ∈ [996, 998], y ∈ [496, 498] → Unity x ∈ [2, 4], z ∈ [−4, −2].
            if (!m_Objects.Any(o => o.name.EndsWith("ChunkBuilding")))
                Box("ChunkBuilding", new Vector3(3f, 1.5f, -3f), new Vector3(2f, 3f, 2f));
            return ChunkedMapExport.Export(m_Settings, TestGrid(), dir, "test export", null, skipEmpty);
        }

        [Test]
        public void ChunkedExport_WritesChunksCoarseAndIndex()
        {
            string dir = ChunkedDir("files");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            try
            {
                var result = ExportChunked(dir);
                CollectionAssert.AreEqual(new[] { "r00_c00", "r00_c01", "r01_c00", "r01_c01" }, result.WrittenChunks);
                var files = Directory.GetFiles(Path.Combine(dir, "chunks")).Select(Path.GetFileName).OrderBy(f => f, System.StringComparer.Ordinal);
                CollectionAssert.AreEqual(new[]
                {
                    "r00_c00.pgm", "r00_c00.yaml", "r00_c01.pgm", "r00_c01.yaml",
                    "r01_c00.pgm", "r01_c00.yaml", "r01_c01.pgm", "r01_c01.yaml",
                }, files);

                string index = File.ReadAllText(Path.Combine(dir, "map.yaml"));
                StringAssert.StartsWith("# test export\n", index);
                StringAssert.Contains("\nformat: chunked\nresolution: 0.05\nchunk_size: 50.0\nrows: 2\ncols: 4\n" +
                                      "origin: [950.0, 450.0, 0.0]\nchunks: chunks\nchunk_files:\n  - r00_c00\n  - r00_c01\n" +
                                      "  - r01_c00\n  - r01_c01\ncoarse: coarse.yaml\ncoarse_resolution: 0.25\nlayers: []\n" +
                                      "negate: 0\noccupied_thresh: 0.65\nfree_thresh: 0.1\n", index);

                string chunkYaml = File.ReadAllText(Path.Combine(dir, "chunks", "r00_c01.yaml"));
                StringAssert.Contains("image: r00_c01.pgm\n", chunkYaml);
                StringAssert.Contains("origin: [1000.0, 450.0, 0.0]\n", chunkYaml);

                byte[] pixels = OccupancyGrid.ReadPgmPixels(File.ReadAllBytes(Path.Combine(dir, "chunks", "r00_c00.pgm")), out int w, out int h);
                Assert.AreEqual(1000, w);
                Assert.AreEqual(1000, h);
                // Building corner cell (920, 920) of r00_c00; image row = 999 − 920.
                Assert.AreEqual(OccupancyGrid.Occupied, pixels[(999 - 920) * w + 920]);
                Assert.AreEqual(OccupancyGrid.Free, pixels[(999 - 920) * w + 919]);
                Assert.AreEqual(OccupancyGrid.Unknown, pixels[0], "no ground at map (950, 500)");

                var coarse = result.Coarse;
                Assert.AreEqual(800, coarse.Width);
                Assert.AreEqual(400, coarse.Height);
                Assert.AreEqual(0.25, coarse.Resolution, 1e-12);
                Assert.AreEqual(950.0, coarse.OriginX, 1e-9);
                Assert.AreEqual(450.0, coarse.OriginY, 1e-9);
                Assert.AreEqual(OccupancyGrid.Occupied, coarse[184, 184], "building");
                Assert.AreEqual(OccupancyGrid.Occupied, coarse[191, 191]);
                Assert.AreEqual(OccupancyGrid.Free, coarse[192, 192]);
                Assert.AreEqual(OccupancyGrid.Free, coarse[198, 198], "ground just below the chunk border");
                Assert.AreEqual(OccupancyGrid.Free, coarse[201, 201], "ground in r01_c01");
                Assert.AreEqual(OccupancyGrid.Unknown, coarse[0, 0]);
                Assert.AreEqual(OccupancyGrid.Unknown, coarse[410, 10], "chunk that wasn't written");
                Assert.IsTrue(File.Exists(Path.Combine(dir, "coarse.pgm")));
                StringAssert.Contains("resolution: 0.25\n", File.ReadAllText(Path.Combine(dir, "coarse.yaml")));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ChunkedExport_TwiceGivesIdenticalBytes_AndSkipEmptyChangesNothing()
        {
            string a = ChunkedDir("a"), b = ChunkedDir("b");
            foreach (string d in new[] { a, b }) if (Directory.Exists(d)) Directory.Delete(d, true);
            try
            {
                ExportChunked(a);
                ExportChunked(b, skipEmpty: false);
                var namesA = Directory.GetFiles(a, "*", SearchOption.AllDirectories).Select(f => f.Substring(a.Length)).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
                var namesB = Directory.GetFiles(b, "*", SearchOption.AllDirectories).Select(f => f.Substring(b.Length)).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
                CollectionAssert.AreEqual(namesA, namesB);
                Assert.AreEqual(2 + 1 + 8, namesA.Length); // coarse x2, map.yaml, chunk files
                foreach (string n in namesA)
                    CollectionAssert.AreEqual(File.ReadAllBytes(a + n), File.ReadAllBytes(b + n), n);
            }
            finally
            {
                foreach (string d in new[] { a, b }) if (Directory.Exists(d)) Directory.Delete(d, true);
            }
        }

        // ---------------------------------------------------------------- zone layer (#108)

        // Sidewalk x, y in [996, 1004] (crosses the chunk borders at x = 1000 and y = 500) and the building of ExportChunked on top of it.
        static ZoneSource TestZones()
        {
            var ring = new List<MapPoint> { new MapPoint(996, 496), new MapPoint(1004, 496), new MapPoint(1004, 504), new MapPoint(996, 504) };
            var piece = new SurfacePiece
            {
                Class = CityClass.Sidewalk, TopHeight = 0.1, OsmKey = "way/1", Kind = "sidewalk-area",
                Polygon = new MapPolygon(ring), Bounds = new DeliveryBot.CityImport.MapRect(996, 496, 1004, 504)
            };
            var building = new MapPolygon(new List<MapPoint>
            {
                new MapPoint(996, 496), new MapPoint(998, 496), new MapPoint(998, 498), new MapPoint(996, 498)
            });
            return new ZoneSource(new[] { piece }, new[] { building });
        }

        ChunkedExportResult ExportWithZones(string dir)
        {
            if (!m_Objects.Any(o => o.name.EndsWith("ChunkBuilding")))
                Box("ChunkBuilding", new Vector3(3f, 1.5f, -3f), new Vector3(2f, 3f, 2f));
            return ChunkedMapExport.Export(m_Settings, TestGrid(), dir, "test export", null, true, TestZones());
        }

        [Test]
        public void ChunkedExport_WithZones_WritesTheLayerOnTheSameGrid()
        {
            string dir = ChunkedDir("zones");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            try
            {
                var result = ExportWithZones(dir);
                string index = File.ReadAllText(Path.Combine(dir, "map.yaml"));
                StringAssert.Contains("coarse_resolution: 0.25\nlayers: [zones]\nnegate: 0\n", index);

                string zoneChunks = Path.Combine(dir, "zones", "chunks");
                string[] names = Directory.GetFiles(zoneChunks, "*.pgm").Select(Path.GetFileNameWithoutExtension)
                    .OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
                CollectionAssert.AreEqual(result.WrittenChunks, names, "the zone chunk set equals the map's chunk set");
                foreach (string n in names)
                {
                    Assert.IsTrue(File.Exists(Path.Combine(zoneChunks, n + ".yaml")), n);
                    Assert.AreEqual(
                        YamlLine(Path.Combine(dir, "chunks", n + ".yaml"), "origin"), YamlLine(Path.Combine(zoneChunks, n + ".yaml"), "origin"), n);
                    Assert.AreEqual(
                        YamlLine(Path.Combine(dir, "chunks", n + ".yaml"), "resolution"), YamlLine(Path.Combine(zoneChunks, n + ".yaml"), "resolution"), n);
                }
                string zoneYaml = File.ReadAllText(Path.Combine(zoneChunks, "r01_c01.yaml"));
                StringAssert.Contains("image: r01_c01.pgm\n", zoneYaml);
                StringAssert.Contains("mode: raw\n", zoneYaml);
                StringAssert.Contains("ZoneCode", zoneYaml);

                // Raw codes: map (1002, 502) = r01_c01 cell (40, 40) is sidewalk; (1010, 510) is outside every piece.
                byte[] px = OccupancyGrid.ReadPgmPixels(File.ReadAllBytes(Path.Combine(zoneChunks, "r01_c01.pgm")), out int w, out int h);
                Assert.AreEqual(1000, w);
                Assert.AreEqual(1000, h);
                Assert.AreEqual(ZoneCode.Sidewalk, px[(999 - 40) * w + 40]);
                Assert.AreEqual(ZoneCode.NoData, px[(999 - 200) * w + 200]);
                // The building footprint wins in r00_c00 at (997.0, 997.0) = cell (940, 940).
                byte[] px0 = OccupancyGrid.ReadPgmPixels(File.ReadAllBytes(Path.Combine(zoneChunks, "r00_c00.pgm")), out w, out h);
                Assert.AreEqual(ZoneCode.Building, px0[(999 - 940) * w + 940]);
                Assert.AreEqual(ZoneCode.Sidewalk, px0[(999 - 970) * w + 970], "sidewalk beside the building, (998.5, 498.5)");

                // Coarse zone map: same size and origin as the occupancy coarse map; the sidewalk cell (1002, 502) is cell (210, 210).
                string coarseYaml = File.ReadAllText(Path.Combine(dir, "zones", "coarse.yaml"));
                Assert.AreEqual(YamlLine(Path.Combine(dir, "coarse.yaml"), "origin"), YamlLine(Path.Combine(dir, "zones", "coarse.yaml"), "origin"));
                Assert.AreEqual("resolution: 0.25", YamlLine(Path.Combine(dir, "zones", "coarse.yaml"), "resolution"));
                StringAssert.Contains("mode: raw\n", coarseYaml);
                byte[] cpx = OccupancyGrid.ReadPgmPixels(File.ReadAllBytes(Path.Combine(dir, "zones", "coarse.pgm")), out int cw, out int ch);
                Assert.AreEqual(result.Coarse.Width, cw);
                Assert.AreEqual(result.Coarse.Height, ch);
                Assert.AreEqual(ZoneCode.Sidewalk, cpx[(ch - 1 - 210) * cw + 210]);
                Assert.AreEqual(ZoneCode.NoData, cpx[(ch - 1 - 10) * cw + 410], "chunk that wasn't written");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ChunkedExport_WithoutZones_HasNoLayerAndNoZonesFolder()
        {
            string dir = ChunkedDir("nozones");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            try
            {
                ExportChunked(dir);
                StringAssert.Contains("\nlayers: []\n", File.ReadAllText(Path.Combine(dir, "map.yaml")));
                Assert.IsFalse(Directory.Exists(Path.Combine(dir, "zones")));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ChunkedExport_WithZones_TwiceGivesIdenticalBytes()
        {
            string a = ChunkedDir("za"), b = ChunkedDir("zb");
            foreach (string d in new[] { a, b }) if (Directory.Exists(d)) Directory.Delete(d, true);
            try
            {
                ExportWithZones(a);
                ExportWithZones(b);
                var namesA = Directory.GetFiles(a, "*", SearchOption.AllDirectories).Select(f => f.Substring(a.Length)).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
                var namesB = Directory.GetFiles(b, "*", SearchOption.AllDirectories).Select(f => f.Substring(b.Length)).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
                CollectionAssert.AreEqual(namesA, namesB);
                Assert.AreEqual(3 + 8 + 2 + 8, namesA.Length); // index + coarse x2, chunks x8, zone coarse x2, zone chunks x8
                foreach (string n in namesA)
                    CollectionAssert.AreEqual(File.ReadAllBytes(a + n), File.ReadAllBytes(b + n), n);
            }
            finally
            {
                foreach (string d in new[] { a, b }) if (Directory.Exists(d)) Directory.Delete(d, true);
            }
        }

        static string YamlLine(string path, string key) =>
            File.ReadAllLines(path).First(l => l.StartsWith(key + ":"));
    }
}
