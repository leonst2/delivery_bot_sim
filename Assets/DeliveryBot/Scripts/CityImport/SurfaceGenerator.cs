using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// The fixed height order of the generated surfaces, in metres above map z = 0 (Unity Y = 0). Walkable surfaces
    /// overlap (a street over an area, a crosswalk over a street), so each gets its own level and its own collider and
    /// the topmost one carries the wheel. Slabs (sidewalks, islands) top out at <see cref="SlabTop"/>, a few millimetres
    /// above the crosswalk, so every drivable surface is level and the robot does not tilt on a border. Slabs lower than
    /// <see cref="MinCurbHeight"/> get no curb faces.
    /// </summary>
    public static class SurfaceHeights
    {
        public const double Ground = 0.0;
        public const double Water = -0.05;
        public const double Area = 0.001;
        public const double Street = 0.002;

        /// <summary>Tram bed: above the street it lies in, below every pedestrian surface (crosswalk, slabs).</summary>
        public const double TramBed = 0.0025;
        public const double Crosswalk = 0.003;
        public const double SlabTop = 0.004;

        /// <summary>Slabs with less height than this get no curb side faces (they would be degenerate slivers).</summary>
        public const double MinCurbHeight = 0.02;

        /// <summary>Height of a bridge railing above the deck (obstacle; T7 builds them from <see cref="SurfaceResult.Railings"/>).</summary>
        public const double RailingHeight = 1.0;

        /// <summary>Thickness of a raised deck and its ramps: the side faces reach this far below the top (not down to the ground, so streets under the deck stay open).</summary>
        public const double DeckThickness = 0.4;
    }

    /// <summary>Widths and tag rules of the generated surfaces (one place, so the table is easy to change).</summary>
    public static class SurfaceRules
    {
        public const double LaneWidth = 3.0;
        public const double SidewalkWidth = 2.0;
        public const double CrosswalkWidth = 3.0;

        /// <summary>Width of the tram bed (the tagged width is not used).</summary>
        public const double TramBedWidth = 3.0;

        /// <summary>Rail strip width and height above the bed (visual only, far below the 0.08 m obstacle band).</summary>
        public const double RailWidth = 0.06;
        public const double RailHeight = 0.04;

        /// <summary>Track gauge in metres when the way has no usable gauge tag (millimetres in OSM).</summary>
        public const double DefaultGauge = 1.435;

        /// <summary>A generated sidewalk strip sits this far beyond the street edge (strip centre = half width + 1.0).</summary>
        public const double StripGap = 1.0;

        /// <summary>Sample spacing and match distance when checking whether a generated strip duplicates a mapped sidewalk.</summary>
        public const double MappedSidewalkSampleStep = 4.0;
        public const double MappedSidewalkMatchDistance = 2.5;

        /// <summary>A branch counts for strip trimming only if sin(angle) to the street exceeds this; the strip stops short by half the branch width / sin(angle) (sin floored at 0.5) plus the margin.</summary>
        public const double JunctionMinSine = 0.3;
        public const double JunctionMinSineFloor = 0.5;
        public const double JunctionTrimMargin = 0.5;

        /// <summary>Sampling step of bridge railings along a deck edge.</summary>
        public const double RailingSampleStep = 2.0;

        /// <summary>Width of a street by highway value when neither width nor lanes is tagged.</summary>
        public static readonly IReadOnlyDictionary<string, double> StreetDefaults = new Dictionary<string, double>
        {
            { "motorway", 14 }, { "trunk", 12 }, { "primary", 10 }, { "secondary", 9 }, { "tertiary", 7 },
            { "residential", 6 }, { "unclassified", 6 }, { "living_street", 5 }, { "service", 4 },
            { "motorway_link", 6 }, { "trunk_link", 6 }, { "primary_link", 6 }, { "secondary_link", 5 },
            { "tertiary_link", 5 }, { "road", 6 }, { "track", 3 }, { "cycleway", 2.5 },
        };

        public const double StreetFallbackWidth = 6.0;

        /// <summary>Width of a waterway line by waterway value.</summary>
        public static readonly IReadOnlyDictionary<string, double> WaterwayDefaults = new Dictionary<string, double>
        {
            { "river", 12 }, { "canal", 8 }, { "stream", 3 }, { "ditch", 1.5 }, { "drain", 1.5 },
        };

        public const double WaterwayFallbackWidth = 2.0;

        /// <summary>Parses "6", "6.5", "6,5", "6 m". False for anything else.</summary>
        public static bool TryParseMetres(string text, out double metres)
        {
            metres = 0;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            string t = text.Trim();
            if (t.EndsWith("m", StringComparison.Ordinal)) { t = t.Substring(0, t.Length - 1).TrimEnd(); }
            t = t.Replace(',', '.');
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out metres) && metres > 0;
        }

        /// <summary>Street width: width tag, then lanes x 3.0 m, then the default of the highway value. Clamped to 1.5 to 40 m.</summary>
        public static double StreetWidth(OsmElement way)
        {
            double w;
            if (TryParseMetres(way.Tag("width"), out w))
            {
                return Math.Min(40.0, Math.Max(1.5, w));
            }
            if (int.TryParse(way.Tag("lanes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int lanes) && lanes > 0)
            {
                return Math.Min(40.0, Math.Max(1.5, lanes * LaneWidth));
            }
            string highway = way.Tag("highway");
            if (highway != null && StreetDefaults.TryGetValue(highway, out w))
            {
                return w;
            }
            return StreetFallbackWidth;
        }

        /// <summary>Width of a walkway line: tagged width within 1 to 12 m, otherwise 2.0 m.</summary>
        public static double SidewalkLineWidth(OsmElement way)
        {
            return TryParseMetres(way.Tag("width"), out double w) && w >= 1.0 && w <= 12.0 ? w : SidewalkWidth;
        }

        /// <summary>
        /// True if the street has a sidewalk on that side that is not mapped as its own way: sidewalk:left/right = yes,
        /// else sidewalk:both = yes, else sidewalk = both or the side. "separate", "no" and "none" mean none.
        /// </summary>
        public static bool HasSideSidewalk(OsmElement way, bool left)
        {
            string side = left ? "left" : "right";
            string v = way.Tag("sidewalk:" + side);
            if (v != null) { return v == "yes"; }
            v = way.Tag("sidewalk:both");
            if (v != null) { return v == "yes"; }
            v = way.Tag("sidewalk");
            return v == "both" || v == side;
        }

        /// <summary>A highway way on a bridge (bridge=* other than "no").</summary>
        public static bool IsBridge(OsmElement way)
        {
            string b = way.Tag("bridge");
            return b != null && b != "no";
        }
    }

    /// <summary>
    /// A vertical face of a raised slab (the curb): from <see cref="A"/> to <see cref="B"/>, between
    /// <see cref="BottomZ"/> and <see cref="TopZ"/>. The outside of the slab is on the right of the direction A to B
    /// (outer rings are counter-clockwise, hole rings clockwise), so the outward face normal is the right-hand normal.
    /// </summary>
    public readonly struct SideWall
    {
        public readonly MapPoint A;
        public readonly MapPoint B;
        public readonly double BottomZ;
        public readonly double TopZ;

        public SideWall(MapPoint a, MapPoint b, double bottomZ, double topZ)
        {
            A = a;
            B = b;
            BottomZ = bottomZ;
            TopZ = topZ;
        }
    }

    /// <summary>
    /// Height profile of a sloped piece (a ramp of a raised bridge): a polyline with a height per point. The height at any map
    /// point is the interpolated height of its nearest point on the polyline (ties: lowest segment index), so it is
    /// deterministic and needs no per-vertex storage; it stays valid when <c>CutByOutranking</c> replaces the mesh.
    /// </summary>
    public sealed class SlopeProfile
    {
        private readonly List<MapPoint> m_Points;
        private readonly List<double> m_Heights;

        public SlopeProfile(IReadOnlyList<MapPoint> points, IReadOnlyList<double> heights)
        {
            if (points.Count < 2 || points.Count != heights.Count)
            {
                throw new ArgumentException("a profile needs at least two points and one height per point");
            }
            m_Points = new List<MapPoint>(points);
            m_Heights = new List<double>(heights);
            MaxHeight = double.MinValue;
            MinHeight = double.MaxValue;
            foreach (double h in m_Heights)
            {
                MaxHeight = Math.Max(MaxHeight, h);
                MinHeight = Math.Min(MinHeight, h);
            }
        }

        public IReadOnlyList<MapPoint> Points => m_Points;
        public IReadOnlyList<double> Heights => m_Heights;
        public double MaxHeight { get; }
        public double MinHeight { get; }

        /// <summary>Interpolated height at the nearest point of the polyline.</summary>
        public double HeightAt(MapPoint p)
        {
            double bestDistance = double.MaxValue;
            double bestHeight = m_Heights[0];
            for (int i = 0; i + 1 < m_Points.Count; i++)
            {
                MapPoint a = m_Points[i], b = m_Points[i + 1];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double len2 = dx * dx + dy * dy;
                double t = len2 <= 1e-18 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
                double ex = p.X - (a.X + dx * t), ey = p.Y - (a.Y + dy * t);
                double d = ex * ex + ey * ey;
                if (d < bestDistance - 1e-12)
                {
                    bestDistance = d;
                    bestHeight = m_Heights[i] + (m_Heights[i + 1] - m_Heights[i]) * t;
                }
            }
            return bestHeight;
        }
    }

    /// <summary>
    /// One generated surface: a flat top at <see cref="TopHeight"/> (triangles in map coordinates), for slabs also side
    /// walls down to <see cref="BaseHeight"/>. Everything is in map coordinates (metres, doubles, x east, y north, z up);
    /// the Unity mesh is built from it in the importer.
    /// </summary>
    public sealed class SurfacePiece
    {
        public CityClass Class { get; set; }

        /// <summary>What produced it: "chunk-ground", "water", "street", "sidewalk-line", "sidewalk-area", "sidewalk-strip",
        /// "crossing-way", "crossing-node", "traffic-island", "area" (meadow / ground areas).</summary>
        public string Kind { get; set; }

        /// <summary>OSM surface=* tag (asphalt, paving_stones, ...) or null.</summary>
        public string Surface { get; set; }

        /// <summary>Crosswalks only: marked (a legal crossing) or not.</summary>
        public bool Marked { get; set; }

        /// <summary>Source element ("way/12"), or "ground" for the chunk ground. Generated strips use their street's key.</summary>
        public string OsmKey { get; set; }

        public double BaseHeight { get; set; }
        public double TopHeight { get; set; }

        /// <summary>False for water (no ground there: unknown in the occupancy map).</summary>
        public bool HasCollider { get; set; }

        /// <summary>A highway deck (bridge=*). It lies at street level like any street.</summary>
        public bool IsBridge { get; set; }

        /// <summary>Chunk (row, col, relative, see <see cref="ChunkGrid"/>) of the piece. Exact for chunk ground, the chunk of
        /// the bounds centre for all other pieces (they are not cut at chunk borders).</summary>
        public int Row { get; set; }
        public int Col { get; set; }

        public MapRect Bounds { get; set; }

        /// <summary>
        /// The cleaned outline (outer ring counter-clockwise, holes clockwise), already clipped to the section. It is the outline before the
        /// building cut: <see cref="Mesh"/> and <see cref="SideWalls"/> are cut by solid building footprints, and <see cref="Mesh"/> also by the
        /// surfaces that outrank this one (higher top, or a tie won by a different surface); this and <see cref="Bounds"/> are not.
        /// </summary>
        public MapPolygon Polygon { get; set; }

        /// <summary>The triangles of the top face (counter-clockwise seen from above, all at <see cref="TopHeight"/> unless <see cref="Slope"/> is set).</summary>
        public TriangleMesh Mesh { get; set; }

        /// <summary>
        /// Null for every flat piece. A ramp of a raised bridge carries its height profile here: the vertices of <see cref="Mesh"/>
        /// lie at the profile height, not at <see cref="TopHeight"/> (which is then the highest point), and the side faces follow it.
        /// </summary>
        public SlopeProfile Slope { get; set; }

        /// <summary>Curb faces; only for raised slabs. Edges on the section border are left out.</summary>
        public List<SideWall> SideWalls { get; } = new List<SideWall>();

        /// <summary>True if the ring could not be triangulated and the convex strip pieces were used (overlapping triangles).</summary>
        public bool UsedFallback { get; set; }

        public bool IsSlab => TopHeight > BaseHeight + 1e-9;
    }

    /// <summary>
    /// A railing along a bridge edge where the deck crosses water. Hook for T7: an obstacle (box per segment) of
    /// <see cref="SurfaceHeights.RailingHeight"/> on <see cref="DeckHeight"/>, polyline in map coordinates.
    /// </summary>
    public sealed class RailingLine
    {
        public string OsmKey { get; set; }
        public double DeckHeight { get; set; }
        public List<MapPoint> Points { get; } = new List<MapPoint>();
    }

    /// <summary>Output of <see cref="SurfaceGenerator.Generate"/>. Order is deterministic.</summary>
    public sealed class SurfaceResult
    {
        public List<SurfacePiece> Pieces { get; } = new List<SurfacePiece>();
        public List<RailingLine> Railings { get; } = new List<RailingLine>();

        /// <summary>Visual-only tram rails (kind "rail", class Tram): top mesh and side walls, no collider, no zone. Not part of <see cref="Pieces"/>.</summary>
        public List<SurfacePiece> Rails { get; } = new List<SurfacePiece>();

        /// <summary>Polygons that could not be triangulated (dropped) and other skipped input, one line each.</summary>
        public List<string> Problems { get; } = new List<string>();

        public int DroppedPolygons { get; set; }
        public int FallbackPieces { get; set; }

        public int Count(CityClass c)
        {
            int n = 0;
            foreach (SurfacePiece p in Pieces) { if (p.Class == c) { n++; } }
            return n;
        }

        public int TriangleCount
        {
            get
            {
                int n = 0;
                foreach (SurfacePiece p in Pieces) { n += p.Mesh.TriangleCount; }
                return n;
            }
        }
    }

    /// <summary>
    /// A set of counter-clockwise triangles (a footprint or a finished piece) that other geometry is cut against.
    /// Cutting works on convex fragments, so it needs no general polygon boolean: a triangle minus a triangle is at
    /// most three convex pieces. Used for surfaces and obstacles under buildings and for the barrier rank rule.
    /// </summary>
    public sealed class CutSet
    {
        /// <summary>Intersections smaller than this (m2) count as touching: nothing is cut.</summary>
        public const double MinOverlapArea = 1e-6;

        /// <summary>Fragments smaller than this (m2) are dropped.</summary>
        public const double MinFragmentArea = 1e-6;

        private const double WallEpsilon = 1e-6;

        private readonly List<MapPoint[]> triangles = new List<MapPoint[]>();
        private readonly List<MapRect> bounds = new List<MapRect>();
        private MapRect all;

        public int Count => triangles.Count;

        public MapRect All => all;

        public static CutSet FromMesh(TriangleMesh mesh)
        {
            var set = new CutSet();
            set.AddMesh(mesh);
            return set;
        }

        /// <summary>Clips the polygon to the section, triangulates it (holes stay open) and returns its triangles. Null if nothing usable remains.</summary>
        public static CutSet FromPolygon(MapPolygon polygon, MapRect section)
        {
            List<MapPoint> outer = PolygonClip.ClipToRect(polygon.Outer, section);
            List<MapPoint> cleaned = outer.Count >= 3 ? Triangulator.CleanRing(outer, true) : null;
            if (cleaned == null)
            {
                return null;
            }
            var poly = new MapPolygon(cleaned);
            foreach (List<MapPoint> hole in polygon.Holes)
            {
                bool inside = true;
                foreach (MapPoint p in hole) { if (!section.Contains(p)) { inside = false; break; } }
                List<MapPoint> h = inside ? Triangulator.CleanRing(hole, false) : null;
                if (h != null) { poly.Holes.Add(h); }
            }
            TriangleMesh mesh = Triangulator.Triangulate(poly);
            return mesh.Success ? FromMesh(mesh) : null;
        }

        public void AddMesh(TriangleMesh mesh)
        {
            for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
            {
                Add(mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]);
            }
        }

        public void Add(CutSet other)
        {
            for (int i = 0; i < other.triangles.Count; i++)
            {
                MapPoint[] t = other.triangles[i];
                Add(t[0], t[1], t[2]);
            }
        }

        private void Add(MapPoint a, MapPoint b, MapPoint c)
        {
            double area = Cross(a, b, c) * 0.5;
            if (Math.Abs(area) < 1e-9)
            {
                return;
            }
            MapPoint[] t = area > 0 ? new[] { a, b, c } : new[] { a, c, b };
            MapRect r = PolygonClip.Bounds(t);
            all = triangles.Count == 0 ? r : new MapRect(Math.Min(all.MinX, r.MinX), Math.Min(all.MinY, r.MinY),
                Math.Max(all.MaxX, r.MaxX), Math.Max(all.MaxY, r.MaxY));
            triangles.Add(t);
            bounds.Add(r);
        }

        private static double Cross(MapPoint a, MapPoint b, MapPoint c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        public static double Area(IReadOnlyList<MapPoint> ring)
        {
            double a = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                MapPoint p = ring[i], q = ring[(i + 1) % ring.Count];
                a += p.X * q.Y - q.X * p.Y;
            }
            return a * 0.5;
        }

        public static double MeshArea(TriangleMesh mesh)
        {
            double a = 0;
            for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
            {
                a += Math.Abs(Cross(mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]])) * 0.5;
            }
            return a;
        }

        /// <summary>Keeps the part of a convex ring on the left (inside) or right of the directed line a to b.</summary>
        private static List<MapPoint> ClipHalf(List<MapPoint> poly, MapPoint a, MapPoint b, bool keepLeft)
        {
            var result = new List<MapPoint>(poly.Count + 2);
            double sign = keepLeft ? 1.0 : -1.0;
            for (int i = 0; i < poly.Count; i++)
            {
                MapPoint p = poly[i], q = poly[(i + 1) % poly.Count];
                double dp = sign * Cross(a, b, p);
                double dq = sign * Cross(a, b, q);
                if (dp >= 0) { result.Add(p); }
                if ((dp > 0 && dq < 0) || (dp < 0 && dq > 0))
                {
                    double t = dp / (dp - dq);
                    result.Add(new MapPoint(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t));
                }
            }
            return result;
        }

        private static List<MapPoint> Intersect(List<MapPoint> convex, MapPoint[] tri)
        {
            List<MapPoint> cur = convex;
            for (int e = 0; e < 3 && cur.Count >= 3; e++)
            {
                cur = ClipHalf(cur, tri[e], tri[(e + 1) % 3], true);
            }
            return cur;
        }

        /// <summary>Area of a convex counter-clockwise ring that lies inside the set (triangles do not overlap each other).</summary>
        public double OverlapArea(IReadOnlyList<MapPoint> convexCcw)
        {
            if (triangles.Count == 0) { return 0; }
            MapRect rb = PolygonClip.Bounds(convexCcw);
            if (!rb.Intersects(all)) { return 0; }
            var ring = new List<MapPoint>(convexCcw);
            double sum = 0;
            for (int k = 0; k < triangles.Count; k++)
            {
                if (!rb.Intersects(bounds[k])) { continue; }
                List<MapPoint> part = Intersect(ring, triangles[k]);
                if (part.Count >= 3) { sum += Math.Abs(Area(part)); }
            }
            return sum;
        }

        /// <summary>Area of a mesh that lies inside the set.</summary>
        public double OverlapArea(TriangleMesh mesh)
        {
            double sum = 0;
            for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
            {
                var tri = new List<MapPoint> { mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]] };
                if (Area(tri) < 0) { tri.Reverse(); }
                sum += OverlapArea(tri);
            }
            return sum;
        }

        /// <summary>Distance from a point to the set (0 inside). Only searches triangles within <paramref name="max"/>; returns max if none is closer.</summary>
        public double Distance(MapPoint p, double max)
        {
            double best = max;
            var probe = new MapRect(p.X - max, p.Y - max, p.X + max, p.Y + max);
            for (int k = 0; k < triangles.Count; k++)
            {
                if (!probe.Intersects(bounds[k])) { continue; }
                MapPoint[] t = triangles[k];
                if (Cross(t[0], t[1], p) >= 0 && Cross(t[1], t[2], p) >= 0 && Cross(t[2], t[0], p) >= 0) { return 0; }
                for (int e = 0; e < 3; e++)
                {
                    best = Math.Min(best, SegmentDistance(p, t[e], t[(e + 1) % 3]));
                }
            }
            return best;
        }

        private static double SegmentDistance(MapPoint p, MapPoint a, MapPoint b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            double t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
            return LineBuffer.Distance(p, new MapPoint(a.X + dx * t, a.Y + dy * t));
        }

        /// <summary>
        /// The mesh minus the set. Returns null if nothing overlaps (the mesh stays as it is), else a new mesh (empty
        /// if everything is covered). Fragments are convex, fan-triangulated counter-clockwise.
        /// </summary>
        public TriangleMesh CutMesh(TriangleMesh mesh)
        {
            if (triangles.Count == 0 || mesh.Indices.Count == 0)
            {
                return null;
            }
            var polys = new List<List<MapPoint>>();
            var rects = new List<MapRect>();
            MapRect mb = PolygonClip.Bounds(mesh.Vertices);
            if (!mb.Intersects(all))
            {
                return null;
            }
            for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
            {
                var tri = new List<MapPoint> { mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]] };
                if (Area(tri) < 0) { tri.Reverse(); }
                polys.Add(tri);
                rects.Add(PolygonClip.Bounds(tri));
            }
            bool changed = false;
            for (int k = 0; k < triangles.Count; k++)
            {
                MapPoint[] cutter = triangles[k];
                MapRect cb = bounds[k];
                var nextPolys = new List<List<MapPoint>>(polys.Count + 2);
                var nextRects = new List<MapRect>(polys.Count + 2);
                for (int i = 0; i < polys.Count; i++)
                {
                    List<MapPoint> poly = polys[i];
                    if (!rects[i].Intersects(cb))
                    {
                        nextPolys.Add(poly);
                        nextRects.Add(rects[i]);
                        continue;
                    }
                    List<MapPoint> inter = Intersect(poly, cutter);
                    if (inter.Count < 3 || Math.Abs(Area(inter)) < MinOverlapArea)
                    {
                        nextPolys.Add(poly);
                        nextRects.Add(rects[i]);
                        continue;
                    }
                    changed = true;
                    List<MapPoint> remaining = poly;
                    for (int e = 0; e < 3 && remaining.Count >= 3; e++)
                    {
                        List<MapPoint> outside = ClipHalf(remaining, cutter[e], cutter[(e + 1) % 3], false);
                        if (outside.Count >= 3 && Math.Abs(Area(outside)) >= MinFragmentArea)
                        {
                            nextPolys.Add(outside);
                            nextRects.Add(PolygonClip.Bounds(outside));
                        }
                        remaining = ClipHalf(remaining, cutter[e], cutter[(e + 1) % 3], true);
                    }
                }
                polys = nextPolys;
                rects = nextRects;
            }
            if (!changed)
            {
                return null;
            }
            var result = new TriangleMesh { Success = true };
            foreach (List<MapPoint> poly in polys)
            {
                if (poly.Count < 3 || Area(poly) < MinFragmentArea) { continue; }
                int first = result.Vertices.Count;
                result.Vertices.AddRange(poly);
                for (int i = 1; i + 1 < poly.Count; i++)
                {
                    result.Indices.Add(first);
                    result.Indices.Add(first + i);
                    result.Indices.Add(first + i + 1);
                }
            }
            return result;
        }

        /// <summary>The wall segments minus the parts strictly inside the set. Walls along the set's border stay.</summary>
        public List<SideWall> CutWalls(IReadOnlyList<SideWall> walls, out bool changed)
        {
            changed = false;
            var result = new List<SideWall>(walls.Count);
            foreach (SideWall w in walls)
            {
                MapRect wb = PolygonClip.Bounds(new[] { w.A, w.B });
                if (triangles.Count == 0 || !wb.Intersects(all))
                {
                    result.Add(w);
                    continue;
                }
                var kept = new List<double[]> { new[] { 0.0, 1.0 } };
                double dx = w.B.X - w.A.X, dy = w.B.Y - w.A.Y;
                for (int k = 0; k < triangles.Count && kept.Count > 0; k++)
                {
                    if (!wb.Intersects(bounds[k])) { continue; }
                    if (!InsideInterval(w.A, dx, dy, triangles[k], out double lo, out double hi)) { continue; }
                    var next = new List<double[]>(kept.Count + 1);
                    foreach (double[] iv in kept)
                    {
                        if (hi <= iv[0] || lo >= iv[1]) { next.Add(iv); continue; }
                        if (lo > iv[0]) { next.Add(new[] { iv[0], lo }); }
                        if (hi < iv[1]) { next.Add(new[] { hi, iv[1] }); }
                    }
                    kept = next;
                }
                if (kept.Count == 1 && kept[0][0] == 0.0 && kept[0][1] == 1.0)
                {
                    result.Add(w);
                    continue;
                }
                changed = true;
                double len = Math.Sqrt(dx * dx + dy * dy);
                foreach (double[] iv in kept)
                {
                    if ((iv[1] - iv[0]) * len <= WallEpsilon) { continue; }
                    MapPoint a = iv[0] == 0.0 ? w.A : new MapPoint(w.A.X + dx * iv[0], w.A.Y + dy * iv[0]);
                    MapPoint b = iv[1] == 1.0 ? w.B : new MapPoint(w.A.X + dx * iv[1], w.A.Y + dy * iv[1]);
                    result.Add(new SideWall(a, b, w.BottomZ, w.TopZ));
                }
            }
            return result;
        }

        /// <summary>Parameter interval of the segment a + t d that is strictly inside the counter-clockwise triangle (a segment parallel to an edge and within 1 micrometre of it counts as outside).</summary>
        private static bool InsideInterval(MapPoint a, double dx, double dy, MapPoint[] tri, out double lo, out double hi)
        {
            lo = 0;
            hi = 1;
            for (int e = 0; e < 3; e++)
            {
                MapPoint p = tri[e], q = tri[(e + 1) % 3];
                double ex = q.X - p.X, ey = q.Y - p.Y;
                double elen = Math.Sqrt(ex * ex + ey * ey);
                double num = ex * (a.Y - p.Y) - ey * (a.X - p.X);
                double den = ex * dy - ey * dx;
                if (Math.Abs(den) < 1e-12)
                {
                    // Parallel to the edge: inside only if clearly on the inner side; a wall along the border stays.
                    if (num <= WallEpsilon * elen) { return false; }
                    continue;
                }
                double t = -num / den;
                if (den > 0) { lo = Math.Max(lo, t); } else { hi = Math.Min(hi, t); }
                if (hi <= lo) { return false; }
            }
            return hi > lo;
        }
    }

    /// <summary>Which buildings are solid footprints for the overlap rules, shared by surfaces and obstacles.</summary>
    public static class BuildingFootprintRule
    {
        /// <summary>
        /// True for a building that has a wall in the 0.08 to 0.6 m band (as <see cref="ObstacleGenerator"/> builds a fill slab for
        /// it): a real building (not building:part only, not roof, not bridge) whose base is below the band top.
        /// </summary>
        public static bool IsSolid(OsmElement element)
        {
            string building = element.Tag("building");
            bool hasBuilding = building != null && building != "no";
            string part = element.Tag("building:part");
            if (!hasBuilding && part != null && part != "no" && part != "roof") { return false; }
            if (building == "bridge" || building == "roof" || part == "roof") { return false; }
            if (element is OsmNode) { return false; }
            double top = ObstacleRules.BuildingHeight(element, out string source);
            double baseZ = ObstacleRules.BuildingBase(element);
            if (baseZ >= top) { baseZ = 0; }
            return baseZ < ObstacleRules.ObstacleBandTop;
        }
    }

    /// <summary>
    /// Builds the walkable and drivable surfaces from a classified OSM snapshot, in map coordinates, without Unity
    /// objects. Only the area of interest (the section bbox of the grid) is generated: lines are clipped to it (plus
    /// the stroke margin) and polygons are cut at its border, so far-away way nodes make no geometry. Elements of
    /// class Ignored, Unclassified, Building, Vegetation, Barrier, Furniture, Steps and Bridge outlines produce
    /// nothing here (T7 handles obstacles). Tram ways make a 3 m bed (class Tram, kind "tram", collider, below every
    /// pedestrian surface) and two visual rails; Tram nodes (crossings) and tunnel ways make nothing.
    /// <para>Heights, widths and tag rules are in <see cref="SurfaceHeights"/> and <see cref="SurfaceRules"/>.
    /// Water islands (inner rings of water multipolygons) are not modelled: they count as water and are reported.
    /// Ground is the only surface cut at chunk borders; water polygons are cut out of it as holes (disjoint water
    /// only: a water shape that overlaps an earlier one is not cut out and reported). Pieces are produced in a fixed
    /// order: ground by chunk (row, col), water, areas, sidewalks, streets, tram beds (then rails, in
    /// <see cref="SurfaceResult.Rails"/>), strips, crosswalks, each in element order
    /// (nodes, ways, relations, ascending id).</para>
    /// </summary>
    public static class SurfaceGenerator
    {
        /// <param name="bridgeOverrides">The "bridges" section of overrides.json (may be null: no override, today's output).</param>
        public static SurfaceResult Generate(OsmData data, CityClassification classification, GeoProjection projection, ChunkGrid grid,
            BridgeOverrides bridgeOverrides = null)
        {
            return new Builder(data, classification, projection, grid, bridgeOverrides).Run();
        }

        private sealed class StreetInfo
        {
            public OsmWay Way;
            public List<MapPoint> Points = new List<MapPoint>();
            public List<long> NodeIds = new List<long>();
            public double Width;
        }

        private struct Spec
        {
            public CityClass Class;
            public string Kind;
            public string Key;
            public string Surface;
            public bool Marked;
            public double Base;
            public double Top;
            public bool Collider;
            public bool Bridge;
        }

        private sealed class CuttingRegion
        {
            public string Key;
            public List<MapPoint> Ring;
            public MapRect Bounds;
            public double Depth;
        }

        /// <summary>One stretch of an approach way: a ramp with its profile, or (profile null) the remainder at grade.</summary>
        private sealed class RampPart
        {
            public List<MapPoint> Line;
            public SlopeProfile Profile;
        }

        private sealed class Shape
        {
            public string Key;
            public List<MapPoint> Ring;
            public MapRect Bounds;
        }

        private sealed class Builder
        {
            private readonly OsmData data;
            private readonly CityClassification cls;
            private readonly GeoProjection projection;
            private readonly ChunkGrid grid;
            private readonly MapRect section;
            private readonly SurfaceResult result = new SurfaceResult();
            private readonly Dictionary<long, MapPoint> nodePoints = new Dictionary<long, MapPoint>();

            private readonly List<StreetInfo> streets = new List<StreetInfo>();
            private readonly Dictionary<long, List<KeyValuePair<StreetInfo, int>>> streetsByNode =
                new Dictionary<long, List<KeyValuePair<StreetInfo, int>>>();
            private readonly HashSet<long> crossingWayNodes = new HashSet<long>();
            private readonly List<KeyValuePair<MapPoint, MapPoint>> mappedSidewalkSegments = new List<KeyValuePair<MapPoint, MapPoint>>();
            private readonly List<Shape> acceptedWater = new List<Shape>();
            private readonly List<Shape> allWater = new List<Shape>();

            // Cuttings (bridges the model marks as cutting, with a usable outline): the outline is cut out of the chunk ground,
            // gets a floor at -depth, and every non-deck line piece inside it is lowered by the depth. Empty for flat and
            // water-only bridges, so those keep today's output.
            private readonly List<CuttingRegion> cuttings = new List<CuttingRegion>();
            private readonly HashSet<string> cuttingDeckKeys = new HashSet<string>(StringComparer.Ordinal);

            // Bridge decks collected while building (key, centre line clipped, width, deck height) for railings.
            private readonly List<KeyValuePair<string, KeyValuePair<List<MapPoint>, double>>> bridgeDecks =
                new List<KeyValuePair<string, KeyValuePair<List<MapPoint>, double>>>();

            // Raised bridges (override only): deck way key -> deck top; approach way key -> its stretches (ramp and grade remainder).
            // Empty without a raised override, so those maps keep today's output.
            private readonly BridgeOverrides bridgeOverrides;
            private BridgeModel bridgeModel = BridgeModel.Empty;
            private readonly Dictionary<string, double> raisedDeckTops = new Dictionary<string, double>(StringComparer.Ordinal);
            private readonly Dictionary<string, List<RampPart>> rampParts = new Dictionary<string, List<RampPart>>(StringComparer.Ordinal);

            public Builder(OsmData data, CityClassification cls, GeoProjection projection, ChunkGrid grid, BridgeOverrides bridgeOverrides)
            {
                this.bridgeOverrides = bridgeOverrides;
                this.data = data;
                this.cls = cls;
                this.projection = projection;
                this.grid = grid;
                section = grid.Section;
            }

            public SurfaceResult Run()
            {
                CollectCrossingWayNodes();
                CollectStreets();
                BuildWater();
                BuildBridgeModel();
                BuildCuttings();
                BuildRaised();
                BuildGround();
                BuildCuttingFloors();
                BuildAreas();
                BuildSidewalkLines();
                BuildStreets();
                BuildTramBeds();
                BuildStrips();
                BuildCrosswalks();
                BuildRailings();
                CutByBuildings();
                CutByOutranking();
                return result;
            }

            // ------------------------------------------------------------------ geometry access

            private bool Node(long id, out MapPoint p)
            {
                if (nodePoints.TryGetValue(id, out p))
                {
                    return true;
                }
                if (!data.TryGetNode(id, out OsmNode node))
                {
                    return false;
                }
                p = projection.ToMap(node.Lat, node.Lon);
                nodePoints[id] = p;
                return true;
            }

            private void WayPoints(OsmWay way, List<MapPoint> points, List<long> ids)
            {
                foreach (long id in way.NodeIds)
                {
                    if (Node(id, out MapPoint p))
                    {
                        points.Add(p);
                        ids?.Add(id);
                    }
                }
            }

            private List<MapPoint> WayLine(OsmWay way)
            {
                var points = new List<MapPoint>(way.NodeIds.Count);
                WayPoints(way, points, null);
                return points;
            }

            private static bool IsAreaLike(OsmWay way)
            {
                return way.IsClosed && (way.Tag("area") == "yes" || way.Tag("area:highway") != null
                    || way.Tag("highway") == "platform" || way.Tag("railway") == "platform"
                    || way.Tag("public_transport") == "platform");
            }

            private List<MapPolygon> RelationPolygons(OsmRelation relation)
            {
                var polygons = new List<MapPolygon>();
                if (relation.Tag("type") != "multipolygon")
                {
                    return polygons;
                }
                RingSet rings = RingAssembler.Assemble(data, relation, projection);
                foreach (string problem in rings.Problems) { result.Problems.Add(problem); }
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
                    polygons.Add(polygon);
                }
                return polygons;
            }

            // ------------------------------------------------------------------ piece creation

            private void AddPolygon(MapPolygon polygon, Spec spec, string surface, bool alreadyClipped,
                IReadOnlyList<MapPoint> fallbackLine = null, double fallbackWidth = 0, SlopeProfile slope = null)
            {
                MapPolygon poly = polygon;
                if (!alreadyClipped)
                {
                    List<MapPoint> outer = PolygonClip.ClipToRect(polygon.Outer, section);
                    List<MapPoint> cleaned = outer.Count >= 3 ? Triangulator.CleanRing(outer, true) : null;
                    if (cleaned == null)
                    {
                        return;     // outside the section or no area left
                    }
                    poly = new MapPolygon(cleaned);
                    foreach (List<MapPoint> hole in polygon.Holes)
                    {
                        bool inside = true;
                        bool outside = true;
                        foreach (MapPoint p in hole)
                        {
                            if (section.Contains(p)) { outside = false; } else { inside = false; }
                        }
                        if (inside)
                        {
                            poly.Holes.Add(hole);
                        }
                        else if (!outside)
                        {
                            result.Problems.Add(spec.Key + ": a hole crosses the section border and was dropped");
                        }
                    }

                    if (grid.Mask != null)
                    {
                        List<List<MapPoint>> maskPieces = grid.Mask.ClipPolygon(poly.Outer, out bool cutByMask);
                        if (maskPieces.Count == 0)
                        {
                            return;     // outside the area mask
                        }
                        if (cutByMask)
                        {
                            AddMasked(poly, maskPieces, spec, surface, fallbackLine, fallbackWidth, slope);
                            return;
                        }
                    }
                }

                AddPiece(poly, spec, surface, fallbackLine, fallbackWidth, slope, false);
            }

            /// <summary>
            /// A polygon that the area mask cut: one piece per mask rectangle it overlaps, in the mask's fixed order. A hole goes to
            /// the piece that holds it whole; a hole that crosses the mask border or a seam is dropped with a problem line, like a hole
            /// that crosses the section border. Edges on the cut get no curb wall (<see cref="AddPiece"/>).
            /// </summary>
            private void AddMasked(MapPolygon poly, List<List<MapPoint>> maskPieces, Spec spec, string surface,
                IReadOnlyList<MapPoint> fallbackLine, double fallbackWidth, SlopeProfile slope)
            {
                var polys = new List<MapPolygon>(maskPieces.Count);
                foreach (List<MapPoint> ring in maskPieces)
                {
                    List<MapPoint> cleaned = Triangulator.CleanRing(ring, true);
                    if (cleaned != null) { polys.Add(new MapPolygon(cleaned)); }
                }
                foreach (List<MapPoint> hole in poly.Holes)
                {
                    List<List<MapPoint>> holeParts = grid.Mask.ClipPolygon(hole, out bool holeClipped);
                    if (holeParts.Count == 0)
                    {
                        continue;       // the hole lies outside the area
                    }
                    bool placed = false;
                    if (!holeClipped)
                    {
                        foreach (MapPolygon mp in polys)
                        {
                            bool all = true;
                            foreach (MapPoint p in hole) { if (!PolygonClip.PointInPolygon(p, mp.Outer)) { all = false; break; } }
                            if (all) { mp.Holes.Add(hole); placed = true; break; }
                        }
                    }
                    if (!placed)
                    {
                        result.Problems.Add(spec.Key + ": a hole crosses the mask border and was dropped");
                    }
                }
                foreach (MapPolygon mp in polys)
                {
                    AddPiece(mp, spec, surface, fallbackLine, fallbackWidth, slope, true);
                }
            }

            private void AddPiece(MapPolygon poly, Spec spec, string surface, IReadOnlyList<MapPoint> fallbackLine,
                double fallbackWidth, SlopeProfile slope, bool maskCut)
            {
                TriangleMesh mesh = Triangulator.Triangulate(poly);
                bool fallback = false;
                if (!mesh.Success && fallbackLine != null)
                {
                    List<List<MapPoint>> pieces = LineBuffer.BufferPieces(fallbackLine, fallbackWidth);
                    var fan = new TriangleMesh();
                    if (pieces != null)
                    {
                        foreach (List<MapPoint> piece in pieces)
                        {
                            List<MapPoint> clipped = PolygonClip.ClipToRect(piece, section);
                            if (maskCut && clipped.Count >= 3)
                            {
                                // Keep the fan inside this mask piece's box, so neighbouring pieces do not overlap.
                                clipped = PolygonClip.ClipToRect(clipped, PolygonClip.Bounds(poly.Outer));
                            }
                            if (clipped.Count >= 3) { Triangulator.AppendConvexFan(clipped, fan); }
                        }
                    }
                    if (fan.Indices.Count > 0)
                    {
                        fan.Success = true;
                        mesh = fan;
                        fallback = true;
                        result.FallbackPieces++;
                    }
                }
                if (!mesh.Success)
                {
                    result.DroppedPolygons++;
                    result.Problems.Add(spec.Key + " (" + spec.Kind + "): dropped, " + mesh.Problem);
                    return;
                }

                var piece0 = new SurfacePiece
                {
                    Class = spec.Class,
                    Kind = spec.Kind,
                    Surface = surface,
                    Marked = spec.Marked,
                    OsmKey = spec.Key,
                    BaseHeight = spec.Base,
                    TopHeight = spec.Top,
                    HasCollider = spec.Collider,
                    IsBridge = spec.Bridge,
                    Polygon = poly,
                    Mesh = mesh,
                    UsedFallback = fallback,
                    Slope = slope,
                    Bounds = PolygonClip.Bounds(poly.Outer),
                };
                grid.ChunkOf(piece0.Bounds.CenterX, piece0.Bounds.CenterY, out int row, out int col);
                piece0.Row = row;
                piece0.Col = col;
                if (piece0.IsSlab && spec.Top - spec.Base >= SurfaceHeights.MinCurbHeight)
                {
                    AddWalls(piece0.SideWalls, poly.Outer, spec.Base, spec.Top, maskCut);
                    foreach (List<MapPoint> hole in poly.Holes) { AddWalls(piece0.SideWalls, hole, spec.Base, spec.Top, false); }
                }
                (spec.Kind == "rail" ? result.Rails : result.Pieces).Add(piece0);
            }

            private void AddWalls(List<SideWall> walls, List<MapPoint> ring, double bottom, double top, bool maskCut)
            {
                const double e = 1e-6;
                for (int i = 0; i < ring.Count; i++)
                {
                    MapPoint a = ring[i], b = ring[(i + 1) % ring.Count];
                    bool onBorder = (Math.Abs(a.X - section.MinX) < e && Math.Abs(b.X - section.MinX) < e)
                        || (Math.Abs(a.X - section.MaxX) < e && Math.Abs(b.X - section.MaxX) < e)
                        || (Math.Abs(a.Y - section.MinY) < e && Math.Abs(b.Y - section.MinY) < e)
                        || (Math.Abs(a.Y - section.MaxY) < e && Math.Abs(b.Y - section.MaxY) < e);
                    if (!onBorder && maskCut && grid.Mask.IsOnMaskCut(a, b))
                    {
                        onBorder = true;
                    }
                    if (!onBorder && LineBuffer.Distance(a, b) > 1e-6)
                    {
                        walls.Add(new SideWall(a, b, bottom, top));
                    }
                }
            }

            /// <summary>Buffers every part of a line that lies in the section (plus the stroke margin) and adds it.</summary>
            private void AddBuffered(IReadOnlyList<MapPoint> line, double width, Spec spec, string surface)
            {
                if ((raisedDeckTops.Count > 0 || rampParts.Count > 0) && (spec.Kind == "street" || spec.Kind == "sidewalk-line"))
                {
                    if (raisedDeckTops.TryGetValue(spec.Key, out double deckTop))
                    {
                        spec.Top = deckTop;
                        spec.Base = Math.Max(spec.Base, deckTop - SurfaceHeights.DeckThickness);
                    }
                    else if (rampParts.TryGetValue(spec.Key, out List<RampPart> parts))
                    {
                        foreach (RampPart part in parts)
                        {
                            Spec partSpec = spec;
                            if (part.Profile != null) { partSpec.Top = part.Profile.MaxHeight; }
                            AddBufferedCore(part.Line, width, partSpec, surface, part.Profile);
                        }
                        return;
                    }
                }
                AddBufferedCore(line, width, spec, surface, null);
            }

            private void AddBufferedCore(IReadOnlyList<MapPoint> line, double width, Spec spec, string surface, SlopeProfile slope)
            {
                foreach (List<MapPoint> part in LineBuffer.ClipPolyline(line, section.Expand(width * 0.5 + 1.0)))
                {
                    if (cuttings.Count > 0 && slope == null && !spec.Bridge && !cuttingDeckKeys.Contains(spec.Key))
                    {
                        List<KeyValuePair<List<MapPoint>, CuttingRegion>> runs = SplitByCuttings(part);
                        if (runs != null)
                        {
                            foreach (KeyValuePair<List<MapPoint>, CuttingRegion> run in runs)
                            {
                                Spec runSpec = spec;
                                if (run.Value != null)
                                {
                                    runSpec.Base -= run.Value.Depth;
                                    runSpec.Top -= run.Value.Depth;
                                }
                                List<MapPoint> runRing = LineBuffer.Buffer(run.Key, width);
                                if (runRing != null)
                                {
                                    AddPolygon(new MapPolygon(runRing), runSpec, surface, false, run.Key, width);
                                }
                            }
                            continue;
                        }
                    }
                    List<MapPoint> ring = LineBuffer.Buffer(part, width);
                    if (ring == null)
                    {
                        continue;
                    }
                    AddPolygon(new MapPolygon(ring), spec, surface, false, part, width, slope);
                    if (spec.Bridge)
                    {
                        bridgeDecks.Add(new KeyValuePair<string, KeyValuePair<List<MapPoint>, double>>(
                            spec.Key, new KeyValuePair<List<MapPoint>, double>(part, width)));
                    }
                }
            }

            // ------------------------------------------------------------------ collection passes

            private void CollectCrossingWayNodes()
            {
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class == CityClass.Crosswalk && ce.Element is OsmWay way)
                    {
                        foreach (long id in way.NodeIds) { crossingWayNodes.Add(id); }
                    }
                }
            }

            private void CollectStreets()
            {
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class != CityClass.Street || !(ce.Element is OsmWay way))
                    {
                        continue;
                    }
                    var info = new StreetInfo { Way = way, Width = SurfaceRules.StreetWidth(way) };
                    WayPoints(way, info.Points, info.NodeIds);
                    if (info.Points.Count < 2)
                    {
                        continue;
                    }
                    streets.Add(info);
                    for (int i = 0; i < info.NodeIds.Count; i++)
                    {
                        if (!streetsByNode.TryGetValue(info.NodeIds[i], out List<KeyValuePair<StreetInfo, int>> list))
                        {
                            list = new List<KeyValuePair<StreetInfo, int>>();
                            streetsByNode[info.NodeIds[i]] = list;
                        }
                        list.Add(new KeyValuePair<StreetInfo, int>(info, i));
                    }
                }
            }

            // ------------------------------------------------------------------ water and ground

            private static bool IsWaterArea(OsmWay way)
            {
                string waterway = way.Tag("waterway");
                if (waterway == "riverbank" || waterway == "dock")
                {
                    return true;
                }
                return way.IsClosed && (waterway == null || way.Tag("area") == "yes");
            }

            private void BuildWater()
            {
                var lineGroups = new SortedDictionary<string, List<List<long>>>(StringComparer.Ordinal);
                var groupWays = new Dictionary<string, List<OsmWay>>();
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class != CityClass.Water)
                    {
                        continue;
                    }
                    if (ce.Element is OsmWay way)
                    {
                        if (IsWaterArea(way))
                        {
                            MapRing ring = RingAssembler.FromClosedWay(data, way, projection);
                            if (ring != null) { AddWaterShape(way.Key, new List<MapPoint>(ring.Points)); }
                        }
                        else if (way.Tag("waterway") != null && way.NodeIds.Count >= 2)
                        {
                            string kind = way.Tag("waterway");
                            if (!lineGroups.TryGetValue(kind, out List<List<long>> segments))
                            {
                                segments = new List<List<long>>();
                                lineGroups[kind] = segments;
                                groupWays[kind] = new List<OsmWay>();
                            }
                            segments.Add(new List<long>(way.NodeIds));
                            groupWays[kind].Add(way);
                        }
                    }
                    else if (ce.Element is OsmRelation relation && relation.Tag("type") == "multipolygon")
                    {
                        foreach (MapPolygon polygon in RelationPolygons(relation))
                        {
                            // Limitation: inner rings (islands in the water) are not modelled; the island is water too.
                            if (polygon.Holes.Count > 0)
                            {
                                result.Problems.Add(relation.Key + ": " + polygon.Holes.Count + " inner ring(s) (islands) of the water polygon ignored");
                            }
                            AddWaterShape(relation.Key, polygon.Outer);
                        }
                    }
                }

                // Streams and canals: end-to-end ways of one kind become one line, so their buffers do not touch each other.
                foreach (KeyValuePair<string, List<List<long>>> group in lineGroups)
                {
                    List<List<long>> closed = RingAssembler.JoinSegments(group.Value, out List<List<long>> open);
                    var chains = new List<List<long>>(closed);
                    chains.AddRange(open);
                    double width = SurfaceRules.WaterwayFallbackWidth;
                    if (SurfaceRules.WaterwayDefaults.TryGetValue(group.Key, out double known)) { width = known; }
                    string key = groupWays[group.Key][0].Key;
                    foreach (List<long> chain in chains)
                    {
                        var line = new List<MapPoint>();
                        foreach (long id in chain) { if (Node(id, out MapPoint p)) { line.Add(p); } }
                        foreach (List<MapPoint> part in LineBuffer.ClipPolyline(line, section.Expand(width * 0.5 + 1.0)))
                        {
                            List<MapPoint> ring = LineBuffer.Buffer(part, width, WaterMitreLimit, false);
                            if (ring != null) { AddWaterShape(key, ring, part, width); }
                        }
                    }
                }

                foreach (Shape shape in allWater)
                {
                    var spec = new Spec
                    {
                        Class = CityClass.Water, Kind = "water", Key = shape.Key,
                        Base = SurfaceHeights.Water, Top = SurfaceHeights.Water, Collider = false,
                    };
                    AddPolygon(new MapPolygon(shape.Ring), spec, null, false);
                }
            }

            /// <summary>
            /// Registers a water shape: always for the water surface, and for the ground cut-out only if it does not overlap
            /// an accepted one. A water line that overlaps (a stream running into a pond) is shortened at its ends in 0.5 m
            /// steps (up to 8 m) until it fits, which leaves a short stretch of ground at the mouth; otherwise it is reported.
            /// </summary>
            private void AddWaterShape(string key, List<MapPoint> ring, List<MapPoint> line = null, double width = 0)
            {
                List<MapPoint> ccw = Triangulator.CleanRing(ring, true);
                if (ccw == null)
                {
                    return;
                }
                MapRect bounds = PolygonClip.Bounds(ccw);
                if (!bounds.Intersects(section))
                {
                    return;
                }
                var shape = new Shape { Key = key, Ring = ccw, Bounds = bounds };
                allWater.Add(shape);
                if (!PolygonClip.IsSimple(ccw))
                {
                    result.Problems.Add(key + ": water outline is not simple, not cut out of the ground");
                    return;
                }
                if (!OverlapsAccepted(shape))
                {
                    acceptedWater.Add(shape);
                    return;
                }
                if (line != null && RepairWaterLine(key, line, width))
                {
                    return;
                }
                result.Problems.Add(key + ": water overlaps other water, not cut out of the ground");
            }

            private bool InsideAccepted(MapPoint p)
            {
                foreach (Shape other in acceptedWater)
                {
                    if (other.Bounds.Contains(p) && PolygonClip.PointInPolygon(p, other.Ring)) { return true; }
                }
                return false;
            }

            /// <summary>
            /// A water line that overlaps accepted water (a stream running through or into a pond): the stretches inside
            /// the accepted shapes are cut away (sampled every 0.5 m), the remaining runs are shortened at the cut ends in
            /// 0.5 m steps (up to 4 m) until their buffer no longer overlaps. Returns true if any run was accepted.
            /// </summary>
            private bool RepairWaterLine(string key, List<MapPoint> line, double width)
            {
                const double step = 0.5;
                List<MapPoint> samples = LineBuffer.Sample(line, step);
                double total = LineBuffer.Length(line);
                var runs = new List<int[]>();   // [first sample, last sample] outside accepted water
                int start = -1;
                for (int i = 0; i < samples.Count; i++)
                {
                    if (InsideAccepted(samples[i]))
                    {
                        if (start >= 0) { runs.Add(new[] { start, i - 1 }); start = -1; }
                    }
                    else if (start < 0)
                    {
                        start = i;
                    }
                }
                if (start >= 0) { runs.Add(new[] { start, samples.Count - 1 }); }
                bool any = false;
                foreach (int[] r in runs)
                {
                    // The run keeps the original vertices of the line between its two arc lengths (no resampling: dense
                    // vertices would make the corners of the buffer ring self-intersect).
                    List<MapPoint> piece = LineBuffer.SubLine(line, Math.Min(total, r[0] * step), Math.Min(total, r[1] * step));
                    bool cutStart = r[0] > 0;
                    bool cutEnd = r[1] < samples.Count - 1;
                    for (int k = 0; k <= 8; k++)
                    {
                        double t = k * 0.5;
                        List<MapPoint> trimmed = piece.Count < 2 ? null : LineBuffer.Trim(piece, cutStart ? t : 0, cutEnd ? t : 0);
                        List<MapPoint> ring = trimmed == null ? null : LineBuffer.Buffer(trimmed, width, WaterMitreLimit, false);
                        List<MapPoint> ccw = ring == null ? null : Triangulator.CleanRing(ring, true);
                        if (ccw == null) { break; }
                        var shape = new Shape { Key = key, Ring = ccw, Bounds = PolygonClip.Bounds(ccw) };
                        if (PolygonClip.IsSimple(ccw) && !OverlapsAccepted(shape))
                        {
                            acceptedWater.Add(shape);
                            any = true;
                            break;
                        }
                    }
                }
                if (any)
                {
                    result.Problems.Add(key + ": water line overlaps other water, the parts inside it were cut away (small ground gaps possible)");
                }
                return any;
            }

            /// <summary>Accepted water shapes keep this distance (0.25 m): touching shapes would pinch the ground outline.</summary>
            private const double WaterClearance = 0.25;

            /// <summary>Water lines are buffered with a wider mitre limit and clamped inner corners, so the outline stays simple.</summary>
            private const double WaterMitreLimit = 4.0;

            private bool OverlapsAccepted(Shape shape)
            {
                foreach (Shape other in acceptedWater)
                {
                    if (other.Bounds.Expand(WaterClearance).Intersects(shape.Bounds) && PolygonClip.WithinDistance(other.Ring, shape.Ring, WaterClearance))
                    {
                        return true;
                    }
                }
                return false;
            }

            private void BuildGround()
            {
                for (int row = 0; row < grid.Rows; row++)
                {
                    for (int col = 0; col < grid.Cols; col++)
                    {
                        if (!grid.IsIncluded(row, col))
                        {
                            continue;   // outside the area mask: no ground
                        }
                        MapRect rect = grid.ClippedBounds(row, col);
                        if (rect.Width < 0.01 || rect.Height < 0.01)
                        {
                            continue;
                        }
                        var rings = new List<IReadOnlyList<MapPoint>>();
                        foreach (Shape water in acceptedWater)
                        {
                            if (water.Bounds.Intersects(rect)) { rings.Add(water.Ring); }
                        }
                        foreach (CuttingRegion cutting in cuttings)
                        {
                            if (cutting.Bounds.Intersects(rect)) { rings.Add(cutting.Ring); }
                        }
                        var problems = new List<string>();
                        List<MapPolygon> polygons = PolygonClip.SubtractFromRect(rect, rings, problems);
                        foreach (string problem in problems) { result.Problems.Add(ChunkGrid.Name(row, col) + ": " + problem); }
                        foreach (MapPolygon polygon in polygons)
                        {
                            if (!Triangulator.Triangulate(polygon).Success)
                            {
                                result.Problems.Add(ChunkGrid.Name(row, col) + ": ground around water" + (cuttings.Count > 0 ? " or cuttings" : "") + " could not be triangulated, chunk keeps full ground");
                                var full = new List<MapPolygon> { new MapPolygon(new List<MapPoint> {
                                    new MapPoint(rect.MinX, rect.MinY), new MapPoint(rect.MaxX, rect.MinY),
                                    new MapPoint(rect.MaxX, rect.MaxY), new MapPoint(rect.MinX, rect.MaxY) }) };
                                polygons = full;
                                break;
                            }
                        }
                        foreach (MapPolygon polygon in polygons)
                        {
                            var spec = new Spec
                            {
                                Class = CityClass.Ground, Kind = "chunk-ground", Key = "ground",
                                Base = SurfaceHeights.Ground, Top = SurfaceHeights.Ground, Collider = true,
                            };
                            int before = result.Pieces.Count;
                            AddPolygon(polygon, spec, null, true);
                            if (result.Pieces.Count > before)
                            {
                                result.Pieces[before].Row = row;
                                result.Pieces[before].Col = col;
                            }
                        }
                    }
                }
            }

            // ------------------------------------------------------------------ bridge model

            /// <summary>
            /// The bridge model with the overrides. Its problems (override that names no bridge, a height on a flat bridge) go to the
            /// result only if there are overrides, so a map without a bridges section reports exactly what it did before.
            /// </summary>
            private void BuildBridgeModel()
            {
                var modelProblems = new List<string>();
                bridgeModel = BridgeModel.Build(data, bridgeOverrides, modelProblems);
                if (bridgeOverrides != null && bridgeOverrides.Count > 0)
                {
                    foreach (string problem in modelProblems) { result.Problems.Add(problem); }
                }
            }

            // ------------------------------------------------------------------ raised bridges

            private sealed class WayRamp
            {
                public OsmWay Way;
                public List<MapPoint> Ramp = new List<MapPoint>();
                public List<double> Heights = new List<double>();
                public List<MapPoint> Grade;
            }

            private static string Metres(double value)
            {
                return value.ToString("0.0", CultureInfo.InvariantCulture);
            }

            private static bool IsRoadway(OsmWay way)
            {
                return way.Tag("highway") != null || way.Tag("railway") != null;
            }

            private bool IsApproach(OsmWay way, Dictionary<long, CityClass> classOf)
            {
                return classOf.TryGetValue(way.Id, out CityClass c) && (c == CityClass.Street || c == CityClass.Sidewalk)
                    && way.Tag("highway") != null && !way.IsClosed && !IsAreaLike(way) && !SurfaceRules.IsBridge(way);
            }

            private static bool HasOtherRoadway(OsmNodeWayIndex index, long nodeId, OsmWay except, out OsmWay only, out int count)
            {
                only = null;
                count = 0;
                foreach (OsmWay other in index.WaysAt(nodeId))
                {
                    if (other.Id == except.Id || !IsRoadway(other)) { continue; }
                    only = other;
                    count++;
                }
                return count > 0;
            }

            /// <summary>
            /// Raised bridges (only by override, <see cref="BridgeMode.Raised"/>): every deck way is lifted to the deck top
            /// (street level plus the bridge height), and from each bridge end the approach way gets a ramp that spreads the rise at the
            /// rule's slope (<see cref="BridgeClearance.PlanRamp"/>, at most 6 %). The ramp follows the approach way and continues
            /// into the next way across a node that no other road or rail way touches; it never crosses a junction node, which
            /// stays at grade. Where a ramp ends inside a way, that way is split there (the rest stays a normal piece). If any
            /// end has no approach way or too short a one, no steeper ramp is built: the bridge stays flat and the problem is reported.
            /// Deck and ramp ways must be street or footway lines. Deterministic: bridges, ends and ways in ascending id order.
            /// </summary>
            private void BuildRaised()
            {
                OsmNodeWayIndex index = null;
                Dictionary<long, CityClass> classOf = null;
                foreach (Bridge bridge in bridgeModel.Bridges)
                {
                    if (bridge.Mode != BridgeMode.Raised)
                    {
                        continue;
                    }
                    if (index == null)
                    {
                        index = new OsmNodeWayIndex(data);
                        classOf = new Dictionary<long, CityClass>();
                        foreach (ClassifiedElement ce in cls.Elements)
                        {
                            if (ce.Element is OsmWay w) { classOf[w.Id] = ce.Result.Class; }
                        }
                    }
                    PlanRaised(bridge, index, classOf);
                }
            }

            private void PlanRaised(Bridge bridge, OsmNodeWayIndex index, Dictionary<long, CityClass> classOf)
            {
                string name = "bridge " + bridge.Id.ToString(CultureInfo.InvariantCulture);
                double rise = bridge.Height;
                if (!(rise > 0.0))
                {
                    result.Problems.Add(name + ": raised without a positive height, stays flat");
                    return;
                }
                RampPlan plan = BridgeClearance.PlanRamp(rise, double.MaxValue);
                double deckTop = SurfaceHeights.Street + rise;
                var deckSet = new HashSet<long>(bridge.WayIds);

                var nodeUse = new SortedDictionary<long, int>();
                var endCandidates = new SortedSet<long>();
                foreach (long wayId in bridge.WayIds)
                {
                    if (!data.TryGetWay(wayId, out OsmWay deck) || deck.IsClosed || IsAreaLike(deck)
                        || !classOf.TryGetValue(wayId, out CityClass deckClass)
                        || (deckClass != CityClass.Street && deckClass != CityClass.Sidewalk))
                    {
                        result.Problems.Add(name + ": raised deck way " + wayId.ToString(CultureInfo.InvariantCulture)
                            + " is not a street or footway line, bridge stays flat");
                        return;
                    }
                    foreach (long nodeId in new SortedSet<long>(deck.NodeIds))
                    {
                        nodeUse.TryGetValue(nodeId, out int n);
                        nodeUse[nodeId] = n + 1;
                    }
                    endCandidates.Add(deck.NodeIds[0]);
                    endCandidates.Add(deck.NodeIds[deck.NodeIds.Count - 1]);
                }

                var walks = new List<WayRamp>();
                var claimed = new HashSet<string>(StringComparer.Ordinal);
                foreach (long endNode in endCandidates)
                {
                    if (nodeUse[endNode] != 1)
                    {
                        continue;       // joint of two deck ways of the bridge
                    }
                    string where = " at node " + endNode.ToString(CultureInfo.InvariantCulture);
                    int found = 0;
                    foreach (OsmWay approach in index.WaysAt(endNode))
                    {
                        if (deckSet.Contains(approach.Id) || !IsApproach(approach, classOf))
                        {
                            continue;
                        }
                        found++;
                        string failure = WalkRamp(approach, endNode, rise, plan, deckSet, index, classOf, claimed, walks, out double available);
                        if (failure != null)
                        {
                            string text = name + ": raised deck needs a ramp of " + Metres(plan.Length) + " m (rise " + Metres(rise)
                                + " m at " + Metres(plan.Slope * 100.0) + " %), approach" + where + ": " + failure;
                            if (failure.StartsWith("only", StringComparison.Ordinal)) { text += " (" + Metres(available) + " m)"; }
                            result.Problems.Add(text + ", bridge stays flat");
                            return;
                        }
                    }
                    if (found == 0)
                    {
                        result.Problems.Add(name + ": raised deck has no street or footway approach" + where + ", bridge stays flat");
                        return;
                    }
                }

                foreach (long wayId in bridge.WayIds)
                {
                    raisedDeckTops["way/" + wayId.ToString(CultureInfo.InvariantCulture)] = deckTop;
                }
                foreach (WayRamp walk in walks)
                {
                    var parts = new List<RampPart>
                    {
                        new RampPart { Line = walk.Ramp, Profile = new SlopeProfile(walk.Ramp, walk.Heights) },
                    };
                    if (walk.Grade != null) { parts.Add(new RampPart { Line = walk.Grade, Profile = null }); }
                    rampParts[walk.Way.Key] = parts;
                }
            }

            /// <summary>
            /// Walks from a bridge end along an approach way (and on into following ways) for one ramp length and records the ramp parts.
            /// Returns null on success, else why the ramp cannot be built; <paramref name="available"/> is the run found.
            /// </summary>
            private string WalkRamp(OsmWay first, long entryNode, double rise, RampPlan plan, HashSet<long> deckSet, OsmNodeWayIndex index,
                Dictionary<long, CityClass> classOf, HashSet<string> claimed, List<WayRamp> walks, out double available)
            {
                double dist = 0.0;
                available = 0.0;
                OsmWay way = first;
                long entry = entryNode;
                while (true)
                {
                    if (!claimed.Add(way.Key) || rampParts.ContainsKey(way.Key))
                    {
                        available = dist;
                        return "way " + way.Key + " already belongs to another ramp";
                    }
                    var points = new List<MapPoint>();
                    var ids = new List<long>();
                    WayPoints(way, points, ids);
                    int n = points.Count;
                    if (n != way.NodeIds.Count || n < 2)
                    {
                        available = dist;
                        return "way " + way.Key + " has unknown nodes";
                    }
                    int start = ids[0] == entry ? 0 : (ids[n - 1] == entry ? n - 1 : -1);
                    if (start < 0)
                    {
                        available = dist;
                        return "the approach way " + way.Key + " does not end at the bridge";
                    }
                    int step = start == 0 ? 1 : -1;
                    int last = start == 0 ? n - 1 : 0;
                    var ramp = new WayRamp { Way = way };
                    ramp.Ramp.Add(points[start]);
                    ramp.Heights.Add(RampHeight(rise, plan, dist));
                    int i = start;
                    while (i != last)
                    {
                        int next = i + step;
                        double len = LineBuffer.Distance(points[i], points[next]);
                        if (dist + len >= plan.Length - 1e-9)
                        {
                            double t = len < 1e-9 ? 1.0 : (plan.Length - dist) / len;
                            var grade = new List<MapPoint>();
                            if (t >= 1.0 - 1e-9)
                            {
                                ramp.Ramp.Add(points[next]);
                                grade.Add(points[next]);
                            }
                            else
                            {
                                var split = new MapPoint(points[i].X + (points[next].X - points[i].X) * t,
                                    points[i].Y + (points[next].Y - points[i].Y) * t);
                                ramp.Ramp.Add(split);
                                grade.Add(split);
                                grade.Add(points[next]);
                            }
                            ramp.Heights.Add(SurfaceHeights.Street);
                            for (int k = next + step; k >= 0 && k < n; k += step) { grade.Add(points[k]); }
                            if (grade.Count >= 2) { ramp.Grade = grade; }
                            walks.Add(ramp);
                            available = plan.Length;
                            return null;
                        }
                        dist += len;
                        i = next;
                        ramp.Ramp.Add(points[i]);
                        ramp.Heights.Add(RampHeight(rise, plan, dist));
                        if (i != last && HasOtherRoadway(index, ids[i], way, out _, out _))
                        {
                            available = dist;
                            return "only a short run to the junction at node " + ids[i].ToString(CultureInfo.InvariantCulture);
                        }
                    }
                    // The way ends before the ramp does: continue only across a node that nothing else touches.
                    walks.Add(ramp);
                    long end = ids[last];
                    if (!HasOtherRoadway(index, end, way, out OsmWay onward, out int count))
                    {
                        available = dist;
                        return "only a short run to the dead end at node " + end.ToString(CultureInfo.InvariantCulture);
                    }
                    if (count != 1 || deckSet.Contains(onward.Id) || !IsApproach(onward, classOf))
                    {
                        available = dist;
                        return "only a short run to the junction at node " + end.ToString(CultureInfo.InvariantCulture);
                    }
                    way = onward;
                    entry = end;
                }
            }

            private static double RampHeight(double rise, RampPlan plan, double dist)
            {
                return SurfaceHeights.Street + Math.Max(0.0, rise - dist * plan.Slope);
            }

            // ------------------------------------------------------------------ cuttings

            /// <summary>
            /// Bridges the model marks as cutting (a rail, street or path passes under the deck, no overrides here) become
            /// cuttings (overrides included, see <see cref="BuildBridgeModel"/>): each outline ring that is simple, lies in the section and keeps clear of water and of other cuttings.
            /// A cutting bridge without a usable outline stays flat (reported).
            /// </summary>
            private void BuildCuttings()
            {
                foreach (Bridge bridge in bridgeModel.Bridges)
                {
                    if (bridge.Mode != BridgeMode.Cutting)
                    {
                        continue;
                    }
                    int accepted = 0;
                    foreach (long outlineId in bridge.OutlineIds)
                    {
                        if (!data.TryGetWay(outlineId, out OsmWay outline))
                        {
                            continue;
                        }
                        MapRing mapRing = RingAssembler.FromClosedWay(data, outline, projection);
                        List<MapPoint> ring = mapRing == null ? null : Triangulator.CleanRing(new List<MapPoint>(mapRing.Points), true);
                        if (ring == null)
                        {
                            continue;
                        }
                        MapRect bounds = PolygonClip.Bounds(ring);
                        if (!bounds.Intersects(section))
                        {
                            continue;
                        }
                        string key = outline.Key;
                        if (!PolygonClip.IsSimple(ring))
                        {
                            result.Problems.Add(key + ": cutting outline is not simple, bridge stays flat");
                            continue;
                        }
                        var shape = new Shape { Key = key, Ring = ring, Bounds = bounds };
                        if (OverlapsAccepted(shape) || OverlapsCuttings(shape))
                        {
                            result.Problems.Add(key + ": cutting outline overlaps water or another cutting, bridge stays flat");
                            continue;
                        }
                        cuttings.Add(new CuttingRegion { Key = key, Ring = ring, Bounds = bounds, Depth = bridge.Height });
                        accepted++;
                    }
                    if (accepted == 0)
                    {
                        result.Problems.Add("bridge " + bridge.Id.ToString(CultureInfo.InvariantCulture)
                            + ": cutting without a usable outline, stays flat");
                        continue;
                    }
                    foreach (long wayId in bridge.WayIds)
                    {
                        cuttingDeckKeys.Add("way/" + wayId.ToString(CultureInfo.InvariantCulture));
                    }
                }
            }

            private bool OverlapsCuttings(Shape shape)
            {
                foreach (CuttingRegion other in cuttings)
                {
                    if (other.Bounds.Expand(WaterClearance).Intersects(shape.Bounds) && PolygonClip.WithinDistance(other.Ring, shape.Ring, WaterClearance))
                    {
                        return true;
                    }
                }
                return false;
            }

            /// <summary>The floor of a cutting: the outline at -depth, class Ground. Lowered pieces lie on it; the deck covers it.</summary>
            private void BuildCuttingFloors()
            {
                foreach (CuttingRegion cutting in cuttings)
                {
                    var spec = new Spec
                    {
                        Class = CityClass.Ground, Kind = "cutting-floor", Key = cutting.Key,
                        Base = SurfaceHeights.Ground - cutting.Depth, Top = SurfaceHeights.Ground - cutting.Depth, Collider = true,
                    };
                    AddPolygon(new MapPolygon(new List<MapPoint>(cutting.Ring)), spec, null, false);
                }
            }

            private CuttingRegion CuttingAt(MapPoint p)
            {
                foreach (CuttingRegion cutting in cuttings)
                {
                    if (cutting.Bounds.Contains(p) && PolygonClip.PointInPolygon(p, cutting.Ring)) { return cutting; }
                }
                return null;
            }

            /// <summary>
            /// Splits a line at the cutting outlines into runs, each inside one cutting (value) or outside all (null).
            /// Null if the line never meets a cutting (the caller keeps the line whole).
            /// </summary>
            private List<KeyValuePair<List<MapPoint>, CuttingRegion>> SplitByCuttings(IReadOnlyList<MapPoint> line)
            {
                MapRect lineBounds = PolygonClip.Bounds(line);
                bool near = false;
                foreach (CuttingRegion cutting in cuttings)
                {
                    if (cutting.Bounds.Intersects(lineBounds)) { near = true; break; }
                }
                if (!near)
                {
                    return null;
                }
                var runs = new List<KeyValuePair<List<MapPoint>, CuttingRegion>>();
                List<MapPoint> current = null;
                CuttingRegion currentRegion = null;
                bool anyInside = false;
                var ts = new List<double>();
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    MapPoint a = line[i], b = line[i + 1];
                    ts.Clear();
                    ts.Add(0);
                    ts.Add(1);
                    foreach (CuttingRegion cutting in cuttings)
                    {
                        if (!cutting.Bounds.Intersects(PolygonClip.Bounds(new[] { a, b }))) { continue; }
                        IReadOnlyList<MapPoint> ring = cutting.Ring;
                        for (int k = 0; k < ring.Count; k++)
                        {
                            if (SegmentParameter(a, b, ring[k], ring[(k + 1) % ring.Count], out double t) && t > 1e-9 && t < 1 - 1e-9)
                            {
                                ts.Add(t);
                            }
                        }
                    }
                    ts.Sort();
                    for (int k = 0; k + 1 < ts.Count; k++)
                    {
                        double t0 = ts[k], t1 = ts[k + 1];
                        if (t1 - t0 < 1e-9) { continue; }
                        MapPoint pa = t0 <= 0 ? a : new MapPoint(a.X + (b.X - a.X) * t0, a.Y + (b.Y - a.Y) * t0);
                        MapPoint pb = t1 >= 1 ? b : new MapPoint(a.X + (b.X - a.X) * t1, a.Y + (b.Y - a.Y) * t1);
                        double tm = 0.5 * (t0 + t1);
                        CuttingRegion region = CuttingAt(new MapPoint(a.X + (b.X - a.X) * tm, a.Y + (b.Y - a.Y) * tm));
                        if (region != null) { anyInside = true; }
                        if (current == null || !ReferenceEquals(region, currentRegion))
                        {
                            if (current != null) { runs.Add(new KeyValuePair<List<MapPoint>, CuttingRegion>(current, currentRegion)); }
                            current = new List<MapPoint> { pa };
                            currentRegion = region;
                        }
                        current.Add(pb);
                    }
                }
                if (current != null) { runs.Add(new KeyValuePair<List<MapPoint>, CuttingRegion>(current, currentRegion)); }
                return anyInside ? runs : null;
            }

            /// <summary>Parameter t on segment a-b where it crosses segment c-d (proper or touching intersection).</summary>
            private static bool SegmentParameter(MapPoint a, MapPoint b, MapPoint c, MapPoint d, out double t)
            {
                t = 0;
                double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
                double denom = rx * sy - ry * sx;
                if (Math.Abs(denom) < 1e-12)
                {
                    return false;
                }
                double qx = c.X - a.X, qy = c.Y - a.Y;
                t = (qx * sy - qy * sx) / denom;
                double u = (qx * ry - qy * rx) / denom;
                return t >= 0 && t <= 1 && u >= 0 && u <= 1;
            }

            // ------------------------------------------------------------------ areas

            private void BuildAreas()
            {
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    CityClass c = ce.Result.Class;
                    if (c != CityClass.Meadow && c != CityClass.Ground && c != CityClass.TrafficIsland && c != CityClass.Sidewalk)
                    {
                        continue;
                    }
                    var spec = new Spec { Class = c, Key = ce.Element.Key, Collider = true };
                    switch (c)
                    {
                        case CityClass.TrafficIsland:
                            spec.Kind = "traffic-island";
                            spec.Base = SurfaceHeights.Ground;
                            spec.Top = SurfaceHeights.SlabTop;
                            break;
                        case CityClass.Sidewalk:
                            spec.Kind = "sidewalk-area";
                            spec.Base = SurfaceHeights.Ground;
                            spec.Top = SurfaceHeights.SlabTop;
                            break;
                        default:
                            spec.Kind = "area";
                            spec.Base = SurfaceHeights.Area;
                            spec.Top = SurfaceHeights.Area;
                            break;
                    }
                    string surface = ce.Element.Tag("surface");
                    if (ce.Element is OsmWay way)
                    {
                        // Sidewalk ways are areas only when closed and drawn as areas; open ones are lines (BuildSidewalkLines).
                        if (c == CityClass.Sidewalk && !IsAreaLike(way)) { continue; }
                        MapRing ring = RingAssembler.FromClosedWay(data, way, projection);
                        if (ring != null)
                        {
                            spec.Bridge = SurfaceRules.IsBridge(way);
                            AddPolygon(new MapPolygon(new List<MapPoint>(ring.Points)), spec, surface, false);
                        }
                    }
                    else if (ce.Element is OsmRelation relation)
                    {
                        foreach (MapPolygon polygon in RelationPolygons(relation))
                        {
                            AddPolygon(polygon, spec, surface, false);
                        }
                    }
                }
            }

            // ------------------------------------------------------------------ lines

            private void BuildSidewalkLines()
            {
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class != CityClass.Sidewalk || !(ce.Element is OsmWay way) || IsAreaLike(way))
                    {
                        continue;
                    }
                    List<MapPoint> line = WayLine(way);
                    if (line.Count < 2)
                    {
                        continue;
                    }
                    for (int i = 0; i + 1 < line.Count; i++)
                    {
                        mappedSidewalkSegments.Add(new KeyValuePair<MapPoint, MapPoint>(line[i], line[i + 1]));
                    }
                    var spec = new Spec
                    {
                        Class = CityClass.Sidewalk, Kind = "sidewalk-line", Key = way.Key,
                        Base = SurfaceHeights.Ground, Top = SurfaceHeights.SlabTop, Collider = true,
                        Bridge = SurfaceRules.IsBridge(way),
                    };
                    AddBuffered(line, SurfaceRules.SidewalkLineWidth(way), spec, way.Tag("surface"));
                }
            }

            private void BuildStreets()
            {
                foreach (StreetInfo s in streets)
                {
                    var spec = new Spec
                    {
                        Class = CityClass.Street, Kind = "street", Key = s.Way.Key,
                        Base = SurfaceHeights.Street, Top = SurfaceHeights.Street, Collider = true,
                        Bridge = SurfaceRules.IsBridge(s.Way),
                    };
                    AddBuffered(s.Points, s.Width, spec, s.Way.Tag("surface"));
                }
            }

            // ------------------------------------------------------------------ tram beds and rails

            private static double GaugeOf(OsmWay way)
            {
                string tag = way.Tag("gauge");
                if (tag != null && double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out double mm)
                    && mm >= 500 && mm <= 3000)
                {
                    return mm / 1000.0;
                }
                return SurfaceRules.DefaultGauge;
            }

            /// <summary>
            /// A bed (3 m, class Tram, collider) for every Tram way, and two rails per way at plus and minus half the
            /// gauge from the clipped centre line. No pedestrian surface is subtracted here: crosswalks, slabs and
            /// islands outrank the bed in <see cref="CutByOutranking"/> and in the zone rasterizer. Tram nodes and
            /// tunnel ways produce nothing.
            /// </summary>
            private void BuildTramBeds()
            {
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class != CityClass.Tram || !(ce.Element is OsmWay way))
                    {
                        continue;
                    }
                    string tunnel = way.Tag("tunnel");
                    if (tunnel != null && tunnel != "no")
                    {
                        continue;
                    }
                    List<MapPoint> line = WayLine(way);
                    if (line.Count < 2)
                    {
                        continue;
                    }
                    var bed = new Spec
                    {
                        Class = CityClass.Tram, Kind = "tram", Key = way.Key,
                        Base = SurfaceHeights.TramBed, Top = SurfaceHeights.TramBed, Collider = true,
                        Bridge = SurfaceRules.IsBridge(way),
                    };
                    AddBuffered(line, SurfaceRules.TramBedWidth, bed, way.Tag("surface"));

                    var rail = new Spec
                    {
                        Class = CityClass.Tram, Kind = "rail", Key = way.Key,
                        Base = SurfaceHeights.TramBed, Top = SurfaceHeights.TramBed + SurfaceRules.RailHeight, Collider = false,
                    };
                    double half = 0.5 * GaugeOf(way);
                    foreach (List<MapPoint> part in LineBuffer.ClipPolyline(line, section.Expand(half + 1.0)))
                    {
                        foreach (double side in new[] { half, -half })
                        {
                            List<MapPoint> offset = LineBuffer.Offset(part, side);
                            if (offset != null)
                            {
                                AddBuffered(offset, SurfaceRules.RailWidth, rail, null);
                            }
                        }
                    }
                }
            }

            // ------------------------------------------------------------------ generated sidewalk strips

            private static MapPoint Unit(MapPoint from, MapPoint to)
            {
                double dx = to.X - from.X, dy = to.Y - from.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                return len < 1e-9 ? new MapPoint(0, 0) : new MapPoint(dx / len, dy / len);
            }

            /// <summary>
            /// How far a strip must stop short of a node where other streets branch off on its side: half the other
            /// street's width (over the sine of the angle) plus 0.5 m. Streets continuing straight on, and branches on
            /// the other side, do not cut the strip.
            /// </summary>
            private double JunctionTrim(StreetInfo self, long nodeId, MapPoint forward, double side)
            {
                if (!streetsByNode.TryGetValue(nodeId, out List<KeyValuePair<StreetInfo, int>> others))
                {
                    return 0;
                }
                double trim = 0;
                foreach (KeyValuePair<StreetInfo, int> other in others)
                {
                    if (other.Key == self) { continue; }
                    List<MapPoint> pts = other.Key.Points;
                    int k = other.Value;
                    for (int arm = -1; arm <= 1; arm += 2)
                    {
                        int j = k + arm;
                        if (j < 0 || j >= pts.Count) { continue; }
                        MapPoint a = Unit(pts[k], pts[j]);
                        double cross = forward.X * a.Y - forward.Y * a.X;
                        if (cross * side > SurfaceRules.JunctionMinSine)
                        {
                            trim = Math.Max(trim, other.Key.Width * 0.5 / Math.Max(SurfaceRules.JunctionMinSineFloor, Math.Abs(cross)) + SurfaceRules.JunctionTrimMargin);
                        }
                    }
                }
                return trim;
            }

            private bool CoveredByMappedSidewalk(IReadOnlyList<MapPoint> line)
            {
                if (mappedSidewalkSegments.Count == 0)
                {
                    return false;
                }
                List<MapPoint> samples = LineBuffer.Sample(line, SurfaceRules.MappedSidewalkSampleStep);
                int near = 0;
                foreach (MapPoint p in samples)
                {
                    foreach (KeyValuePair<MapPoint, MapPoint> seg in mappedSidewalkSegments)
                    {
                        if (DistanceToSegment(p, seg.Key, seg.Value) < SurfaceRules.MappedSidewalkMatchDistance)
                        {
                            near++;
                            break;
                        }
                    }
                }
                return near * 2 >= samples.Count;
            }

            private static double DistanceToSegment(MapPoint p, MapPoint a, MapPoint b)
            {
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double len2 = dx * dx + dy * dy;
                double t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
                return LineBuffer.Distance(p, new MapPoint(a.X + dx * t, a.Y + dy * t));
            }

            private void BuildStrips()
            {
                foreach (StreetInfo s in streets)
                {
                    if (raisedDeckTops.ContainsKey(s.Way.Key) || rampParts.ContainsKey(s.Way.Key))
                    {
                        continue;       // no generated sidewalk strips on raised decks and ramps (they would stay at grade)
                    }
                    string highway = s.Way.Tag("highway");
                    if (highway != null && (highway.StartsWith("motorway", StringComparison.Ordinal)
                        || highway.StartsWith("trunk", StringComparison.Ordinal) || highway == "cycleway" || highway == "track"))
                    {
                        continue;
                    }
                    for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                    {
                        bool left = sideIndex == 0;
                        if (!SurfaceRules.HasSideSidewalk(s.Way, left))
                        {
                            continue;
                        }
                        BuildStrip(s, left ? 1.0 : -1.0);
                    }
                }
            }

            private void BuildStrip(StreetInfo s, double side)
            {
                int n = s.Points.Count;
                var breaks = new List<int> { 0 };
                for (int i = 1; i < n - 1; i++)
                {
                    if (streetsByNode.TryGetValue(s.NodeIds[i], out List<KeyValuePair<StreetInfo, int>> at) && at.Count > 1)
                    {
                        breaks.Add(i);
                    }
                }
                breaks.Add(n - 1);
                var spec = new Spec
                {
                    Class = CityClass.Sidewalk, Kind = "sidewalk-strip", Key = s.Way.Key,
                    Base = SurfaceHeights.Ground, Top = SurfaceHeights.SlabTop, Collider = true,
                    Bridge = SurfaceRules.IsBridge(s.Way),
                };
                for (int b = 0; b + 1 < breaks.Count; b++)
                {
                    int i0 = breaks[b], i1 = breaks[b + 1];
                    if (i1 <= i0) { continue; }
                    List<MapPoint> sub = s.Points.GetRange(i0, i1 - i0 + 1);
                    double startTrim = JunctionTrim(s, s.NodeIds[i0], Unit(sub[0], sub[1]), side);
                    double endTrim = JunctionTrim(s, s.NodeIds[i1], Unit(sub[sub.Count - 2], sub[sub.Count - 1]), side);
                    List<MapPoint> trimmed = LineBuffer.Trim(sub, startTrim, endTrim);
                    if (trimmed == null)
                    {
                        continue;
                    }
                    List<MapPoint> offset = LineBuffer.Offset(trimmed, side * (s.Width * 0.5 + SurfaceRules.StripGap));
                    if (offset == null || CoveredByMappedSidewalk(offset))
                    {
                        continue;
                    }
                    AddBuffered(offset, SurfaceRules.SidewalkWidth, spec, null);
                }
            }

            // ------------------------------------------------------------------ crosswalks

            private void BuildCrosswalks()
            {
                var nodeToStreet = new Dictionary<long, KeyValuePair<StreetInfo, int>>();
                foreach (StreetInfo s in streets)
                {
                    for (int i = 0; i < s.NodeIds.Count; i++)
                    {
                        if (!nodeToStreet.ContainsKey(s.NodeIds[i]))
                        {
                            nodeToStreet[s.NodeIds[i]] = new KeyValuePair<StreetInfo, int>(s, i);
                        }
                    }
                }

                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class != CityClass.Crosswalk)
                    {
                        continue;
                    }
                    var spec = new Spec
                    {
                        Class = CityClass.Crosswalk, Key = ce.Element.Key, Marked = ce.Result.Marked,
                        Base = SurfaceHeights.Crosswalk, Top = SurfaceHeights.Crosswalk, Collider = true,
                    };
                    string surface = ce.Element.Tag("surface");
                    if (ce.Element is OsmWay way)
                    {
                        spec.Kind = "crossing-way";
                        List<MapPoint> line = WayLine(way);
                        if (line.Count >= 2)
                        {
                            AddBuffered(line, SurfaceRules.CrosswalkWidth, spec, surface);
                        }
                    }
                    else if (ce.Element is OsmNode node)
                    {
                        spec.Kind = "crossing-node";
                        // A crossing node that is also part of a crossing way is covered by that way's strip.
                        if (crossingWayNodes.Contains(node.Id))
                        {
                            continue;
                        }
                        if (!nodeToStreet.TryGetValue(node.Id, out KeyValuePair<StreetInfo, int> at))
                        {
                            result.Problems.Add(node.Key + ": crossing node is on no street way, skipped");
                            continue;
                        }
                        AddCrossingNode(at.Key, at.Value, spec, surface);
                    }
                }
            }

            private void AddCrossingNode(StreetInfo s, int index, Spec spec, string surface)
            {
                List<MapPoint> p = s.Points;
                MapPoint from = index > 0 ? p[index - 1] : p[index];
                MapPoint to = index < p.Count - 1 ? p[index + 1] : p[index];
                MapPoint t = Unit(from, to);
                if (t.X == 0 && t.Y == 0)
                {
                    return;
                }
                MapPoint c = p[index];
                double along = SurfaceRules.CrosswalkWidth * 0.5;
                double across = s.Width * 0.5;
                // Basis: t along the street, n = left normal; the ring (-a,-b), (+a,-b), (+a,+b), (-a,+b) is counter-clockwise.
                double nx = -t.Y, ny = t.X;
                var ring = new List<MapPoint>
                {
                    new MapPoint(c.X - t.X * along - nx * across, c.Y - t.Y * along - ny * across),
                    new MapPoint(c.X + t.X * along - nx * across, c.Y + t.Y * along - ny * across),
                    new MapPoint(c.X + t.X * along + nx * across, c.Y + t.Y * along + ny * across),
                    new MapPoint(c.X - t.X * along + nx * across, c.Y - t.Y * along + ny * across),
                };
                AddPolygon(new MapPolygon(ring), spec, surface, false);
            }

            // ------------------------------------------------------------------ overlap with buildings

            private List<MapPolygon> BuildingFootprints(OsmElement element)
            {
                var polygons = new List<MapPolygon>();
                if (element is OsmWay way)
                {
                    MapRing ring = RingAssembler.FromClosedWay(data, way, projection, true);
                    if (ring != null) { polygons.Add(new MapPolygon(new List<MapPoint>(ring.Points))); }
                }
                else if (element is OsmRelation relation)
                {
                    polygons.AddRange(RelationPolygons(relation));
                }
                return polygons;
            }

            /// <summary>
            /// Buildings are authoritative: every surface except the chunk ground and water is cut by the footprints of
            /// the solid buildings (courtyards stay open). Ground stays whole as the base. Pieces that lose all area are
            /// removed. The cut outline gets no curb wall: the building wall stands there.
            /// </summary>
            private void CutByBuildings()
            {
                var cut = new CutSet();
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class != CityClass.Building || !BuildingFootprintRule.IsSolid(ce.Element)) { continue; }
                    foreach (MapPolygon polygon in BuildingFootprints(ce.Element))
                    {
                        CutSet part = CutSet.FromPolygon(polygon, section);
                        if (part != null) { cut.Add(part); }
                    }
                }
                if (cut.Count == 0)
                {
                    return;
                }
                var cutPerKind = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var removedPerKind = new SortedDictionary<string, int>(StringComparer.Ordinal);
                double removedArea = 0;
                var kept = new List<SurfacePiece>(result.Pieces.Count);
                foreach (SurfacePiece p in result.Pieces)
                {
                    if (p.Kind == "chunk-ground" || p.Kind == "water" || !p.Bounds.Intersects(cut.All))
                    {
                        kept.Add(p);
                        continue;
                    }
                    TriangleMesh cutMesh = cut.CutMesh(p.Mesh);
                    List<SideWall> walls = cut.CutWalls(p.SideWalls, out bool wallsChanged);
                    if (cutMesh == null && !wallsChanged)
                    {
                        kept.Add(p);
                        continue;
                    }
                    if (cutMesh != null)
                    {
                        removedArea += CutSet.MeshArea(p.Mesh) - CutSet.MeshArea(cutMesh);
                        if (cutMesh.Indices.Count == 0)
                        {
                            removedPerKind.TryGetValue(p.Kind, out int r);
                            removedPerKind[p.Kind] = r + 1;
                            continue;
                        }
                        p.Mesh = cutMesh;
                        cutPerKind.TryGetValue(p.Kind, out int c);
                        cutPerKind[p.Kind] = c + 1;
                    }
                    p.SideWalls.Clear();
                    p.SideWalls.AddRange(walls);
                    kept.Add(p);
                }
                if (cutPerKind.Count == 0 && removedPerKind.Count == 0)
                {
                    return;
                }
                result.Pieces.Clear();
                result.Pieces.AddRange(kept);
                var sb = new System.Text.StringBuilder("overlap: surfaces cut by building footprints (")
                    .Append(removedArea.ToString("0.0", CultureInfo.InvariantCulture)).Append(" m2 removed)");
                foreach (KeyValuePair<string, int> kv in cutPerKind) { sb.Append(", ").Append(kv.Key).Append(" cut ").Append(kv.Value); }
                foreach (KeyValuePair<string, int> kv in removedPerKind) { sb.Append(", ").Append(kv.Key).Append(" removed ").Append(kv.Value); }
                result.Problems.Add(sb.ToString());
            }

            /// <summary>Tops closer than this count as the same level (a tie between pieces).</summary>
            private const double TieHeight = 1e-9;

            /// <summary>
            /// Pieces overlap (buffered streets, footways, areas), and the height order alone leaves the lower mesh under the higher
            /// one (a 1 to 4 mm step) or, at equal height, z-fighting with it. Every collider surface except chunk ground (the base) is cut
            /// by the original meshes of the pieces that outrank it: a strictly higher top, or an equal top that comes later in build order
            /// and differs in class or surface (same class and surface look alike, so they stay). The walkable top is the same, only the
            /// hidden part goes. Outlines (<see cref="SurfacePiece.Polygon"/>) and heights are untouched, so zones and the occupancy map
            /// stay. A fully covered piece keeps an empty mesh.
            /// </summary>
            private void CutByOutranking()
            {
                List<SurfacePiece> pieces = result.Pieces;
                var originals = new List<TriangleMesh>(pieces.Count);
                foreach (SurfacePiece p in pieces) { originals.Add(p.Mesh); }
                var cutters = new Dictionary<int, TriangleMesh>();
                var perKind = new SortedDictionary<string, int>(StringComparer.Ordinal);
                double removedArea = 0;
                for (int i = 0; i < pieces.Count; i++)
                {
                    SurfacePiece low = pieces[i];
                    if (low.Kind == "chunk-ground" || low.Kind == "water" || !low.HasCollider || originals[i].Indices.Count == 0)
                    {
                        continue;
                    }
                    CutSet set = null;
                    for (int j = 0; j < pieces.Count; j++)
                    {
                        SurfacePiece high = pieces[j];
                        if (j == i || !high.HasCollider || high.Kind == "chunk-ground" || originals[j].Indices.Count == 0
                            || !high.Bounds.Intersects(low.Bounds))
                        {
                            continue;
                        }
                        bool outranks = high.TopHeight > low.TopHeight + TieHeight
                            || (Math.Abs(high.TopHeight - low.TopHeight) <= TieHeight && j > i
                                && (high.Class != low.Class || !string.Equals(high.Surface, low.Surface, StringComparison.Ordinal)));
                        if (!outranks) { continue; }
                        if (set == null) { set = new CutSet(); }
                        set.AddMesh(originals[j]);
                    }
                    if (set == null) { continue; }
                    TriangleMesh cut = set.CutMesh(originals[i]);
                    if (cut == null) { continue; }
                    removedArea += CutSet.MeshArea(originals[i]) - CutSet.MeshArea(cut);
                    low.Mesh = cut;
                    perKind.TryGetValue(low.Kind, out int n);
                    perKind[low.Kind] = n + 1;
                }
                if (perKind.Count == 0)
                {
                    return;
                }
                var sb = new System.Text.StringBuilder("overlap: surfaces cut by higher or tied surfaces (")
                    .Append(removedArea.ToString("0.0", CultureInfo.InvariantCulture)).Append(" m2 removed)");
                foreach (KeyValuePair<string, int> kv in perKind) { sb.Append(", ").Append(kv.Key).Append(" cut ").Append(kv.Value); }
                result.Problems.Add(sb.ToString());
            }

            // ------------------------------------------------------------------ railings

            private bool InWater(MapPoint p)
            {
                foreach (Shape water in allWater)
                {
                    if (water.Bounds.Contains(p) && PolygonClip.PointInPolygon(p, water.Ring)) { return true; }
                }
                return false;
            }

            /// <summary>
            /// Railings: both deck edges of every bridge way, the stretches (sampled every 2 m, one sample more on each
            /// side) that lie over water, or over a cutting (inside its outline) for the decks of a cutting bridge. Footways on a
            /// bridge get them too. Flat bridges over streets or rails get none. On decks over a cutting, samples that lie on another
            /// cutting deck piece are dropped (railings stay on the outer edges of a deck group, never across a neighbouring deck).
            /// Decks of raised bridges get railings along their whole length, at the deck top (none on the ramps).
            /// </summary>
            private void BuildRailings()
            {
                if (allWater.Count == 0 && cuttings.Count == 0 && raisedDeckTops.Count == 0)
                {
                    return;
                }
                const double step = SurfaceRules.RailingSampleStep;
                // Cutting decks only (water bridges keep their output): rings slightly wider than the deck, so a shared edge counts as on it.
                var cuttingRings = new List<KeyValuePair<string, List<MapPoint>>>();
                if (cuttings.Count > 0)
                {
                    foreach (KeyValuePair<string, KeyValuePair<List<MapPoint>, double>> other in bridgeDecks)
                    {
                        if (!cuttingDeckKeys.Contains(other.Key)) { continue; }
                        List<MapPoint> ring = LineBuffer.Buffer(other.Value.Key, other.Value.Value + 0.2);
                        if (ring != null) { cuttingRings.Add(new KeyValuePair<string, List<MapPoint>>(other.Key, ring)); }
                    }
                }
                foreach (KeyValuePair<string, KeyValuePair<List<MapPoint>, double>> deck in bridgeDecks)
                {
                    List<MapPoint> line = deck.Value.Key;
                    double half = deck.Value.Value * 0.5;
                    bool overCutting = cuttings.Count > 0 && cuttingDeckKeys.Contains(deck.Key);
                    bool raised = raisedDeckTops.TryGetValue(deck.Key, out double raisedTop);
                    for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                    {
                        List<MapPoint> edge = LineBuffer.Offset(line, sideIndex == 0 ? half : -half);
                        if (edge == null) { continue; }
                        List<MapPoint> samples = LineBuffer.Sample(edge, step);
                        var wet = new bool[samples.Count];
                        var blocked = new bool[samples.Count];
                        for (int i = 0; i < samples.Count; i++)
                        {
                            wet[i] = raised || InWater(samples[i]) || (overCutting && CuttingAt(samples[i]) != null);
                            if (wet[i] && grid.Mask != null && !grid.Mask.IsIncludedAt(samples[i].X, samples[i].Y)) { wet[i] = false; }
                            if (overCutting && wet[i])
                            {
                                foreach (KeyValuePair<string, List<MapPoint>> other in cuttingRings)
                                {
                                    if (other.Key != deck.Key && PolygonClip.PointInPolygon(samples[i], other.Value)) { blocked[i] = true; break; }
                                }
                                if (blocked[i]) { wet[i] = false; }
                            }
                        }
                        int k = 0;
                        while (k < samples.Count)
                        {
                            if (!wet[k]) { k++; continue; }
                            int end = k;
                            while (end + 1 < samples.Count && wet[end + 1]) { end++; }
                            var railing = new RailingLine { OsmKey = deck.Key, DeckHeight = raised ? raisedTop : SurfaceHeights.Street };
                            for (int i = Math.Max(0, k - 1); i <= Math.Min(samples.Count - 1, end + 1); i++)
                            {
                                if (blocked[i]) { continue; }
                                railing.Points.Add(samples[i]);
                            }
                            if (railing.Points.Count >= 2) { result.Railings.Add(railing); }
                            k = end + 1;
                        }
                    }
                }
            }
        }
    }
}
