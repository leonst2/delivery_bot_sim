using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeliveryBot.CityImport
{
    /// <summary>A polygon with holes in map coordinates. Outer ring counter-clockwise, holes clockwise; no repeated closing point.</summary>
    public sealed class MapPolygon
    {
        public List<MapPoint> Outer { get; }
        public List<List<MapPoint>> Holes { get; } = new List<List<MapPoint>>();

        public MapPolygon(List<MapPoint> outer)
        {
            Outer = outer;
        }

        /// <summary>Area in m2: outer minus holes (orientation independent).</summary>
        public double Area
        {
            get
            {
                double a = Math.Abs(MapRing.ComputeSignedArea(Outer));
                foreach (List<MapPoint> hole in Holes) { a -= Math.Abs(MapRing.ComputeSignedArea(hole)); }
                return a;
            }
        }
    }

    /// <summary>
    /// A triangle mesh in map coordinates. <see cref="Indices"/> are triples into <see cref="Vertices"/>, wound
    /// counter-clockwise seen from above (map +z). Vertices can repeat (hole bridges); the height is not stored.
    /// </summary>
    public sealed class TriangleMesh
    {
        public List<MapPoint> Vertices { get; } = new List<MapPoint>();
        public List<int> Indices { get; } = new List<int>();

        /// <summary>False if the input was degenerate or the triangles do not cover the polygon (see <see cref="Problem"/>).</summary>
        public bool Success { get; set; }

        public string Problem { get; set; }

        public int TriangleCount => Indices.Count / 3;
    }

    /// <summary>
    /// Ear clipping with holes. Holes are merged into the outer ring by bridges (rightmost hole vertex to a visible
    /// outer vertex, holes in order of decreasing x), then ears are cut in ring order, so the result depends only on
    /// the input order. Degenerate input is reported, never thrown: collinear and duplicate points are dropped, a
    /// failure returns <see cref="TriangleMesh.Success"/> = false with a <see cref="TriangleMesh.Problem"/>. The
    /// triangle area is checked against the polygon area, which catches self-intersecting input.
    /// </summary>
    public static class Triangulator
    {
        private const double CollinearEps = 1e-9;

        public static TriangleMesh Triangulate(MapPolygon polygon)
        {
            var mesh = new TriangleMesh();
            List<MapPoint> outer = CleanRing(polygon.Outer, true);
            if (outer == null)
            {
                mesh.Problem = "outer ring is degenerate";
                return mesh;
            }
            double expected = Math.Abs(MapRing.ComputeSignedArea(outer));

            var holes = new List<List<MapPoint>>();
            foreach (List<MapPoint> h in polygon.Holes)
            {
                List<MapPoint> hole = CleanRing(h, false);
                if (hole != null)
                {
                    holes.Add(hole);
                    expected -= Math.Abs(MapRing.ComputeSignedArea(hole));
                }
            }
            holes.Sort((a, b) =>
            {
                int ia = RightmostIndex(a), ib = RightmostIndex(b);
                int c = b[ib].X.CompareTo(a[ia].X);
                return c != 0 ? c : a[ia].Y.CompareTo(b[ib].Y);
            });

            List<MapPoint> ring = outer;
            foreach (List<MapPoint> hole in holes)
            {
                List<MapPoint> merged = Bridge(ring, hole);
                if (merged == null)
                {
                    mesh.Problem = "a hole could not be bridged to the outer ring";
                    return mesh;
                }
                ring = merged;
            }

            mesh.Vertices.AddRange(ring);
            double covered = EarClip(mesh.Vertices, mesh.Indices);
            double tolerance = 1e-6 * Math.Max(1.0, expected);
            if (Math.Abs(covered - expected) > tolerance)
            {
                mesh.Problem = "triangles cover " + covered.ToString("0.###", CultureInfo.InvariantCulture) + " m2 of " + expected.ToString("0.###", CultureInfo.InvariantCulture)
                    + " m2 (self-intersecting or invalid ring)";
                return mesh;
            }
            mesh.Success = mesh.Indices.Count > 0;
            if (!mesh.Success)
            {
                mesh.Problem = "no triangles";
            }
            return mesh;
        }

        /// <summary>Fan triangulation of a convex ring (fallback pieces). Orientation is normalised to counter-clockwise.</summary>
        public static void AppendConvexFan(IReadOnlyList<MapPoint> convex, TriangleMesh mesh)
        {
            List<MapPoint> ring = CleanRing(convex, true);
            if (ring == null)
            {
                return;
            }
            int baseIndex = mesh.Vertices.Count;
            mesh.Vertices.AddRange(ring);
            for (int i = 1; i + 1 < ring.Count; i++)
            {
                mesh.Indices.Add(baseIndex);
                mesh.Indices.Add(baseIndex + i);
                mesh.Indices.Add(baseIndex + i + 1);
            }
        }

        /// <summary>Copy without duplicate neighbours and closing point; oriented as requested. Null if fewer than three points or no area.</summary>
        public static List<MapPoint> CleanRing(IReadOnlyList<MapPoint> ring, bool counterClockwise)
        {
            var result = new List<MapPoint>(ring.Count);
            foreach (MapPoint p in ring)
            {
                if (result.Count == 0 || !Same(result[result.Count - 1], p)) { result.Add(p); }
            }
            while (result.Count > 1 && Same(result[0], result[result.Count - 1])) { result.RemoveAt(result.Count - 1); }
            if (result.Count < 3)
            {
                return null;
            }
            double area = MapRing.ComputeSignedArea(result);
            if (Math.Abs(area) < 1e-9)
            {
                return null;
            }
            if ((area > 0) != counterClockwise)
            {
                result.Reverse();
            }
            return result;
        }

        private static bool Same(MapPoint a, MapPoint b)
        {
            return Math.Abs(a.X - b.X) < 1e-9 && Math.Abs(a.Y - b.Y) < 1e-9;
        }

        /// <summary>Twice the signed area of (a, b, c): positive = counter-clockwise.</summary>
        private static double Cross(MapPoint a, MapPoint b, MapPoint c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        private static bool InTriangle(MapPoint a, MapPoint b, MapPoint c, MapPoint p)
        {
            double c1 = Cross(a, b, p), c2 = Cross(b, c, p), c3 = Cross(c, a, p);
            return (c1 >= 0 && c2 >= 0 && c3 >= 0) || (c1 <= 0 && c2 <= 0 && c3 <= 0);
        }

        private static int RightmostIndex(List<MapPoint> ring)
        {
            int best = 0;
            for (int i = 1; i < ring.Count; i++)
            {
                if (ring[i].X > ring[best].X || (ring[i].X == ring[best].X && ring[i].Y < ring[best].Y))
                {
                    best = i;
                }
            }
            return best;
        }

        /// <summary>
        /// Merges a clockwise hole into a counter-clockwise ring: the rightmost hole vertex M is connected to a visible
        /// ring vertex (Eberly's method: the ring edge hit by the ray to +x, its right endpoint, or a reflex vertex
        /// inside the triangle M, hit point, endpoint with the smallest angle to the ray). Null if the ray hits nothing.
        /// </summary>
        private static List<MapPoint> Bridge(List<MapPoint> ring, List<MapPoint> hole)
        {
            int m = RightmostIndex(hole);
            MapPoint M = hole[m];
            int n = ring.Count;
            double bestX = double.PositiveInfinity;
            int edge = -1;
            for (int i = 0; i < n; i++)
            {
                MapPoint a = ring[i];
                MapPoint b = ring[(i + 1) % n];
                if (a.Y == b.Y || (M.Y < Math.Min(a.Y, b.Y)) || (M.Y > Math.Max(a.Y, b.Y)))
                {
                    continue;
                }
                double x = a.X + (M.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X);
                if (x >= M.X - 1e-12 && x < bestX)
                {
                    bestX = x;
                    edge = i;
                }
            }
            if (edge < 0)
            {
                return null;
            }
            var hit = new MapPoint(bestX, M.Y);
            int ia = edge;
            int ib = (edge + 1) % n;
            int p = ring[ia].X >= ring[ib].X ? ia : ib;
            if (Same(hit, ring[ia])) { p = ia; }
            else if (Same(hit, ring[ib])) { p = ib; }
            else
            {
                MapPoint P = ring[p];
                int best = p;
                double bestTan = TanToRay(M, P);
                for (int j = 0; j < n; j++)
                {
                    if (j == p) { continue; }
                    MapPoint q = ring[j];
                    if (q.X < M.X || !InTriangle(M, hit, P, q) || Same(q, M) || Same(q, hit)) { continue; }
                    if (Cross(ring[(j + n - 1) % n], q, ring[(j + 1) % n]) > 0) { continue; }   // only reflex vertices block
                    double tan = TanToRay(M, q);
                    if (tan < bestTan || (tan == bestTan && q.X < ring[best].X))
                    {
                        best = j;
                        bestTan = tan;
                    }
                }
                p = best;
            }

            var merged = new List<MapPoint>(n + hole.Count + 2);
            for (int i = 0; i <= p; i++) { merged.Add(ring[i]); }
            for (int k = 0; k < hole.Count; k++) { merged.Add(hole[(m + k) % hole.Count]); }
            merged.Add(hole[m]);
            merged.Add(ring[p]);
            for (int i = p + 1; i < n; i++) { merged.Add(ring[i]); }
            return merged;
        }

        private static double TanToRay(MapPoint m, MapPoint q)
        {
            double dx = q.X - m.X;
            return dx <= 0 ? 0 : Math.Abs(q.Y - m.Y) / dx;
        }

        /// <summary>Ear clipping of one counter-clockwise ring (may contain bridge duplicates). Returns the covered area.</summary>
        private static double EarClip(List<MapPoint> v, List<int> indices)
        {
            int n = v.Count;
            var prev = new int[n];
            var next = new int[n];
            for (int i = 0; i < n; i++)
            {
                prev[i] = (i + n - 1) % n;
                next[i] = (i + 1) % n;
            }
            int count = n;
            double covered = 0;
            int start = 0;
            Filter(v, prev, next, ref count, ref start);
            int stuck = 0;
            while (count > 3)
            {
                int pr = prev[start];
                int nx = next[start];
                if (IsEar(v, prev, next, pr, start, nx))
                {
                    Emit(v, indices, ref covered, pr, start, nx);
                    next[pr] = nx;
                    prev[nx] = pr;
                    count--;
                    start = nx;
                    stuck = 0;
                    continue;
                }
                start = nx;
                stuck++;
                if (stuck >= count)
                {
                    int before = count;
                    Filter(v, prev, next, ref count, ref start);
                    if (count == before)
                    {
                        break;
                    }
                    stuck = 0;
                }
            }
            if (count == 3)
            {
                int a = start, b = next[a], c = next[b];
                if (Cross(v[a], v[b], v[c]) > CollinearEps)
                {
                    Emit(v, indices, ref covered, a, b, c);
                }
            }
            return covered;
        }

        private static void Emit(List<MapPoint> v, List<int> indices, ref double covered, int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
            covered += 0.5 * Cross(v[a], v[b], v[c]);
        }

        private static bool IsEar(List<MapPoint> v, int[] prev, int[] next, int a, int b, int c)
        {
            MapPoint pa = v[a], pb = v[b], pc = v[c];
            if (Cross(pa, pb, pc) <= CollinearEps)
            {
                return false;
            }
            for (int q = next[c]; q != a; q = next[q])
            {
                MapPoint pq = v[q];
                if (Same(pq, pa) || Same(pq, pb) || Same(pq, pc)) { continue; }
                if (InTriangle(pa, pb, pc, pq) && Cross(v[prev[q]], pq, v[next[q]]) <= 0)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Drops duplicate and collinear (zero-area) vertices from the linked ring.</summary>
        private static void Filter(List<MapPoint> v, int[] prev, int[] next, ref int count, ref int start)
        {
            bool changed = true;
            while (changed && count > 3)
            {
                changed = false;
                int p = start;
                int steps = count;
                while (steps-- > 0 && count > 3)
                {
                    int nx = next[p];
                    if (Same(v[p], v[nx]) || Math.Abs(Cross(v[prev[p]], v[p], v[nx])) <= CollinearEps)
                    {
                        next[prev[p]] = nx;
                        prev[nx] = prev[p];
                        count--;
                        changed = true;
                        start = nx;
                        p = nx;
                    }
                    else
                    {
                        p = nx;
                    }
                }
            }
        }
    }

    /// <summary>Polygon clipping helpers for the generator: rectangle clipping and subtracting polygons from a rectangle.</summary>
    public static class PolygonClip
    {
        private static bool Inside(int side, MapPoint p, MapRect r)
        {
            switch (side)
            {
                case 0: return p.X >= r.MinX;
                case 1: return p.X <= r.MaxX;
                case 2: return p.Y >= r.MinY;
                default: return p.Y <= r.MaxY;
            }
        }

        private static MapPoint Cut(int side, MapPoint a, MapPoint b, MapRect r)
        {
            if (side < 2)
            {
                double x = side == 0 ? r.MinX : r.MaxX;
                double t = (x - a.X) / (b.X - a.X);
                return new MapPoint(x, a.Y + t * (b.Y - a.Y));
            }
            else
            {
                double y = side == 2 ? r.MinY : r.MaxY;
                double t = (y - a.Y) / (b.Y - a.Y);
                return new MapPoint(a.X + t * (b.X - a.X), y);
            }
        }

        /// <summary>
        /// Sutherland-Hodgman clip of a ring to a rectangle. A concave ring that is cut into several parts comes back as
        /// one ring joined along the border by zero-width edges (the triangulator drops those). Empty if nothing remains.
        /// </summary>
        public static List<MapPoint> ClipToRect(IReadOnlyList<MapPoint> ring, MapRect rect)
        {
            var cur = new List<MapPoint>(ring);
            for (int side = 0; side < 4 && cur.Count > 0; side++)
            {
                var result = new List<MapPoint>(cur.Count + 4);
                for (int i = 0; i < cur.Count; i++)
                {
                    MapPoint a = cur[(i + cur.Count - 1) % cur.Count];
                    MapPoint b = cur[i];
                    bool ai = Inside(side, a, rect);
                    bool bi = Inside(side, b, rect);
                    if (bi)
                    {
                        if (!ai) { result.Add(Cut(side, a, b, rect)); }
                        result.Add(b);
                    }
                    else if (ai)
                    {
                        result.Add(Cut(side, a, b, rect));
                    }
                }
                cur = result;
            }
            return cur;
        }

        /// <summary>Liang-Barsky: the parameter interval [t0, t1] of the segment inside the rectangle (border included). False if outside.</summary>
        public static bool ClipSegment(MapPoint a, MapPoint b, MapRect r, out double t0, out double t1)
        {
            t0 = 0;
            t1 = 1;
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double[] p = { -dx, dx, -dy, dy };
            double[] q = { a.X - r.MinX, r.MaxX - a.X, a.Y - r.MinY, r.MaxY - a.Y };
            for (int i = 0; i < 4; i++)
            {
                if (p[i] == 0)
                {
                    if (q[i] < 0) { return false; }
                    continue;
                }
                double t = q[i] / p[i];
                if (p[i] < 0)
                {
                    if (t > t1) { return false; }
                    if (t > t0) { t0 = t; }
                }
                else
                {
                    if (t < t0) { return false; }
                    if (t < t1) { t1 = t; }
                }
            }
            return true;
        }

        /// <summary>Even-odd point in polygon test.</summary>
        public static bool PointInPolygon(MapPoint p, IReadOnlyList<MapPoint> ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                MapPoint a = ring[i], b = ring[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        public static MapRect Bounds(IReadOnlyList<MapPoint> ring)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (MapPoint p in ring)
            {
                if (p.X < minX) { minX = p.X; }
                if (p.X > maxX) { maxX = p.X; }
                if (p.Y < minY) { minY = p.Y; }
                if (p.Y > maxY) { maxY = p.Y; }
            }
            return new MapRect(minX, minY, maxX, maxY);
        }

        private static double Side(MapPoint a, MapPoint b, MapPoint c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        private static bool OnSegment(MapPoint a, MapPoint b, MapPoint p)
        {
            return Math.Min(a.X, b.X) - 1e-9 <= p.X && p.X <= Math.Max(a.X, b.X) + 1e-9
                && Math.Min(a.Y, b.Y) - 1e-9 <= p.Y && p.Y <= Math.Max(a.Y, b.Y) + 1e-9;
        }

        /// <summary>Inclusive segment intersection (touching counts).</summary>
        public static bool SegmentsIntersect(MapPoint a, MapPoint b, MapPoint c, MapPoint d)
        {
            double d1 = Side(a, b, c), d2 = Side(a, b, d), d3 = Side(c, d, a), d4 = Side(c, d, b);
            if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
            {
                return true;
            }
            const double e = 1e-9;
            return (Math.Abs(d1) <= e && OnSegment(a, b, c)) || (Math.Abs(d2) <= e && OnSegment(a, b, d))
                || (Math.Abs(d3) <= e && OnSegment(c, d, a)) || (Math.Abs(d4) <= e && OnSegment(c, d, b));
        }

        /// <summary>True if two rings share area or touch: any edge pair intersects, or one contains the other.</summary>
        public static bool Overlap(IReadOnlyList<MapPoint> a, IReadOnlyList<MapPoint> b)
        {
            if (!Bounds(a).Intersects(Bounds(b)))
            {
                return false;
            }
            for (int i = 0; i < a.Count; i++)
            {
                MapPoint a0 = a[i], a1 = a[(i + 1) % a.Count];
                for (int j = 0; j < b.Count; j++)
                {
                    if (SegmentsIntersect(a0, a1, b[j], b[(j + 1) % b.Count])) { return true; }
                }
            }
            return PointInPolygon(a[0], b) || PointInPolygon(b[0], a);
        }

        /// <summary>True if no two non-adjacent edges of the ring intersect (O(n^2)).</summary>
        public static bool IsSimple(IReadOnlyList<MapPoint> ring)
        {
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                MapPoint a0 = ring[i], a1 = ring[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) { continue; }
                    if (SegmentsIntersect(a0, a1, ring[j], ring[(j + 1) % n])) { return false; }
                }
            }
            return true;
        }

        private static double DistanceToSegment(MapPoint p, MapPoint a, MapPoint b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            double t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
            return LineBuffer.Distance(p, new MapPoint(a.X + dx * t, a.Y + dy * t));
        }

        /// <summary>True if two rings overlap, contain one another, or their outlines come closer than <paramref name="tolerance"/> metres.</summary>
        public static bool WithinDistance(IReadOnlyList<MapPoint> a, IReadOnlyList<MapPoint> b, double tolerance)
        {
            if (!Bounds(a).Expand(tolerance).Intersects(Bounds(b)))
            {
                return false;
            }
            for (int i = 0; i < a.Count; i++)
            {
                MapPoint a0 = a[i], a1 = a[(i + 1) % a.Count];
                for (int j = 0; j < b.Count; j++)
                {
                    MapPoint b0 = b[j], b1 = b[(j + 1) % b.Count];
                    if (SegmentsIntersect(a0, a1, b0, b1)
                        || DistanceToSegment(a0, b0, b1) < tolerance || DistanceToSegment(a1, b0, b1) < tolerance
                        || DistanceToSegment(b0, a0, a1) < tolerance || DistanceToSegment(b1, a0, a1) < tolerance)
                    {
                        return true;
                    }
                }
            }
            return PointInPolygon(a[0], b) || PointInPolygon(b[0], a);
        }

        private static double Perimeter(MapRect r, MapPoint p)
        {
            double w = r.Width, h = r.Height;
            double db = Math.Abs(p.Y - r.MinY), dr = Math.Abs(p.X - r.MaxX), dt = Math.Abs(p.Y - r.MaxY), dl = Math.Abs(p.X - r.MinX);
            double m = Math.Min(Math.Min(db, dr), Math.Min(dt, dl));
            if (m == db) { return Math.Min(w, Math.Max(0, p.X - r.MinX)); }
            if (m == dr) { return w + Math.Min(h, Math.Max(0, p.Y - r.MinY)); }
            if (m == dt) { return w + h + Math.Min(w, Math.Max(0, r.MaxX - p.X)); }
            return 2 * w + h + Math.Min(h, Math.Max(0, r.MaxY - p.Y));
        }

        /// <summary>
        /// The rectangle minus a set of mutually disjoint simple counter-clockwise rings (water): the pieces of the
        /// rectangle outside all rings, each with its holes. Rings crossing the border are traced along it, so ground
        /// that ends at a river bank gets a proper outline (no hole touching the border). Empty if the rectangle lies
        /// inside a ring. On inconsistent input (touching rings) a problem is added and the whole rectangle is returned.
        /// </summary>
        public static List<MapPolygon> SubtractFromRect(MapRect rect, IReadOnlyList<IReadOnlyList<MapPoint>> rings, List<string> problems)
        {
            var chains = new List<List<MapPoint>>();
            var holes = new List<List<MapPoint>>();
            bool covered = false;
            foreach (IReadOnlyList<MapPoint> ring in rings)
            {
                int s = -1;
                for (int i = 0; i < ring.Count; i++)
                {
                    if (!rect.Contains(ring[i])) { s = i; break; }
                }
                if (s < 0)
                {
                    holes.Add(new List<MapPoint>(ring));
                    continue;
                }
                List<MapPoint> current = null;
                bool any = false;
                int n = ring.Count;
                for (int k = 0; k < n; k++)
                {
                    MapPoint a = ring[(s + k) % n], b = ring[(s + k + 1) % n];
                    if (!ClipSegment(a, b, rect, out double t0, out double t1))
                    {
                        continue;
                    }
                    any = true;
                    MapPoint pa = t0 <= 0 ? a : new MapPoint(a.X + (b.X - a.X) * t0, a.Y + (b.Y - a.Y) * t0);
                    MapPoint pb = t1 >= 1 ? b : new MapPoint(a.X + (b.X - a.X) * t1, a.Y + (b.Y - a.Y) * t1);
                    if (current == null || t0 > 0)
                    {
                        AddChain(chains, current);
                        current = new List<MapPoint> { pa };
                    }
                    current.Add(pb);
                    if (t1 < 1)
                    {
                        AddChain(chains, current);
                        current = null;
                    }
                }
                AddChain(chains, current);
                if (!any && PointInPolygon(new MapPoint(rect.CenterX, rect.CenterY), ring))
                {
                    covered = true;
                }
            }
            if (covered)
            {
                return new List<MapPolygon>();
            }

            var result = new List<MapPolygon>();
            if (chains.Count == 0)
            {
                result.Add(new MapPolygon(RectRing(rect)));
            }
            else if (!Trace(rect, chains, result))
            {
                problems?.Add("water outline could not be traced along the border of a chunk; the chunk keeps full ground");
                result.Clear();
                result.Add(new MapPolygon(RectRing(rect)));
                return result;
            }

            foreach (List<MapPoint> hole in holes)
            {
                MapPolygon owner = null;
                foreach (MapPolygon poly in result)
                {
                    if (PointInPolygon(hole[0], poly.Outer)) { owner = poly; break; }
                }
                if (owner == null)
                {
                    problems?.Add("water ring inside a chunk has no ground around it");
                    continue;
                }
                var cw = new List<MapPoint>(hole);
                if (MapRing.ComputeSignedArea(cw) > 0) { cw.Reverse(); }
                owner.Holes.Add(cw);
            }
            return result;
        }

        private static void AddChain(List<List<MapPoint>> chains, List<MapPoint> chain)
        {
            if (chain != null && chain.Count >= 2 && LineBuffer.Distance(chain[0], chain[chain.Count - 1]) > 1e-9)
            {
                chains.Add(chain);
            }
        }

        private static List<MapPoint> RectRing(MapRect r)
        {
            return new List<MapPoint>
            {
                new MapPoint(r.MinX, r.MinY), new MapPoint(r.MaxX, r.MinY),
                new MapPoint(r.MaxX, r.MaxY), new MapPoint(r.MinX, r.MaxY),
            };
        }

        /// <summary>
        /// Ground outlines: each water chain (entry E to exit X, water on its left) is walked backwards (X to E), then the
        /// border counter-clockwise from E to the next chain exit, and so on until the start is reached again.
        /// </summary>
        private static bool Trace(MapRect rect, List<List<MapPoint>> chains, List<MapPolygon> result)
        {
            int m = chains.Count;
            double total = 2 * (rect.Width + rect.Height);
            var tExit = new double[m];
            var tEntry = new double[m];
            for (int i = 0; i < m; i++)
            {
                tEntry[i] = Perimeter(rect, chains[i][0]);
                tExit[i] = Perimeter(rect, chains[i][chains[i].Count - 1]);
            }
            double[] cornerT = { 0, rect.Width, rect.Width + rect.Height, 2 * rect.Width + rect.Height };
            MapPoint[] corners = RectRing(rect).ToArray();
            var used = new bool[m];
            for (int c0 = 0; c0 < m; c0++)
            {
                if (used[c0]) { continue; }
                var outline = new List<MapPoint>();
                int c = c0;
                while (true)
                {
                    used[c] = true;
                    for (int i = chains[c].Count - 1; i >= 0; i--) { outline.Add(chains[c][i]); }
                    double tE = tEntry[c];
                    int next = -1;
                    double bestDelta = double.MaxValue;
                    for (int j = 0; j < m; j++)
                    {
                        double delta = ((tExit[j] - tE) % total + total) % total;
                        if (delta < bestDelta - 1e-9)
                        {
                            bestDelta = delta;
                            next = j;
                        }
                    }
                    var passed = new List<KeyValuePair<double, MapPoint>>();
                    for (int k = 0; k < 4; k++)
                    {
                        double delta = ((cornerT[k] - tE) % total + total) % total;
                        if (delta > 1e-9 && delta < bestDelta - 1e-9)
                        {
                            passed.Add(new KeyValuePair<double, MapPoint>(delta, corners[k]));
                        }
                    }
                    passed.Sort((a, b) => a.Key.CompareTo(b.Key));
                    foreach (KeyValuePair<double, MapPoint> kv in passed) { outline.Add(kv.Value); }
                    if (next == c0)
                    {
                        break;
                    }
                    if (next < 0 || used[next])
                    {
                        return false;
                    }
                    c = next;
                }
                if (MapRing.ComputeSignedArea(outline) < 0) { outline.Reverse(); }
                result.Add(new MapPolygon(outline));
            }
            return true;
        }
    }
}
