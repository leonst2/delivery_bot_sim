using NUnit.Framework;

namespace DeliveryBot.Trams.Tests
{
    public class TramMotionTests
    {
        private const double Dt = 0.02;
        private static readonly double Inf = double.PositiveInfinity;

        private static TramMotionState Run(TramMotionState s, double limit, double freeDistance, double seconds, ref double travelled)
        {
            int n = (int)(seconds / Dt);
            for (int i = 0; i < n; i++)
            {
                s = TramMotion.Step(s, limit, limit, 0, freeDistance - travelled, Dt);
                travelled += s.Speed * Dt;
            }
            return s;
        }

        [Test]
        public void Accelerates_to_the_limit_without_overshoot()
        {
            var s = new TramMotionState();
            double max = 0;
            for (int i = 0; i < 5000; i++)
            {
                s = TramMotion.Step(s, 10.0, 10.0, 0, Inf, Dt);
                max = System.Math.Max(max, s.Speed);
            }
            Assert.AreEqual(10.0, s.Speed, 1e-9);
            Assert.LessOrEqual(max, 10.0 + 1e-9);
            Assert.IsFalse(s.Stopping);
        }

        [Test]
        public void Acceleration_rate_is_one_metre_per_second_squared()
        {
            var s = TramMotion.Step(new TramMotionState(), 10.0, 10.0, 0, Inf, 1.0);
            Assert.AreEqual(TramMotion.Accelerate, s.Speed, 1e-9);
        }

        [Test]
        public void Slows_down_before_a_lower_limit_ahead()
        {
            var s = new TramMotionState(10.0, 0, false, false);
            double dist = 60.0;
            double lowest = 100;
            for (int i = 0; i < 3000 && dist > 0; i++)
            {
                s = TramMotion.Step(s, 10.0, 4.0, dist, Inf, Dt);
                dist -= s.Speed * Dt;
                if (dist <= 0) { break; }
                lowest = System.Math.Min(lowest, s.Speed);
            }
            Assert.LessOrEqual(s.Speed, 4.0 + 0.2, "at the limit change the speed is the lower limit");
            Assert.Less(lowest, 10.0);
        }

        [Test]
        public void Stops_at_the_margin_before_a_blocker()
        {
            var s = new TramMotionState(10.0, 0, false, false);
            const double blocker = 120.0;
            double travelled = 0;
            s = Run(s, 10.0, blocker, 40, ref travelled);
            Assert.AreEqual(0.0, s.Speed, 1e-9);
            Assert.IsTrue(s.Stopping);
            Assert.AreEqual(blocker - TramMotion.Margin, travelled, 0.05);
        }

        [Test]
        public void Lookahead_covers_the_service_stop_distance_at_fifty_kmh()
        {
            Assert.GreaterOrEqual(TramMotion.Lookahead, TramMotion.ServiceStopDistance(50.0 / 3.6) + TramMotion.Margin);
        }

        [Test]
        public void Zero_dt_changes_nothing()
        {
            var s = new TramMotionState(7.0, 0.5, false, false);
            TramMotionState n = TramMotion.Step(s, 10.0, 10.0, 0, 30.0, 0.0);
            Assert.AreEqual(s.Speed, n.Speed, 1e-12);
            Assert.AreEqual(s.Held, n.Held);
        }

        [Test]
        public void A_coarse_step_still_stops_near_the_margin()
        {
            var s = new TramMotionState(10.0, 0, false, false);
            const double blocker = 120.0;
            double travelled = 0;
            for (int i = 0; i < 200; i++)
            {
                s = TramMotion.Step(s, 10.0, 10.0, 0, blocker - travelled, 0.5);
                travelled += s.Speed * 0.5;
            }
            Assert.AreEqual(0.0, s.Speed, 1e-9);
            Assert.AreEqual(blocker - TramMotion.Margin, travelled, 0.2);
        }

        [Test]
        public void Standstill_with_a_blocker_just_beyond_the_margin_stays_put()
        {
            var s = new TramMotionState(0, 0, false, false);
            for (int i = 0; i < 200; i++)
            {
                s = TramMotion.Step(s, 10.0, 10.0, 0, TramMotion.Margin + 0.01, Dt);
                Assert.AreEqual(0.0, s.Speed, 0.05, "step " + i);
            }
            Assert.IsTrue(s.Stopping);
        }

        [Test]
        public void Slowing_for_a_lower_limit_never_exceeds_the_service_brake()
        {
            var s = new TramMotionState(10.0, 0, false, false);
            double dist = 80.0;
            for (int i = 0; i < 3000 && dist > 0; i++)
            {
                TramMotionState n = TramMotion.Step(s, 10.0, 3.0, dist, double.PositiveInfinity, Dt);
                Assert.GreaterOrEqual(s.Speed - n.Speed, -1e-9 - TramMotion.Accelerate * Dt);
                Assert.LessOrEqual((s.Speed - n.Speed) / Dt, TramMotion.ServiceBrake + 1e-9);
                s = n;
                dist -= s.Speed * Dt;
            }
        }

        [Test]
        public void Uses_the_emergency_rate_when_the_service_brake_is_too_late()
        {
            var s = new TramMotionState(10.0, 0, false, false);
            // Service brake needs 38 m (+5 margin); the blocker is 30 m away.
            s = TramMotion.Step(s, 10.0, 10.0, 0, 30.0, 1.0);
            Assert.Less(s.Speed, 10.0 - TramMotion.ServiceBrake - 1e-6);
            Assert.GreaterOrEqual(s.Speed, 10.0 - TramMotion.EmergencyBrake - 1e-6);
        }

        [Test]
        public void Emergency_brake_when_inside_the_margin()
        {
            var s = TramMotion.Step(new TramMotionState(5.0, 0, false, false), 10.0, 10.0, 0, 2.0, 1.0);
            Assert.AreEqual(5.0 - TramMotion.EmergencyBrake, s.Speed, 1e-9);
        }

        [Test]
        public void Drives_on_only_after_two_seconds_clear()
        {
            var s = new TramMotionState(0, 0, false, false);
            s = TramMotion.Step(s, 10.0, 10.0, 0, 3.0, Dt);
            Assert.IsTrue(s.Held);
            // Clear for just under 2 s: still held and standing.
            for (int i = 0; i < 99; i++) { s = TramMotion.Step(s, 10.0, 10.0, 0, Inf, Dt); }
            Assert.IsTrue(s.Held);
            Assert.AreEqual(0.0, s.Speed);
            for (int i = 0; i < 3; i++) { s = TramMotion.Step(s, 10.0, 10.0, 0, Inf, Dt); }
            Assert.IsFalse(s.Held);
            s = TramMotion.Step(s, 10.0, 10.0, 0, Inf, Dt);
            Assert.Greater(s.Speed, 0.0);
        }

        [Test]
        public void Hold_timer_resets_when_blocked_again()
        {
            var s = new TramMotionState(0, 0, false, false);
            s = TramMotion.Step(s, 10.0, 10.0, 0, 3.0, Dt);
            for (int i = 0; i < 90; i++) { s = TramMotion.Step(s, 10.0, 10.0, 0, Inf, Dt); }
            Assert.Greater(s.ClearTime, 1.0);
            s = TramMotion.Step(s, 10.0, 10.0, 0, 3.0, Dt);
            Assert.AreEqual(0.0, s.ClearTime);
            for (int i = 0; i < 90; i++) { s = TramMotion.Step(s, 10.0, 10.0, 0, Inf, Dt); }
            Assert.IsTrue(s.Held);
        }

        [Test]
        public void Speed_is_never_negative()
        {
            var s = new TramMotionState(0.01, 0, false, false);
            for (int i = 0; i < 100; i++)
            {
                s = TramMotion.Step(s, 0.0, 0.0, 0, 0.0, Dt);
                Assert.GreaterOrEqual(s.Speed, 0.0);
            }
        }

        [Test]
        public void Same_inputs_give_the_same_sequence()
        {
            double[] a = Sequence();
            double[] b = Sequence();
            CollectionAssert.AreEqual(a, b);
        }

        private static double[] Sequence()
        {
            var s = new TramMotionState();
            var list = new double[600];
            for (int i = 0; i < list.Length; i++)
            {
                double free = i > 200 && i < 400 ? 40.0 : double.PositiveInfinity;
                s = TramMotion.Step(s, 8.0, 5.0, 30.0, free, Dt);
                list[i] = s.Speed;
            }
            return list;
        }
    }
}
