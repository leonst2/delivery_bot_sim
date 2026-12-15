using System;
using System.Collections.Generic;

namespace DeliveryBot.CityImport
{
    /// <summary>A closed ring in map coordinates. The first point is not repeated at the end.</summary>
    public sealed class MapRing
    {
        public IReadOnlyList<MapPoint> Points { get; }

        /// <summary>Signed area in m2: positive = counter-clockwise (map frame, y north).</summary>
        public double SignedArea { get; }

        internal MapRing(List<MapPoint> points)
        {
            Points = points;
            SignedArea = ComputeSignedArea(points);
        }

        public static double ComputeSignedArea(IReadOnlyList<MapPoint> points)
        {
            double sum = 0;
            for (int i = 0; i < points.Count; i++)
            {
                MapPoint a = points[i];
                MapPoint b = points[(i + 1) % points.Count];
                sum += a.X * b.Y - b.X * a.Y;
            }
            return sum * 0.5;
        }
    }

    /// <summary>Rings of one multipolygon: outer rings counter-clockwise, inner rings clockwise.</summary>
    public sealed class RingSet
    {
        public List<MapRing> Outers { get; } = new List<MapRing>();
        public List<MapRing> Inners { get; } = new List<MapRing>();

        /// <summary>Human-readable reasons for member ways that could not be closed or resolved (never thrown).</summary>
        public List<string> Problems { get; } = new List<string>();
    }

    /// <summary>
    /// Joins the member ways of a multipolygon relation into closed rings. Deterministic: members are processed
    /// in relation order, the next segment is always the first unused one (lowest member index) that continues
    /// the current ring end, and ways are reversed as needed. Rings are then oriented (outer CCW, inner CW).
    /// Only the roles "outer" and "inner" are used (an empty role is ignored). Unclosable chains and missing ways
    /// or nodes are reported in <see cref="RingSet.Problems"/>.
    /// </summary>
    public static class RingAssembler
    {
        public static RingSet Assemble(OsmData data, OsmRelation relation, GeoProjection projection)
        {
            var result = new RingSet();
            AssembleRole(data, relation, "outer", projection, result.Outers, result.Problems);
            AssembleRole(data, relation, "inner", projection, result.Inners, result.Problems);
            // Outer rings CCW (positive area), inner rings CW (negative area).
            Orient(result.Outers, true);
            Orient(result.Inners, false);
            return result;
        }

        private static void AssembleRole(OsmData data, OsmRelation relation, string role, GeoProjection projection,
            List<MapRing> rings, List<string> problems)
        {
            var segments = new List<List<long>>();
            foreach (OsmMember member in relation.Members)
            {
                if (member.Type != OsmType.Way || member.Role != role)
                {
                    continue;
                }
                if (!data.TryGetWay(member.Ref, out OsmWay way) || way.NodeIds.Count < 2)
                {
                    problems.Add(relation.Key + ": member way/" + member.Ref + " missing or too short");
                    continue;
                }
                segments.Add(new List<long>(way.NodeIds));
            }

            List<List<long>> closedChains = JoinSegments(segments, out List<List<long>> open);
            foreach (List<long> ring in closedChains)
            {
                var points = new List<MapPoint>(ring.Count);
                bool ok = true;
                for (int i = 0; i < ring.Count - 1; i++)
                {
                    if (!data.TryGetNode(ring[i], out OsmNode node))
                    {
                        problems.Add(relation.Key + ": node/" + ring[i] + " missing");
                        ok = false;
                        break;
                    }
                    points.Add(projection.ToMap(node.Lat, node.Lon));
                }
                if (ok && points.Count >= 3)
                {
                    rings.Add(new MapRing(points));
                }
            }
            foreach (List<long> chain in open)
            {
                problems.Add(relation.Key + ": " + role + " chain node/" + chain[0] + " .. node/"
                    + chain[chain.Count - 1] + " is not closed");
            }
        }

        /// <summary>
        /// Joins node-id chains end to end. Returns closed chains (first id == last id, in discovery order) and
        /// reports chains that never close in <paramref name="open"/>. Pure function on ids, for tests.
        /// </summary>
        public static List<List<long>> JoinSegments(IReadOnlyList<List<long>> segments, out List<List<long>> open)
        {
            var closed = new List<List<long>>();
            open = new List<List<long>>();
            var used = new bool[segments.Count];
            for (int start = 0; start < segments.Count; start++)
            {
                if (used[start])
                {
                    continue;
                }
                used[start] = true;
                var chain = new List<long>(segments[start]);
                while (chain[0] != chain[chain.Count - 1])
                {
                    long tail = chain[chain.Count - 1];
                    int next = -1;
                    bool reverse = false;
                    for (int i = 0; i < segments.Count && next < 0; i++)
                    {
                        if (used[i])
                        {
                            continue;
                        }
                        List<long> s = segments[i];
                        if (s[0] == tail)
                        {
                            next = i;
                        }
                        else if (s[s.Count - 1] == tail)
                        {
                            next = i;
                            reverse = true;
                        }
                    }
                    if (next < 0)
                    {
                        break;
                    }
                    used[next] = true;
                    List<long> add = segments[next];
                    if (reverse)
                    {
                        for (int i = add.Count - 2; i >= 0; i--) { chain.Add(add[i]); }
                    }
                    else
                    {
                        for (int i = 1; i < add.Count; i++) { chain.Add(add[i]); }
                    }
                }
                if (chain[0] == chain[chain.Count - 1] && chain.Count >= 4)
                {
                    closed.Add(chain);
                }
                else
                {
                    open.Add(chain);
                }
            }
            return closed;
        }

        private static void Orient(List<MapRing> rings, bool counterClockwise)
        {
            for (int i = 0; i < rings.Count; i++)
            {
                MapRing ring = rings[i];
                if ((ring.SignedArea > 0) != counterClockwise)
                {
                    var reversed = new List<MapPoint>(ring.Points);
                    reversed.Reverse();
                    rings[i] = new MapRing(reversed);
                }
            }
        }

        /// <summary>Ring of a closed way (building outlines, areas). Null if the way is open or a node is missing.</summary>
        public static MapRing FromClosedWay(OsmData data, OsmWay way, GeoProjection projection, bool counterClockwise = true)
        {
            if (!way.IsClosed)
            {
                return null;
            }
            var points = new List<MapPoint>(way.NodeIds.Count - 1);
            for (int i = 0; i < way.NodeIds.Count - 1; i++)
            {
                if (!data.TryGetNode(way.NodeIds[i], out OsmNode node))
                {
                    return null;
                }
                points.Add(projection.ToMap(node.Lat, node.Lon));
            }
            var ring = new MapRing(points);
            if ((ring.SignedArea > 0) != counterClockwise)
            {
                points.Reverse();
                ring = new MapRing(points);
            }
            return ring;
        }
    }
}
