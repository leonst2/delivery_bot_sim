using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeliveryBot.CityImport
{
    /// <summary>How the surface under and on a bridge is modelled.</summary>
    public enum BridgeMode
    {
        /// <summary>The deck lies at street level and nothing is lowered (footbridges, crossings of water).</summary>
        Flat,
        /// <summary>The deck stays at street level and what lies under the outline is lowered (deck over rails or streets).</summary>
        Cutting,
        /// <summary>The deck is lifted and ramps lead up to it. Only by override.</summary>
        Raised
    }

    /// <summary>What lies under a deck.</summary>
    public enum UnderKind
    {
        Water,
        Path,
        Street,
        Rail
    }

    /// <summary>The way under a deck that fixes the clearance, with the clearance it asks for.</summary>
    public readonly struct BridgeCrossing
    {
        public long WayId { get; }
        public UnderKind Kind { get; }

        /// <summary>Clearance this way asks for, metres (table value, or <c>maxheight</c> plus margin, plus layer stacking).</summary>
        public double Clearance { get; }

        public BridgeCrossing(long wayId, UnderKind kind, double clearance)
        {
            WayId = wayId;
            Kind = kind;
            Clearance = clearance;
        }
    }

    /// <summary>The clearance table and the ramp rule. Pure functions, all values in metres or as a slope (rise / run).</summary>
    public static class BridgeClearance
    {
        /// <summary>Water or canal: mid of 1.5 to 2.5 m.</summary>
        public const double Water = 2.0;
        /// <summary>Path or footway: mid of 2.5 to 3.0 m.</summary>
        public const double Path = 2.75;
        /// <summary>Street: 4.5 m.</summary>
        public const double Street = 4.5;
        /// <summary>Rail or tram (overhead wire): mid of 5.0 to 5.5 m.</summary>
        public const double Rail = 5.25;
        /// <summary>Added to a numeric <c>maxheight</c> of the way below.</summary>
        public const double MaxHeightMargin = 0.5;
        /// <summary>Added for every <c>layer</c> level between the way below and the deck beyond the first.</summary>
        public const double LayerStep = 4.5;
        /// <summary>Steepest ramp slope (rise / run), the design value of the plan.</summary>
        public const double MaxRampSlope = 0.06;

        /// <summary>The table value for what lies under a deck.</summary>
        public static double ForKind(UnderKind kind)
        {
            switch (kind)
            {
                case UnderKind.Water: return Water;
                case UnderKind.Path: return Path;
                case UnderKind.Street: return Street;
                default: return Rail;
            }
        }

        /// <summary>
        /// Clearance for one way below. A numeric <paramref name="maxHeight"/> replaces the table value (value plus margin).
        /// <paramref name="levels"/> is the layer difference between deck and way below (at least 1); every level beyond
        /// the first adds <see cref="LayerStep"/>.
        /// </summary>
        public static double Compute(UnderKind kind, double? maxHeight, int levels)
        {
            double basis = maxHeight.HasValue ? maxHeight.Value + MaxHeightMargin : ForKind(kind);
            return basis + Math.Max(0, levels - 1) * LayerStep;
        }

        /// <summary>
        /// Parses a <c>maxheight</c> tag: a plain number of metres ("4.2", "4.2 m", "4.2m"). "default", "none", feet and
        /// everything else give null.
        /// </summary>
        public static double? ParseMaxHeight(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }
            string text = value.Trim();
            if (text.EndsWith("m", StringComparison.Ordinal))
            {
                text = text.Substring(0, text.Length - 1).TrimEnd();
            }
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double metres)
                && !double.IsNaN(metres) && !double.IsInfinity(metres) && metres > 0.0)
            {
                return metres;
            }
            return null;
        }

        /// <summary>
        /// The ramp for a rise: the shortest run at <paramref name="maxSlope"/> (rise / maxSlope). It is reachable only if
        /// <paramref name="availableApproach"/> holds that run, otherwise the bridge is flagged unreachable and no steeper ramp is built.
        /// A rise of 0 or less needs no ramp.
        /// </summary>
        public static RampPlan PlanRamp(double rise, double availableApproach, double maxSlope = MaxRampSlope)
        {
            if (rise <= 0.0)
            {
                return new RampPlan(0.0, 0.0, true);
            }
            double length = rise / maxSlope;
            return new RampPlan(length, maxSlope, availableApproach >= length);
        }
    }

    /// <summary>Result of <see cref="BridgeClearance.PlanRamp"/>.</summary>
    public readonly struct RampPlan
    {
        /// <summary>Run of the ramp, metres.</summary>
        public double Length { get; }
        /// <summary>Slope of the ramp (rise / run).</summary>
        public double Slope { get; }
        /// <summary>False if the approach is too short for the rise at the maximum slope: no ramp is built then.</summary>
        public bool Reachable { get; }

        public RampPlan(double length, double slope, bool reachable)
        {
            Length = length;
            Slope = slope;
            Reachable = reachable;
        }
    }

    /// <summary>Which ways meet at a node. OSM data has no such index. Ways are listed in ascending id order.</summary>
    public sealed class OsmNodeWayIndex
    {
        private static readonly IReadOnlyList<OsmWay> None = new OsmWay[0];

        private readonly Dictionary<long, List<OsmWay>> m_ByNode = new Dictionary<long, List<OsmWay>>();

        /// <summary>Indexes every way of the snapshot (each way once per node, closed ways once at their first node).</summary>
        public OsmNodeWayIndex(OsmData data)
        {
            foreach (OsmWay way in data.Ways)
            {
                long previous = long.MinValue;
                var seen = new HashSet<long>();
                foreach (long nodeId in way.NodeIds)
                {
                    if (nodeId == previous || !seen.Add(nodeId))
                    {
                        previous = nodeId;
                        continue;
                    }
                    previous = nodeId;
                    if (!m_ByNode.TryGetValue(nodeId, out List<OsmWay> list))
                    {
                        list = new List<OsmWay>();
                        m_ByNode[nodeId] = list;
                    }
                    list.Add(way);
                }
            }
        }

        /// <summary>The ways through a node, ascending by id. Empty for an unknown node.</summary>
        public IReadOnlyList<OsmWay> WaysAt(long nodeId)
        {
            return m_ByNode.TryGetValue(nodeId, out List<OsmWay> list) ? list : None;
        }
    }

    /// <summary>One bridge: the deck ways that belong together, how it is modelled and how high.</summary>
    public sealed class Bridge
    {
        /// <summary>The smallest deck way id; names the bridge in reports.</summary>
        public long Id { get; }

        /// <summary>The deck ways (highway or railway ways with a bridge tag), ascending by id.</summary>
        public IReadOnlyList<long> WayIds { get; }

        /// <summary>The outline ways (man_made=bridge, building=bridge) that tie the decks together, ascending by id.</summary>
        public IReadOnlyList<long> OutlineIds { get; }

        /// <summary>What lies under the decks, ordered by way id. Empty if nothing was found below.</summary>
        public IReadOnlyList<BridgeCrossing> Crossings { get; }

        public BridgeMode Mode { get; }

        /// <summary>
        /// Deck height above ground (<see cref="BridgeMode.Raised"/>), cutting depth below the deck
        /// (<see cref="BridgeMode.Cutting"/>) or the clearance the ways below ask for (<see cref="BridgeMode.Flat"/>, informative), metres.
        /// </summary>
        public double Height { get; }

        /// <summary>True if an override fixed the mode or the height.</summary>
        public bool Overridden { get; }

        /// <summary>Sum of the deck way lengths, metres (the ways are parallel, so this is a size measure, not a span).</summary>
        public double DeckLength { get; }

        internal Bridge(long id, IReadOnlyList<long> wayIds, IReadOnlyList<long> outlineIds,
            IReadOnlyList<BridgeCrossing> crossings, BridgeMode mode, double height, bool overridden, double deckLength)
        {
            Id = id;
            WayIds = wayIds;
            OutlineIds = outlineIds;
            Crossings = crossings;
            Mode = mode;
            Height = height;
            Overridden = overridden;
            DeckLength = deckLength;
        }
    }

    /// <summary>
    /// Groups the bridge ways of a snapshot into bridges and gives each a mode and a height. Deck ways that share an outline
    /// (shared node, or a deck middle inside the outline) or a node form one bridge, so parallel carriageways get one height.
    /// The mode is flat by default and cutting when a rail or street way crosses under a deck; raised only by
    /// <see cref="BridgeOverrides"/>. Deterministic: id order, no randomness. Pure data, no scene access.
    /// </summary>
    public sealed class BridgeModel
    {
        private readonly List<Bridge> m_Bridges;
        private readonly Dictionary<long, Bridge> m_ByWay = new Dictionary<long, Bridge>();

        private BridgeModel(List<Bridge> bridges)
        {
            m_Bridges = bridges;
            foreach (Bridge bridge in bridges)
            {
                foreach (long id in bridge.WayIds)
                {
                    m_ByWay[id] = bridge;
                }
            }
        }

        /// <summary>All bridges, ascending by <see cref="Bridge.Id"/>.</summary>
        public IReadOnlyList<Bridge> Bridges => m_Bridges;

        /// <summary>The bridge a deck way belongs to.</summary>
        public bool TryGetBridgeOfWay(long wayId, out Bridge bridge)
        {
            return m_ByWay.TryGetValue(wayId, out bridge);
        }

        /// <summary>An empty model (no bridge).</summary>
        public static BridgeModel Empty => new BridgeModel(new List<Bridge>());

        /// <summary>
        /// Builds the model. <paramref name="overrides"/> may be null. Problems (an override that names no bridge, a height on a
        /// flat bridge) go to <paramref name="problems"/>; nothing throws.
        /// </summary>
        public static BridgeModel Build(OsmData data, BridgeOverrides overrides, List<string> problems)
        {
            var decks = new List<OsmWay>();
            var outlines = new List<OsmWay>();
            foreach (OsmWay way in data.Ways)
            {
                if (way.NodeIds.Count < 2)
                {
                    continue;
                }
                if (IsDeck(way))
                {
                    decks.Add(way);
                }
                else if (IsOutline(way))
                {
                    outlines.Add(way);
                }
            }
            if (decks.Count == 0)
            {
                ReportUnknownOverrides(overrides, new Dictionary<long, Bridge>(), problems);
                return new BridgeModel(new List<Bridge>());
            }

            MapPoint origin = FirstPoint(data);
            var projection = new GeoProjection(origin.Y, origin.X);
            var nodeIndex = new OsmNodeWayIndex(data);

            // Union-find over decks: shared node, or shared outline.
            var parent = new int[decks.Count];
            for (int i = 0; i < parent.Length; i++) { parent[i] = i; }
            var deckIndex = new Dictionary<long, int>();
            for (int i = 0; i < decks.Count; i++) { deckIndex[decks[i].Id] = i; }
            foreach (OsmWay deck in decks)
            {
                foreach (long nodeId in deck.NodeIds)
                {
                    foreach (OsmWay other in nodeIndex.WaysAt(nodeId))
                    {
                        if (other.Id != deck.Id && deckIndex.TryGetValue(other.Id, out int j))
                        {
                            Union(parent, deckIndex[deck.Id], j);
                        }
                    }
                }
            }
            var outlinesOfDeck = new List<List<long>>();
            for (int i = 0; i < decks.Count; i++) { outlinesOfDeck.Add(new List<long>()); }
            foreach (OsmWay outline in outlines)
            {
                List<MapPoint> ring = ProjectWay(data, projection, outline);
                if (ring == null || ring.Count < 4)
                {
                    continue;
                }
                var outlineNodes = new HashSet<long>(outline.NodeIds);
                int first = -1;
                for (int i = 0; i < decks.Count; i++)
                {
                    if (!DeckInOutline(data, projection, decks[i], outlineNodes, ring))
                    {
                        continue;
                    }
                    outlinesOfDeck[i].Add(outline.Id);
                    if (first < 0) { first = i; } else { Union(parent, first, i); }
                }
            }

            // Collect groups, in order of the smallest deck id (decks are id-ordered, so the first member is the smallest).
            var groups = new SortedDictionary<int, List<int>>();
            for (int i = 0; i < decks.Count; i++)
            {
                int root = Find(parent, i);
                if (!groups.TryGetValue(root, out List<int> members))
                {
                    members = new List<int>();
                    groups[root] = members;
                }
                members.Add(i);
            }

            List<UnderCandidate> candidates = CollectCandidates(data, projection);
            var bridges = new List<Bridge>();
            var byWay = new Dictionary<long, Bridge>();
            foreach (List<int> members in groups.Values)
            {
                bridges.Add(BuildBridge(data, projection, decks, members, outlinesOfDeck, candidates, overrides, problems));
            }
            bridges.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (Bridge bridge in bridges)
            {
                foreach (long id in bridge.WayIds) { byWay[id] = bridge; }
            }
            ReportUnknownOverrides(overrides, byWay, problems);
            return new BridgeModel(bridges);
        }

        /// <summary>A highway or railway way with a bridge tag (any value but "no") that is not underground.</summary>
        public static bool IsDeck(OsmWay way)
        {
            return SurfaceRules.IsBridge(way)
                && (way.Tag("highway") != null || way.Tag("railway") != null)
                && !CityClassifier.IsUnderground(way.Tags);
        }

        /// <summary>A closed way that outlines a bridge or a skyway (man_made=bridge, building=bridge).</summary>
        public static bool IsOutline(OsmWay way)
        {
            return way.IsClosed && (way.Tag("man_made") == "bridge" || way.Tag("building") == "bridge");
        }

        /// <summary>What a way is when it lies under a deck, or null if it is not relevant (not a way that can pass under a deck).
        /// Underground state is not checked here: <see cref="Build"/> skips underground street, rail and path ways, since the importer drops them.</summary>
        public static UnderKind? ClassifyUnder(OsmWay way)
        {
            if (SurfaceRules.IsBridge(way))
            {
                return null;
            }
            string waterway = way.Tag("waterway");
            if (waterway != null)
            {
                switch (waterway)
                {
                    case "river":
                    case "stream":
                    case "canal":
                    case "ditch":
                    case "drain":
                    case "riverbank":
                    case "dock":
                        return UnderKind.Water;
                    default:
                        return null;
                }
            }
            if (way.Tag("natural") == "water")
            {
                return UnderKind.Water;
            }
            string railway = way.Tag("railway");
            if (railway != null)
            {
                switch (railway)
                {
                    case "rail":
                    case "tram":
                    case "light_rail":
                    case "subway":
                    case "narrow_gauge":
                    case "funicular":
                    case "monorail":
                    case "preserved":
                        return UnderKind.Rail;
                    default:
                        return null;
                }
            }
            string highway = way.Tag("highway");
            if (highway != null)
            {
                switch (highway)
                {
                    case "footway":
                    case "path":
                    case "cycleway":
                    case "steps":
                    case "pedestrian":
                    case "bridleway":
                    case "track":
                        return UnderKind.Path;
                    case "proposed":
                    case "construction":
                    case "razed":
                    case "abandoned":
                    case "platform":
                    case "bus_stop":
                    case "rest_area":
                    case "services":
                    case "corridor":
                    case "elevator":
                        return null;
                    default:
                        return UnderKind.Street;
                }
            }
            return null;
        }

        /// <summary>The <c>layer</c> tag as an integer; missing or invalid gives <paramref name="fallback"/>.</summary>
        public static int LayerOf(OsmWay way, int fallback)
        {
            string layer = way.Tag("layer");
            return layer != null && int.TryParse(layer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback;
        }

        // ---- internals -------------------------------------------------------------------------------------------------

        private readonly struct UnderCandidate
        {
            public readonly OsmWay Way;
            public readonly UnderKind Kind;
            public readonly List<MapPoint> Points;
            public readonly double MinX, MinY, MaxX, MaxY;

            public UnderCandidate(OsmWay way, UnderKind kind, List<MapPoint> points)
            {
                Way = way;
                Kind = kind;
                Points = points;
                MinX = double.MaxValue; MinY = double.MaxValue; MaxX = double.MinValue; MaxY = double.MinValue;
                foreach (MapPoint p in points)
                {
                    if (p.X < MinX) { MinX = p.X; }
                    if (p.X > MaxX) { MaxX = p.X; }
                    if (p.Y < MinY) { MinY = p.Y; }
                    if (p.Y > MaxY) { MaxY = p.Y; }
                }
            }
        }

        private static Bridge BuildBridge(OsmData data, GeoProjection projection, List<OsmWay> decks, List<int> members,
            List<List<long>> outlinesOfDeck, List<UnderCandidate> candidates, BridgeOverrides overrides, List<string> problems)
        {
            var wayIds = new List<long>();
            var outlineIds = new SortedSet<long>();
            var deckNodes = new HashSet<long>();
            var crossings = new Dictionary<long, BridgeCrossing>();
            double length = 0.0;
            foreach (int member in members)
            {
                OsmWay deck = decks[member];
                wayIds.Add(deck.Id);
                foreach (long outlineId in outlinesOfDeck[member]) { outlineIds.Add(outlineId); }
                foreach (long nodeId in deck.NodeIds) { deckNodes.Add(nodeId); }
            }
            wayIds.Sort();
            foreach (int member in members)
            {
                OsmWay deck = decks[member];
                List<MapPoint> line = ProjectWay(data, projection, deck);
                if (line == null || line.Count < 2)
                {
                    continue;
                }
                length += Length(line);
                double[] deckBounds = BoundsOf(line);
                int deckLayer = LayerOf(deck, 1);
                foreach (UnderCandidate candidate in candidates)
                {
                    if (!BoundsOverlap(candidate, deckBounds) || SharesNode(candidate.Way, deckNodes))
                    {
                        continue;
                    }
                    int underLayer = LayerOf(candidate.Way, 0);
                    int levels = deckLayer - underLayer;
                    if (levels < 1 || !Crosses(candidate.Points, line))
                    {
                        continue;
                    }
                    double clearance = BridgeClearance.Compute(candidate.Kind,
                        BridgeClearance.ParseMaxHeight(candidate.Way.Tag("maxheight")), levels);
                    if (!crossings.TryGetValue(candidate.Way.Id, out BridgeCrossing known) || clearance > known.Clearance)
                    {
                        crossings[candidate.Way.Id] = new BridgeCrossing(candidate.Way.Id, candidate.Kind, clearance);
                    }
                }
            }

            var crossingList = new List<BridgeCrossing>(crossings.Values);
            crossingList.Sort((a, b) => a.WayId.CompareTo(b.WayId));
            double clearanceMax = 0.0;
            bool railOrStreet = false;
            foreach (BridgeCrossing crossing in crossingList)
            {
                clearanceMax = Math.Max(clearanceMax, crossing.Clearance);
                railOrStreet |= crossing.Kind == UnderKind.Rail || crossing.Kind == UnderKind.Street;
            }

            long id = wayIds[0];
            BridgeMode mode = railOrStreet ? BridgeMode.Cutting : BridgeMode.Flat;
            double height = clearanceMax;
            bool overridden = false;
            foreach (long wayId in wayIds)
            {
                if (overrides == null || !overrides.TryGet(wayId, out BridgeOverride value))
                {
                    continue;
                }
                if (overridden)
                {
                    problems?.Add("bridge override: bridge way/" + id.ToString(CultureInfo.InvariantCulture)
                        + " has more than one override; way/" + wayId.ToString(CultureInfo.InvariantCulture) + " is ignored");
                    continue;
                }
                overridden = true;
                mode = value.Mode;
                if (value.Height.HasValue)
                {
                    if (mode == BridgeMode.Flat)
                    {
                        problems?.Add("bridge override way/" + wayId.ToString(CultureInfo.InvariantCulture)
                            + ": height is ignored for a flat bridge");
                    }
                    else
                    {
                        height = value.Height.Value;
                    }
                }
            }
            if (mode == BridgeMode.Raised && height <= 0.0)
            {
                height = BridgeClearance.Water;
            }
            else if (mode == BridgeMode.Cutting && height <= 0.0)
            {
                height = BridgeClearance.Rail;
            }
            return new Bridge(id, wayIds, new List<long>(outlineIds), crossingList, mode, height, overridden, length);
        }

        private static void ReportUnknownOverrides(BridgeOverrides overrides, Dictionary<long, Bridge> byWay, List<string> problems)
        {
            if (overrides == null)
            {
                return;
            }
            foreach (long wayId in overrides.WayIds)
            {
                if (!byWay.ContainsKey(wayId))
                {
                    problems?.Add("bridge override way/" + wayId.ToString(CultureInfo.InvariantCulture) + ": not a bridge deck way");
                }
            }
        }

        private static List<UnderCandidate> CollectCandidates(OsmData data, GeoProjection projection)
        {
            var result = new List<UnderCandidate>();
            foreach (OsmWay way in data.Ways)
            {
                UnderKind? kind = ClassifyUnder(way);
                if (!kind.HasValue || way.NodeIds.Count < 2)
                {
                    continue;
                }
                // The importer drops underground ways, so only water (informative height) may stay.
                if (kind.Value != UnderKind.Water && CityClassifier.IsUnderground(way.Tags))
                {
                    continue;
                }
                List<MapPoint> points = ProjectWay(data, projection, way);
                if (points != null && points.Count >= 2)
                {
                    result.Add(new UnderCandidate(way, kind.Value, points));
                }
            }
            return result;
        }

        private static bool SharesNode(OsmWay way, HashSet<long> nodes)
        {
            foreach (long id in way.NodeIds)
            {
                if (nodes.Contains(id)) { return true; }
            }
            return false;
        }

        private static double[] BoundsOf(List<MapPoint> line)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (MapPoint p in line)
            {
                if (p.X < minX) { minX = p.X; }
                if (p.X > maxX) { maxX = p.X; }
                if (p.Y < minY) { minY = p.Y; }
                if (p.Y > maxY) { maxY = p.Y; }
            }
            return new[] { minX, minY, maxX, maxY };
        }

        private static bool BoundsOverlap(UnderCandidate candidate, double[] b)
        {
            return candidate.MaxX >= b[0] && candidate.MinX <= b[2] && candidate.MaxY >= b[1] && candidate.MinY <= b[3];
        }

        private static bool Crosses(List<MapPoint> a, List<MapPoint> b)
        {
            for (int i = 0; i + 1 < a.Count; i++)
            {
                for (int j = 0; j + 1 < b.Count; j++)
                {
                    if (SegmentsIntersect(a[i], a[i + 1], b[j], b[j + 1])) { return true; }
                }
            }
            return false;
        }

        private static bool SegmentsIntersect(MapPoint p1, MapPoint p2, MapPoint p3, MapPoint p4)
        {
            double d1 = Cross(p3, p4, p1);
            double d2 = Cross(p3, p4, p2);
            double d3 = Cross(p1, p2, p3);
            double d4 = Cross(p1, p2, p4);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        private static double Cross(MapPoint a, MapPoint b, MapPoint c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        private static bool DeckInOutline(OsmData data, GeoProjection projection, OsmWay deck, HashSet<long> outlineNodes,
            List<MapPoint> ring)
        {
            if (SharesNode(deck, outlineNodes))
            {
                return true;
            }
            List<MapPoint> line = ProjectWay(data, projection, deck);
            if (line == null || line.Count < 2)
            {
                return false;
            }
            // The middle of the longest segment is a stable test point for ways that only cross the outline.
            int best = 0;
            double bestLength = -1.0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double l = Distance(line[i], line[i + 1]);
                if (l > bestLength) { bestLength = l; best = i; }
            }
            var mid = new MapPoint((line[best].X + line[best + 1].X) * 0.5, (line[best].Y + line[best + 1].Y) * 0.5);
            return PointInRing(mid, ring);
        }

        private static bool PointInRing(MapPoint p, List<MapPoint> ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                if ((ring[i].Y > p.Y) != (ring[j].Y > p.Y)
                    && p.X < (ring[j].X - ring[i].X) * (p.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static double Length(List<MapPoint> line)
        {
            double sum = 0.0;
            for (int i = 0; i + 1 < line.Count; i++) { sum += Distance(line[i], line[i + 1]); }
            return sum;
        }

        private static double Distance(MapPoint a, MapPoint b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Projects a way; null if a node is missing from the snapshot.</summary>
        private static List<MapPoint> ProjectWay(OsmData data, GeoProjection projection, OsmWay way)
        {
            var points = new List<MapPoint>(way.NodeIds.Count);
            foreach (long id in way.NodeIds)
            {
                if (!data.TryGetNode(id, out OsmNode node))
                {
                    return null;
                }
                points.Add(projection.ToMap(node.Lat, node.Lon));
            }
            return points;
        }

        /// <summary>x = lon, y = lat of the lowest-id node (a fixed projection origin).</summary>
        private static MapPoint FirstPoint(OsmData data)
        {
            return data.Nodes.Count > 0 ? new MapPoint(data.Nodes[0].Lon, data.Nodes[0].Lat) : new MapPoint(0.0, 0.0);
        }

        private static int Find(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        private static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a), rb = Find(parent, b);
            if (ra == rb) { return; }
            // The smaller index (smaller way id) stays the root, so the result doesn't depend on the order of unions.
            if (ra < rb) { parent[rb] = ra; } else { parent[ra] = rb; }
        }
    }
}
