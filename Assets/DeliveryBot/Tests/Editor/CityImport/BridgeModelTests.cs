using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class BridgeModelTests
    {
        private const double OriginLat = 48.37;
        private const double OriginLon = 10.9;

        /// <summary>Builds an Overpass-style snapshot from metre coordinates (x east, y north of the origin).</summary>
        private sealed class Fixture
        {
            private readonly List<string> m_Elements = new List<string>();

            public Fixture Node(long id, double x, double y)
            {
                double lat = OriginLat + y / 111320.0;
                double lon = OriginLon + x / (111320.0 * System.Math.Cos(OriginLat * System.Math.PI / 180.0));
                m_Elements.Add("{\"type\":\"node\",\"id\":" + id + ",\"lat\":" + lat.ToString("R", CultureInfo.InvariantCulture)
                    + ",\"lon\":" + lon.ToString("R", CultureInfo.InvariantCulture) + "}");
                return this;
            }

            public Fixture Way(long id, long[] nodes, params string[] tags)
            {
                var sb = new StringBuilder();
                sb.Append("{\"type\":\"way\",\"id\":").Append(id).Append(",\"nodes\":[").Append(string.Join(",", nodes)).Append("],\"tags\":{");
                for (int i = 0; i < tags.Length; i++)
                {
                    int eq = tags[i].IndexOf('=');
                    if (i > 0) { sb.Append(','); }
                    sb.Append('"').Append(tags[i].Substring(0, eq)).Append("\":\"").Append(tags[i].Substring(eq + 1)).Append('"');
                }
                sb.Append("}}");
                m_Elements.Add(sb.ToString());
                return this;
            }

            public OsmData Build(bool reversed = false)
            {
                var list = new List<string>(m_Elements);
                if (reversed) { list.Reverse(); }
                return OsmData.Parse("{\"elements\":[" + string.Join(",", list) + "]}");
            }

            /// <summary>Same elements in a fixed pseudo-random order.</summary>
            public OsmData BuildShuffled()
            {
                var list = new List<string>(m_Elements);
                var rng = new System.Random(12345);
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    string t = list[i]; list[i] = list[j]; list[j] = t;
                }
                return OsmData.Parse("{\"elements\":[" + string.Join(",", list) + "]}");
            }
        }

        /// <summary>A west-east deck (way 100, nodes 1..2) and a south-north way (way 200, nodes 3..4) crossing it.</summary>
        private static Fixture Crossing(string[] deckTags, string[] underTags)
        {
            return new Fixture()
                .Node(1, -20, 0).Node(2, 20, 0).Node(3, 0, -20).Node(4, 0, 20)
                .Way(100, new long[] { 1, 2 }, deckTags)
                .Way(200, new long[] { 3, 4 }, underTags);
        }

        private static Bridge Single(BridgeModel model)
        {
            Assert.AreEqual(1, model.Bridges.Count);
            return model.Bridges[0];
        }

        private static string Signature(BridgeModel model)
        {
            var sb = new StringBuilder();
            foreach (Bridge b in model.Bridges)
            {
                sb.Append(b.Id).Append('|').Append(string.Join(",", b.WayIds)).Append('|').Append(string.Join(",", b.OutlineIds)).Append('|')
                    .Append(b.Mode).Append('|').Append(b.Height.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(b.Overridden)
                    .Append('|').Append(b.DeckLength.ToString("R", CultureInfo.InvariantCulture));
                foreach (BridgeCrossing c in b.Crossings)
                {
                    sb.Append('|').Append(c.WayId).Append(':').Append(c.Kind).Append(':').Append(c.Clearance.ToString("R", CultureInfo.InvariantCulture));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        // ---- clearance table ----

        [Test]
        public void ParseMaxHeight_PlainMetres()
        {
            Assert.AreEqual(4.2, BridgeClearance.ParseMaxHeight("4.2").Value, 1e-9);
            Assert.AreEqual(4.2, BridgeClearance.ParseMaxHeight("4.2 m").Value, 1e-9);
            Assert.AreEqual(4.2, BridgeClearance.ParseMaxHeight("4.2m").Value, 1e-9);
            Assert.AreEqual(4.0, BridgeClearance.ParseMaxHeight(" 4 ").Value, 1e-9);
        }

        [Test]
        public void ParseMaxHeight_NonMetresGiveNull()
        {
            Assert.IsNull(BridgeClearance.ParseMaxHeight("default"));
            Assert.IsNull(BridgeClearance.ParseMaxHeight("none"));
            Assert.IsNull(BridgeClearance.ParseMaxHeight("13'6\""));
            Assert.IsNull(BridgeClearance.ParseMaxHeight("13.5 ft"));
            Assert.IsNull(BridgeClearance.ParseMaxHeight("0"));
            Assert.IsNull(BridgeClearance.ParseMaxHeight("-2"));
            Assert.IsNull(BridgeClearance.ParseMaxHeight(""));
            Assert.IsNull(BridgeClearance.ParseMaxHeight(null));
        }

        [Test]
        public void Compute_TableMaxHeightAndLayers()
        {
            Assert.AreEqual(BridgeClearance.Rail, BridgeClearance.Compute(UnderKind.Rail, null, 1), 1e-9);
            Assert.AreEqual(BridgeClearance.Water, BridgeClearance.Compute(UnderKind.Water, null, 1), 1e-9);
            Assert.AreEqual(4.2 + BridgeClearance.MaxHeightMargin, BridgeClearance.Compute(UnderKind.Street, 4.2, 1), 1e-9);
            Assert.AreEqual(BridgeClearance.Street + 2 * BridgeClearance.LayerStep, BridgeClearance.Compute(UnderKind.Street, null, 3), 1e-9);
        }

        // ---- ramp rule ----

        [Test]
        public void PlanRamp_Reachable()
        {
            RampPlan plan = BridgeClearance.PlanRamp(3.0, 100.0);
            Assert.IsTrue(plan.Reachable);
            Assert.AreEqual(3.0 / BridgeClearance.MaxRampSlope, plan.Length, 1e-9);
            Assert.AreEqual(BridgeClearance.MaxRampSlope, plan.Slope, 1e-9);
        }

        [Test]
        public void PlanRamp_TooShortApproach_IsUnreachableWithoutSteeperRamp()
        {
            RampPlan plan = BridgeClearance.PlanRamp(3.0, 20.0);
            Assert.IsFalse(plan.Reachable);
            Assert.AreEqual(BridgeClearance.MaxRampSlope, plan.Slope, 1e-9);
            Assert.AreEqual(50.0, plan.Length, 1e-9);
        }

        [Test]
        public void PlanRamp_NoRise_NeedsNoRamp()
        {
            foreach (double rise in new[] { 0.0, -1.0 })
            {
                RampPlan plan = BridgeClearance.PlanRamp(rise, 0.0);
                Assert.IsTrue(plan.Reachable);
                Assert.AreEqual(0.0, plan.Length, 1e-9);
                Assert.AreEqual(0.0, plan.Slope, 1e-9);
            }
        }

        // ---- grouping ----

        [Test]
        public void NoDeck_GivesEmptyModel()
        {
            var problems = new List<string>();
            OsmData data = new Fixture().Node(1, 0, 0).Node(2, 10, 0).Way(5, new long[] { 1, 2 }, "highway=residential").Build();
            BridgeModel model = BridgeModel.Build(data, null, problems);
            Assert.AreEqual(0, model.Bridges.Count);
            Assert.AreEqual(0, problems.Count);
        }

        [Test]
        public void DecksSharingANode_FormOneBridge()
        {
            OsmData data = new Fixture()
                .Node(1, -20, 0).Node(2, 0, 0).Node(3, 20, 0)
                .Way(101, new long[] { 2, 3 }, "highway=residential", "bridge=yes")
                .Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes")
                .Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(100, b.Id);
            CollectionAssert.AreEqual(new long[] { 100, 101 }, b.WayIds);
            Assert.AreEqual(40.0, b.DeckLength, 0.5);
        }

        [Test]
        public void ParallelDecksInOneOutline_FormOneBridge()
        {
            OsmData data = new Fixture()
                .Node(1, -20, 0).Node(2, 20, 0).Node(3, -20, 10).Node(4, 20, 10)
                .Node(11, -25, -5).Node(12, 25, -5).Node(13, 25, 15).Node(14, -25, 15)
                .Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes")
                .Way(101, new long[] { 3, 4 }, "highway=residential", "bridge=yes")
                .Way(300, new long[] { 11, 12, 13, 14, 11 }, "man_made=bridge")
                .Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            CollectionAssert.AreEqual(new long[] { 100, 101 }, b.WayIds);
            CollectionAssert.AreEqual(new long[] { 300 }, b.OutlineIds);
        }

        [Test]
        public void ParallelDecksWithoutOutline_AreSeparateBridges()
        {
            OsmData data = new Fixture()
                .Node(1, -20, 0).Node(2, 20, 0).Node(3, -20, 10).Node(4, 20, 10)
                .Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes")
                .Way(101, new long[] { 3, 4 }, "highway=residential", "bridge=yes")
                .Build();
            BridgeModel model = BridgeModel.Build(data, null, new List<string>());
            Assert.AreEqual(2, model.Bridges.Count);
            Assert.AreEqual(100, model.Bridges[0].Id);
            Assert.AreEqual(101, model.Bridges[1].Id);
            Assert.IsTrue(model.TryGetBridgeOfWay(101, out Bridge b));
            Assert.AreEqual(101, b.Id);
            Assert.IsFalse(model.TryGetBridgeOfWay(999, out _));
        }

        [Test]
        public void DeckInsideOutlineThatSharesNoNode_IsGroupedByPoint()
        {
            // The outline closes around the middle of the deck only; no node is shared.
            OsmData data = new Fixture()
                .Node(1, -20, 0).Node(2, 20, 0)
                .Node(11, -5, -5).Node(12, 5, -5).Node(13, 5, 5).Node(14, -5, 5)
                .Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes")
                .Way(300, new long[] { 11, 12, 13, 14, 11 }, "building=bridge")
                .Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            CollectionAssert.AreEqual(new long[] { 300 }, b.OutlineIds);
        }

        [Test]
        public void UndergroundWayWithBridgeTag_IsNoDeck()
        {
            OsmData data = new Fixture().Node(1, 0, 0).Node(2, 10, 0)
                .Way(5, new long[] { 1, 2 }, "highway=residential", "bridge=yes", "tunnel=yes").Build();
            Assert.AreEqual(0, BridgeModel.Build(data, null, new List<string>()).Bridges.Count);
        }

        // ---- mode and clearance ----

        [Test]
        public void FootbridgeOverCanal_IsFlatWithInformativeHeight()
        {
            OsmData data = Crossing(new[] { "highway=footway", "bridge=yes" }, new[] { "waterway=canal" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(BridgeMode.Flat, b.Mode);
            Assert.AreEqual(BridgeClearance.Water, b.Height, 1e-9);
            Assert.AreEqual(1, b.Crossings.Count);
            Assert.AreEqual(UnderKind.Water, b.Crossings[0].Kind);
            Assert.IsFalse(b.Overridden);
        }

        [Test]
        public void DeckOverRail_IsCuttingWithRailClearance()
        {
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "railway=rail" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(BridgeMode.Cutting, b.Mode);
            Assert.AreEqual(BridgeClearance.Rail, b.Height, 1e-9);
            Assert.AreEqual(200, b.Crossings[0].WayId);
            Assert.AreEqual(UnderKind.Rail, b.Crossings[0].Kind);
        }

        [Test]
        public void DeckOverStreet_IsCuttingWithStreetClearance()
        {
            OsmData data = Crossing(new[] { "highway=footway", "bridge=yes" }, new[] { "highway=residential" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(BridgeMode.Cutting, b.Mode);
            Assert.AreEqual(BridgeClearance.Street, b.Height, 1e-9);
        }

        [Test]
        public void DeckOverPath_IsFlat()
        {
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "highway=footway" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(BridgeMode.Flat, b.Mode);
            Assert.AreEqual(BridgeClearance.Path, b.Height, 1e-9);
        }

        [Test]
        public void MaxHeightOfWayBelow_ReplacesTheTableValue()
        {
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "railway=rail", "maxheight=4.2" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(4.2 + BridgeClearance.MaxHeightMargin, b.Height, 1e-9);
        }

        [Test]
        public void LayerDifference_StacksClearance()
        {
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes", "layer=3" }, new[] { "railway=rail" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(BridgeClearance.Rail + 2 * BridgeClearance.LayerStep, b.Height, 1e-9);

            // Same layer difference of 1: no stacking.
            data = Crossing(new[] { "highway=residential", "bridge=yes", "layer=2" }, new[] { "railway=rail", "layer=1" }).Build();
            Assert.AreEqual(BridgeClearance.Rail, Single(BridgeModel.Build(data, null, new List<string>())).Height, 1e-9);
        }

        [Test]
        public void WayNotBelowTheDeck_IsNoCrossing()
        {
            // The rail runs on the deck's layer: not under it.
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "railway=rail", "layer=1" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(BridgeMode.Flat, b.Mode);
            Assert.AreEqual(0, b.Crossings.Count);
        }

        [Test]
        public void UndergroundStreetOrRailUnderDeck_KeepsBridgeFlat()
        {
            foreach (string[] under in new[]
            {
                new[] { "railway=rail", "tunnel=yes" },
                new[] { "highway=residential", "tunnel=yes" },
                new[] { "highway=residential", "layer=-1" },
                new[] { "railway=subway", "layer=-1" },
            })
            {
                OsmData data = Crossing(new[] { "highway=footway", "bridge=yes" }, under).Build();
                Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
                Assert.AreEqual(BridgeMode.Flat, b.Mode, string.Join(" ", under));
                Assert.AreEqual(0, b.Crossings.Count, string.Join(" ", under));
                Assert.AreEqual(0.0, b.Height, 1e-9, string.Join(" ", under));
            }
        }

        [Test]
        public void UndergroundWaterwayUnderDeck_IsOnlyInformative()
        {
            OsmData data = Crossing(new[] { "highway=footway", "bridge=yes" }, new[] { "waterway=canal", "tunnel=culvert" }).Build();
            Bridge b = Single(BridgeModel.Build(data, null, new List<string>()));
            Assert.AreEqual(BridgeMode.Flat, b.Mode);
            Assert.AreEqual(1, b.Crossings.Count);
            Assert.AreEqual(UnderKind.Water, b.Crossings[0].Kind);
            Assert.AreEqual(BridgeClearance.Water, b.Height, 1e-9);
        }

        [Test]
        public void WayThatSharesANodeWithTheDeck_IsNoCrossing()
        {
            // The rail ends on the deck's end node: a junction, not a passage underneath.
            OsmData data = new Fixture()
                .Node(1, -20, 0).Node(2, 20, 0).Node(3, 0, -20)
                .Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes")
                .Way(200, new long[] { 3, 1 }, "railway=rail")
                .Build();
            Assert.AreEqual(0, Single(BridgeModel.Build(data, null, new List<string>())).Crossings.Count);
        }

        // ---- overrides applied by the model ----

        [Test]
        public void Override_BeatsTheTable()
        {
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "railway=rail" }).Build();
            var overrides = new BridgeOverrides();
            overrides.Set(100, new BridgeOverride(BridgeMode.Raised, 6.0));
            var problems = new List<string>();
            Bridge b = Single(BridgeModel.Build(data, overrides, problems));
            Assert.AreEqual(BridgeMode.Raised, b.Mode);
            Assert.AreEqual(6.0, b.Height, 1e-9);
            Assert.IsTrue(b.Overridden);
            Assert.AreEqual(0, problems.Count);

            overrides.Set(100, new BridgeOverride(BridgeMode.Flat, null));
            b = Single(BridgeModel.Build(data, overrides, problems));
            Assert.AreEqual(BridgeMode.Flat, b.Mode);
            Assert.AreEqual(BridgeClearance.Rail, b.Height, 1e-9);
            Assert.AreEqual(0, problems.Count);
        }

        [Test]
        public void ModeOverrideWithoutHeight_KeepsTheEstimate_OrDefaults()
        {
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "railway=rail" }).Build();
            var overrides = new BridgeOverrides();
            overrides.Set(100, new BridgeOverride(BridgeMode.Raised, null));
            Assert.AreEqual(BridgeClearance.Rail, Single(BridgeModel.Build(data, overrides, null)).Height, 1e-9);

            OsmData plain = new Fixture().Node(1, 0, 0).Node(2, 20, 0).Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes").Build();
            Assert.AreEqual(BridgeClearance.Water, Single(BridgeModel.Build(plain, overrides, null)).Height, 1e-9);
            overrides.Set(100, new BridgeOverride(BridgeMode.Cutting, null));
            Assert.AreEqual(BridgeClearance.Rail, Single(BridgeModel.Build(plain, overrides, null)).Height, 1e-9);
        }

        [Test]
        public void HeightOnFlatOverride_IsReportedAndIgnored()
        {
            OsmData data = Crossing(new[] { "highway=footway", "bridge=yes" }, new[] { "waterway=canal" }).Build();
            var overrides = new BridgeOverrides();
            overrides.Set(100, new BridgeOverride(BridgeMode.Flat, 9.0));
            var problems = new List<string>();
            Bridge b = Single(BridgeModel.Build(data, overrides, problems));
            Assert.AreEqual(BridgeMode.Flat, b.Mode);
            Assert.AreEqual(BridgeClearance.Water, b.Height, 1e-9);
            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("flat", problems[0]);
        }

        [Test]
        public void OverrideOnANonDeckWay_IsReported()
        {
            OsmData data = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "railway=rail" }).Build();
            var overrides = new BridgeOverrides();
            overrides.Set(200, new BridgeOverride(BridgeMode.Raised, 5.0));
            overrides.Set(777, new BridgeOverride(BridgeMode.Cutting, null));
            var problems = new List<string>();
            Bridge b = Single(BridgeModel.Build(data, overrides, problems));
            Assert.IsFalse(b.Overridden);
            Assert.AreEqual(BridgeMode.Cutting, b.Mode);
            Assert.AreEqual(2, problems.Count);
            StringAssert.Contains("way/200", problems[0]);
            StringAssert.Contains("way/777", problems[1]);
        }

        [Test]
        public void OverrideWithNoDecksAtAll_IsReported()
        {
            var overrides = new BridgeOverrides();
            overrides.Set(5, new BridgeOverride(BridgeMode.Flat, null));
            var problems = new List<string>();
            OsmData data = new Fixture().Node(1, 0, 0).Node(2, 10, 0).Way(9, new long[] { 1, 2 }, "highway=residential").Build();
            Assert.AreEqual(0, BridgeModel.Build(data, overrides, problems).Bridges.Count);
            Assert.AreEqual(1, problems.Count);
        }

        [Test]
        public void TwoOverridesOnOneBridge_LowestIdWins_RestReported()
        {
            OsmData data = new Fixture()
                .Node(1, -20, 0).Node(2, 0, 0).Node(3, 20, 0)
                .Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes")
                .Way(101, new long[] { 2, 3 }, "highway=residential", "bridge=yes")
                .Build();
            var overrides = new BridgeOverrides();
            overrides.Set(101, new BridgeOverride(BridgeMode.Cutting, 4.0));
            overrides.Set(100, new BridgeOverride(BridgeMode.Raised, 7.0));
            var problems = new List<string>();
            Bridge b = Single(BridgeModel.Build(data, overrides, problems));
            Assert.AreEqual(BridgeMode.Raised, b.Mode);
            Assert.AreEqual(7.0, b.Height, 1e-9);
            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("way/101", problems[0]);
        }

        // ---- determinism ----

        [Test]
        public void TwoBuilds_AreEqual()
        {
            Fixture f = Crossing(new[] { "highway=residential", "bridge=yes" }, new[] { "railway=rail" });
            string a = Signature(BridgeModel.Build(f.Build(), null, new List<string>()));
            string b = Signature(BridgeModel.Build(f.Build(), null, new List<string>()));
            Assert.AreEqual(a, b);
            Assert.IsNotEmpty(a);
        }

        [Test]
        public void InputOrder_DoesNotChangeTheResult()
        {
            Fixture f = new Fixture()
                .Node(1, -20, 0).Node(2, 0, 0).Node(3, 20, 0).Node(4, 0, -20).Node(5, 0, 20)
                .Node(6, -20, 10).Node(7, 20, 10)
                .Node(11, -25, -5).Node(12, 25, -5).Node(13, 25, 15).Node(14, -25, 15)
                .Way(100, new long[] { 1, 2 }, "highway=residential", "bridge=yes")
                .Way(101, new long[] { 2, 3 }, "highway=residential", "bridge=yes")
                .Way(102, new long[] { 6, 7 }, "highway=residential", "bridge=yes")
                .Way(200, new long[] { 4, 5 }, "railway=rail")
                .Way(300, new long[] { 11, 12, 13, 14, 11 }, "man_made=bridge");
            var overrides = new BridgeOverrides();
            overrides.Set(101, new BridgeOverride(BridgeMode.Cutting, 4.0));
            string expected = Signature(BridgeModel.Build(f.Build(), overrides, new List<string>()));
            Assert.AreEqual(expected, Signature(BridgeModel.Build(f.Build(true), overrides, new List<string>())));
            Assert.AreEqual(expected, Signature(BridgeModel.Build(f.BuildShuffled(), overrides, new List<string>())));
        }

        [Test]
        public void NodeWayIndex_ListsWaysAscending()
        {
            OsmData data = new Fixture()
                .Node(1, 0, 0).Node(2, 10, 0).Node(3, 20, 0)
                .Way(30, new long[] { 1, 2 }, "highway=residential")
                .Way(10, new long[] { 2, 3 }, "highway=residential")
                .Way(20, new long[] { 3, 2 }, "highway=residential")
                .Build();
            var index = new OsmNodeWayIndex(data);
            var ids = new List<long>();
            foreach (OsmWay w in index.WaysAt(2)) { ids.Add(w.Id); }
            CollectionAssert.AreEqual(new long[] { 10, 20, 30 }, ids);
            Assert.AreEqual(0, index.WaysAt(999).Count);
        }
    }
}
