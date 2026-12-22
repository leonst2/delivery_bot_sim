using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DeliveryBot.CityImport;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
        readonly List<Mesh> m_Meshes = new List<Mesh>();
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
            foreach (var mesh in m_Meshes) Object.DestroyImmediate(mesh);
            m_Meshes.Clear();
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

        // ---------------------------------------------------------------- relative band over decks and ramps (T12/T13)
        //
        // Probe geometry (OccupancyMapRasterizer.FindReferenceSurface): a ray from Unity Y = 12 down lists the colliders top-down. A hit is a
        // reference surface if its normal Y >= 0.99; a flat one (normal Y > 0.9999) must be named "BridgeDeck", lie above 0.6 m, have at least
        // 1.5 m of nothing below it and an empty absolute band at the cell; a sloped one must be a MeshCollider above 0.08 m. Everything else
        // uses the absolute band 0.08..0.6 m above Y = 0 (ground probe 1.08 m down from 0.08). Local coordinates (lx, lz) are Unity coordinates
        // relative to the test world; map x = 1000 + lz, map y = 500 - lx.

        GameObject Prim(PrimitiveType type, string name, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "MapExportTest_" + name;
            go.transform.position = center + Offset;
            go.transform.localScale = size;
            m_Objects.Add(go);
            return go;
        }

        /// <summary>A flat slab the exporter recognises as a bridge deck (GameObject name "BridgeDeck", as the importer names it).</summary>
        GameObject Deck(Vector3 center, Vector3 size)
        {
            var go = Box("Deck", center, size);
            go.name = "BridgeDeck";
            return go;
        }

        /// <summary>Single-sided quad ramp (a MeshCollider, like the generated ramps): rises from Y = 0 at z0 to y1 at z1, over x0..x1.</summary>
        GameObject RampMesh(float x0, float x1, float z0, float z1, float y1)
        {
            var mesh = new Mesh { name = "MapExportTest_RampMesh" };
            mesh.vertices = new[]
            {
                new Vector3(x0, 0f, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, 0f, z0)
            };
            // Clockwise seen from above (Unity front face), so the top faces up: cross(B - A, C - A) = (0, +, -small).
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            m_Meshes.Add(mesh);
            var go = new GameObject("MapExportTest_Ramp");
            go.transform.position = Offset;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            m_Objects.Add(go);
            return go;
        }

        void RemoveGround() => m_Objects[0].SetActive(false);

        static byte CellAt(OccupancyGrid grid, float lx, float lz)
        {
            Assert.IsTrue(grid.TryGetCell(MapOffsetX + lz, MapOffsetY - lx, out int col, out int row), $"({lx}, {lz}) is outside the grid");
            return grid[col, row];
        }

        [Test]
        public void Deck_FlatBridgeDeckOverGround_IsFree_AndRailOnTheDeckIsOccupied()
        {
            // Deck x, z in [-2, 2], top at 5.0 m, 5 m of air over the ground. Rail 0.5 x 1 x 0.5 on it at x in [1, 1.5].
            Deck(new Vector3(0f, 4.9f, 0f), new Vector3(4f, 0.2f, 4f));
            Box("Rail", new Vector3(1.25f, 5.5f, 0f), new Vector3(0.5f, 1f, 0.5f));
            var grid = Rasterize();

            // Deck cell: the band is measured from Y = 5 and 5.08..5.6 is empty. The rail (5..6) is only occupied through the relative band.
            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, -1.02f, 0.02f), "bare deck");
            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, 1.27f, 0.02f), "rail reaches 5.0..6.0, inside the band above the deck");
            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, 1.27f, 0.52f), "deck beside the rail");
            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, 3.02f, 0.02f), "ground beside the deck");
        }

        [Test]
        public void Deck_OverNoGround_Water_IsFree_AndOutsideIsUnknown()
        {
            RemoveGround();
            Deck(new Vector3(0f, 4.9f, 0f), new Vector3(4f, 0.2f, 4f));
            var grid = Rasterize();

            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, 0.02f, 0.02f), "deck over water has no support collider and is the reference surface");
            Assert.AreEqual(OccupancyGrid.Unknown, CellAt(grid, 3.02f, 0.02f), "water beside the deck has no ground");
        }

        [Test]
        public void Deck_RailOnDeckOverWater_IsOccupied()
        {
            RemoveGround();
            Deck(new Vector3(0f, 4.9f, 0f), new Vector3(4f, 0.2f, 4f));
            Box("Rail", new Vector3(1.25f, 5.5f, 0f), new Vector3(0.5f, 1f, 0.5f));
            var grid = Rasterize();

            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, 1.27f, 0.02f));
            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, -1.02f, 0.02f));
        }

        [Test]
        public void Roof_NotNamedBridgeDeck_UsesTheAbsoluteBand()
        {
            // Same slab at 3 m, but a roof: no reference surface, so the absolute band at 0.08..0.6 m is empty and the ground is below: free.
            Box("Roof", new Vector3(0f, 2.9f, 0f), new Vector3(4f, 0.2f, 4f));
            var grid = Rasterize();
            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, 0.02f, 0.02f), "ground below the roof, as before");
        }

        [Test]
        public void Roof_NotNamedBridgeDeck_OverNoGround_IsUnknown()
        {
            RemoveGround();
            Box("Roof", new Vector3(0f, 2.9f, 0f), new Vector3(4f, 0.2f, 4f));
            var grid = Rasterize();
            Assert.AreEqual(OccupancyGrid.Unknown, CellAt(grid, 0.02f, 0.02f), "no ground, and a roof is not a surface");
        }

        [Test]
        public void FillSlabWithRoofAbove_StaysOccupied_EvenIfTheRoofIsNamedBridgeDeck()
        {
            // 0.3 m high fill slabs (a building's collider-only fill) with a roof 3 m up. Left: ordinary roof. Right: roof named like a deck,
            // which passes the name and the support gap (2.7 m) but not the "absolute band must be empty" test.
            Box("FillA", new Vector3(-3f, 0.15f, 0f), new Vector3(1f, 0.3f, 1f));
            Box("RoofA", new Vector3(-3f, 2.9f, 0f), new Vector3(2f, 0.2f, 2f));
            Box("FillB", new Vector3(3f, 0.15f, 0f), new Vector3(1f, 0.3f, 1f));
            Deck(new Vector3(3f, 2.9f, 0f), new Vector3(2f, 0.2f, 2f));
            var grid = Rasterize();

            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, -3.02f, 0.02f), "fill slab under an ordinary roof");
            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, 3.02f, 0.02f), "fill slab under a roof named BridgeDeck");
        }

        [Test]
        public void MeshRamp_SixPercent_IsFreeAlongItsWholeLength_IncludingTheFoot()
        {
            // 6 % ramp, 4 m long (x in [-1, 1]), rising from Y = 0 at its foot z0 to 0.24 m. The absolute band 0.08..0.6 would mark it occupied
            // from y = 0.08 on. The foot is swept in 5 mm steps (a cell is 50 mm), so every phase between the cell grid and the 0.08 m
            // crossing is covered, including a cell centre just below 0.08 m whose column still reaches into the absolute band.
            for (int k = 0; k < 10; k++)
            {
                float z0 = -2.02f - 0.005f * k;
                GameObject ramp = RampMesh(-1f, 1f, z0, z0 + 4f, 0.24f);
                var grid = Rasterize();

                for (int i = 0; i < 79; i++)
                {
                    float lz = -2.025f + 0.05f * i;
                    Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, 0.02f, lz), $"k = {k}, ramp cell at z = {lz}, x = 0.02");
                    Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, -0.52f, lz), $"k = {k}, ramp cell at z = {lz}, x = -0.52");
                }

                m_Objects.Remove(ramp);
                Object.DestroyImmediate(ramp);
                Object.DestroyImmediate(m_Meshes[m_Meshes.Count - 1]);
                m_Meshes.RemoveAt(m_Meshes.Count - 1);
            }
        }

        [Test]
        public void TiltedBoxRamp_IsNotAMeshCollider_SoTheAbsoluteBandApplies_Occupied()
        {
            // The same slope as a rotated BoxCollider is no reference surface (only MeshColliders are): the old path marks the cells where
            // the box reaches into 0.08..0.6 m as occupied. Box top at the centre is about 0.3 m. Documents the intent, not a wish.
            var ramp = Box("TiltedRamp", new Vector3(0f, 0.2f, 0f), new Vector3(2f, 0.2f, 4f));
            ramp.transform.rotation = Quaternion.Euler(3.43f, 0f, 0f);
            var grid = Rasterize();

            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, 0.02f, 0.02f), "box body at 0.1..0.3 m over the centre");
        }

        [Test]
        public void CapsuleSpanningTheBand_ApexCellStaysOccupied()
        {
            // Capsule (radius 0.5, height 2) standing on the ground: its apex has an up-facing, almost flat normal, but it is no deck.
            Prim(PrimitiveType.Capsule, "Capsule", new Vector3(-3f, 1f, 3f), Vector3.one);
            var grid = Rasterize();

            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, -2.98f, 3.02f), "apex cell");
            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, -3.2f, 3.2f), "off the axis, still inside the radius");
        }

        [Test]
        public void StreetLevelDeckOverATrench_DeckFree_CuttingWallOccupied_OpenTrenchUnknown()
        {
            // No ground: a trench floor at -5.25 m (out of reach of every probe), cutting walls from -5.25 to +1 m at x in [2.5, 3] and
            // [-3, -2.5], and a 0.002 m street-level deck across the trench for z in [-1, 1].
            RemoveGround();
            Box("TrenchFloor", new Vector3(0f, -5.3f, 0f), new Vector3(6f, 0.1f, 8f));
            Box("CuttingWallE", new Vector3(2.75f, -2.125f, 0f), new Vector3(0.5f, 6.25f, 8f));
            Box("CuttingWallW", new Vector3(-2.75f, -2.125f, 0f), new Vector3(0.5f, 6.25f, 8f));
            Deck(new Vector3(0f, -0.098f, 0f), new Vector3(5f, 0.2f, 2f));
            var grid = Rasterize();

            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, 0.02f, 0.02f), "deck at street level (surface below the band, ground probe hits the deck)");
            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, 2.77f, 0.02f), "cutting wall (top at +1 m is no surface)");
            Assert.AreEqual(OccupancyGrid.Occupied, CellAt(grid, -2.77f, 3.02f), "cutting wall beyond the deck");
            Assert.AreEqual(OccupancyGrid.Unknown, CellAt(grid, 0.02f, 3.02f), "open trench: the floor is 5 m down");
        }

        [Test]
        public void MoreThan32StackedColliders_DoNotCrash()
        {
            for (int i = 0; i < 40; i++)
                Box("Stack" + i, new Vector3(3f, 0.7f + 0.1f * i, 0f), new Vector3(1f, 0.02f, 1f));
            OccupancyGrid grid = null;
            Assert.DoesNotThrow(() => grid = Rasterize());
            Assert.AreEqual(OccupancyGrid.Free, CellAt(grid, 3.02f, 0.02f), "all slabs lie above the band and none is a deck; the ground is free");
        }

        // Builds the same scene from a list of builders, in the given order.
        void BuildMixedScene(bool reversed)
        {
            var builders = new List<System.Action>
            {
                () => Deck(new Vector3(-2.5f, 4.9f, 2.5f), new Vector3(4f, 0.2f, 4f)),
                () => Box("Rail", new Vector3(-2.5f, 5.5f, 2.5f), new Vector3(0.5f, 1f, 0.5f)),
                () => RampMesh(1f, 3f, -4.02f, -0.02f, 0.24f),
                () => Prim(PrimitiveType.Capsule, "Capsule", new Vector3(3.5f, 1f, 3.5f), Vector3.one),
                () => Box("LowWall", new Vector3(4f, 0.15f, -3.5f), new Vector3(0.5f, 0.3f, 1f)),
                () => Box("Roof", new Vector3(-3.5f, 2.9f, -3f), new Vector3(2f, 0.2f, 2f)),
                () => Box("Slab1", new Vector3(0f, 1.0f, 3f), new Vector3(1f, 0.02f, 1f)),
                () => Box("Slab2", new Vector3(0f, 1.1f, 3f), new Vector3(1f, 0.02f, 1f)),
            };
            if (reversed) builders.Reverse();
            foreach (var build in builders) build();
        }

        [Test]
        public void Determinism_SameBytesTwice_IndependentOfColliderCreationOrder()
        {
            BuildMixedScene(false);
            var first = Rasterize();
            byte[] bytesA = first.ToPgm();
            Assert.Greater(first.Count(OccupancyGrid.Occupied), 0);
            Assert.Greater(first.Count(OccupancyGrid.Free), 0);
            byte[] bytesB = Rasterize().ToPgm();
            CollectionAssert.AreEqual(bytesA, bytesB, "same scene, second run");

            // Rebuild everything but the ground in reverse creation order.
            while (m_Objects.Count > 1)
            {
                Object.DestroyImmediate(m_Objects[m_Objects.Count - 1]);
                m_Objects.RemoveAt(m_Objects.Count - 1);
            }
            BuildMixedScene(true);
            byte[] bytesC = Rasterize().ToPgm();
            CollectionAssert.AreEqual(bytesA, bytesC, "reverse creation order");
        }

        [Test]
        public void ChunkedExport_WithADeck_TwiceGivesIdenticalBytes()
        {
            // Deck and rail at map x in [1001, 1003] (Unity z in [1, 3]), clear of the ChunkBuilding of ExportChunked.
            Deck(new Vector3(0f, 4.9f, 2f), new Vector3(2f, 0.2f, 2f));
            Box("Rail", new Vector3(0.5f, 5.5f, 2f), new Vector3(0.3f, 1f, 0.3f));
            string a = ChunkedDir("da"), b = ChunkedDir("db");
            foreach (string d in new[] { a, b }) if (Directory.Exists(d)) Directory.Delete(d, true);
            try
            {
                ExportChunked(a);
                ExportChunked(b);
                var namesA = Directory.GetFiles(a, "*", SearchOption.AllDirectories).Select(f => f.Substring(a.Length)).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
                var namesB = Directory.GetFiles(b, "*", SearchOption.AllDirectories).Select(f => f.Substring(b.Length)).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
                CollectionAssert.AreEqual(namesA, namesB);
                foreach (string n in namesA)
                    CollectionAssert.AreEqual(File.ReadAllBytes(a + n), File.ReadAllBytes(b + n), n);
                // r00_c01 has its origin at map (1000, 450). Rail at map x 1001.85..1002.15, y 499.35..499.65 = cell (40, 990); deck cell (30, 990).
                byte[] px = OccupancyGrid.ReadPgmPixels(File.ReadAllBytes(Path.Combine(a, "chunks", "r00_c01.pgm")), out int w, out int h);
                Assert.AreEqual(OccupancyGrid.Occupied, px[(h - 1 - 990) * w + 40], "rail on the deck at map (1002.0, 499.5)");
                Assert.AreEqual(OccupancyGrid.Free, px[(h - 1 - 990) * w + 30], "deck at map (1001.5, 499.5)");
            }
            finally
            {
                foreach (string d in new[] { a, b }) if (Directory.Exists(d)) Directory.Delete(d, true);
            }
        }

        // ---------------------------------------------------------------- hidden allowed zones warning

        [Test]
        public void FormatHidden_UsesTheInvariantCulture()
        {
            var old = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo german;
                try { german = new CultureInfo("de-DE"); }
                catch (CultureNotFoundException) { Assert.Ignore("de-DE is not available on this runtime."); return; }
                CultureInfo.CurrentCulture = german;
                var hidden = new ZoneRasterizer.HiddenAllowedPiece
                {
                    Key = "way/12", Kind = "sidewalk", Zone = 3, Reason = ZoneRasterizer.HiddenReason.UnderDeck, Area = 4.25, X = 1.5, Y = 2.5
                };
                string text = ZoneSource.FormatHidden(hidden, 0.004, "r00_c01");
                Assert.AreEqual("[MapExport] hidden allowed zone (chunk r00_c01): key=way/12 kind=sidewalk zone=3 reason=UnderDeck " +
                                "area=4.25 m2 at (1.5, 2.5) piece top 0.004 m", text);
            }
            finally
            {
                CultureInfo.CurrentCulture = old;
            }
        }

        [Test]
        public void WarnHiddenAllowed_LogsAWarning_AndDoesNotThrow()
        {
            // A sidewalk footpath lowered into a cutting (top -5 m) with no deck over it: reported as Lowered.
            var polygon = new MapPolygon(new List<MapPoint> { new MapPoint(4, 2), new MapPoint(6, 2), new MapPoint(6, 18), new MapPoint(4, 18) });
            var piece = new SurfacePiece
            {
                Class = CityClass.Sidewalk, TopHeight = -5.0, OsmKey = "way/71", Kind = "sidewalk-line",
                Polygon = polygon, Bounds = new DeliveryBot.CityImport.MapRect(4, 2, 6, 18)
            };
            var zones = new ZoneSource(new[] { piece }, new MapPolygon[0]);
            var window = new ZoneWindow(0, 0, 1.0, 20, 20);

            LogAssert.Expect(LogType.Warning, new Regex(
                Regex.Escape("[MapExport] hidden allowed zone (chunk r01_c02): key=way/71 kind=sidewalk-line zone=") + ".*reason=Lowered.*piece top -5 m"));
            int count = 0;
            Assert.DoesNotThrow(() => count = zones.WarnHiddenAllowed(window, "r01_c02"));
            Assert.AreEqual(1, count);
        }

        // ---------------------------------------------------------------- area mask (osm-polygon-area)

        // Masked grid: bbox map x [1000, 1100], y [500, 600] (inset by 1e-5 m, like the generator tests, so no section edge adds a chunk row)
        // = 2 x 2 chunks, rows 2, cols 2, origin [1000, 500]. Chunk r00_c00 = x 1000..1050, y 500..550; r01_c01 = x 1050..1100, y 550..600.
        static readonly double[][] MaskLPolygon =
        {
            new[] { 1000.0, 500.0 }, new[] { 1100.0, 500.0 }, new[] { 1100.0, 550.0 },
            new[] { 1050.0, 550.0 }, new[] { 1050.0, 600.0 }, new[] { 1000.0, 600.0 },
        };
        static readonly double[][] MaskFullPolygon =
        {
            new[] { 1000.0, 500.0 }, new[] { 1100.0, 500.0 }, new[] { 1100.0, 600.0 }, new[] { 1000.0, 600.0 },
        };
        static readonly string[] MaskLIncluded = { "r00_c00", "r00_c01", "r01_c00" };

        static ChunkGrid AreaGrid(double[][] polygon)
        {
            var projection = new GeoProjection(48.0, 10.0);
            string R(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            projection.ToLatLon(new MapPoint(1000 + 1e-5, 500 + 1e-5), out double south, out double west);
            projection.ToLatLon(new MapPoint(1100 - 1e-5, 600 - 1e-5), out double north, out double east);
            var sb = new System.Text.StringBuilder();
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

        /// <summary>Box from a map rectangle (absolute map metres) and a Unity height range; map x = Unity z, map y = −Unity x.</summary>
        GameObject MapBox(string name, double minX, double minY, double maxX, double maxY, float bottom, float top)
        {
            float cx = (float)(0.5 * (minX + maxX) - MapOffsetX), cy = (float)(0.5 * (minY + maxY) - MapOffsetY);
            return Box(name, new Vector3(-cy, 0.5f * (bottom + top), cx),
                new Vector3((float)(maxY - minY), top - bottom, (float)(maxX - minX)));
        }

        /// <summary>Ground over the whole bbox (so the excluded chunk has ground too) and a 0.2 x 10 x 0.5 m barrier inside r01_c00 at the mask border x = 1050.</summary>
        void BuildMaskScene(bool barrier = true)
        {
            MapBox("MaskGround", 1000, 500, 1100, 600, -0.1f, 0f);
            if (barrier) MapBox("MaskBarrier", 1049.8, 560, 1050.0, 570, 0f, 0.5f);
        }

        static string[] FileNames(string folder, string pattern) => !Directory.Exists(folder)
            ? new string[0]
            : Directory.GetFiles(folder, pattern).Select(Path.GetFileNameWithoutExtension).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();

        static string[] RelativeFiles(string root) =>
            Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(f => f.Substring(root.Length)).OrderBy(f => f, System.StringComparer.Ordinal).ToArray();

        static void AssertSameBytes(string a, string b)
        {
            string[] namesA = RelativeFiles(a), namesB = RelativeFiles(b);
            CollectionAssert.AreEqual(namesA, namesB);
            Assert.Greater(namesA.Length, 0);
            foreach (string n in namesA)
                CollectionAssert.AreEqual(File.ReadAllBytes(a + n), File.ReadAllBytes(b + n), n);
        }

        static void Clean(params string[] dirs)
        {
            foreach (string d in dirs) if (Directory.Exists(d)) Directory.Delete(d, true);
        }

        [Test]
        public void MaskedExport_SkipsExcludedChunks_AndKeepsTheBboxGrid()
        {
            ChunkGrid grid = AreaGrid(MaskLPolygon);
            Assert.AreEqual(2, grid.Rows);
            Assert.AreEqual(2, grid.Cols);
            CollectionAssert.AreEqual(MaskLIncluded, grid.IncludedChunks.Select(c => ChunkGrid.Name(c.Row, c.Col)).ToArray());
            BuildMaskScene();
            string dir = ChunkedDir("mask_files");
            Clean(dir);
            try
            {
                var result = ChunkedMapExport.Export(m_Settings, grid, dir, "test export", null, true, TestZones());
                Assert.AreEqual(grid.IncludedChunks.Count, result.TotalChunks);
                Assert.AreEqual(3, result.TotalChunks);
                CollectionAssert.AreEqual(MaskLIncluded, result.WrittenChunks);
                CollectionAssert.IsSubsetOf(result.WrittenChunks, grid.IncludedChunks.Select(c => ChunkGrid.Name(c.Row, c.Col)).ToList());

                string[] files = FileNames(Path.Combine(dir, "chunks"), "*.pgm");
                CollectionAssert.AreEqual(MaskLIncluded, files);
                CollectionAssert.AreEqual(MaskLIncluded, FileNames(Path.Combine(dir, "chunks"), "*.yaml"));
                Assert.IsFalse(File.Exists(Path.Combine(dir, "chunks", "r01_c01.pgm")));
                Assert.IsFalse(File.Exists(Path.Combine(dir, "chunks", "r01_c01.yaml")));

                // The zone chunk set equals the occupancy chunk set; the excluded chunk has no zone file either.
                string zoneChunks = Path.Combine(dir, "zones", "chunks");
                CollectionAssert.AreEqual(files, FileNames(zoneChunks, "*.pgm"));
                CollectionAssert.AreEqual(files, FileNames(zoneChunks, "*.yaml"));
                Assert.IsFalse(File.Exists(Path.Combine(zoneChunks, "r01_c01.pgm")));

                // The index keeps the bbox rows/cols/origin and lists the written chunks only.
                string index = File.ReadAllText(Path.Combine(dir, "map.yaml"));
                StringAssert.Contains("\nrows: 2\ncols: 2\norigin: [1000.0, 500.0, 0.0]\nchunks: chunks\nchunk_files:\n" +
                                      "  - r00_c00\n  - r00_c01\n  - r01_c00\ncoarse: coarse.yaml\n", index);
                StringAssert.DoesNotContain("r01_c01", index);

                // Coarse maps: the excluded block (cols 200..399, rows 200..399) is all unknown / zone 0 although there is ground under it.
                Assert.AreEqual(400, result.Coarse.Width);
                Assert.AreEqual(400, result.Coarse.Height);
                for (int row = 200; row < 400; row++)
                for (int col = 200; col < 400; col++)
                    if (result.Coarse[col, row] != OccupancyGrid.Unknown)
                        Assert.Fail($"coarse cell ({col}, {row}) in the excluded chunk is {result.Coarse[col, row]}, not unknown");
                Assert.AreEqual(OccupancyGrid.Free, result.Coarse[100, 100], "r00_c00");
                Assert.AreEqual(OccupancyGrid.Free, result.Coarse[300, 100], "r00_c01");
                Assert.AreEqual(OccupancyGrid.Free, result.Coarse[100, 300], "r01_c00");

                byte[] zc = OccupancyGrid.ReadPgmPixels(File.ReadAllBytes(Path.Combine(dir, "zones", "coarse.pgm")), out int cw, out int ch);
                Assert.AreEqual(400, cw);
                Assert.AreEqual(400, ch);
                for (int row = 200; row < 400; row++)
                for (int col = 200; col < 400; col++)
                    if (zc[(ch - 1 - row) * cw + col] != ZoneCode.NoData)
                        Assert.Fail($"zone coarse cell ({col}, {row}) in the excluded chunk is {zc[(ch - 1 - row) * cw + col]}, not 0");
                Assert.AreEqual(ZoneCode.Sidewalk, zc[(ch - 1 - 10) * cw + 10], "sidewalk piece x, y 1000..1004 in r00_c00 (coarse cell 10, 10)");
            }
            finally
            {
                Clean(dir);
            }
        }

        [Test]
        public void MaskedExport_BarrierAtTheMaskBorder_IsOccupied_AndTheExcludedNeighbourIsUnknown()
        {
            ChunkGrid grid = AreaGrid(MaskLPolygon);
            BuildMaskScene();
            string dir = ChunkedDir("mask_barrier");
            Clean(dir);
            try
            {
                var result = ChunkedMapExport.Export(m_Settings, grid, dir, "test export", null, true);
                // r01_c00 origin (1000, 550): barrier x 1049.8..1050 = cells 996..999, y 560..570 = rows 200..399.
                byte[] px = OccupancyGrid.ReadPgmPixels(File.ReadAllBytes(Path.Combine(dir, "chunks", "r01_c00.pgm")), out int w, out int h);
                Assert.AreEqual(1000, w);
                Assert.AreEqual(1000, h);
                foreach (int col in new[] { 996, 997, 998, 999 })
                    foreach (int row in new[] { 200, 300, 399 })
                        Assert.AreEqual(OccupancyGrid.Occupied, px[(999 - row) * w + col], $"barrier cell ({col}, {row})");
                Assert.AreEqual(OccupancyGrid.Free, px[(999 - 300) * w + 995], "just beside the barrier");
                Assert.AreEqual(OccupancyGrid.Free, px[(999 - 199) * w + 998], "just below the barrier");

                // Across the border: the excluded chunk has no file and its coarse cells (x 1050.1, y 565 → coarse cell (200, 260)) are unknown.
                Assert.IsFalse(File.Exists(Path.Combine(dir, "chunks", "r01_c01.pgm")));
                Assert.AreEqual(OccupancyGrid.Unknown, result.Coarse[200, 260]);
                Assert.AreEqual(OccupancyGrid.Unknown, result.Coarse[201, 260]);
            }
            finally
            {
                Clean(dir);
            }
        }

        [Test]
        public void MaskedExport_ProgressCountsTheIncludedChunksOnly()
        {
            ChunkGrid grid = AreaGrid(MaskLPolygon);
            BuildMaskScene();
            string dir = ChunkedDir("mask_progress");
            Clean(dir);
            try
            {
                var texts = new List<string>();
                ChunkedMapExport.Export(m_Settings, grid, dir, "test export", (p, t) => { texts.Add(t); return false; }, true);
                var chunkTexts = texts.Where(t => t.StartsWith("Chunk ")).ToList();
                CollectionAssert.AreEqual(new[] { "Chunk r00_c00 (1/3)", "Chunk r00_c01 (2/3)", "Chunk r01_c00 (3/3)" }, chunkTexts);
                Assert.AreEqual("Done", texts[texts.Count - 1]);
            }
            finally
            {
                Clean(dir);
            }
        }

        [Test]
        public void MaskedExport_ThrowsWhenEveryIncludedChunkIsEmpty()
        {
            ChunkGrid grid = AreaGrid(MaskLPolygon);
            m_Objects[0].SetActive(false); // the SetUp ground touches r00_c00
            MapBox("ExcludedOnly", 1060, 560, 1090, 590, -0.1f, 0.5f); // collider only in the excluded chunk r01_c01
            string dir = ChunkedDir("mask_empty");
            Clean(dir);
            try
            {
                Assert.Throws<System.InvalidOperationException>(() =>
                    ChunkedMapExport.Export(m_Settings, grid, dir, "test export", null, true));
            }
            finally
            {
                Clean(dir);
            }
        }

        [Test]
        public void MaskedExport_TwiceGivesIdenticalBytes()
        {
            ChunkGrid grid = AreaGrid(MaskLPolygon);
            BuildMaskScene();
            string a = ChunkedDir("mask_a"), b = ChunkedDir("mask_b");
            Clean(a, b);
            try
            {
                ChunkedMapExport.Export(m_Settings, grid, a, "test export", null, true, TestZones());
                ChunkedMapExport.Export(m_Settings, grid, b, "test export", null, true, TestZones());
                AssertSameBytes(a, b);
            }
            finally
            {
                Clean(a, b);
            }
        }

        [Test]
        public void MaskedExport_WholeBboxMask_IsByteIdenticalToTheMasklessExport()
        {
            ChunkGrid plain = AreaGrid(null), full = AreaGrid(MaskFullPolygon);
            Assert.IsNull(plain.Mask);
            Assert.AreEqual(4, plain.IncludedCount);
            Assert.AreEqual(4, full.IncludedCount);
            BuildMaskScene();
            string a = ChunkedDir("mask_plain"), b = ChunkedDir("mask_full");
            Clean(a, b);
            try
            {
                var ra = ChunkedMapExport.Export(m_Settings, plain, a, "test export", null, true, TestZones());
                var rb = ChunkedMapExport.Export(m_Settings, full, b, "test export", null, true, TestZones());
                CollectionAssert.AreEqual(new[] { "r00_c00", "r00_c01", "r01_c00", "r01_c01" }, ra.WrittenChunks);
                CollectionAssert.AreEqual(ra.WrittenChunks, rb.WrittenChunks);
                AssertSameBytes(a, b);
            }
            finally
            {
                Clean(a, b);
            }
        }

        static string YamlLine(string path, string key) =>
            File.ReadAllLines(path).First(l => l.StartsWith(key + ":"));
    }
}
