using System;
using System.Collections.Generic;

namespace DeliveryBot.CityImport
{
    /// <summary>A window of the zone grid. Cell (col, row) is centred at (OriginX + (col + 0.5) * Resolution, OriginY + (row + 0.5) * Resolution); row 0 is the lowest y.</summary>
    public readonly struct ZoneWindow
    {
        public readonly double OriginX;
        public readonly double OriginY;
        public readonly double Resolution;
        public readonly int Width;
        public readonly int Height;

        public ZoneWindow(double originX, double originY, double resolution, int width, int height)
        {
            OriginX = originX;
            OriginY = originY;
            Resolution = resolution;
            Width = width;
            Height = height;
        }

        public MapRect Bounds => new MapRect(OriginX, OriginY, OriginX + Width * Resolution, OriginY + Height * Resolution);

        public double CenterX(int col) { return OriginX + (col + 0.5) * Resolution; }

        public double CenterY(int row) { return OriginY + (row + 0.5) * Resolution; }
    }

    /// <summary>
    /// Rasterizes surface pieces into a grid of <see cref="ZoneCode"/> bytes (row-major, row 0 = lowest y). Pure polygon math,
    /// deterministic, independent of the input order.
    /// <para>Rule per cell: a cell takes the piece whose polygon contains the cell centre and that comes last in the order
    /// (TopHeight, class priority of the code, OSM key ordinal, kind ordinal). Cells no piece covers stay 0. Solid building
    /// footprints are applied last and win over every piece, because <see cref="SurfacePiece.Polygon"/> is the outline before
    /// the building cut.</para>
    /// <para>Edge convention: a cell centre counts as inside a ring if it lies on its left or bottom edge, and outside if it lies on
    /// its right or top edge (even-odd rule over the outer ring and the holes, half-open in y, left-closed in x). Two pieces sharing
    /// an edge therefore never claim the same centre twice and leave no gap.</para>
    /// </summary>
    public static class ZoneRasterizer
    {
        public static byte[] Rasterize(IReadOnlyList<SurfacePiece> pieces, IReadOnlyList<MapPolygon> buildings, ZoneWindow window)
        {
            var cells = new byte[window.Width * window.Height];
            MapRect bounds = window.Bounds;

            var relevant = new List<SurfacePiece>();
            foreach (SurfacePiece p in pieces)
            {
                if (p.Polygon != null && p.Polygon.Outer.Count >= 3 && p.Bounds.Intersects(bounds)) { relevant.Add(p); }
            }
            relevant.Sort(Compare);
            foreach (SurfacePiece p in relevant) { Fill(cells, window, p.Polygon, ZoneCode.FromPiece(p)); }

            if (buildings != null)
            {
                foreach (MapPolygon b in buildings)
                {
                    if (b != null && b.Outer.Count >= 3) { Fill(cells, window, b, ZoneCode.Building); }
                }
            }
            return cells;
        }

        /// <summary>Why an allowed piece is reported by <see cref="FindHiddenAllowed"/>.</summary>
        public enum HiddenReason
        {
            /// <summary>Covered in 2D by a higher bridge deck: the zone layer shows the deck there, so the robot may drive through the deck's zone but the piece's own area is not reachable as that zone.</summary>
            UnderDeck,

            /// <summary>Lowered below ground (a cutting) and not under a deck: usually walled off in the pit.</summary>
            Lowered
        }

        /// <summary>One allowed piece that the zone layer hides or that is out of reach.</summary>
        public sealed class HiddenAllowedPiece
        {
            public string Key;
            public string Kind;
            public byte Zone;
            public HiddenReason Reason;

            /// <summary>Window cells inside the piece's polygon (all of them, covered or not).</summary>
            public int PieceCells;

            /// <summary>UnderDeck: cells under a higher deck. Lowered: cells of the piece that no deck covers.</summary>
            public int Cells;

            /// <summary>Cells * resolution squared, in m2.</summary>
            public double Area;

            /// <summary>Centre of the first reported cell (lowest row, then lowest column): one representative location.</summary>
            public double X;
            public double Y;
        }

        /// <summary>A piece lies this far below ground or lower: it counts as lowered (cuttings are 5 m deep, water is -0.05).</summary>
        public const double LoweredBelow = -0.5;

        /// <summary>
        /// Warning helper for the export, never throws for a finding. Reports every piece whose zone is in <paramref name="allowed"/> and that is
        /// <see cref="HiddenReason.UnderDeck"/> (at least one window cell centre lies inside a higher bridge deck) or, when
        /// <paramref name="includeLowered"/>, <see cref="HiddenReason.Lowered"/> (TopHeight below <see cref="LoweredBelow"/>, at least one cell
        /// no deck covers; the cells under a deck are reported as UnderDeck instead). "Higher deck" = an IsBridge piece with a greater TopHeight.
        /// Lowered pieces of a zone that is not allowed (the tram bed in a cutting) are never reported. Uses the same cell centres and edge
        /// convention as <see cref="Rasterize"/>. Result is sorted by key, kind, zone, reason, then location, independent of the input order.
        /// </summary>
        public static List<HiddenAllowedPiece> FindHiddenAllowed(IReadOnlyList<SurfacePiece> pieces, ZoneWindow window,
            IReadOnlyList<byte> allowed, bool includeLowered = true)
        {
            var result = new List<HiddenAllowedPiece>();
            if (pieces == null || allowed == null) { return result; }
            MapRect bounds = window.Bounds;

            var decks = new List<SurfacePiece>();
            foreach (SurfacePiece p in pieces)
            {
                if (p != null && p.IsBridge && Usable(p, bounds)) { decks.Add(p); }
            }

            foreach (SurfacePiece p in pieces)
            {
                if (p == null || !Usable(p, bounds)) { continue; }
                byte zone = ZoneCode.FromPiece(p);
                if (zone == ZoneCode.Building || !Contains(allowed, zone)) { continue; }
                bool lowered = includeLowered && p.TopHeight < LoweredBelow;

                var own = new List<int>();
                Spans(p.Polygon, window, (row, c0, c1) =>
                {
                    for (int c = c0; c <= c1; c++) { own.Add(row * window.Width + c); }
                });
                if (own.Count == 0) { continue; }

                var covered = new HashSet<int>();
                var ownSet = new HashSet<int>(own);
                foreach (SurfacePiece d in decks)
                {
                    if (d == p || d.TopHeight <= p.TopHeight || !d.Bounds.Intersects(p.Bounds)) { continue; }
                    Spans(d.Polygon, window, (row, c0, c1) =>
                    {
                        for (int c = c0; c <= c1; c++)
                        {
                            int i = row * window.Width + c;
                            if (ownSet.Contains(i)) { covered.Add(i); }
                        }
                    });
                }

                if (covered.Count > 0) { result.Add(Report(p, zone, HiddenReason.UnderDeck, own.Count, covered, window)); }
                if (lowered)
                {
                    var exposed = new HashSet<int>(own);
                    exposed.ExceptWith(covered);
                    if (exposed.Count > 0) { result.Add(Report(p, zone, HiddenReason.Lowered, own.Count, exposed, window)); }
                }
            }

            result.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Key, b.Key);
                if (c != 0) { return c; }
                c = string.CompareOrdinal(a.Kind, b.Kind);
                if (c != 0) { return c; }
                c = a.Zone.CompareTo(b.Zone);
                if (c != 0) { return c; }
                c = a.Reason.CompareTo(b.Reason);
                if (c != 0) { return c; }
                c = a.Y.CompareTo(b.Y);
                return c != 0 ? c : a.X.CompareTo(b.X);
            });
            return result;
        }

        private static bool Usable(SurfacePiece p, MapRect bounds)
        {
            return p.Polygon != null && p.Polygon.Outer.Count >= 3 && p.Bounds.Intersects(bounds);
        }

        private static bool Contains(IReadOnlyList<byte> list, byte value)
        {
            for (int i = 0; i < list.Count; i++) { if (list[i] == value) { return true; } }
            return false;
        }

        private static HiddenAllowedPiece Report(SurfacePiece p, byte zone, HiddenReason reason, int pieceCells, HashSet<int> cells, ZoneWindow w)
        {
            int first = int.MaxValue;
            foreach (int i in cells) { if (i < first) { first = i; } }
            return new HiddenAllowedPiece
            {
                Key = p.OsmKey, Kind = p.Kind, Zone = zone, Reason = reason, PieceCells = pieceCells, Cells = cells.Count,
                Area = cells.Count * w.Resolution * w.Resolution,
                X = w.CenterX(first % w.Width), Y = w.CenterY(first / w.Width)
            };
        }

        /// <summary>Ascending paint order: the last piece painted wins.</summary>
        private static int Compare(SurfacePiece a, SurfacePiece b)
        {
            int c = a.TopHeight.CompareTo(b.TopHeight);
            if (c != 0) { return c; }
            c = ZoneCode.ClassPriority(ZoneCode.FromPiece(a)).CompareTo(ZoneCode.ClassPriority(ZoneCode.FromPiece(b)));
            if (c != 0) { return c; }
            c = string.CompareOrdinal(a.OsmKey, b.OsmKey);
            if (c != 0) { return c; }
            return string.CompareOrdinal(a.Kind, b.Kind);
        }

        private static void Fill(byte[] cells, ZoneWindow w, MapPolygon polygon, byte code)
        {
            Spans(polygon, w, (row, c0, c1) =>
            {
                for (int c = c0; c <= c1; c++) { cells[row * w.Width + c] = code; }
            });
        }

        /// <summary>Calls <paramref name="span"/> (row, first col, last col) for every run of window cells whose centres lie inside the polygon, by the edge convention above.</summary>
        private static void Spans(MapPolygon polygon, ZoneWindow w, Action<int, int, int> span)
        {
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (MapPoint p in polygon.Outer)
            {
                if (p.Y < minY) { minY = p.Y; }
                if (p.Y > maxY) { maxY = p.Y; }
            }
            // Rows whose centre lies in [minY, maxY).
            int row0 = Math.Max(0, (int)Math.Ceiling((minY - w.OriginY) / w.Resolution - 0.5) - 1);
            int row1 = Math.Min(w.Height - 1, (int)Math.Ceiling((maxY - w.OriginY) / w.Resolution - 0.5) + 1);
            var xs = new List<double>();
            for (int row = row0; row <= row1; row++)
            {
                double py = w.CenterY(row);
                if (py < minY || py >= maxY) { continue; }
                xs.Clear();
                Crossings(polygon.Outer, py, xs);
                foreach (List<MapPoint> hole in polygon.Holes) { Crossings(hole, py, xs); }
                xs.Sort();
                for (int i = 0; i + 1 < xs.Count; i += 2)
                {
                    int c0 = FirstCol(w, xs[i]);
                    int c1 = FirstCol(w, xs[i + 1]) - 1; // centres in [x0, x1)
                    if (c0 < 0) { c0 = 0; }
                    if (c1 >= w.Width) { c1 = w.Width - 1; }
                    if (c0 <= c1) { span(row, c0, c1); }
                }
            }
        }

        /// <summary>X positions where the ring's edges cross the scan line y = py, half-open (bottom included, top excluded).</summary>
        private static void Crossings(List<MapPoint> ring, double py, List<double> xs)
        {
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                MapPoint a = ring[i];
                MapPoint b = ring[(i + 1) % n];
                if ((a.Y <= py) == (b.Y <= py)) { continue; }
                xs.Add(a.X + (py - a.Y) * (b.X - a.X) / (b.Y - a.Y));
            }
        }

        /// <summary>The first column (may be outside the window) whose centre is at or right of x.</summary>
        private static int FirstCol(ZoneWindow w, double x)
        {
            double f = Math.Ceiling((x - w.OriginX) / w.Resolution - 0.5);
            int c = (int)Math.Max(-1e9, Math.Min(1e9, f));
            while (w.CenterX(c - 1) >= x) { c--; }
            while (w.CenterX(c) < x) { c++; }
            return c;
        }
    }
}
