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
        public void StepsUntilGrid_StepNeverHitsGrid_MinusOne()
        {
            Assert.AreEqual(-1, SensorGrid.StepsUntilGrid(0.01, Step));
            Assert.AreEqual(-1, SensorGrid.StepsUntilGrid(0.05, 0.1));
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
