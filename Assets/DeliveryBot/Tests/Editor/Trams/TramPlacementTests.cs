using System;
using System.Collections.Generic;
using DeliveryBot.CityImport;
using NUnit.Framework;

namespace DeliveryBot.Trams.Tests
{
    public class TramPlacementTests
    {
        private static TramRoute Route(params double[] xy)
        {
            var pts = new List<MapPoint>();
            for (int i = 0; i < xy.Length; i += 2) { pts.Add(new MapPoint(xy[i], xy[i + 1])); }
            var speeds = new List<double>();
            for (int i = 1; i < pts.Count; i++) { speeds.Add(10.0); }
            return new TramRoute(pts, speeds, null, null);
        }

        [Test]
        public void Modules_on_a_straight_route_are_spaced_by_the_module_length()
        {
            TramRoute r = Route(0, 0, 200, 0);
            var poses = new List<ModulePose>();
            TramPlacement.ModulePoses(r, 100, poses);
            Assert.AreEqual(TramPlacement.ModuleCount, poses.Count);
            for (int m = 0; m < poses.Count; m++)
            {
                Assert.AreEqual(100 - 4 - m * 8, poses[m].X, 1e-9);
                Assert.AreEqual(0, poses[m].Y, 1e-9);
                Assert.AreEqual(0, poses[m].Yaw, 1e-9);
            }
        }

        [Test]
        public void Modules_bend_around_a_right_angle_corner()
        {
            TramRoute r = Route(0, 0, 100, 0, 100, 100);
            var poses = new List<ModulePose>();
            // Head 10 m after the corner: modules 0 and 1 are (partly) on the second leg.
            TramPlacement.ModulePoses(r, 110, poses);
            Assert.AreEqual(Math.PI / 2, poses[0].Yaw, 1e-9);
            Assert.AreEqual(100, poses[0].X, 1e-9);
            Assert.AreEqual(6, poses[0].Y, 1e-9);
            // Module 1 spans the corner: front bogie at arc 102 (leg 2), rear bogie at arc 94 (leg 1).
            ModulePose p1 = poses[1];
            Assert.Greater(p1.Yaw, 0.0);
            Assert.Less(p1.Yaw, Math.PI / 2);
            // Later modules are still on the first leg.
            Assert.AreEqual(0.0, poses[3].Yaw, 1e-9);
            // Bogie points stay on the polyline: front bogie of module 1 at arc 102 is (100, 2).
            MapPoint f = TramPlacement.PointAt(r, TramPlacement.FrontArc(110, 1));
            Assert.AreEqual(100, f.X, 1e-9);
            Assert.AreEqual(2, f.Y, 1e-9);
            MapPoint rear = TramPlacement.PointAt(r, TramPlacement.RearArc(110, 1));
            Assert.AreEqual(94, rear.X, 1e-9);
            Assert.AreEqual(0, rear.Y, 1e-9);
            // The chord is shorter than the module length, but at least 8 / sqrt(2) at a right angle.
            double chord = Math.Sqrt(Math.Pow(f.X - rear.X, 2) + Math.Pow(f.Y - rear.Y, 2));
            Assert.LessOrEqual(chord, TramPlacement.ModuleLength + 1e-9);
            Assert.GreaterOrEqual(chord, TramPlacement.ModuleLength / Math.Sqrt(2) - 1e-9);
        }

        [Test]
        public void Route_is_extended_straight_before_the_start()
        {
            TramRoute r = Route(0, 0, 100, 0);
            var poses = new List<ModulePose>();
            TramPlacement.ModulePoses(r, 0, poses);
            Assert.AreEqual(-4, poses[0].X, 1e-9);
            Assert.AreEqual(-36, poses[4].X, 1e-9);
            Assert.AreEqual(0, poses[4].Yaw, 1e-9);
        }

        [Test]
        public void Route_is_extended_straight_after_the_end()
        {
            TramRoute r = Route(0, 0, 0, 100);
            ModulePose p = TramPlacement.ModulePoseAt(r, 120, 0);
            Assert.AreEqual(0, p.X, 1e-9);
            Assert.AreEqual(116, p.Y, 1e-9);
            Assert.AreEqual(Math.PI / 2, p.Yaw, 1e-9);
        }

        [Test]
        public void Tail_has_left_the_route_after_route_length_plus_tram_length()
        {
            TramRoute r = Route(0, 0, 100, 0);
            Assert.AreEqual(140, TramPlacement.TailLeftArc(r), 1e-9);
            Assert.AreEqual(40, TramPlacement.TramLength, 1e-9);
        }

        [Test]
        public void Envelope_samples_are_one_metre_apart_up_to_the_lookahead()
        {
            var arcs = new List<double>();
            TramPlacement.EnvelopeArcs(10.5, 5, arcs);
            Assert.AreEqual(6, arcs.Count);
            Assert.AreEqual(10.5, arcs[0], 1e-9);
            Assert.AreEqual(15.5, arcs[5], 1e-9);
            for (int i = 1; i < arcs.Count; i++) { Assert.AreEqual(1.0, arcs[i] - arcs[i - 1], 1e-9); }
        }
    }
}
