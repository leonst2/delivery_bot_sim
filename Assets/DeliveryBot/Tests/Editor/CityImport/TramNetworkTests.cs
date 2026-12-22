using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class TramNetworkTests
    {
        private static readonly MapRect Section = new MapRect(0, 0, 200, 200);
        private const double Kmh = 1.0 / 3.6;

        private sealed class Fixture
        {
            private readonly GeoProjection projection = new GeoProjection(48.0, 10.0);
            private readonly List<string> parts = new List<string>();
            private long next = 1;

            private static string F(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }

            private static string TagJson(string[] tags)
            {
                var sb = new StringBuilder(",\"tags\":{");
                for (int i = 0; i + 1 < tags.Length; i += 2)
                {
                    if (i > 0) { sb.Append(','); }
                    sb.Append('"').Append(tags[i]).Append("\":\"").Append(tags[i + 1]).Append('"');
                }
                return sb.Append('}').ToString();
            }

            public long Node(double x, double y, params string[] tags)
            {
                projection.ToLatLon(new MapPoint(x, y), out double lat, out double lon);
                long id = next++;
                parts.Add("{\"type\":\"node\",\"id\":" + id + ",\"lat\":" + F(lat) + ",\"lon\":" + F(lon)
                    + (tags.Length > 0 ? TagJson(tags) : "") + "}");
                return id;
            }

            public long Way(string[] tags, params long[] nodes)
            {
                long id = next++;
                parts.Add("{\"type\":\"way\",\"id\":" + id + ",\"nodes\":[" + string.Join(",", nodes) + "]" + TagJson(tags) + "}");
                return id;
            }

            /// <summary>A tram way over new nodes from the coordinate list.</summary>
            public long Track(string[] extra, params double[] xy)
            {
                var ids = new List<long>();
                for (int i = 0; i + 1 < xy.Length; i += 2) { ids.Add(Node(xy[i], xy[i + 1])); }
                return Way(Tags(extra), ids.ToArray());
            }

            public TramNetworkResult Run(string overridesJson = null, AreaMask mask = null, MapRect? section = null)
            {
                OsmData data = OsmData.Parse("{\"elements\":[" + string.Join(",", parts) + "]}");
                CityClassification cls = CityClassifier.ClassifyAll(data);
                var problems = new List<string>();
                TramOverrides overrides = TramOverrides.Parse(overridesJson, problems);
                Assert.AreEqual(0, problems.Count);
                return TramNetwork.Build(data, cls, projection, section ?? Section, overrides, mask);
            }
        }

        private static string[] Tags(string[] extra)
        {
            var all = new List<string> { "railway", "tram" };
            if (extra != null) { all.AddRange(extra); }
            return all.ToArray();
        }

        private static string[] Fwd(params string[] more)
        {
            var l = new List<string> { "railway:preferred_direction", "forward" };
            l.AddRange(more);
            return l.ToArray();
        }

        private static MapPoint First(TramRoute r) { return r.Points[0]; }
        private static MapPoint Last(TramRoute r) { return r.Points[r.Points.Count - 1]; }

        [Test]
        public void OppositeSingleTracks_GiveTwoRoutesWithTheTaggedDirections()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 50, 100, 50, 250, 50);
            f.Track(Fwd(), 250, 60, 100, 60, -50, 60);
            TramNetworkResult r = f.Run();
            Assert.AreEqual(2, r.Routes.Count);
            Assert.AreEqual(0, r.Problems.Count);
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(200.0, Last(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(200.0, First(r.Routes[1]).X, 1e-6);
            Assert.AreEqual(0.0, Last(r.Routes[1]).X, 1e-6);
            Assert.AreEqual(200.0, r.Routes[0].Length, 1e-6);
        }

        [Test]
        public void UntaggedWay_RunsBothDirections()
        {
            var f = new Fixture();
            f.Track(null, -50, 50, 250, 50);
            TramNetworkResult r = f.Run();
            Assert.AreEqual(2, r.Routes.Count);
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(200.0, First(r.Routes[1]).X, 1e-6);
        }

        [Test]
        public void UntaggedWayWithInteriorNode_ReportsNoProblems()
        {
            var f = new Fixture();
            f.Track(null, -50, 50, 100, 50, 250, 50);
            TramNetworkResult r = f.Run();
            Assert.AreEqual(2, r.Routes.Count);
            Assert.AreEqual(0, r.Problems.Count, string.Join("; ", r.Problems));
        }

        [Test]
        public void FromJson_MissingKeyOrBadTokensThrowFormatException()
        {
            const string head = "{\"version\":1,\"routes\":[{";
            Assert.Throws<System.FormatException>(() => TramRoute.FromJson(
                head + "\"ways\":[1],\"points\":[[0,0],[10,0]],\"speeds\":[5]}]}"), "missing crossings");
            Assert.Throws<System.FormatException>(() => TramRoute.FromJson(
                head + "\"ways\":[1],\"points\":[[0,0],[10]],\"speeds\":[5],\"crossings\":[]}]}"), "one-element point");
            Assert.Throws<System.FormatException>(() => TramRoute.FromJson(
                head + "\"ways\":[1],\"points\":[[0,0],[10,0]],\"speeds\":[\"fast\"],\"crossings\":[]}]}"), "non-numeric speed");
            Assert.Throws<System.FormatException>(() => TramRoute.FromJson(
                head + "\"ways\":[\"x\"],\"points\":[[0,0],[10,0]],\"speeds\":[5],\"crossings\":[]}]}"), "non-numeric way id");
            Assert.Throws<System.FormatException>(() => TramRoute.FromJson(
                head + "\"ways\":[1],\"points\":[[0,0],[\"a\",0]],\"speeds\":[5],\"crossings\":[]}]}"), "non-numeric point");
            Assert.AreEqual(1, TramRoute.FromJson(
                head + "\"ways\":[1],\"points\":[[0,0],[10,0]],\"speeds\":[5],\"crossings\":[]}]}").Count);
        }

        [Test]
        public void OnewayYes_IsOneDirection()
        {
            var f = new Fixture();
            f.Track(new[] { "oneway", "yes" }, -50, 50, 250, 50);
            TramNetworkResult r = f.Run();
            Assert.AreEqual(1, r.Routes.Count);
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
        }

        [Test]
        public void Switch_KeepsStraightAndSmoothBranchButNotNinetyDegrees()
        {
            var f = new Fixture();
            long a = f.Node(-50, 50);
            long m = f.Node(100, 50);
            long b = f.Node(250, 50);
            long wa = f.Way(Tags(Fwd()), a, m, b);
            long smooth = f.Way(Tags(Fwd()), m, f.Node(150, 60), f.Node(250, 100));
            f.Way(Tags(Fwd()), m, f.Node(100, 250));
            TramNetworkResult r = f.Run();
            Assert.AreEqual(2, r.Routes.Count);
            Assert.IsTrue(r.Routes.Any(x => x.WayIds.SequenceEqual(new[] { wa })));
            Assert.IsTrue(r.Routes.Any(x => x.WayIds.SequenceEqual(new[] { wa, smooth })));
        }

        [Test]
        public void Y_BothSmoothBranchesAreRoutesInFixedOrder()
        {
            var f = new Fixture();
            long a = f.Node(-50, 50);
            long m = f.Node(100, 50);
            long wa = f.Way(Tags(Fwd()), a, m);
            long up = f.Way(Tags(Fwd()), m, f.Node(250, 80));
            long down = f.Way(Tags(Fwd()), m, f.Node(250, 20));
            TramNetworkResult r = f.Run();
            Assert.AreEqual(2, r.Routes.Count);
            var seqs = r.Routes.Select(x => string.Join(",", x.WayIds)).ToList();
            CollectionAssert.AreEquivalent(new[] { wa + "," + up, wa + "," + down }, seqs);
            TramNetworkResult again = f.Run();
            Assert.AreEqual(TramRoute.ToJson(r.Routes), TramRoute.ToJson(again.Routes));
        }

        [Test]
        public void Loop_NeverRevisitsANode()
        {
            var f = new Fixture();
            long n = f.Node(50, 50);
            long p = f.Node(80, 50);
            long q = f.Node(80, 80);
            long rr = f.Node(50, 80);
            long entry = f.Way(Tags(Fwd()), f.Node(-50, 50), n);
            long loop = f.Way(Tags(Fwd()), n, p, q, rr, n);
            long exit = f.Way(Tags(Fwd()), p, f.Node(250, 50));
            TramNetworkResult r = f.Run();
            Assert.AreEqual(1, r.Routes.Count);
            Assert.IsTrue(r.Routes[0].WayIds.SequenceEqual(new[] { entry, loop, exit }));
            Assert.IsTrue(r.Problems.Any(s => s.Contains("revisits")));
        }

        [Test]
        public void YardAndSiding_AreNotRoutedUnlessIncluded()
        {
            var f = new Fixture();
            long yard = f.Track(new[] { "service", "yard" }, -50, 50, 250, 50);
            f.Track(new[] { "service", "siding" }, -50, 100, 250, 100);
            Assert.AreEqual(0, f.Run().Routes.Count);
            TramNetworkResult r = f.Run("{ \"trams\": { \"way/" + yard + "\": \"include\" } }");
            Assert.AreEqual(2, r.Routes.Count);
        }

        [Test]
        public void ExcludeForwardAndBackward_Overrides()
        {
            var f = new Fixture();
            long w = f.Track(null, -50, 50, 250, 50);
            Assert.AreEqual(0, f.Run("{ \"trams\": { \"" + w + "\": \"exclude\" } }").Routes.Count);
            TramNetworkResult fwd = f.Run("{ \"trams\": { \"way/" + w + "\": \"forward\" } }");
            Assert.AreEqual(1, fwd.Routes.Count);
            Assert.AreEqual(0.0, First(fwd.Routes[0]).X, 1e-6);
            TramNetworkResult back = f.Run("{ \"trams\": { \"way/" + w + "\": \"backward\" } }");
            Assert.AreEqual(1, back.Routes.Count);
            Assert.AreEqual(200.0, First(back.Routes[0]).X, 1e-6);
            Assert.AreEqual(2, f.Run("{ \"trams\": { \"way/" + w + "\": \"both\" } }").Routes.Count);
        }

        [Test]
        public void WayThatLeavesAndReenters_IsClippedBySegment()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 50, 50, 50, 50, 250, 150, 250, 150, 50, 250, 50);
            TramNetworkResult r = f.Run();
            Assert.AreEqual(2, r.Routes.Count);
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(200.0, Last(r.Routes[0]).Y, 1e-6);
            Assert.AreEqual(150.0, First(r.Routes[1]).X, 1e-6);
            Assert.AreEqual(200.0, First(r.Routes[1]).Y, 1e-6);
            Assert.AreEqual(200.0, Last(r.Routes[1]).X, 1e-6);
        }

        [Test]
        public void InteriorDeadEnd_DropsTheRouteAndReportsIt()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 50, 100, 50);
            TramNetworkResult r = f.Run();
            Assert.AreEqual(0, r.Routes.Count);
            Assert.IsTrue(r.Problems.Any(s => s.Contains("dead end")));
        }

        [Test]
        public void RouteUnderFiftyMetres_IsDropped()
        {
            var f = new Fixture();
            f.Track(Fwd(), -10, 20, 20, -10);
            TramNetworkResult r = f.Run();
            Assert.AreEqual(0, r.Routes.Count);
            Assert.IsTrue(r.Problems.Any(s => s.Contains("shorter")));
        }

        [Test]
        public void Maxspeed_DefaultCapAndPerSegment()
        {
            var f = new Fixture();
            long a = f.Node(-50, 50);
            long m = f.Node(100, 50);
            long b = f.Node(250, 50);
            f.Way(Tags(Fwd("maxspeed", "15")), a, m);
            f.Way(Tags(Fwd("maxspeed", "70")), m, b);
            TramRoute route = f.Run().Routes.Single();
            Assert.AreEqual(2, route.SegmentSpeed.Count);
            Assert.AreEqual(15 * Kmh, route.SegmentSpeed[0], 1e-9);
            Assert.AreEqual(50 * Kmh, route.SegmentSpeed[1], 1e-9);
            Assert.AreEqual(15 * Kmh, route.SpeedLimitAt(10), 1e-9);
            Assert.AreEqual(50 * Kmh, route.SpeedLimitAt(150), 1e-9);

            var g = new Fixture();
            g.Track(Fwd(), -50, 50, 250, 50);
            Assert.AreEqual(30 * Kmh, g.Run().Routes.Single().SegmentSpeed[0], 1e-9);
        }

        [Test]
        public void CrossingNodes_AreRecordedAsArcPositions()
        {
            var f = new Fixture();
            long a = f.Node(-50, 50);
            long c = f.Node(100, 50, "railway", "tram_crossing");
            long b = f.Node(250, 50);
            f.Way(Tags(Fwd()), a, c, b);
            TramRoute route = f.Run().Routes.Single();
            Assert.AreEqual(1, route.CrossingArcs.Count);
            Assert.AreEqual(100.0, route.CrossingArcs[0], 1e-6);
        }

        [Test]
        public void Json_RoundTripAndSecondRunAreByteIdentical()
        {
            var f = new Fixture();
            f.Track(Fwd("maxspeed", "20"), -50, 50, 100, 70, 250, 50);
            f.Track(null, -50, 120, 250, 120);
            string first = TramRoute.ToJson(f.Run().Routes);
            string second = TramRoute.ToJson(f.Run().Routes);
            Assert.AreEqual(first, second);
            List<TramRoute> loaded = TramRoute.FromJson(first);
            Assert.AreEqual(3, loaded.Count);
            Assert.AreEqual(first, TramRoute.ToJson(loaded));
            StringAssert.DoesNotContain("\r", first);
        }

        [Test]
        public void EmptyNetwork_WritesEmptyRoutes()
        {
            string json = TramRoute.ToJson(new List<TramRoute>());
            Assert.AreEqual(0, TramRoute.FromJson(json).Count);
        }

        [Test]
        public void RouteCap_IsAppliedAndReported()
        {
            var f = new Fixture();
            for (int i = 0; i < TramNetwork.MaxRoutes + 5; i++)
            {
                f.Track(Fwd(), -50, 1 + i, 250, 1 + i);
            }
            TramNetworkResult r = f.Run();
            Assert.AreEqual(TramNetwork.MaxRoutes, r.Routes.Count);
            Assert.IsTrue(r.Problems.Any(s => s.Contains("capped")));
        }

        // ------------------------------------------------------------------ masked routes

        private static readonly MapRect Big = new MapRect(0, 0, 400, 400);

        private static AreaMask Mask(MapRect section, params double[] xy)
        {
            var pts = new List<MapPoint>();
            for (int i = 0; i + 1 < xy.Length; i += 2) { pts.Add(new MapPoint(xy[i], xy[i + 1])); }
            return new AreaMask(pts, new ChunkGrid(section));
        }

        /// <summary>The 400 m section with a notch: row 0 and the columns x 0..150 and 250..400 are included.</summary>
        private static AreaMask NotchMask()
        {
            return Mask(Big, 0, 0, 400, 0, 400, 400, 250, 400, 250, 50, 150, 50, 150, 400, 0, 400);
        }

        private static void AssertRouteInsideMask(TramRoute r, AreaMask mask)
        {
            for (int i = 0; i < r.Points.Count; i++)
            {
                // A point on a cell border may be off by float noise, so the 1e-7 diagonal neighbours count too.
                double px = r.Points[i].X, py = r.Points[i].Y;
                bool near = mask.IsIncludedAt(px, py) || mask.IsIncludedAt(px - 1e-7, py - 1e-7) || mask.IsIncludedAt(px + 1e-7, py - 1e-7)
                    || mask.IsIncludedAt(px - 1e-7, py + 1e-7) || mask.IsIncludedAt(px + 1e-7, py + 1e-7);
                Assert.IsTrue(near, "point " + i + " " + px + "," + py);
                if (i > 0)
                {
                    // Interior samples of the segment (strict): a chord across an excluded gap cannot hide on a border.
                    const int samples = 20;
                    for (int k = 1; k < samples; k++)
                    {
                        double t = (double)k / samples;
                        double sx = r.Points[i - 1].X + (r.Points[i].X - r.Points[i - 1].X) * t;
                        double sy = r.Points[i - 1].Y + (r.Points[i].Y - r.Points[i - 1].Y) * t;
                        Assert.IsTrue(mask.IsIncludedAt(sx, sy), "segment " + i + " sample " + sx + "," + sy);
                    }
                }
            }
        }

        private static Fixture SwitchFixture()
        {
            var f = new Fixture();
            long a = f.Node(-50, 50);
            long m = f.Node(100, 50);
            f.Way(Tags(Fwd()), a, m);
            f.Way(Tags(Fwd()), m, f.Node(250, 80));
            f.Way(Tags(Fwd()), m, f.Node(250, 20));
            f.Way(Tags(Fwd()), m, f.Node(250, 50));
            return f;
        }

        [Test]
        public void Masked_UnmaskedSwitchGolden_AndWholeBboxMaskMatchesNull()
        {
            TramNetworkResult plain = SwitchFixture().Run();
            Assert.AreEqual(3, plain.Routes.Count);
            Assert.AreEqual(GoldenSwitch, TramRoute.ToJson(plain.Routes));
            AreaMask whole = Mask(Section, 0, 0, 200, 0, 200, 200, 0, 200);
            TramNetworkResult masked = SwitchFixture().Run(null, whole);
            Assert.AreEqual(TramRoute.ToJson(plain.Routes), TramRoute.ToJson(masked.Routes));
            CollectionAssert.AreEqual(plain.Problems, masked.Problems);
        }

        [Test]
        public void Masked_TrackCrossingTheMaskEdgeBetweenNodes_ExitsOnTheBorder()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 50, 60, 50, 150, 50);
            AreaMask mask = Mask(Section, 0, 0, 100, 0, 100, 200, 0, 200);
            TramNetworkResult r = f.Run(null, mask);
            Assert.AreEqual(1, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(100.0, Last(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(100.0, r.Routes[0].Length, 1e-6);
            AssertRouteInsideMask(r.Routes[0], mask);
        }

        [Test]
        public void Masked_NodeExactlyOnTheMaskBorder_GivesAnExit()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 50, 100, 50, 250, 50);
            AreaMask mask = Mask(Section, 0, 0, 100, 0, 100, 200, 0, 200);
            TramNetworkResult r = f.Run(null, mask);
            Assert.AreEqual(1, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(100.0, Last(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(0, r.Problems.Count, string.Join("; ", r.Problems));
        }

        [Test]
        public void Masked_WayEndExactlyOnTheMaskBorder_GivesAnExitThroughTheProbe()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 50, 100, 50);
            AreaMask mask = Mask(Section, 0, 0, 100, 0, 100, 200, 0, 200);
            TramNetworkResult r = f.Run(null, mask);
            Assert.AreEqual(1, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(100.0, Last(r.Routes[0]).X, 1e-6);
        }

        [Test]
        public void Masked_WayEndInsideTheMask_GivesNoCut()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 50, 60, 50);
            AreaMask mask = Mask(Section, 0, 0, 100, 0, 100, 200, 0, 200);
            TramNetworkResult r = f.Run(null, mask);
            Assert.AreEqual(0, r.Routes.Count);
            Assert.IsTrue(r.Problems.Any(s => s.Contains("dead end")), string.Join("; ", r.Problems));
        }

        [Test]
        public void Masked_NodeOnAnInteriorSeam_GivesOneRouteAndNoCut()
        {
            var f = new Fixture();
            f.Track(Fwd(), 50, -50, 50, 100, 50, 250);
            // L shape: the greedy rectangles are x 0..200, y 0..100 and x 0..100, y 100..200, so y = 100 is a seam.
            AreaMask mask = Mask(Section, 0, 0, 200, 0, 200, 100, 100, 100, 100, 200, 0, 200);
            Assert.AreEqual(2, mask.Rects.Count);
            TramNetworkResult r = f.Run(null, mask);
            Assert.AreEqual(1, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(0.0, First(r.Routes[0]).Y, 1e-6);
            Assert.AreEqual(200.0, Last(r.Routes[0]).Y, 1e-6);
            Assert.AreEqual(200.0, r.Routes[0].Length, 1e-6);
            Assert.AreEqual(0, r.Problems.Count, string.Join("; ", r.Problems));
        }

        [Test]
        public void Masked_LeaveAndReenterAcrossNodes_GivesTwoRoutes()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 200, 100, 200, 200, 200, 300, 200, 450, 200);
            AreaMask mask = NotchMask();
            TramNetworkResult r = f.Run(null, mask, Big);
            Assert.AreEqual(2, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(150.0, Last(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(250.0, First(r.Routes[1]).X, 1e-6);
            Assert.AreEqual(400.0, Last(r.Routes[1]).X, 1e-6);
            foreach (TramRoute route in r.Routes) { AssertRouteInsideMask(route, mask); }
        }

        [Test]
        public void Masked_LeaveAndReenterInsideOneSegment_GivesTwoRoutesAndNoChord()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 200, 450, 200);
            AreaMask mask = NotchMask();
            TramNetworkResult r = f.Run(null, mask, Big);
            Assert.AreEqual(2, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(150.0, Last(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(250.0, First(r.Routes[1]).X, 1e-6);
            Assert.AreEqual(400.0, Last(r.Routes[1]).X, 1e-6);
            foreach (TramRoute route in r.Routes) { AssertRouteInsideMask(route, mask); }
        }

        [Test]
        public void Masked_LeaveAndReenterWithAnInsideNode_GivesTwoRoutesAndNoChord()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, 200, 100, 200, 450, 200);
            AreaMask mask = NotchMask();
            TramNetworkResult r = f.Run(null, mask, Big);
            Assert.AreEqual(2, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(150.0, Last(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(250.0, First(r.Routes[1]).X, 1e-6);
            Assert.AreEqual(400.0, Last(r.Routes[1]).X, 1e-6);
            foreach (TramRoute route in r.Routes) { AssertRouteInsideMask(route, mask); }
        }

        [Test]
        public void Masked_RemainderUnderFiftyMetres_IsDroppedAndReported()
        {
            var f = new Fixture();
            f.Track(Fwd(), 20, -20, 70, 30);
            AreaMask mask = Mask(Big, 0, 0, 50, 0, 50, 50, 0, 50);
            TramNetworkResult r = f.Run(null, mask, Big);
            Assert.AreEqual(0, r.Routes.Count);
            Assert.IsTrue(r.Problems.Any(s => s.Contains("shorter")), string.Join("; ", r.Problems));
        }

        private static AreaMask FigureEight()
        {
            // Cells (0,0) and (1,1) touch only at the corner (50, 50).
            return Mask(Big, 0, 0, 50, 0, 50, 50, 100, 50, 100, 100, 50, 100, 50, 50, 0, 50);
        }

        [Test]
        public void Masked_SegmentThroughTheDiagonalCornerOfTwoIncludedCells_StaysOneRoute()
        {
            var f = new Fixture();
            f.Track(Fwd(), -50, -50, 150, 150);
            TramNetworkResult r = f.Run(null, FigureEight(), Big);
            Assert.AreEqual(1, r.Routes.Count, string.Join("; ", r.Problems));
            Assert.AreEqual(0.0, First(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(100.0, Last(r.Routes[0]).X, 1e-6);
            Assert.AreEqual(100.0 * System.Math.Sqrt(2), r.Routes[0].Length, 1e-6);
        }

        [Test]
        public void Masked_SegmentThatOnlyTouchesAnIncludedCorner_GivesNoRoute()
        {
            var f = new Fixture();
            f.Track(Fwd(), 150, -50, -50, 150);
            TramNetworkResult r = f.Run(null, FigureEight(), Big);
            Assert.AreEqual(0, r.Routes.Count);
            Assert.AreEqual(0, r.Problems.Count, string.Join("; ", r.Problems));
        }

        [Test]
        public void Masked_TwoBuildsAreIdentical()
        {
            Fixture Make()
            {
                var f = new Fixture();
                f.Track(Fwd(), -50, 200, 100, 200, 200, 200, 300, 200, 450, 200);
                f.Track(Fwd(), -50, 120, 450, 120);
                f.Track(null, 450, 300, 100, 300, -50, 300);
                return f;
            }
            AreaMask mask = NotchMask();
            TramNetworkResult a = Make().Run(null, mask, Big);
            TramNetworkResult b = Make().Run(null, mask, Big);
            Assert.Greater(a.Routes.Count, 2);
            Assert.AreEqual(TramRoute.ToJson(a.Routes), TramRoute.ToJson(b.Routes));
            CollectionAssert.AreEqual(a.Problems, b.Problems);
        }

        private const string GoldenSwitch =
            "{\n  \"version\": 1,\n  \"routes\": [\n"
            + "    {\n      \"ways\": [3, 9],\n      \"points\": [[0, 50], [100, 50], [200, 50]],\n      \"speeds\": [8.333, 8.333],\n      \"crossings\": []\n    },\n"
            + "    {\n      \"ways\": [3, 5],\n      \"points\": [[0, 50], [100, 50], [200, 70]],\n      \"speeds\": [8.333, 8.333],\n      \"crossings\": []\n    },\n"
            + "    {\n      \"ways\": [3, 7],\n      \"points\": [[0, 50], [100, 50], [200, 30]],\n      \"speeds\": [8.333, 8.333],\n      \"crossings\": []\n    }\n"
            + "  ]\n}\n";
    }
}
