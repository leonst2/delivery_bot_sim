using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DeliveryBot.CityImport;

namespace DeliveryBot.MapExport
{
    /// <summary>What <see cref="ChunkedMapExport.Export"/> wrote.</summary>
    public sealed class ChunkedExportResult
    {
        /// <summary>Names (rRR_cCC) of the chunks that were written, sorted.</summary>
        public readonly List<string> WrittenChunks = new List<string>();
        public int TotalChunks;
        public OccupancyGrid Coarse;
        public long Occupied, Free, Unknown;
        public string IndexPath;
        /// <summary>Written only with a zone layer: cells per zone code over the written fine chunks, and over the coarse map.</summary>
        public long[] ZoneFineHistogram;
        public long[] ZoneCoarseHistogram;
    }

    /// <summary>
    /// The inputs of the zone layer (#108): the surface pieces of the area's OSM snapshot and the footprints of its solid buildings,
    /// regenerated with the importer's own pure generator (same snapshot, same pieces).
    /// </summary>
    public sealed class ZoneSource
    {
        public const string SnapshotFile = "snapshot.osm.json";
        public const string FolderName = "zones";

        public readonly IReadOnlyList<SurfacePiece> Pieces;
        public readonly IReadOnlyList<MapPolygon> Buildings;
        readonly List<DeliveryBot.CityImport.MapRect> m_BuildingBounds = new List<DeliveryBot.CityImport.MapRect>();

        public ZoneSource(IReadOnlyList<SurfacePiece> pieces, IReadOnlyList<MapPolygon> buildings)
        {
            Pieces = pieces;
            Buildings = buildings;
            foreach (MapPolygon b in buildings) m_BuildingBounds.Add(BoundsOf(b));
        }

        public static bool Exists(string areaFolder) =>
            !string.IsNullOrEmpty(areaFolder) && File.Exists(Path.Combine(Path.GetFullPath(areaFolder), SnapshotFile));

        /// <summary>Reads area.json, the snapshot and the overrides of <paramref name="areaFolder"/> and generates the surfaces.</summary>
        public static ZoneSource Load(string areaFolder, ChunkGrid grid)
        {
            string dir = Path.GetFullPath(areaFolder);
            AreaDefinition area = AreaDefinition.Parse(File.ReadAllText(Path.Combine(dir, "area.json")));
            GeoProjection projection = area.CreateProjection();
            OsmData data = OsmData.Parse(File.ReadAllText(Path.Combine(dir, SnapshotFile)));
            Dictionary<string, Classification> overrides = null;
            BridgeOverrides bridgeOverrides = null;
            string overridesPath = Path.Combine(dir, "overrides.json");
            if (File.Exists(overridesPath))
            {
                // Same overrides as the importer, so the zones and the scene agree on the deck heights and ramps.
                string overridesText = File.ReadAllText(overridesPath);
                overrides = CityClassifier.ParseOverrides(overridesText, new List<string>());
                var bridgeProblems = new List<string>();
                bridgeOverrides = BridgeOverrides.Parse(overridesText, bridgeProblems);
                foreach (string problem in bridgeProblems)
                    UnityEngine.Debug.LogWarning("[MapExport] bridges override: " + problem);
            }
            CityClassification classification = CityClassifier.ClassifyAll(data, overrides);
            SurfaceResult surfaces = SurfaceGenerator.Generate(data, classification, projection, grid, bridgeOverrides);

            // Same ring assembly as SurfaceGenerator.RelationPolygons / BuildingFootprints (private there): keep them in step.
            var buildings = new List<MapPolygon>();
            foreach (ClassifiedElement ce in classification.Elements)
            {
                if (ce.Result.Class != CityClass.Building || !BuildingFootprintRule.IsSolid(ce.Element)) continue;
                if (ce.Element is OsmWay way)
                {
                    MapRing ring = RingAssembler.FromClosedWay(data, way, projection, true);
                    if (ring != null) buildings.Add(new MapPolygon(new List<MapPoint>(ring.Points)));
                }
                else if (ce.Element is OsmRelation relation && relation.Tag("type") == "multipolygon")
                {
                    RingSet rings = RingAssembler.Assemble(data, relation, projection);
                    var assigned = new bool[rings.Inners.Count];
                    foreach (MapRing outer in rings.Outers)
                    {
                        var polygon = new MapPolygon(new List<MapPoint>(outer.Points));
                        for (int i = 0; i < rings.Inners.Count; i++)
                        {
                            if (!assigned[i] && PolygonClip.PointInPolygon(rings.Inners[i].Points[0], outer.Points))
                            {
                                assigned[i] = true;
                                polygon.Holes.Add(new List<MapPoint>(rings.Inners[i].Points));
                            }
                        }
                        buildings.Add(polygon);
                    }
                }
            }
            return new ZoneSource(surfaces.Pieces, buildings);
        }

        /// <summary>The zone codes of one window (row-major, row 0 = lowest y).</summary>
        public byte[] Rasterize(ZoneWindow window)
        {
            DeliveryBot.CityImport.MapRect b = window.Bounds;
            var near = new List<MapPolygon>();
            for (int i = 0; i < Buildings.Count; i++)
                if (m_BuildingBounds[i].Intersects(b)) near.Add(Buildings[i]);
            return ZoneRasterizer.Rasterize(Pieces, near, window);
        }

        /// <summary>
        /// Logs one warning per allowed zone piece that the zone layer hides in this window (under a higher deck, or lowered in a cutting
        /// without a deck over it): <see cref="ZoneRasterizer.FindHiddenAllowed"/>. Never throws for a finding. Returns the number of warnings.
        /// </summary>
        public int WarnHiddenAllowed(ZoneWindow window, string chunkName)
        {
            List<ZoneRasterizer.HiddenAllowedPiece> hidden = ZoneRasterizer.FindHiddenAllowed(Pieces, window, ZoneCode.DefaultAllowed);
            foreach (ZoneRasterizer.HiddenAllowedPiece h in hidden)
                UnityEngine.Debug.LogWarning(FormatHidden(h, HeightAt(h), chunkName));
            return hidden.Count;
        }

        /// <summary>
        /// <c>[MapExport] hidden allowed zone (chunk rRR_cCC): key=way/12 kind=sidewalk zone=3 reason=UnderDeck area=4.25 m2 at (x, y) piece top 0.004 m</c>
        /// (map frame, invariant culture).
        /// </summary>
        public static string FormatHidden(ZoneRasterizer.HiddenAllowedPiece h, double height, string chunkName)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "[MapExport] hidden allowed zone (chunk {0}): key={1} kind={2} zone={3} reason={4} area={5:0.##} m2 at ({6:0.##}, {7:0.##}) piece top {8:0.###} m",
                chunkName, h.Key, h.Kind, h.Zone, h.Reason, h.Area, h.X, h.Y, height);
        }

        // Height of the reported piece at the reported location: the slope profile of a ramp piece (its TopHeight is the highest point), else TopHeight.
        double HeightAt(ZoneRasterizer.HiddenAllowedPiece h)
        {
            foreach (SurfacePiece p in Pieces)
            {
                if (p == null || p.OsmKey != h.Key || p.Kind != h.Kind) continue;
                if (h.X < p.Bounds.MinX || h.X > p.Bounds.MaxX || h.Y < p.Bounds.MinY || h.Y > p.Bounds.MaxY) continue;
                return p.Slope != null ? p.Slope.HeightAt(new MapPoint(h.X, h.Y)) : p.TopHeight;
            }
            return double.NaN;
        }

        static DeliveryBot.CityImport.MapRect BoundsOf(MapPolygon polygon)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (MapPoint p in polygon.Outer)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
            return new DeliveryBot.CityImport.MapRect(minX, minY, maxX, maxY);
        }
    }

    /// <summary>
    /// Chunked occupancy map export (#113), read by delivery_bot_core#73. The city is cut along the importer's
    /// 50 m chunk grid (<see cref="ChunkGrid"/>, so the names match the city chunks) and rasterised one chunk at a
    /// time, so memory stays at one chunk.
    ///
    /// Output folder:
    /// <code>
    /// map.yaml                 index
    /// coarse.pgm / .yaml       whole grid at 0.25 m
    /// chunks/rRR_cCC.pgm/.yaml fine maps, only chunks with at least one non-unknown cell
    /// </code>
    /// Fine chunks: every chunk is a full 50 x 50 m grid at the export resolution (0.05 m: 1000 x 1000 cells),
    /// aligned to <see cref="ChunkGrid.ChunkBounds"/> and not clipped to the section. Cells without ground
    /// (outside the section, water) are unknown. Each chunk is a standard single map (our map format: P5 PGM,
    /// 0 occupied / 254 free / 205 unknown, image row 0 = highest y; yaml with image, resolution, origin = the
    /// chunk's lower-left corner, negate 0, occupied_thresh 0.65, free_thresh 0.1).
    ///
    /// Coarse map: rows x cols chunks at 0.25 m (factor 5), origin = lower-left corner of r00_c00. Every fine
    /// chunk is block-downsampled with core's rule (occupied if any fine cell is occupied, else unknown if any is
    /// unknown, else free; see <see cref="OccupancyGrid.Downsample"/>). A chunk that wasn't written is all unknown.
    ///
    /// Index <c>map.yaml</c> (comment header, then fixed key order, invariant number format):
    /// <c>format: chunked</c>, <c>resolution</c> (fine, m/cell), <c>chunk_size</c> (m), <c>rows</c>, <c>cols</c>,
    /// <c>origin: [x, y, 0.0]</c> (lower-left corner of r00_c00 = the grid's lower-left; chunk (r, c) has origin
    /// x + c * chunk_size, y + r * chunk_size), <c>chunks</c> (sub folder), <c>chunk_files</c> (the sorted list of
    /// chunk names that exist; a chunk not on the list is unknown), <c>coarse</c> (yaml of the coarse map),
    /// <c>coarse_resolution</c>, <c>layers</c> (<c>[zones]</c> with a zone layer, else <c>[]</c>; see below), <c>negate</c>, <c>occupied_thresh</c>,
    /// <c>free_thresh</c>. The output is deterministic: the same scene gives the same bytes.
    ///
    /// Zone layer (#108, optional): <c>zones/chunks/rRR_cCC.{pgm,yaml}</c> and <c>zones/coarse.{pgm,yaml}</c> on the same grid,
    /// resolution, origin and chunk set as the occupancy layer, with <c>mode: raw</c> (pixel = <see cref="ZoneCode"/>). The coarse
    /// zone map is built from the fine zone chunks with <see cref="ZoneDownsampler"/>, chunk by chunk.
    /// </summary>
    public static class ChunkedMapExport
    {
        public const int CoarseFactor = 5;
        public const string ChunksFolder = "chunks";
        public const string CoarseName = "coarse";
        public const string IndexFile = "map.yaml";
        public const string LicenseNote = "Map data from OpenStreetMap contributors, ODbL 1.0 (https://www.openstreetmap.org/copyright)";

        /// <summary>The comment written into the map files: tool, loaded scenes, frame and obstacle band.</summary>
        public static string BuildComment(RasterSettings settings, IEnumerable<string> scenePaths,
            string tool = "Tools > City > Export Occupancy Map")
        {
            return "Exported by " + tool + " (delivery_bot_sim)\n" +
                   $"scenes: {string.Join(", ", scenePaths)}\n" +
                   "frame: map = Unity world origin, axes ROS FLU\n" +
                   string.Format(CultureInfo.InvariantCulture, "obstacle band: [{0}, {1}] m above Unity Y = 0",
                       settings.MinObstacleHeight, settings.MaxObstacleHeight);
        }

        /// <summary>
        /// Chunked export of the loaded scenes for the area in <paramref name="areaFolder"/> (area.json gives the chunk grid; the zone
        /// layer needs snapshot.osm.json there and <paramref name="writeZones"/>). Logs the two [MapExport] summary lines.
        /// Returns null when <paramref name="progress"/> cancelled. Throws on a missing area.json or any export error.
        /// </summary>
        public static ChunkedExportResult ExportArea(RasterSettings settings, string areaFolder, string outputDir, bool writeZones,
            string comment, Func<float, string, bool> progress = null)
        {
            string areaPath = Path.Combine(Path.GetFullPath(areaFolder), "area.json");
            if (!File.Exists(areaPath)) throw new FileNotFoundException("No area.json in " + areaFolder);
            AreaDefinition area = AreaDefinition.Parse(File.ReadAllText(areaPath));
            ChunkGrid grid = ChunkGrid.FromArea(area, area.CreateProjection());
            var watch = System.Diagnostics.Stopwatch.StartNew();
            ZoneSource zones = writeZones && ZoneSource.Exists(areaFolder) ? ZoneSource.Load(areaFolder, grid) : null;
            ChunkedExportResult result = Export(settings, grid, outputDir, comment, progress, true, zones);
            if (result == null)
            {
                UnityEngine.Debug.Log("[MapExport] Cancelled.");
                return null;
            }
            UnityEngine.Debug.Log($"[MapExport] {result.WrittenChunks.Count}/{result.TotalChunks} chunks, coarse {result.Coarse.Width}×{result.Coarse.Height}, " +
                                  $"{result.Occupied} occupied / {result.Free} free / {result.Unknown} unknown (written chunks), " +
                                  $"{watch.Elapsed.TotalSeconds:0.0} s → {outputDir}");
            if (result.ZoneFineHistogram != null)
                UnityEngine.Debug.Log("[MapExport] zones fine " + Histogram(result.ZoneFineHistogram) + "; coarse " + Histogram(result.ZoneCoarseHistogram));
            return result;
        }

        static string Histogram(long[] counts)
        {
            var parts = new List<string>();
            for (int code = 0; code < counts.Length; code++)
                if (counts[code] > 0) parts.Add(code + ":" + counts[code]);
            return string.Join(" ", parts);
        }

        /// <param name="progress">Called with (0..1, text); return true to cancel (the method then returns null).</param>
        /// <param name="skipEmpty">
        /// Skip rasterising chunks that no collider's bounds touch (they'd be unknown anyway). Same bytes, faster.
        /// </param>
        public static ChunkedExportResult Export(RasterSettings settings, ChunkGrid grid, string directory, string comment,
            Func<float, string, bool> progress = null, bool skipEmpty = true, ZoneSource zones = null)
        {
            double chunkCells = ChunkGrid.ChunkSize / settings.Resolution;
            if (Math.Abs(chunkCells - Math.Round(chunkCells)) > 1e-6 || ((long)Math.Round(chunkCells)) % CoarseFactor != 0)
                throw new ArgumentException("The chunk size must be a whole multiple of " + CoarseFactor + " cells at this resolution.");

            UnityEngine.Physics.SyncTransforms(); // collider bounds are stale until then
            var colliders = OccupancyMapRasterizer.CollectStaticColliders(settings);
            var footprints = new List<MapRect>(colliders.Count);
            if (skipEmpty)
                foreach (var c in colliders)
                    footprints.Add(OccupancyMapRasterizer.FootprintOf(new[] { c }));

            string chunkDir = Path.Combine(directory, ChunksFolder);
            Directory.CreateDirectory(chunkDir);
            DeleteOldFiles(directory, chunkDir);

            var result = new ChunkedExportResult { TotalChunks = grid.IncludedChunks.Count };
            var lowerLeft = grid.ChunkBounds(0, 0);
            var first = new MapRect(lowerLeft.MinX, lowerLeft.MinY, lowerLeft.MaxX, lowerLeft.MaxY);
            OccupancyGrid coarse = null;
            OccupancyGrid zoneCoarse = null;
            string zoneComment = zones != null ? ZoneComment(comment) : null;
            string zoneChunkDir = Path.Combine(directory, ZoneSource.FolderName, ChunksFolder);
            if (zones != null)
            {
                Directory.CreateDirectory(zoneChunkDir);
                result.ZoneFineHistogram = new long[256];
                result.ZoneCoarseHistogram = new long[256];
            }
            // Chunks outside the area mask are skipped before any collider query or raster work (they stay unknown / 0, and get no file);
            // the grid itself (rows x cols, origin) stays that of the bounding box. Progress counts the included chunks only.
            int total = grid.IncludedChunks.Count, done = 0;
            for (int row = 0; row < grid.Rows; row++)
            for (int col = 0; col < grid.Cols; col++)
            {
                if (!grid.IsIncluded(row, col)) continue;
                done++;
                string name = ChunkGrid.Name(row, col);
                if (progress != null && progress((float)(done - 1) / total, $"Chunk {name} ({done}/{total})")) return null;
                var b = grid.ChunkBounds(row, col);
                var area = new MapRect(b.MinX, b.MinY, b.MaxX, b.MaxY);
                if (skipEmpty && !AnyTouches(footprints, area)) continue;

                // Cancelling inside a chunk is not offered: a chunk is about a second of work plus the per-cell surface probe (one more raycast per cell).
                OccupancyGrid fine = OccupancyMapRasterizer.Rasterize(settings, area);
                if (coarse == null)
                {
                    OccupancyGrid probe = fine.Downsample(CoarseFactor);
                    coarse = new OccupancyGrid(probe.Width * grid.Cols, probe.Height * grid.Rows, probe.Resolution,
                        probe.CellOffsetX - (long)col * probe.Width, probe.CellOffsetY - (long)row * probe.Height);
                    if (zones != null)
                        zoneCoarse = new OccupancyGrid(coarse.Width, coarse.Height, coarse.Resolution, coarse.CellOffsetX, coarse.CellOffsetY, 0);
                }
                int unknown = fine.Count(OccupancyGrid.Unknown);
                if (unknown == fine.Cells.Length) continue;

                fine.Save(chunkDir, name, comment);
                result.WrittenChunks.Add(name);
                result.Occupied += fine.Count(OccupancyGrid.Occupied);
                result.Free += fine.Count(OccupancyGrid.Free);
                result.Unknown += unknown;
                OccupancyGrid small = fine.Downsample(CoarseFactor);
                coarse.Blit(small, col * small.Width, row * small.Height);

                if (zones != null)
                {
                    // Same chunk set as the occupancy layer: written exactly when the fine chunk is written.
                    var zoneFine = new OccupancyGrid(fine.Width, fine.Height, fine.Resolution, fine.CellOffsetX, fine.CellOffsetY, 0);
                    var zoneWindow = new ZoneWindow(fine.OriginX, fine.OriginY, fine.Resolution, fine.Width, fine.Height);
                    byte[] codes = zones.Rasterize(zoneWindow);
                    zones.WarnHiddenAllowed(zoneWindow, name);
                    Array.Copy(codes, zoneFine.Cells, codes.Length);
                    zoneFine.SaveRaw(zoneChunkDir, name, zoneComment);
                    foreach (byte code in codes) result.ZoneFineHistogram[code]++;
                    byte[] coarseCodes = ZoneDownsampler.Downsample(codes, fine.Width, fine.Height, CoarseFactor, out int cw, out int ch);
                    var zoneSmall = new OccupancyGrid(cw, ch, small.Resolution, small.CellOffsetX, small.CellOffsetY, 0);
                    Array.Copy(coarseCodes, zoneSmall.Cells, coarseCodes.Length);
                    zoneCoarse.Blit(zoneSmall, col * cw, row * ch);
                }
            }

            if (coarse == null) throw new InvalidOperationException("No chunk of the grid has any collider.");
            result.WrittenChunks.Sort(string.CompareOrdinal);
            result.Coarse = coarse;
            coarse.Save(directory, CoarseName, comment);
            if (zones != null)
            {
                zoneCoarse.SaveRaw(Path.Combine(directory, ZoneSource.FolderName), CoarseName, zoneComment);
                foreach (byte code in zoneCoarse.Cells) result.ZoneCoarseHistogram[code]++;
            }
            result.IndexPath = Path.Combine(directory, IndexFile);
            File.WriteAllText(result.IndexPath, IndexYaml(settings.Resolution, grid, first, coarse.Resolution, result.WrittenChunks, comment,
                zones != null ? new[] { ZoneSource.FolderName } : null),
                new UTF8Encoding(false));
            progress?.Invoke(1f, "Done");
            return result;
        }

        public static string IndexYaml(double resolution, ChunkGrid grid, MapRect lowerLeftChunk, double coarseResolution,
            IReadOnlyList<string> chunkNames, string comment, IReadOnlyList<string> layers = null)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(comment))
                foreach (string line in comment.Split('\n'))
                    sb.Append("# ").Append(line).Append('\n');
            sb.Append("# ").Append(LicenseNote).Append('\n');
            sb.Append("format: chunked\n");
            sb.Append("resolution: ").Append(OccupancyGrid.Num(resolution)).Append('\n');
            sb.Append("chunk_size: ").Append(OccupancyGrid.Num(ChunkGrid.ChunkSize)).Append('\n');
            sb.Append("rows: ").Append(grid.Rows.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("cols: ").Append(grid.Cols.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("origin: [").Append(OccupancyGrid.Num(lowerLeftChunk.MinX)).Append(", ")
                .Append(OccupancyGrid.Num(lowerLeftChunk.MinY)).Append(", 0.0]\n");
            sb.Append("chunks: ").Append(ChunksFolder).Append('\n');
            if (chunkNames.Count == 0) sb.Append("chunk_files: []\n");
            else
            {
                sb.Append("chunk_files:\n");
                foreach (string n in chunkNames) sb.Append("  - ").Append(n).Append('\n');
            }
            sb.Append("coarse: ").Append(CoarseName).Append(".yaml\n");
            sb.Append("coarse_resolution: ").Append(OccupancyGrid.Num(coarseResolution)).Append('\n');
            sb.Append("layers: [").Append(layers == null ? "" : string.Join(", ", layers)).Append("]\n");
            sb.Append("negate: 0\n");
            sb.Append("occupied_thresh: ").Append(OccupancyGrid.Num(OccupancyGrid.OccupiedThresh)).Append('\n');
            sb.Append("free_thresh: ").Append(OccupancyGrid.Num(OccupancyGrid.FreeThresh)).Append('\n');
            return sb.ToString();
        }

        /// <summary>Comment header of the zone YAMLs: names the code table, so the files explain themselves.</summary>
        static string ZoneComment(string comment)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(comment)) sb.Append(comment).Append('\n');
            sb.Append("zone layer (mode: raw, pixel value = zone code, 0 = no data). Code table: DeliveryBot.CityImport.ZoneCode\n");
            sb.Append("1 ground, 2 street, 3 sidewalk, 4 marked crosswalk, 5 unmarked crosswalk, 6 traffic island, 7 tram, 8 meadow, ")
              .Append("9 water, 10 sidewalk bridge deck, 11 building\n");
            sb.Append("default allowed: 3, 4, 6, 10");
            return sb.ToString();
        }

        static bool AnyTouches(List<MapRect> footprints, MapRect area)
        {
            foreach (var f in footprints)
                if (f.MaxX >= area.MinX && f.MinX <= area.MaxX && f.MaxY >= area.MinY && f.MinY <= area.MaxY)
                    return true;
            return false;
        }

        /// <summary>Removes the files of an earlier export so no stale chunk stays behind.</summary>
        static void DeleteOldFiles(string directory, string chunkDir)
        {
            foreach (string f in Directory.GetFiles(chunkDir, "r*_c*.*"))
            {
                string ext = Path.GetExtension(f);
                if ((ext == ".pgm" || ext == ".yaml") && ChunkGrid.TryParseName(Path.GetFileNameWithoutExtension(f), out _, out _))
                    File.Delete(f);
            }
            string zoneDir = Path.Combine(directory, ZoneSource.FolderName);
            string zoneChunks = Path.Combine(zoneDir, ChunksFolder);
            if (Directory.Exists(zoneChunks))
                foreach (string f in Directory.GetFiles(zoneChunks, "r*_c*.*"))
                {
                    string ext = Path.GetExtension(f);
                    if ((ext == ".pgm" || ext == ".yaml") && ChunkGrid.TryParseName(Path.GetFileNameWithoutExtension(f), out _, out _))
                        File.Delete(f);
                }
            foreach (string f in new[] { CoarseName + ".pgm", CoarseName + ".yaml" })
            {
                string path = Path.Combine(zoneDir, f);
                if (File.Exists(path)) File.Delete(path);
            }
            if (Directory.Exists(zoneChunks) && Directory.GetFileSystemEntries(zoneChunks).Length == 0)
                Directory.Delete(zoneChunks);
            if (Directory.Exists(zoneDir) && Directory.GetFileSystemEntries(zoneDir).Length == 0)
                Directory.Delete(zoneDir);
            foreach (string f in new[] { CoarseName + ".pgm", CoarseName + ".yaml", IndexFile })
            {
                string path = Path.Combine(directory, f);
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
