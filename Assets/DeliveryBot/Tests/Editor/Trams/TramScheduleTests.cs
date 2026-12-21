using System.Collections.Generic;
using NUnit.Framework;

namespace DeliveryBot.Trams.Tests
{
    public class TramScheduleTests
    {
        private static readonly double[] Draws = { 0.0, 0.25, 0.5, 0.999 };

        [TestCase(60.0)]
        [TestCase(120.0)]
        [TestCase(300.0)]
        public void First_departures_are_draw_times_headway_in_range(double headway)
        {
            var s = new TramSchedule(Draws, headway);
            for (int r = 0; r < Draws.Length; r++)
            {
                Assert.AreEqual(Draws[r] * headway, s.FirstDeparture(r), 1e-9);
                Assert.GreaterOrEqual(s.FirstDeparture(r), 0.0);
                Assert.Less(s.FirstDeparture(r), headway);
            }
        }

        [Test]
        public void Departures_repeat_every_headway()
        {
            var s = new TramSchedule(new[] { 0.25 }, 120.0);
            var list = new List<TramDeparture>();
            s.Departures(0, 400, list);
            Assert.AreEqual(4, list.Count);
            Assert.AreEqual(30, list[0].Time, 1e-9);
            Assert.AreEqual(150, list[1].Time, 1e-9);
            Assert.AreEqual(270, list[2].Time, 1e-9);
            Assert.AreEqual(390, list[3].Time, 1e-9);
        }

        [Test]
        public void Window_queries_across_a_boundary_split_cleanly()
        {
            var s = new TramSchedule(Draws, 60.0);
            var whole = new List<TramDeparture>();
            s.Departures(0, 300, whole);
            var parts = new List<TramDeparture>();
            s.Departures(0, 77.5, parts);
            s.Departures(77.5, 300, parts);
            Assert.AreEqual(whole.Count, parts.Count);
            for (int i = 0; i < whole.Count; i++)
            {
                Assert.AreEqual(whole[i].Route, parts[i].Route);
                Assert.AreEqual(whole[i].Time, parts[i].Time, 1e-9);
            }
        }

        [Test]
        public void Window_is_half_open()
        {
            var s = new TramSchedule(new[] { 0.5 }, 100.0);
            var list = new List<TramDeparture>();
            s.Departures(50, 150, list);
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual(50, list[0].Time, 1e-9);
            list.Clear();
            s.Departures(51, 150, list);
            Assert.AreEqual(0, list.Count, "the end of the window is exclusive");
            s.Departures(51, 150.5, list);
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual(150, list[0].Time, 1e-9);
        }

        [Test]
        public void Departures_are_ordered_by_time_then_route()
        {
            var s = new TramSchedule(new[] { 0.5, 0.5, 0.1 }, 100.0);
            var list = new List<TramDeparture>();
            s.Departures(0, 200, list);
            for (int i = 1; i < list.Count; i++)
            {
                Assert.GreaterOrEqual(list[i].Time, list[i - 1].Time);
                if (list[i].Time == list[i - 1].Time) { Assert.Greater(list[i].Route, list[i - 1].Route); }
            }
            Assert.AreEqual(2, list[0].Route);
        }

        [Test]
        public void Same_draws_give_the_same_list()
        {
            var a = new List<TramDeparture>();
            var b = new List<TramDeparture>();
            new TramSchedule(Draws, 120.0).Departures(0, 1000, a);
            new TramSchedule(Draws, 120.0).Departures(0, 1000, b);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Route, b[i].Route);
                Assert.AreEqual(a[i].Time, b[i].Time);
            }
        }

        [Test]
        public void Non_positive_headway_throws()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new TramSchedule(Draws, 0));
        }
    }
}
