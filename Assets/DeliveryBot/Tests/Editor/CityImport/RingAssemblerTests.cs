using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class RingAssemblerTests
    {
        private const double Lat0 = 48.0;
        private const double Lon0 = 10.0;

        // Nodes sit on a 0.001 degree grid; id = 10 * row + col + 1 gives (col, row). Roughly 74 m x 111 m cells.
        private static string NodeJson(long id, int col, int row)
        {
            return "{\"type\":\"node\",\"id\":" + id + ",\"lat\":" + (Lat0 + row * 0.001).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + ",\"lon\":" + (Lon0 + col * 0.001).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "}";
        }

        private static string WayJson(long id, params long[] nodes)
        {
            return "{\"type\":\"way\",\"id\":" + id + ",\"nodes\":[" + string.Join(",", nodes) + "]}";
        }

        private static string Relation(long id, params string[] members)
        {
            var sb = new StringBuilder("{\"type\":\"relation\",\"id\":" + id + ",\"members\":[");
            sb.Append(string.Join(",", members));
            return sb.Append("],\"tags\":{\"type\":\"multipolygon\"}}").ToString();
        }

        private static string Member(long way, string role)
        {
            return "{\"type\":\"way\",\"ref\":" + way + ",\"role\":\"" + role + "\"}";
        }

        // 5x5 grid of nodes: id = 10 * row + col + 1.
        private static OsmData Build(string[] ways, string relation)
        {
            var parts = new List<string>();
            for (int row = 0; row < 5; row++)
            {
                for (int col = 0; col < 5; col++)
                {
                    parts.Add(NodeJson(10 * row + col + 1, col, row));
                }
            }
            parts.AddRange(ways);
            parts.Add(relation);
            return OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
        }

        private static long N(int col, int row) { return 10 * row + col + 1; }

        private static readonly GeoProjection Projection = new GeoProjection(Lat0, Lon0);

        [Test]
        public void SplitOuterWays_AreJoinedIncludingReversed()
        {
            // Square (0,0)-(4,0)-(4,4)-(0,4), given clockwise as two halves, the second one reversed.
            OsmData data = Build(new[]
            {
                WayJson(100, N(0, 0), N(0, 4), N(4, 4)),
                WayJson(101, N(0, 0), N(4, 0), N(4, 4)),
            }, Relation(900, Member(100, "outer"), Member(101, "outer")));
            data.TryGetRelation(900, out OsmRelation relation);
            RingSet set = RingAssembler.Assemble(data, relation, Projection);
            Assert.AreEqual(1, set.Outers.Count);
            Assert.AreEqual(0, set.Inners.Count);
            Assert.AreEqual(0, set.Problems.Count);
            Assert.AreEqual(4, set.Outers[0].Points.Count);
            Assert.Greater(set.Outers[0].SignedArea, 0);
        }

        [Test]
        public void OuterWithInnerHole_IsOrientedOuterCcwInnerCw()
        {
            // Outer given clockwise, inner given counter-clockwise: both must be flipped.
            OsmData data = Build(new[]
            {
                WayJson(100, N(0, 0), N(0, 4), N(4, 4), N(4, 0), N(0, 0)),
                WayJson(101, N(1, 1), N(3, 1), N(3, 3), N(1, 3), N(1, 1)),
            }, Relation(900, Member(100, "outer"), Member(101, "inner")));
            data.TryGetRelation(900, out OsmRelation relation);
            RingSet set = RingAssembler.Assemble(data, relation, Projection);
            Assert.AreEqual(1, set.Outers.Count);
            Assert.AreEqual(1, set.Inners.Count);
            Assert.AreEqual(0, set.Problems.Count);
            Assert.Greater(set.Outers[0].SignedArea, 0);
            Assert.Less(set.Inners[0].SignedArea, 0);
            Assert.Greater(set.Outers[0].SignedArea, -set.Inners[0].SignedArea);
            Assert.AreEqual(4, set.Outers[0].Points.Count);
        }

        [Test]
        public void OpenRing_IsReportedInProblemsWithoutThrowing()
        {
            OsmData data = Build(new[]
            {
                WayJson(100, N(0, 0), N(4, 0), N(4, 4)),
            }, Relation(900, Member(100, "outer")));
            data.TryGetRelation(900, out OsmRelation relation);
            RingSet set = null;
            Assert.DoesNotThrow(() => set = RingAssembler.Assemble(data, relation, Projection));
            Assert.AreEqual(0, set.Outers.Count);
            Assert.AreEqual(1, set.Problems.Count);
            StringAssert.Contains("relation/900", set.Problems[0]);
            StringAssert.Contains("not closed", set.Problems[0]);
        }

        [Test]
        public void MissingMemberWay_IsReported()
        {
            OsmData data = Build(new string[0], Relation(900, Member(555, "outer")));
            data.TryGetRelation(900, out OsmRelation relation);
            RingSet set = RingAssembler.Assemble(data, relation, Projection);
            Assert.AreEqual(0, set.Outers.Count);
            Assert.AreEqual(1, set.Problems.Count);
            StringAssert.Contains("way/555", set.Problems[0]);
        }

        [Test]
        public void EmptyRole_IsIgnored()
        {
            OsmData data = Build(new[]
            {
                WayJson(100, N(0, 0), N(4, 0), N(4, 4), N(0, 4), N(0, 0)),
            }, Relation(900, Member(100, "")));
            data.TryGetRelation(900, out OsmRelation relation);
            RingSet set = RingAssembler.Assemble(data, relation, Projection);
            Assert.AreEqual(0, set.Outers.Count);
            Assert.AreEqual(0, set.Problems.Count);
        }

        [Test]
        public void JoinSegments_JoinsForwardAndReversedAndReportsOpenChains()
        {
            var segments = new List<List<long>>
            {
                new List<long> { 1, 2, 3 },
                new List<long> { 1, 5, 4, 3 },   // reversed relative to the chain end
                new List<long> { 10, 11 },       // lonely open chain
            };
            List<List<long>> closed = RingAssembler.JoinSegments(segments, out List<List<long>> open);
            Assert.AreEqual(1, closed.Count);
            CollectionAssert.AreEqual(new long[] { 1, 2, 3, 4, 5, 1 }, closed[0]);
            Assert.AreEqual(1, open.Count);
            CollectionAssert.AreEqual(new long[] { 10, 11 }, open[0]);
        }

        [Test]
        public void JoinSegments_IsDeterministicAcrossRuns()
        {
            var segments = new List<List<long>>
            {
                new List<long> { 1, 2 }, new List<long> { 2, 3 }, new List<long> { 3, 1 },
            };
            List<List<long>> a = RingAssembler.JoinSegments(segments, out _);
            List<List<long>> b = RingAssembler.JoinSegments(segments, out _);
            CollectionAssert.AreEqual(a[0], b[0]);
            CollectionAssert.AreEqual(new long[] { 1, 2, 3, 1 }, a[0]);
        }

        [Test]
        public void FromClosedWay_OrientsRequestedDirectionAndDropsClosingPoint()
        {
            OsmData data = Build(new[]
            {
                WayJson(100, N(0, 0), N(0, 2), N(2, 2), N(2, 0), N(0, 0)),   // clockwise
            }, Relation(900));
            data.TryGetWay(100, out OsmWay way);
            MapRing ccw = RingAssembler.FromClosedWay(data, way, Projection);
            MapRing cw = RingAssembler.FromClosedWay(data, way, Projection, false);
            Assert.AreEqual(4, ccw.Points.Count);
            Assert.Greater(ccw.SignedArea, 0);
            Assert.Less(cw.SignedArea, 0);
            Assert.AreEqual(ccw.SignedArea, -cw.SignedArea, 1e-6);
        }

        [Test]
        public void FromClosedWay_OpenWayIsNull()
        {
            OsmData data = Build(new[]
            {
                WayJson(100, N(0, 0), N(2, 0), N(2, 2)),
            }, Relation(900));
            data.TryGetWay(100, out OsmWay way);
            Assert.IsNull(RingAssembler.FromClosedWay(data, way, Projection));
        }

        [Test]
        public void ComputeSignedArea_UnitSquareCcwIsPositive()
        {
            var square = new List<MapPoint>
            {
                new MapPoint(0, 0), new MapPoint(2, 0), new MapPoint(2, 2), new MapPoint(0, 2),
            };
            Assert.AreEqual(4.0, MapRing.ComputeSignedArea(square), 1e-12);
            square.Reverse();
            Assert.AreEqual(-4.0, MapRing.ComputeSignedArea(square), 1e-12);
        }
    }
}
