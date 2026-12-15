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
    /// <c>coarse_resolution</c>, <c>layers: []</c> (reserved for zones, #108), <c>negate</c>, <c>occupied_thresh</c>,
    /// <c>free_thresh</c>. The output is deterministic: the same scene gives the same bytes.
    /// </summary>
    public static class ChunkedMapExport
    {
        public const int CoarseFactor = 5;
        public const string ChunksFolder = "chunks";
        public const string CoarseName = "coarse";
        public const string IndexFile = "map.yaml";
        public const string LicenseNote = "Map data from OpenStreetMap contributors, ODbL 1.0 (https://www.openstreetmap.org/copyright)";

        /// <param name="progress">Called with (0..1, text); return true to cancel (the method then returns null).</param>
        /// <param name="skipEmpty">
        /// Skip rasterising chunks that no collider's bounds touch (they'd be unknown anyway). Same bytes, faster.
        /// </param>
        public static ChunkedExportResult Export(RasterSettings settings, ChunkGrid grid, string directory, string comment,
            Func<float, string, bool> progress = null, bool skipEmpty = true)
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

            var result = new ChunkedExportResult { TotalChunks = grid.Count };
            var lowerLeft = grid.ChunkBounds(0, 0);
            var first = new MapRect(lowerLeft.MinX, lowerLeft.MinY, lowerLeft.MaxX, lowerLeft.MaxY);
            OccupancyGrid coarse = null;
            int total = grid.Count, done = 0;
            for (int row = 0; row < grid.Rows; row++)
            for (int col = 0; col < grid.Cols; col++, done++)
            {
                string name = ChunkGrid.Name(row, col);
                if (progress != null && progress((float)done / total, $"Chunk {name} ({done + 1}/{total})")) return null;
                var b = grid.ChunkBounds(row, col);
                var area = new MapRect(b.MinX, b.MinY, b.MaxX, b.MaxY);
                if (skipEmpty && !AnyTouches(footprints, area)) continue;

                // Cancelling inside a chunk is not offered: a chunk is about a second of work.
                OccupancyGrid fine = OccupancyMapRasterizer.Rasterize(settings, area);
                if (coarse == null)
                {
                    OccupancyGrid probe = fine.Downsample(CoarseFactor);
                    coarse = new OccupancyGrid(probe.Width * grid.Cols, probe.Height * grid.Rows, probe.Resolution,
                        probe.CellOffsetX - (long)col * probe.Width, probe.CellOffsetY - (long)row * probe.Height);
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
            }

            if (coarse == null) throw new InvalidOperationException("No chunk of the grid has any collider.");
            result.WrittenChunks.Sort(string.CompareOrdinal);
            result.Coarse = coarse;
            coarse.Save(directory, CoarseName, comment);
            result.IndexPath = Path.Combine(directory, IndexFile);
            File.WriteAllText(result.IndexPath, IndexYaml(settings.Resolution, grid, first, coarse.Resolution, result.WrittenChunks, comment),
                new UTF8Encoding(false));
            progress?.Invoke(1f, "Done");
            return result;
        }

        public static string IndexYaml(double resolution, ChunkGrid grid, MapRect lowerLeftChunk, double coarseResolution,
            IReadOnlyList<string> chunkNames, string comment)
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
            sb.Append("layers: []\n");
            sb.Append("negate: 0\n");
            sb.Append("occupied_thresh: ").Append(OccupancyGrid.Num(OccupancyGrid.OccupiedThresh)).Append('\n');
            sb.Append("free_thresh: ").Append(OccupancyGrid.Num(OccupancyGrid.FreeThresh)).Append('\n');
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
            foreach (string f in new[] { CoarseName + ".pgm", CoarseName + ".yaml", IndexFile })
            {
                string path = Path.Combine(directory, f);
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
