using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class ZoneGridTests
    {
        const int Street = 2;
        const int Sidewalk = 3;
        const int Building = 11;
        const float Radius = 0.45f;
        const float MaxSnap = 5f;
        const int N = 40; // 10 m x 10 m at 0.25 m

        static readonly byte[] Allowed = { 3 };

        static sbyte[] Filled(int code)
        {
            var data = new sbyte[N * N];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = (sbyte)code;
            }
            return data;
        }

        static void Fill(sbyte[] data, int col0, int row0, int col1, int row1, int code)
        {
            for (int row = row0; row <= row1; row++)
            {
                for (int col = col0; col <= col1; col++)
                {
                    data[row * N + col] = (sbyte)code;
                }
            }
        }

        static ZoneGrid Grid(sbyte[] data)
        {
            return new ZoneGrid(0, 0, 0.25, N, N, data, Allowed);
        }

        [Test]
        public void NonFiniteInputs_AreRefused()
        {
            ZoneGrid g = Grid(Filled(Sidewalk));
            float nan = float.NaN, inf = float.PositiveInfinity;
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(nan, 5f), Radius));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(5f, inf), Radius));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(5f, 5f), nan));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(5f, 5f), inf));
            Assert.IsFalse(g.TrySnap(new Vector2(nan, 5f), MaxSnap, Radius, out _, out _));
            Assert.IsFalse(g.TrySnap(new Vector2(5f, -inf), MaxSnap, Radius, out _, out _));
            Assert.IsFalse(g.TrySnap(new Vector2(5f, 5f), nan, Radius, out _, out _));
            Assert.IsFalse(g.TrySnap(new Vector2(5f, 5f), inf, Radius, out _, out _));
            Assert.IsFalse(g.TrySnap(new Vector2(5f, 5f), MaxSnap, nan, out _, out _));
            Assert.IsFalse(g.TrySnap(new Vector2(5f, 5f), MaxSnap, inf, out _, out _));
        }

        [Test]
        public void IsFootprintAllowed_DiscEdgeExactlyOnCellBorder_TouchesNeighbour()
        {
            // Sidewalk columns 0..19 (x < 5.0), street from column 20. Radius 1 at x = 4 reaches x = 5.0 exactly.
            sbyte[] d = Filled(Street);
            Fill(d, 0, 0, 19, N - 1, Sidewalk);
            ZoneGrid g = Grid(d);
            Assert.IsTrue(g.IsFootprintAllowed(new Vector2(4f, 5f), 0.99f));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(4f, 5f), 1f), "tangent disc counts the neighbour cell");
        }

        [Test]
        public void TryCode_FollowsCellConvention()
        {
            sbyte[] d = Filled(Street);
            Fill(d, 4, 8, 4, 8, Sidewalk);
            ZoneGrid g = Grid(d);
            Assert.IsTrue(g.TryCode(1.1, 2.1, out int code));
            Assert.AreEqual(Sidewalk, code);
            Assert.IsTrue(g.TryCode(0.1, 0.1, out code));
            Assert.AreEqual(Street, code);
            Assert.IsFalse(g.TryCode(-0.01, 1, out _));
            Assert.IsFalse(g.TryCode(10.0, 1, out _));
            Assert.IsFalse(g.TryCode(1, 10.0, out _));
        }

        [Test]
        public void Snap_PointOnWideSidewalk_StaysPut()
        {
            sbyte[] d = Filled(Street);
            Fill(d, 0, 10, N - 1, 29, Sidewalk);
            Assert.IsTrue(Grid(d).TrySnap(new Vector2(5f, 5f), MaxSnap, Radius, out Vector2 s, out float dist));
            Assert.AreEqual(new Vector2(5f, 5f), s);
            Assert.AreEqual(0f, dist);
        }

        [Test]
        public void Snap_StreetNextToSidewalk_MovesToFirstFittingCell()
        {
            sbyte[] d = Filled(Street);
            Fill(d, 0, 20, N - 1, N - 1, Sidewalk); // sidewalk y >= 5.0
            ZoneGrid g = Grid(d);
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(5.125f, 4f), Radius));
            Assert.IsTrue(g.TrySnap(new Vector2(5.125f, 4f), MaxSnap, Radius, out Vector2 s, out float dist));
            Assert.AreEqual(5.125f, s.x, 1e-5f);
            Assert.AreEqual(5.625f, s.y, 1e-5f);
            Assert.AreEqual(1.625f, dist, 1e-5f);
            Assert.IsTrue(g.IsFootprintAllowed(s, Radius));
        }

        [Test]
        public void Snap_BuildingBlockWithoutSidewalkNearby_IsRefused()
        {
            sbyte[] d = Filled(Building);
            Fill(d, 0, 0, N - 1, 3, Sidewalk); // sidewalk only at y < 1.0, 9 m away
            Assert.IsFalse(Grid(d).TrySnap(new Vector2(5f, 9.5f), MaxSnap, Radius, out Vector2 s, out float dist));
            Assert.AreEqual(new Vector2(5f, 9.5f), s);
            Assert.AreEqual(0f, dist);
        }

        [Test]
        public void Snap_SidewalkNarrowerThanFootprint_IsRefused()
        {
            sbyte[] d = Filled(Street);
            Fill(d, 0, 20, N - 1, 21, Sidewalk); // 0.5 m strip
            ZoneGrid g = Grid(d);
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(5f, 5.25f), Radius));
            Assert.IsFalse(g.TrySnap(new Vector2(5f, 5.25f), MaxSnap, Radius, out _, out _));
        }

        [Test]
        public void Snap_NarrowStripWithWidePart_SnapsToWidePart()
        {
            sbyte[] d = Filled(Street);
            Fill(d, 0, 20, N - 1, 21, Sidewalk);
            Fill(d, 30, 14, N - 1, 27, Sidewalk); // wide patch x >= 7.5, y 3.5..7.0
            ZoneGrid g = Grid(d);
            Assert.IsTrue(g.TrySnap(new Vector2(7f, 5.25f), MaxSnap, Radius, out Vector2 s, out float dist));
            Assert.AreEqual(8.125f, s.x, 1e-5f);
            Assert.AreEqual(5.125f, s.y, 1e-5f); // rows 20 and 21 tie, the lower row wins
            Assert.AreEqual(Mathf.Sqrt(1.125f * 1.125f + 0.125f * 0.125f), dist, 1e-5f);
            Assert.IsTrue(g.IsFootprintAllowed(s, Radius));
        }

        [Test]
        public void Footprint_CellsOutsideGridAndNoDataAreNotAllowed()
        {
            sbyte[] d = Filled(Sidewalk);
            Fill(d, 20, 20, 20, 20, -1);
            ZoneGrid g = Grid(d);
            Assert.IsTrue(g.IsFootprintAllowed(new Vector2(2f, 2f), Radius));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(0.2f, 5f), Radius));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(9.9f, 5f), Radius));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(5.125f, 5.125f), Radius));
            Assert.IsFalse(g.IsFootprintAllowed(new Vector2(5.125f, 5.125f), 0f));
        }

        [Test]
        public void Snap_AtGridEdge_MovesInwardWithLowerRowTie()
        {
            ZoneGrid g = Grid(Filled(Sidewalk));
            Assert.IsTrue(g.TrySnap(new Vector2(0.2f, 5f), MaxSnap, Radius, out Vector2 s, out float dist));
            Assert.AreEqual(0.625f, s.x, 1e-5f);
            Assert.AreEqual(4.875f, s.y, 1e-5f);
            Assert.AreEqual(Mathf.Sqrt(0.425f * 0.425f + 0.125f * 0.125f), dist, 1e-5f);
        }

        [Test]
        public void Snap_FarOutsideGrid_IsRefused()
        {
            ZoneGrid g = Grid(Filled(Sidewalk));
            Assert.IsFalse(g.TrySnap(new Vector2(-8f, 5f), MaxSnap, Radius, out _, out _));
        }

        [Test]
        public void Snap_EqualDistanceTies_ResolveToLowerColumnDeterministically()
        {
            sbyte[] d = Filled(Street);
            Fill(d, 0, 0, 9, N - 1, Sidewalk);       // x 0..2.5
            Fill(d, 30, 0, N - 1, N - 1, Sidewalk);  // x 7.5..10
            ZoneGrid g = Grid(d);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(g.TrySnap(new Vector2(5f, 5.125f), MaxSnap, Radius, out Vector2 s, out float dist));
                Assert.AreEqual(1.875f, s.x, 1e-5f);
                Assert.AreEqual(5.125f, s.y, 1e-5f);
                Assert.AreEqual(3.125f, dist, 1e-5f);
            }
        }

        [Test]
        public void Snap_BeyondMaxDistance_IsRefused()
        {
            sbyte[] d = Filled(Street);
            Fill(d, 0, 0, 7, N - 1, Sidewalk); // x 0..2.0; nearest fitting centre x = 1.375
            ZoneGrid g = Grid(d);
            Assert.IsTrue(g.TrySnap(new Vector2(3f, 5f), MaxSnap, Radius, out _, out _));
            Assert.IsFalse(g.TrySnap(new Vector2(3f, 5f), 1f, Radius, out _, out _));
        }

        [Test]
        public void InvalidGrid_RefusesEverything()
        {
            var g = new ZoneGrid(0, 0, 0.25, 4, 4, new sbyte[3], Allowed);
            Assert.IsFalse(g.IsValid);
            Assert.IsFalse(g.TryCode(0.1, 0.1, out _));
            Assert.IsFalse(g.IsFootprintAllowed(Vector2.zero, Radius));
            Assert.IsFalse(g.TrySnap(Vector2.zero, MaxSnap, Radius, out _, out _));
        }
    }
}
