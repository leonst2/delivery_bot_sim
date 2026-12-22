using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeliveryBot.CityImport
{
    /// <summary>Routes and the problems found while deriving them.</summary>
    public sealed class TramNetworkResult
    {
        /// <summary>Border-to-border routes in fixed order (start node id, length, way ids).</summary>
        public List<TramRoute> Routes { get; } = new List<TramRoute>();

        /// <summary>Dropped branches, caps and similar, sorted and without duplicates.</summary>
        public List<string> Problems { get; } = new List<string>();
    }

    /// <summary>
    /// Derives the tram routes from the classified Tram ways. Way nodes shared between ways are the switches.
    /// Segments are clipped to the section (by segment, not by node), a route starts and ends where a directed
    /// track enters or leaves the section, and consecutive segments of different ways at a shared node may turn
    /// by at most <see cref="MaxTurnDegrees"/>. Yard and siding ways are not routed unless overridden with
    /// include. Pure code, deterministic: fixed iteration order and tie-breaking.
    /// </summary>
    public static class TramNetwork
    {
        /// <summary>Largest turn between consecutive segments of different ways at a shared node.</summary>
        public const double MaxTurnDegrees = 35.0;

        /// <summary>Routes shorter than this are dropped.</summary>
        public const double MinRouteLength = 50.0;

        /// <summary>Speed limit when a way has no usable maxspeed, km/h.</summary>
        public const double DefaultSpeedKmh = 30.0;

        /// <summary>Upper speed limit, km/h.</summary>
        public const double MaxSpeedKmh = 50.0;

        /// <summary>Route count cap; hitting it is reported.</summary>
        public const int MaxRoutes = 100;

        /// <summary>Search step cap that keeps an odd network from exploding; hitting it is reported.</summary>
        public const int MaxSteps = 200000;

        private const double BorderTolerance = 1e-6;

        private sealed class Edge
        {
            public long From;
            public long To;
            public long WayId;
            public MapPoint A;
            public MapPoint B;
            public MapPoint ClipStart;
            public MapPoint ClipEnd;
            public double T0;
            public double T1;
            public double Speed;
            public bool Entry;
            public bool Exit;
        }

        private sealed class Candidate
        {
            public long StartNode;
            public TramRoute Route;
        }

        /// <summary>
        /// Builds the routes from the classified Tram ways of <paramref name="data"/>: directed edges, a depth-first
        /// walk from every section-border entry to a border exit, then ordered candidates. Problems (dropped
        /// branches, dead ends, short routes) are reported in <see cref="TramNetworkResult.Problems"/>. Deterministic.
        /// </summary>
        public static TramNetworkResult Build(OsmData data, CityClassification classification, GeoProjection projection,
            MapRect section, TramOverrides overrides, AreaMask mask = null)
        {
            var result = new TramNetworkResult();
            var problems = new SortedSet<string>(StringComparer.Ordinal);
            var crossings = new HashSet<long>();
            var ways = new List<OsmWay>();
            foreach (ClassifiedElement ce in classification.Elements)
            {
                if (ce.Result.Class != CityClass.Tram)
                {
                    continue;
                }
                if (ce.Element is OsmWay way)
                {
                    ways.Add(way);
                }
                else if (ce.Element is OsmNode node && node.Tag("railway") == "tram_crossing")
                {
                    crossings.Add(node.Id);
                }
            }
            ways.Sort((a, b) => a.Id.CompareTo(b.Id));

            var outgoing = new Dictionary<long, List<Edge>>();
            var entries = new List<Edge>();
            foreach (OsmWay way in ways)
            {
                BuildEdges(way, data, projection, section, overrides, mask, outgoing, entries);
            }
            foreach (List<Edge> list in outgoing.Values)
            {
                list.Sort(CompareEdges);
            }
            entries.Sort(CompareEdges);

            var candidates = new List<Candidate>();
            int steps = 0;
            bool stepCap = false;
            foreach (Edge entry in entries)
            {
                var path = new List<Edge>();
                var visited = new HashSet<long> { entry.From };
                Walk(entry, path, visited, outgoing, crossings, candidates, problems, ref steps, ref stepCap);
                if (stepCap)
                {
                    break;
                }
            }
            if (stepCap)
            {
                problems.Add("tram routes: search stopped after " + MaxSteps.ToString(CultureInfo.InvariantCulture) + " steps");
            }

            candidates.Sort(CompareCandidates);
            for (int i = 0; i < candidates.Count; i++)
            {
                if (i >= MaxRoutes)
                {
                    problems.Add("tram routes: capped at " + MaxRoutes.ToString(CultureInfo.InvariantCulture)
                        + " routes, " + (candidates.Count - MaxRoutes).ToString(CultureInfo.InvariantCulture) + " more found");
                    break;
                }
                result.Routes.Add(candidates[i].Route);
            }
            result.Problems.AddRange(problems);
            return result;
        }

        // ------------------------------------------------------------------ graph

        private static int CompareEdges(Edge a, Edge b)
        {
            int c = a.From.CompareTo(b.From);
            if (c != 0) { return c; }
            c = a.To.CompareTo(b.To);
            if (c != 0) { return c; }
            c = a.WayId.CompareTo(b.WayId);
            // T0 only separates the parts of one segment that a mask split; without a mask equal keys mean equal geometry.
            return c != 0 ? c : a.T0.CompareTo(b.T0);
        }

        private static int CompareCandidates(Candidate a, Candidate b)
        {
            int c = a.StartNode.CompareTo(b.StartNode);
            if (c != 0) { return c; }
            c = a.Route.Length.CompareTo(b.Route.Length);
            if (c != 0) { return c; }
            IReadOnlyList<long> wa = a.Route.WayIds;
            IReadOnlyList<long> wb = b.Route.WayIds;
            int n = Math.Min(wa.Count, wb.Count);
            for (int i = 0; i < n; i++)
            {
                c = wa[i].CompareTo(wb[i]);
                if (c != 0) { return c; }
            }
            c = wa.Count.CompareTo(wb.Count);
            if (c != 0) { return c; }
            IReadOnlyList<MapPoint> pa = a.Route.Points;
            IReadOnlyList<MapPoint> pb = b.Route.Points;
            n = Math.Min(pa.Count, pb.Count);
            for (int i = 0; i < n; i++)
            {
                c = pa[i].X.CompareTo(pb[i].X);
                if (c != 0) { return c; }
                c = pa[i].Y.CompareTo(pb[i].Y);
                if (c != 0) { return c; }
            }
            return pa.Count.CompareTo(pb.Count);
        }

        private static bool OnBorder(MapPoint p, MapRect r)
        {
            return Math.Abs(p.X - r.MinX) < BorderTolerance || Math.Abs(p.X - r.MaxX) < BorderTolerance
                || Math.Abs(p.Y - r.MinY) < BorderTolerance || Math.Abs(p.Y - r.MaxY) < BorderTolerance;
        }

        /// <summary>The way's speed limit in m/s: maxspeed in km/h (or mph), default 30, cap 50.</summary>
        public static double SpeedOf(OsmWay way)
        {
            double kmh = DefaultSpeedKmh;
            string tag = way.Tag("maxspeed");
            if (!string.IsNullOrEmpty(tag))
            {
                int end = 0;
                while (end < tag.Length && (char.IsDigit(tag[end]) || tag[end] == '.')) { end++; }
                if (end > 0 && double.TryParse(tag.Substring(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0)
                {
                    kmh = tag.IndexOf("mph", StringComparison.OrdinalIgnoreCase) >= 0 ? v * 1.609344 : v;
                }
            }
            return Math.Min(kmh, MaxSpeedKmh) / 3.6;
        }

        private static void BuildEdges(OsmWay way, OsmData data, GeoProjection projection, MapRect section,
            TramOverrides overrides, AreaMask mask, Dictionary<long, List<Edge>> outgoing, List<Edge> entries)
        {
            TramWayOverride over = TramWayOverride.Both;
            bool hasOverride = overrides != null && overrides.TryGet(way.Id, out over);
            if (hasOverride && over == TramWayOverride.Exclude)
            {
                return;
            }
            string service = way.Tag("service");
            if ((service == "yard" || service == "siding") && !(hasOverride && over == TramWayOverride.Include))
            {
                return;
            }
            bool forward = true;
            bool backward = true;
            if (hasOverride && over == TramWayOverride.Forward) { backward = false; }
            else if (hasOverride && over == TramWayOverride.Backward) { forward = false; }
            else if (!hasOverride || over != TramWayOverride.Both)
            {
                string preferred = way.Tag("railway:preferred_direction");
                string oneway = way.Tag("oneway");
                if (preferred == "forward") { backward = false; }
                else if (preferred == "backward") { forward = false; }
                else if (oneway == "yes" || oneway == "1" || oneway == "true") { backward = false; }
                else if (oneway == "-1") { forward = false; }
            }

            var ids = new List<long>();
            var points = new List<MapPoint>();
            foreach (long id in way.NodeIds)
            {
                if (data.TryGetNode(id, out OsmNode node))
                {
                    ids.Add(id);
                    points.Add(projection.ToMap(node.Lat, node.Lon));
                }
            }
            double speed = SpeedOf(way);
            int segs = ids.Count - 1;
            var spans = new List<double[]>[Math.Max(segs, 0)];
            var reachStart = new bool[Math.Max(segs, 0)];
            var reachEnd = new bool[Math.Max(segs, 0)];
            for (int i = 0; i < segs; i++)
            {
                spans[i] = new List<double[]>();
                if (ids[i] == ids[i + 1])
                {
                    continue;
                }
                if (!PolygonClip.ClipSegment(points[i], points[i + 1], section, out double t0, out double t1))
                {
                    continue;
                }
                double length = LineBuffer.Distance(points[i], points[i + 1]);
                if (mask == null)
                {
                    if ((t1 - t0) * length >= 1e-6)
                    {
                        spans[i].Add(new[] { t0, t1 });
                    }
                }
                else
                {
                    foreach (double[] m in MaskSpans(points[i], points[i + 1], length, mask))
                    {
                        double lo = Math.Max(t0, m[0]);
                        double hi = Math.Min(t1, m[1]);
                        if (hi > lo && (hi - lo) * length >= 1e-6)
                        {
                            spans[i].Add(new[] { lo, hi });
                        }
                    }
                }
                foreach (double[] sp in spans[i])
                {
                    if (sp[0] <= 0) { reachStart[i] = true; }
                    if (sp[1] >= 1) { reachEnd[i] = true; }
                }
            }
            for (int i = 0; i < segs; i++)
            {
                foreach (double[] sp in spans[i])
                {
                    bool startCut = false;
                    bool endCut = false;
                    if (mask != null && sp[0] <= 0)
                    {
                        int j = i - 1;
                        while (j >= 0 && ids[j] == ids[j + 1]) { j--; }
                        startCut = j >= 0 ? !reachEnd[j] : !ProbeIncluded(points[i], points[i + 1], -1, mask);
                    }
                    if (mask != null && sp[1] >= 1)
                    {
                        int j = i + 1;
                        while (j < segs && ids[j] == ids[j + 1]) { j++; }
                        endCut = j < segs ? !reachStart[j] : !ProbeIncluded(points[i + 1], points[i], -1, mask);
                    }
                    if (forward) { AddEdge(ids[i], ids[i + 1], points[i], points[i + 1], sp[0], sp[1], way.Id, speed, section, startCut, endCut, outgoing, entries); }
                    if (backward) { AddEdge(ids[i + 1], ids[i], points[i + 1], points[i], 1 - sp[1], 1 - sp[0], way.Id, speed, section, endCut, startCut, outgoing, entries); }
                }
            }
        }

        /// <summary>Parameter spans of the segment a-b inside the mask (seams merged), in order.</summary>
        private static List<double[]> MaskSpans(MapPoint a, MapPoint b, double length, AreaMask mask)
        {
            var result = new List<double[]>();
            List<List<MapPoint>> parts = mask.ClipPolyline(new[] { a, b });
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            foreach (List<MapPoint> part in parts)
            {
                MapPoint first = part[0];
                MapPoint last = part[part.Count - 1];
                result.Add(new[] { ParamOf(first, a, b, dx, dy, len2), ParamOf(last, a, b, dx, dy, len2) });
            }
            result.Sort((p, q) => p[0].CompareTo(q[0]));
            return result;
        }

        private static double ParamOf(MapPoint p, MapPoint a, MapPoint b, double dx, double dy, double len2)
        {
            if (p.X == a.X && p.Y == a.Y) { return 0; }
            if (p.X == b.X && p.Y == b.Y) { return 1; }
            double t = len2 > 0 ? ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2 : 0;
            return t < 1e-9 ? 0 : t > 1 - 1e-9 ? 1 : t;
        }

        /// <summary>True when the point 1 mm beyond <paramref name="at"/>, away from <paramref name="toward"/> (sign -1), is inside the mask.</summary>
        private static bool ProbeIncluded(MapPoint at, MapPoint toward, int sign, AreaMask mask)
        {
            double len = LineBuffer.Distance(at, toward);
            if (len <= 0) { return true; }
            const double eps = 1e-3;
            double k = sign * eps / len;
            return mask.IsIncludedAt(at.X + (toward.X - at.X) * k, at.Y + (toward.Y - at.Y) * k);
        }

        private static MapPoint Lerp(MapPoint a, MapPoint b, double t)
        {
            return t <= 0 ? a : t >= 1 ? b : new MapPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        private static void AddEdge(long from, long to, MapPoint a, MapPoint b, double t0, double t1, long wayId, double speed,
            MapRect section, bool startCut, bool endCut, Dictionary<long, List<Edge>> outgoing, List<Edge> entries)
        {
            var e = new Edge
            {
                From = from, To = to, WayId = wayId, A = a, B = b, T0 = t0, T1 = t1, Speed = speed,
                ClipStart = Lerp(a, b, t0), ClipEnd = Lerp(a, b, t1)
            };
            e.Entry = t0 > 0 || startCut || OnBorder(e.ClipStart, section);
            e.Exit = t1 < 1 || endCut || OnBorder(e.ClipEnd, section);
            if (!outgoing.TryGetValue(from, out List<Edge> list))
            {
                list = new List<Edge>();
                outgoing[from] = list;
            }
            list.Add(e);
            if (e.Entry)
            {
                entries.Add(e);
            }
        }

        // ------------------------------------------------------------------ search

        private static double TurnDegrees(Edge a, Edge b)
        {
            double ax = a.B.X - a.A.X, ay = a.B.Y - a.A.Y;
            double bx = b.B.X - b.A.X, by = b.B.Y - b.A.Y;
            double la = Math.Sqrt(ax * ax + ay * ay);
            double lb = Math.Sqrt(bx * bx + by * by);
            if (la <= 0 || lb <= 0)
            {
                return 180.0;
            }
            double cos = Math.Max(-1.0, Math.Min(1.0, (ax * bx + ay * by) / (la * lb)));
            return Math.Acos(cos) * 180.0 / Math.PI;
        }

        private static void Walk(Edge edge, List<Edge> path, HashSet<long> visited, Dictionary<long, List<Edge>> outgoing,
            HashSet<long> crossings, List<Candidate> candidates, SortedSet<string> problems, ref int steps, ref bool stepCap)
        {
            if (++steps > MaxSteps)
            {
                stepCap = true;
                return;
            }
            path.Add(edge);
            visited.Add(edge.To);
            if (edge.Exit)
            {
                Emit(path, crossings, candidates, problems);
            }
            else
            {
                bool any = false;
                if (outgoing.TryGetValue(edge.To, out List<Edge> next))
                {
                    foreach (Edge n in next)
                    {
                        if (n.T0 > 0)
                        {
                            continue; // starts mid-segment (mask cut): an entry only, never a continuation
                        }
                        if (n.WayId != edge.WayId && TurnDegrees(edge, n) > MaxTurnDegrees)
                        {
                            continue;
                        }
                        if (n.WayId == edge.WayId && n.To == edge.From)
                        {
                            continue; // the same way back is not a branch
                        }
                        if (visited.Contains(n.To))
                        {
                            problems.Add("tram route from node " + path[0].From.ToString(CultureInfo.InvariantCulture)
                                + " dropped: branch via way " + n.WayId.ToString(CultureInfo.InvariantCulture)
                                + " revisits node " + n.To.ToString(CultureInfo.InvariantCulture));
                            continue;
                        }
                        any = true;
                        Walk(n, path, visited, outgoing, crossings, candidates, problems, ref steps, ref stepCap);
                        if (stepCap)
                        {
                            return;
                        }
                    }
                }
                if (!any)
                {
                    problems.Add("tram route dropped: interior dead end at node " + edge.To.ToString(CultureInfo.InvariantCulture)
                        + " (way " + edge.WayId.ToString(CultureInfo.InvariantCulture) + ")");
                }
            }
            visited.Remove(edge.To);
            path.RemoveAt(path.Count - 1);
        }

        private static void Emit(List<Edge> path, HashSet<long> crossings, List<Candidate> candidates, SortedSet<string> problems)
        {
            var points = new List<MapPoint> { path[0].ClipStart };
            var vertexNode = new List<long> { path[0].T0 <= 0 ? path[0].From : 0 };
            var speeds = new List<double>();
            var ways = new List<long>();
            foreach (Edge e in path)
            {
                points.Add(e.ClipEnd);
                vertexNode.Add(e.T1 >= 1 ? e.To : 0);
                speeds.Add(e.Speed);
                if (ways.Count == 0 || ways[ways.Count - 1] != e.WayId)
                {
                    ways.Add(e.WayId);
                }
            }
            var crossingArcs = new List<double>();
            double arc = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0)
                {
                    arc += LineBuffer.Distance(points[i - 1], points[i]);
                }
                if (vertexNode[i] != 0 && crossings.Contains(vertexNode[i]))
                {
                    crossingArcs.Add(arc);
                }
            }
            if (arc < MinRouteLength)
            {
                problems.Add("tram route from node " + path[0].From.ToString(CultureInfo.InvariantCulture) + " via way "
                    + path[0].WayId.ToString(CultureInfo.InvariantCulture) + " dropped: "
                    + arc.ToString("0.0", CultureInfo.InvariantCulture) + " m is shorter than "
                    + MinRouteLength.ToString("0", CultureInfo.InvariantCulture) + " m");
                return;
            }
            candidates.Add(new Candidate
            {
                StartNode = path[0].From,
                Route = new TramRoute(points, speeds, crossingArcs, ways)
            });
        }
    }
}
