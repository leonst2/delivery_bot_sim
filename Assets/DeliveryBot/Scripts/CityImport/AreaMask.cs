using System;
using System.Collections.Generic;

namespace DeliveryBot.CityImport
{
    /// <summary>A chunk of a <see cref="ChunkGrid"/> by relative (row, col) index, as used in chunk names.</summary>
    public readonly struct ChunkIndex
    {
        public readonly int Row;
        public readonly int Col;

        public ChunkIndex(int row, int col)
        {
            Row = row;
            Col = col;
        }

        public string Name => ChunkGrid.Name(Row, Col);
    }

    /// <summary>Side of a chunk cell. The order is the fixed enumeration order of border edges.</summary>
    public enum MaskSide
    {
        South = 0,
        East = 1,
        North = 2,
        West = 3,
    }

    /// <summary>
    /// A stretch of the mask border: it lies on the border of an included chunk cell, the neighbour across it is excluded
    /// (or outside the grid). Oriented counter-clockwise around the included cell, so the included side is on the left.
    /// <see cref="Row"/>/<see cref="Col"/> name the included cell (the first one of a merged run).
    /// </summary>
    public readonly struct MaskEdge
    {
        public readonly int Row;
        public readonly int Col;
        public readonly MaskSide Side;
        public readonly MapPoint A;
        public readonly MapPoint B;

        public MaskEdge(int row, int col, MaskSide side, MapPoint a, MapPoint b)
        {
            Row = row;
            Col = col;
            Side = side;
            A = a;
            B = b;
        }

        public double Length => Math.Abs(B.X - A.X) + Math.Abs(B.Y - A.Y);
    }

    /// <summary>
    /// The chunk mask of an area drawn as a polygon: the set of 50 m chunks that lie completely inside the polygon.
    /// Pure and deterministic; shared by the importer, the export and the tests.
    /// <para>
    /// A chunk is included when its cell lies inside the polygon (boundary touching allowed) and no polygon edge
    /// passes through the open interior of the cell. Edges that run along a cell border (within <see cref="Tolerance"/>)
    /// or touch only a corner do not cut. Without a cutting edge the interior is entirely inside or outside, so the
    /// cell centre decides (even-odd). Cells outside the grid are excluded. The polygon is a single ring (no holes),
    /// in map coordinates; a repeated closing point is dropped.
    /// </para>
    /// <para>
    /// Clipping helpers cut to the union of the included cells. The union is split once into greedy row-major
    /// rectangles; a ring that overlaps no excluded or off-grid cell is returned unchanged (never split at rectangle seams).
    /// </para>
    /// </summary>
    public sealed class AreaMask
    {
        /// <summary>Metres: edges closer than this to a cell border count as lying on it.</summary>
        public const double Tolerance = 1e-6;

        /// <summary>Minimum area (m2) of a clipped polygon piece; smaller slivers are dropped.</summary>
        public const double MinPieceArea = 1e-4;

        /// <summary>Tolerance of the segment parameter t (0..1) when merging clip intervals.</summary>
        private const double ParamEps = 1e-9;

        /// <summary>Minimum length (m) of a clipped polyline part.</summary>
        private const double MinPartLength = Tolerance;

        private readonly bool[] _included;
        private readonly bool[] _cut;
        private readonly List<MapPoint> _polygon;
        private readonly List<ChunkIndex> _chunks = new List<ChunkIndex>();
        private readonly List<MapRect> _rects = new List<MapRect>();
        private List<MaskEdge> _cellEdges;
        private List<MaskEdge> _mergedEdges;

        public int Rows { get; }
        public int Cols { get; }
        public int MinRow { get; }
        public int MinCol { get; }

        /// <summary>The polygon ring (closing point dropped).</summary>
        public IReadOnlyList<MapPoint> Polygon => _polygon;

        /// <summary>Area of the polygon in m2.</summary>
        public double PolygonArea { get; }

        public int IncludedCount => _chunks.Count;
        public int ExcludedCount => Rows * Cols - _chunks.Count;

        /// <summary>Excluded chunks that the polygon edge cuts through (partly inside, partly outside).</summary>
        public int CutCount { get; }

        /// <summary>Included chunks in fixed row-major order (row 0 first, then by column).</summary>
        public IReadOnlyList<ChunkIndex> IncludedChunks => _chunks;

        /// <summary>Greedy row-major rectangles covering the included cells (full cell bounds), the pieces used for clipping.</summary>
        public IReadOnlyList<MapRect> Rects => _rects;

        public AreaMask(IReadOnlyList<MapPoint> polygon, ChunkGrid grid)
        {
            if (polygon == null) { throw new ArgumentNullException(nameof(polygon)); }
            if (grid == null) { throw new ArgumentNullException(nameof(grid)); }
            _polygon = new List<MapPoint>(polygon);
            int n = _polygon.Count;
            if (n > 1 && _polygon[0].X == _polygon[n - 1].X && _polygon[0].Y == _polygon[n - 1].Y)
            {
                _polygon.RemoveAt(n - 1);
            }
            if (_polygon.Count < 3)
            {
                throw new ArgumentException("an area polygon needs at least 3 distinct points", nameof(polygon));
            }

            Rows = grid.Rows;
            Cols = grid.Cols;
            MinRow = grid.MinRow;
            MinCol = grid.MinCol;
            PolygonArea = Math.Abs(MapRing.ComputeSignedArea(_polygon));

            _included = new bool[Rows * Cols];
            _cut = new bool[Rows * Cols];
            MarkCutCells(grid);

            int cut = 0;
            for (int row = 0; row < Rows; row++)
            {
                for (int col = 0; col < Cols; col++)
                {
                    int i = row * Cols + col;
                    if (_cut[i])
                    {
                        cut++;
                        continue;
                    }
                    MapRect cell = grid.ChunkBounds(row, col);
                    if (PolygonClip.PointInPolygon(new MapPoint(cell.CenterX, cell.CenterY), _polygon))
                    {
                        _included[i] = true;
                        _chunks.Add(new ChunkIndex(row, col));
                    }
                }
            }
            CutCount = cut;
            BuildRects(grid);
        }

        private void MarkCutCells(ChunkGrid grid)
        {
            int n = _polygon.Count;
            for (int k = 0; k < n; k++)
            {
                MapPoint a = _polygon[k];
                MapPoint b = _polygon[(k + 1) % n];
                int c0 = Math.Max(0, ChunkGrid.FloorIndex(Math.Min(a.X, b.X) - Tolerance) - MinCol);
                int c1 = Math.Min(Cols - 1, ChunkGrid.FloorIndex(Math.Max(a.X, b.X) + Tolerance) - MinCol);
                int r0 = Math.Max(0, ChunkGrid.FloorIndex(Math.Min(a.Y, b.Y) - Tolerance) - MinRow);
                int r1 = Math.Min(Rows - 1, ChunkGrid.FloorIndex(Math.Max(a.Y, b.Y) + Tolerance) - MinRow);
                for (int row = r0; row <= r1; row++)
                {
                    for (int col = c0; col <= c1; col++)
                    {
                        int i = row * Cols + col;
                        if (_cut[i]) { continue; }
                        MapRect interior = grid.ChunkBounds(row, col).Expand(-Tolerance);
                        if (PolygonClip.ClipSegment(a, b, interior, out _, out _))
                        {
                            _cut[i] = true;
                        }
                    }
                }
            }
        }

        private void BuildRects(ChunkGrid grid)
        {
            var used = new bool[Rows * Cols];
            for (int row = 0; row < Rows; row++)
            {
                for (int col = 0; col < Cols; col++)
                {
                    int i = row * Cols + col;
                    if (!_included[i] || used[i]) { continue; }
                    int c1 = col;
                    while (c1 + 1 < Cols && _included[row * Cols + c1 + 1] && !used[row * Cols + c1 + 1]) { c1++; }
                    int r1 = row;
                    while (r1 + 1 < Rows && RowRunFree(r1 + 1, col, c1, used)) { r1++; }
                    for (int r = row; r <= r1; r++)
                    {
                        for (int c = col; c <= c1; c++) { used[r * Cols + c] = true; }
                    }
                    MapRect lo = grid.ChunkBounds(row, col);
                    MapRect hi = grid.ChunkBounds(r1, c1);
                    _rects.Add(new MapRect(lo.MinX, lo.MinY, hi.MaxX, hi.MaxY));
                }
            }
        }

        private bool RowRunFree(int row, int c0, int c1, bool[] used)
        {
            for (int c = c0; c <= c1; c++)
            {
                int i = row * Cols + c;
                if (!_included[i] || used[i]) { return false; }
            }
            return true;
        }

        /// <summary>True when the chunk (relative row, col) is completely inside the polygon. Out of range: false.</summary>
        public bool IsIncluded(int row, int col)
        {
            return row >= 0 && row < Rows && col >= 0 && col < Cols && _included[row * Cols + col];
        }

        /// <summary>True when the point lies in an included chunk cell (cell borders belong to both neighbours).</summary>
        public bool IsIncludedAt(double x, double y)
        {
            int col = ChunkGrid.FloorIndex(x) - MinCol;
            int row = ChunkGrid.FloorIndex(y) - MinRow;
            if (IsIncluded(row, col)) { return true; }
            // A point exactly on a cell border also belongs to the cell before it.
            bool onX = x / ChunkGrid.ChunkSize == Math.Floor(x / ChunkGrid.ChunkSize);
            bool onY = y / ChunkGrid.ChunkSize == Math.Floor(y / ChunkGrid.ChunkSize);
            return (onX && IsIncluded(row, col - 1))
                || (onY && IsIncluded(row - 1, col))
                || (onX && onY && IsIncluded(row - 1, col - 1));
        }

        /// <summary>True when the polygon edge passes through the chunk's cell (so it is excluded as cut). Out of range: false.</summary>
        public bool IsCut(int row, int col)
        {
            return row >= 0 && row < Rows && col >= 0 && col < Cols && _cut[row * Cols + col];
        }

        /// <summary>
        /// Border edges between included and excluded (or outside) cells. Per cell: row-major, sides South, East, North, West,
        /// each 50 m. Merged: maximal collinear runs of the same side (South/North scanned row by row, East/West column by
        /// column), sides in the order South, East, North, West.
        /// </summary>
        public IReadOnlyList<MaskEdge> BorderEdges(bool merged = false)
        {
            if (_cellEdges == null)
            {
                _cellEdges = BuildCellEdges();
                _mergedEdges = MergeEdges(_cellEdges);
            }
            return merged ? _mergedEdges : _cellEdges;
        }

        private MapRect Cell(int row, int col)
        {
            double x = (MinCol + col) * ChunkGrid.ChunkSize;
            double y = (MinRow + row) * ChunkGrid.ChunkSize;
            return new MapRect(x, y, x + ChunkGrid.ChunkSize, y + ChunkGrid.ChunkSize);
        }

        private List<MaskEdge> BuildCellEdges()
        {
            var edges = new List<MaskEdge>();
            foreach (ChunkIndex ch in _chunks)
            {
                MapRect r = Cell(ch.Row, ch.Col);
                if (!IsIncluded(ch.Row - 1, ch.Col))
                {
                    edges.Add(new MaskEdge(ch.Row, ch.Col, MaskSide.South, new MapPoint(r.MinX, r.MinY), new MapPoint(r.MaxX, r.MinY)));
                }
                if (!IsIncluded(ch.Row, ch.Col + 1))
                {
                    edges.Add(new MaskEdge(ch.Row, ch.Col, MaskSide.East, new MapPoint(r.MaxX, r.MinY), new MapPoint(r.MaxX, r.MaxY)));
                }
                if (!IsIncluded(ch.Row + 1, ch.Col))
                {
                    edges.Add(new MaskEdge(ch.Row, ch.Col, MaskSide.North, new MapPoint(r.MaxX, r.MaxY), new MapPoint(r.MinX, r.MaxY)));
                }
                if (!IsIncluded(ch.Row, ch.Col - 1))
                {
                    edges.Add(new MaskEdge(ch.Row, ch.Col, MaskSide.West, new MapPoint(r.MinX, r.MaxY), new MapPoint(r.MinX, r.MinY)));
                }
            }
            return edges;
        }

        private List<MaskEdge> MergeEdges(List<MaskEdge> cellEdges)
        {
            var merged = new List<MaskEdge>();
            for (int s = 0; s < 4; s++)
            {
                var side = (MaskSide)s;
                var sel = new List<MaskEdge>();
                foreach (MaskEdge e in cellEdges)
                {
                    if (e.Side == side) { sel.Add(e); }
                }
                if (side == MaskSide.East || side == MaskSide.West)
                {
                    sel.Sort((p, q) => p.Col != q.Col ? p.Col.CompareTo(q.Col) : p.Row.CompareTo(q.Row));
                }
                // South/North are already row-major.
                int i = 0;
                while (i < sel.Count)
                {
                    MaskEdge first = sel[i];
                    MaskEdge last = first;
                    int j = i + 1;
                    while (j < sel.Count && Adjacent(last, sel[j]))
                    {
                        last = sel[j];
                        j++;
                    }
                    // Orientation: South/East run forward along the scan, North/West backward (A of the last, B of the first).
                    bool forward = side == MaskSide.South || side == MaskSide.East;
                    merged.Add(forward
                        ? new MaskEdge(first.Row, first.Col, side, first.A, last.B)
                        : new MaskEdge(first.Row, first.Col, side, last.A, first.B));
                    i = j;
                }
            }
            return merged;
        }

        private static bool Adjacent(MaskEdge a, MaskEdge b)
        {
            if (a.Side == MaskSide.South || a.Side == MaskSide.North)
            {
                return a.Row == b.Row && b.Col == a.Col + 1;
            }
            return a.Col == b.Col && b.Row == a.Row + 1;
        }

        /// <summary>
        /// True when the segment lies on the mask border: it runs along a chunk grid line (within <see cref="Tolerance"/>) and,
        /// on its whole length, exactly one of the two cells beside it is included (the real mask border, for example where a
        /// barrier belongs). It is false on a seam between two included cells; for "no wall on clip-made edges" use
        /// <see cref="IsOnMaskCut"/>.
        /// </summary>
        public bool IsBorderSegment(MapPoint a, MapPoint b)
        {
            return SpansGridLine(a, b, true);
        }

        /// <summary>
        /// True when the segment lies on a chunk grid line (within <see cref="Tolerance"/>) and, along its whole length, every
        /// cell span has at least one included neighbour. That covers a mask border, a seam between two included cells (where
        /// rectangle clipping cuts a piece) and mixed edges. Use it to decide "this edge was produced by mask clipping, so
        /// build no wall here". Use <see cref="IsBorderSegment"/> only when the real border (exactly one included side) matters.
        /// </summary>
        public bool IsOnMaskCut(MapPoint a, MapPoint b)
        {
            return SpansGridLine(a, b, false);
        }

        private bool SpansGridLine(MapPoint a, MapPoint b, bool exactlyOne)
        {
            const double size = ChunkGrid.ChunkSize;
            bool vertical = Math.Abs(a.X - b.X) <= Tolerance;
            if (!vertical && Math.Abs(a.Y - b.Y) > Tolerance) { return false; }
            double mid = vertical ? 0.5 * (a.X + b.X) : 0.5 * (a.Y + b.Y);
            double line = Math.Round(mid / size) * size;
            if (Math.Abs(mid - line) > Tolerance) { return false; }
            int idx = (int)Math.Round(line / size) - (vertical ? MinCol : MinRow);
            double from = vertical ? Math.Min(a.Y, b.Y) : Math.Min(a.X, b.X);
            double to = vertical ? Math.Max(a.Y, b.Y) : Math.Max(a.X, b.X);
            int min = vertical ? MinRow : MinCol;
            int i0 = ChunkGrid.FloorIndex(from + Tolerance) - min;
            int i1 = Math.Max(i0, ChunkGrid.FloorIndex(to - Tolerance) - min);
            for (int i = i0; i <= i1; i++)
            {
                bool before = vertical ? IsIncluded(i, idx - 1) : IsIncluded(idx - 1, i);
                bool after = vertical ? IsIncluded(i, idx) : IsIncluded(idx, i);
                if (exactlyOne ? before == after : !(before || after)) { return false; }
            }
            return true;
        }

        /// <summary>True when every cell the box touches (interior only) is included. A box outside the grid is not.</summary>
        private bool BoxInsideIncluded(double minX, double minY, double maxX, double maxY, out bool touchesIncluded)
        {
            int c0 = ChunkGrid.FloorIndex(minX + Tolerance) - MinCol;
            int c1 = ChunkGrid.FloorIndex(maxX - Tolerance) - MinCol;
            int r0 = ChunkGrid.FloorIndex(minY + Tolerance) - MinRow;
            int r1 = ChunkGrid.FloorIndex(maxY - Tolerance) - MinRow;
            if (c1 < c0) { c1 = c0; }
            if (r1 < r0) { r1 = r0; }
            touchesIncluded = false;
            bool all = true;
            for (int r = r0; r <= r1; r++)
            {
                for (int c = c0; c <= c1; c++)
                {
                    if (IsIncluded(r, c)) { touchesIncluded = true; }
                    else { all = false; }
                    if (touchesIncluded && !all) { return false; }
                }
            }
            return all;
        }

        /// <summary>
        /// Clips a ring to the union of the included cells. A ring that overlaps no non-included or off-grid cell comes back as
        /// one unchanged copy (never split at rectangle seams). A ring overlapping no included cell gives no piece. Otherwise
        /// one piece per greedy rectangle it overlaps (fixed order of <see cref="Rects"/>); pieces meet along the seams, so
        /// their seam edges (<see cref="IsOnMaskCut"/>) must get no wall. Pieces with fewer than 3 points or an area of
        /// <see cref="MinPieceArea"/> or less are dropped. A cell overlaps the ring when a ring edge hits the cell shrunk by
        /// <see cref="Tolerance"/> or the cell centre lies inside the ring; a bounding box that leaves the grid always clips.
        /// </summary>
        public List<List<MapPoint>> ClipPolygon(IReadOnlyList<MapPoint> ring)
        {
            return ClipPolygon(ring, out _);
        }

        /// <summary>
        /// <see cref="ClipPolygon(IReadOnlyList{MapPoint})"/> that also reports whether the ring was really clipped.
        /// <paramref name="clipped"/> is false when the ring came back unchanged or when the result is empty because the ring
        /// lies outside the mask; it is true only when the clip path ran. Callers apply <see cref="IsOnMaskCut"/> only to
        /// edges of clipped rings, so a real wall on a grid line inside the mask is never dropped. A ring that touches no
        /// included cell gives no piece, even if it overlaps no excluded cell (a degenerate ring on a grid line).
        /// </summary>
        public List<List<MapPoint>> ClipPolygon(IReadOnlyList<MapPoint> ring, out bool clipped)
        {
            var result = new List<List<MapPoint>>();
            clipped = false;
            if (ring == null || ring.Count < 3) { return result; }
            Bounds(ring, out double minX, out double minY, out double maxX, out double maxY);
            bool overlaps = OverlapsNonIncluded(ring, minX, minY, maxX, maxY, out bool touches);
            if (!touches) { return result; }
            if (!overlaps)
            {
                result.Add(new List<MapPoint>(ring));
                return result;
            }
            clipped = true;
            var box = new MapRect(minX, minY, maxX, maxY);
            foreach (MapRect rect in _rects)
            {
                if (!rect.Intersects(box)) { continue; }
                List<MapPoint> piece = PolygonClip.ClipToRect(ring, rect);
                if (piece.Count >= 3 && Math.Abs(MapRing.ComputeSignedArea(piece)) > MinPieceArea)
                {
                    result.Add(piece);
                }
            }
            return result;
        }

        /// <summary>True when the ring overlaps a non-included or off-grid cell; touches: it may overlap an included cell.</summary>
        private bool OverlapsNonIncluded(IReadOnlyList<MapPoint> ring, double minX, double minY, double maxX, double maxY, out bool touches)
        {
            int c0 = ChunkGrid.FloorIndex(minX + Tolerance) - MinCol;
            int c1 = Math.Max(c0, ChunkGrid.FloorIndex(maxX - Tolerance) - MinCol);
            int r0 = ChunkGrid.FloorIndex(minY + Tolerance) - MinRow;
            int r1 = Math.Max(r0, ChunkGrid.FloorIndex(maxY - Tolerance) - MinRow);
            touches = true;
            if (c0 < 0 || r0 < 0 || c1 >= Cols || r1 >= Rows) { return true; }
            bool anyIncluded = false;
            bool overlaps = false;
            for (int r = r0; r <= r1; r++)
            {
                for (int c = c0; c <= c1; c++)
                {
                    if (_included[r * Cols + c]) { anyIncluded = true; continue; }
                    if (overlaps) { continue; }
                    MapRect cell = Cell(r, c);
                    MapRect interior = cell.Expand(-Tolerance);
                    if (PolygonClip.PointInPolygon(new MapPoint(cell.CenterX, cell.CenterY), ring)) { overlaps = true; continue; }
                    for (int k = 0; k < ring.Count; k++)
                    {
                        if (PolygonClip.ClipSegment(ring[k], ring[(k + 1) % ring.Count], interior, out _, out _))
                        {
                            overlaps = true;
                            break;
                        }
                    }
                }
            }
            touches = anyIncluded;
            return overlaps;
        }

        /// <summary>
        /// Clips a polyline to the union of the included cells, each expanded by <paramref name="margin"/> (the stroke margin
        /// the section clip uses). Parts that run on across rectangle seams stay one part; parts have at least two points.
        /// A line that touches only included cells (including the margin) comes back unchanged.
        /// This is a pre-filter only: parts can reach up to <paramref name="margin"/> into excluded cells and past the grid edge,
        /// so the caller must clip the buffered stroke polygon with <see cref="ClipPolygon"/>.
        /// </summary>
        public List<List<MapPoint>> ClipPolyline(IReadOnlyList<MapPoint> line, double margin = 0.0)
        {
            var parts = new List<List<MapPoint>>();
            if (line == null || line.Count < 2) { return parts; }
            Bounds(line, out double minX, out double minY, out double maxX, out double maxY);
            if (BoxInsideIncluded(minX - margin, minY - margin, maxX + margin, maxY + margin, out bool touches))
            {
                parts.Add(new List<MapPoint>(line));
                return parts;
            }
            var box = new MapRect(minX, minY, maxX, maxY).Expand(margin);
            var rects = new List<MapRect>();
            foreach (MapRect rect in _rects)
            {
                MapRect e = rect.Expand(margin);
                if (e.Intersects(box)) { rects.Add(e); }
            }
            if (rects.Count == 0) { return parts; }

            var spans = new List<double[]>();
            List<MapPoint> current = null;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                MapPoint a = line[i];
                MapPoint b = line[i + 1];
                spans.Clear();
                foreach (MapRect rect in rects)
                {
                    if (PolygonClip.ClipSegment(a, b, rect, out double t0, out double t1))
                    {
                        spans.Add(new[] { t0, t1 });
                    }
                }
                if (spans.Count == 0)
                {
                    Flush(parts, ref current);
                    continue;
                }
                spans.Sort((p, q) => p[0] != q[0] ? p[0].CompareTo(q[0]) : p[1].CompareTo(q[1]));
                // Union of the spans: overlapping or touching spans form one interval.
                int k = 0;
                while (k < spans.Count)
                {
                    double s0 = spans[k][0];
                    double s1 = spans[k][1];
                    k++;
                    while (k < spans.Count && spans[k][0] <= s1 + ParamEps)
                    {
                        if (spans[k][1] > s1) { s1 = spans[k][1]; }
                        k++;
                    }
                    MapPoint pa = Lerp(a, b, s0);
                    MapPoint pb = Lerp(a, b, s1);
                    if (current == null || s0 > ParamEps)
                    {
                        Flush(parts, ref current);
                        current = new List<MapPoint> { pa };
                    }
                    current.Add(pb);
                    if (s1 < 1.0 - ParamEps)
                    {
                        Flush(parts, ref current);
                    }
                }
            }
            Flush(parts, ref current);
            return parts;
        }

        private static void Flush(List<List<MapPoint>> parts, ref List<MapPoint> current)
        {
            if (current != null && current.Count >= 2)
            {
                double len = 0;
                for (int i = 0; i + 1 < current.Count; i++)
                {
                    len += Math.Abs(current[i + 1].X - current[i].X) + Math.Abs(current[i + 1].Y - current[i].Y);
                }
                if (len > MinPartLength) { parts.Add(current); }
            }
            current = null;
        }

        private static MapPoint Lerp(MapPoint a, MapPoint b, double t)
        {
            return t <= 0 ? a : t >= 1 ? b : new MapPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        private static void Bounds(IReadOnlyList<MapPoint> pts, out double minX, out double minY, out double maxX, out double maxY)
        {
            minX = double.MaxValue;
            minY = double.MaxValue;
            maxX = double.MinValue;
            maxY = double.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                MapPoint p = pts[i];
                if (p.X < minX) { minX = p.X; }
                if (p.X > maxX) { maxX = p.X; }
                if (p.Y < minY) { minY = p.Y; }
                if (p.Y > maxY) { maxY = p.Y; }
            }
        }
    }
}
