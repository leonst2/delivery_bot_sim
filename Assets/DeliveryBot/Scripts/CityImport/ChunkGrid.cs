using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeliveryBot.CityImport
{
    /// <summary>Axis-aligned rectangle in map coordinates (x east, y north), metres.</summary>
    public readonly struct MapRect
    {
        public readonly double MinX;
        public readonly double MinY;
        public readonly double MaxX;
        public readonly double MaxY;

        public MapRect(double minX, double minY, double maxX, double maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public double Width => MaxX - MinX;
        public double Height => MaxY - MinY;
        public double CenterX => 0.5 * (MinX + MaxX);
        public double CenterY => 0.5 * (MinY + MaxY);

        /// <summary>Inclusive: points on the border are inside.</summary>
        public bool Contains(MapPoint p)
        {
            return p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;
        }

        public bool Intersects(MapRect o)
        {
            return o.MinX <= MaxX && o.MaxX >= MinX && o.MinY <= MaxY && o.MaxY >= MinY;
        }

        public MapRect Intersection(MapRect o)
        {
            return new MapRect(Math.Max(MinX, o.MinX), Math.Max(MinY, o.MinY), Math.Min(MaxX, o.MaxX), Math.Min(MaxY, o.MaxY));
        }

        public MapRect Expand(double margin)
        {
            return new MapRect(MinX - margin, MinY - margin, MaxX + margin, MaxY + margin);
        }
    }

    /// <summary>
    /// The 50 m chunk grid. Chunk borders are multiples of 50 m in the map frame, so they are aligned to the map
    /// origin (= Unity world origin) and independent of the section.
    /// <para>
    /// Naming (shared by the importer, T10, and the occupancy export, T11): the name is <c>rRR_cCC</c> with a
    /// non-negative, zero-padded (two digits at least) row and column that are counted from the grid's min corner,
    /// i.e. from the chunk that contains the south-west corner of the section bbox. Column 0 is the westmost chunk
    /// and grows to the east (+x); row 0 is the southmost chunk and grows to the north (+y). So negative absolute
    /// indices never appear in names. The absolute chunk of (row, col) is (MinRow + row, MinCol + col), its bounds
    /// are [(MinCol + col) * 50, (MinCol + col + 1) * 50] in x (likewise y). The grid covers the whole section;
    /// chunks at the section border are only partly inside it (<see cref="ClippedBounds"/>).
    /// </para>
    /// </summary>
    public sealed class ChunkGrid
    {
        public const double ChunkSize = 50.0;

        /// <summary>The section bbox in map coordinates.</summary>
        public MapRect Section { get; }

        /// <summary>Absolute index (floor(x / 50)) of the westmost chunk.</summary>
        public int MinCol { get; }

        /// <summary>Absolute index (floor(y / 50)) of the southmost chunk.</summary>
        public int MinRow { get; }

        public int Cols { get; }
        public int Rows { get; }
        public int Count => Cols * Rows;

        private readonly List<ChunkIndex> _included;

        /// <summary>
        /// The area polygon mask, or null when the area has no polygon (then every chunk counts as included). The grid
        /// itself (names, origin, rows, cols) always comes from the bbox, so chunk names do not depend on the mask.
        /// </summary>
        public AreaMask Mask { get; }

        /// <summary>Chunks inside the polygon, row-major (row 0 first, then col 0..Cols-1); every chunk without a mask.</summary>
        public IReadOnlyList<ChunkIndex> IncludedChunks => _included;

        public int IncludedCount => _included.Count;

        public ChunkGrid(MapRect section) : this(section, null)
        {
        }

        private ChunkGrid(MapRect section, IReadOnlyList<MapPoint> polygon)
        {
            Section = section;
            MinCol = FloorIndex(section.MinX);
            MinRow = FloorIndex(section.MinY);
            int maxCol = Math.Max(MinCol, CeilIndex(section.MaxX) - 1);
            int maxRow = Math.Max(MinRow, CeilIndex(section.MaxY) - 1);
            Cols = maxCol - MinCol + 1;
            Rows = maxRow - MinRow + 1;

            // The mask reads the grid's geometry, which is set above, so it can be built from this.
            Mask = polygon != null && polygon.Count > 0 ? new AreaMask(polygon, this) : null;
            _included = new List<ChunkIndex>();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (Mask == null || Mask.IsIncluded(r, c))
                    {
                        _included.Add(new ChunkIndex(r, c));
                    }
                }
            }
        }

        /// <summary>True when the chunk is inside the area: every in-range chunk without a polygon, the mask's answer with one.</summary>
        public bool IsIncluded(int row, int col)
        {
            if (row < 0 || row >= Rows || col < 0 || col >= Cols)
            {
                return false;
            }
            return Mask == null || Mask.IsIncluded(row, col);
        }

        /// <summary>The grid of an area: bbox corners projected into the map frame.</summary>
        public static ChunkGrid FromArea(AreaDefinition area, GeoProjection projection)
        {
            MapPoint sw = projection.ToMap(area.South, area.West);
            MapPoint ne = projection.ToMap(area.North, area.East);
            MapPoint[] polygon = area.HasPolygon ? area.ProjectPolygon(projection) : null;
            return new ChunkGrid(new MapRect(sw.X, sw.Y, ne.X, ne.Y), polygon);
        }

        public static int FloorIndex(double v)
        {
            return (int)Math.Floor(v / ChunkSize);
        }

        public static int CeilIndex(double v)
        {
            return (int)Math.Ceiling(v / ChunkSize);
        }

        /// <summary>Full 50 x 50 m cell of a chunk (also the part outside the section).</summary>
        public MapRect ChunkBounds(int row, int col)
        {
            double x = (MinCol + col) * ChunkSize;
            double y = (MinRow + row) * ChunkSize;
            return new MapRect(x, y, x + ChunkSize, y + ChunkSize);
        }

        /// <summary>The chunk cell cut to the section bbox: the area the generator fills.</summary>
        public MapRect ClippedBounds(int row, int col)
        {
            return ChunkBounds(row, col).Intersection(Section);
        }

        /// <summary>Relative (row, col) of the chunk containing a point; points outside the grid are clamped to the border chunk.</summary>
        public void ChunkOf(double x, double y, out int row, out int col)
        {
            col = Math.Min(Cols - 1, Math.Max(0, FloorIndex(x) - MinCol));
            row = Math.Min(Rows - 1, Math.Max(0, FloorIndex(y) - MinRow));
        }

        public static string Name(int row, int col)
        {
            return "r" + row.ToString("00", CultureInfo.InvariantCulture) + "_c" + col.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Parses "rRR_cCC". False for anything else (negative numbers are not valid names).</summary>
        public static bool TryParseName(string name, out int row, out int col)
        {
            row = 0;
            col = 0;
            if (string.IsNullOrEmpty(name) || name.Length < 6 || name[0] != 'r')
            {
                return false;
            }
            int sep = name.IndexOf("_c", StringComparison.Ordinal);
            if (sep < 2)
            {
                return false;
            }
            return int.TryParse(name.Substring(1, sep - 1), NumberStyles.None, CultureInfo.InvariantCulture, out row)
                && int.TryParse(name.Substring(sep + 2), NumberStyles.None, CultureInfo.InvariantCulture, out col);
        }
    }
}
