using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class SensorGridTests
    {
        const double Step = 0.02;

        [TestCase(0.0)]
        [TestCase(0.1)]
        [TestCase(0.5)]
        [TestCase(1.0)]
        [TestCase(123.4)]
        public void IsOnGrid_ExactGridPoints_True(double t)
        {
            Assert.IsTrue(SensorGrid.IsOnGrid(t));
        }

        [TestCase(0.02)]
        [TestCase(0.05)]
        [TestCase(0.08)]
        [TestCase(0.15)]
        public void IsOnGrid_BetweenGridPoints_False(double t)
        {
            Assert.IsFalse(SensorGrid.IsOnGrid(t));
        }

        [Test]
        public void IsOnGrid_SmallOffsetsInsideTolerance_True()
        {
            Assert.IsTrue(SensorGrid.IsOnGrid(0.1 + 1e-5));
            Assert.IsTrue(SensorGrid.IsOnGrid(0.1 - 1e-5));
        }

        [Test]
        public void IsOnGrid_OffsetsOutsideTolerance_False()
        {
            Assert.IsFalse(SensorGrid.IsOnGrid(0.1 + 2e-4));
            Assert.IsFalse(SensorGrid.IsOnGrid(0.1 - 2e-4));
        }

        [Test]
        public void IsOnGrid_AccumulatedDoubleSteps_HitsEveryFifthStep()
        {
            double t = 0.0;
            for (int n = 0; n <= 5000; n++)
            {
                Assert.AreEqual(n % 5 == 0, SensorGrid.IsOnGrid(t), $"step {n}, t={t}");
                t += Step;
            }
        }

        [Test]
        public void IsOnGrid_AccumulatedFloatStepsInDouble_HitsEveryFifthStep()
        {
            double t = 0.0;
            for (int n = 0; n <= 5000; n++)
            {
                Assert.AreEqual(n % 5 == 0, SensorGrid.IsOnGrid(t), $"step {n}, t={t}");
                t += 0.02f;
            }
        }

        [Test]
        public void StepsUntilGrid_With50HzStep_CountsZeroToFour()
        {
            double t = 0.0;
            int[] expected = { 0, 4, 3, 2, 1 };
            for (int n = 0; n < 500; n++)
            {
                Assert.AreEqual(expected[n % 5], SensorGrid.StepsUntilGrid(t, Step), $"step {n}, t={t}");
                t += Step;
            }
        }

        [Test]
        public void StepsUntilGrid_OffGridTimes_WaitForNextTickStart()
        {
            Assert.AreEqual(0, SensorGrid.StepsUntilGrid(0.01, Step)); // 0.01 is already past the tick 0 boundary of 0.0
            Assert.AreEqual(3, SensorGrid.StepsUntilGrid(0.05, Step)); // 0.05, 0.07, 0.09, 0.11 crosses 0.1
            Assert.AreEqual(0, SensorGrid.StepsUntilGrid(0.05, 0.1)); // every 0.1 s step starts a tick
        }

        [Test]
        public void StepsUntilGrid_PositiveStep_NeverMinusOne()
        {
            foreach (double dt in new[] { 0.02, 0.0199999921, 0.013, 0.1, 0.25 })
            {
                for (double t = 0.0; t < 3.0; t += 0.0037)
                {
                    int n = SensorGrid.StepsUntilGrid(t, dt);
                    Assert.GreaterOrEqual(n, 0, $"dt={dt} t={t}");
                    Assert.IsTrue(SensorGrid.IsTickStart(t + n * dt, dt), $"dt={dt} t={t} n={n}");
                }
            }
        }

        [Test]
        public void StepsUntilGrid_DriftedTime_StillZeroToFour()
        {
            Assert.That(SensorGrid.StepsUntilGrid(624.03977889739224, 0.0199999921f), Is.InRange(0, 4));
        }

        [Test]
        public void StepsUntilGrid_RealFloatStepAccumulated_AlwaysPointsToTickStart()
        {
            double dt = 0.0199999921f;
            double t = 0.0;
            for (int n = 0; n < 60000; n++)
            {
                int k = SensorGrid.StepsUntilGrid(t, dt);
                // 5 steps of the float dt are 0.09999996 s, so about once per 12 500 ticks a tick takes 6 steps (wait 0..5).
                Assert.That(k, Is.InRange(0, 5), $"step {n}, t={t}");
                Assert.IsTrue(SensorGrid.IsTickStart(t + k * dt, dt), $"step {n}, t={t}");
                t += dt;
            }
        }

        [Test]
        public void StepsUntilGrid_AgreesWithSensorCaptureClock()
        {
            // Replicates SensorCaptureClock.IsDue at 10 Hz (that type lives in Assembly-CSharp, which this test assembly
            // cannot reference): tick = floor(t * 10 + 1e-3); the first step captures only on the grid, later steps capture
            // when the tick is greater than the previous step's tick.
            double dt = 0.0199999921f;
            double t = 0.0;
            long last = 0;
            for (int n = 0; n < 60000; n++)
            {
                double ticks = t * 10.0;
                long tick = (long)System.Math.Floor(ticks + 1e-3);
                bool due;
                if (n == 0) due = System.Math.Abs(ticks - tick) < 1e-3;
                else due = tick > last;
                last = tick;
                Assert.AreEqual(due, SensorGrid.StepsUntilGrid(t, dt) == 0, $"step {n}, t={t}");
                t += dt;
            }
        }

        [TestCase(0.0)]
        [TestCase(-0.02)]
        public void StepsUntilGrid_NonPositiveStep_MinusOne(double dt)
        {
            Assert.AreEqual(-1, SensorGrid.StepsUntilGrid(0.05, dt));
            Assert.AreEqual(-1, SensorGrid.StepsUntilGrid(0.1, dt));
        }
    }
}
