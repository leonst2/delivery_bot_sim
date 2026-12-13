using NUnit.Framework;

namespace DeliveryBot.Performance.Tests
{
    public class PerformanceMetricsTests
    {
        [Test]
        public void SmoothedValue_StartsEmpty()
        {
            var s = new SmoothedValue();
            Assert.IsFalse(s.HasValue);
            Assert.AreEqual(0.0, s.Value);
        }

        [Test]
        public void SmoothedValue_FirstSampleInitialises()
        {
            var s = new SmoothedValue();
            s.Add(60.0, 0.1);
            Assert.IsTrue(s.HasValue);
            Assert.AreEqual(60.0, s.Value, 1e-12);
        }

        [Test]
        public void SmoothedValue_FirstSampleZeroIsValid()
        {
            var s = new SmoothedValue();
            s.Add(0.0, 0.1);
            Assert.IsTrue(s.HasValue);
            Assert.AreEqual(0.0, s.Value);
        }

        [Test]
        public void SmoothedValue_SecondSampleBlendsByAlpha()
        {
            var s = new SmoothedValue();
            s.Add(100.0, 0.25);
            s.Add(200.0, 0.25);
            Assert.AreEqual(125.0, s.Value, 1e-9);
        }

        [Test]
        public void SmoothedValue_ConvergesToConstant()
        {
            var s = new SmoothedValue();
            s.Add(0.0, 0.2);
            for (int i = 0; i < 200; i++)
            {
                s.Add(50.0, 0.2);
            }
            Assert.AreEqual(50.0, s.Value, 1e-6);
        }

        [Test]
        public void SmoothedValue_IgnoresInvalidSamples()
        {
            var s = new SmoothedValue();
            s.Add(10.0, 0.5);
            s.Add(double.NaN, 0.5);
            s.Add(double.PositiveInfinity, 0.5);
            s.Add(double.NegativeInfinity, 0.5);
            s.Add(-1.0, 0.5);
            Assert.AreEqual(10.0, s.Value, 1e-12);
        }

        [Test]
        public void SmoothedValue_InvalidFirstSampleLeavesEmpty()
        {
            var s = new SmoothedValue();
            s.Add(double.NaN, 0.5);
            s.Add(-5.0, 0.5);
            Assert.IsFalse(s.HasValue);
        }

        [Test]
        public void SmoothedValue_AlphaAboveOneClampsToOne()
        {
            var s = new SmoothedValue();
            s.Add(10.0, 0.5);
            s.Add(30.0, 5.0);
            Assert.AreEqual(30.0, s.Value, 1e-12);
        }

        [Test]
        public void SmoothedValue_NonPositiveOrNaNAlphaKeepsValue()
        {
            var s = new SmoothedValue();
            s.Add(10.0, 0.5);
            s.Add(30.0, 0.0);
            s.Add(30.0, -1.0);
            s.Add(30.0, double.NaN);
            Assert.AreEqual(10.0, s.Value, 1e-12);
        }

        [Test]
        public void SmoothedValue_ResetClears()
        {
            var s = new SmoothedValue();
            s.Add(10.0, 0.5);
            s.Reset();
            Assert.IsFalse(s.HasValue);
            Assert.AreEqual(0.0, s.Value);
            s.Add(4.0, 0.5);
            Assert.AreEqual(4.0, s.Value, 1e-12);
        }

        [Test]
        public void CpuPercent_NormalCase()
        {
            Assert.IsTrue(PerformanceMetrics.TryComputeCpuPercent(0.5, 1.0, 1, out double p));
            Assert.AreEqual(50.0, p, 1e-9);
        }

        [Test]
        public void CpuPercent_MultiCoreNormalisesByCores()
        {
            Assert.IsTrue(PerformanceMetrics.TryComputeCpuPercent(2.0, 1.0, 8, out double p));
            Assert.AreEqual(25.0, p, 1e-9);
        }

        [Test]
        public void CpuPercent_ClampsHigh()
        {
            Assert.IsTrue(PerformanceMetrics.TryComputeCpuPercent(5.0, 1.0, 2, out double p));
            Assert.AreEqual(100.0, p, 1e-12);
        }

        [Test]
        public void CpuPercent_NegativeProcessorDeltaClampsToZero()
        {
            Assert.IsTrue(PerformanceMetrics.TryComputeCpuPercent(-0.5, 1.0, 4, out double p));
            Assert.AreEqual(0.0, p, 1e-12);
        }

        [Test]
        public void CpuPercent_ZeroOrInvalidCoreCountTreatedAsOne()
        {
            Assert.IsTrue(PerformanceMetrics.TryComputeCpuPercent(0.4, 1.0, 0, out double p0));
            Assert.AreEqual(40.0, p0, 1e-9);
            Assert.IsTrue(PerformanceMetrics.TryComputeCpuPercent(0.4, 1.0, -3, out double pn));
            Assert.AreEqual(40.0, pn, 1e-9);
        }

        [Test]
        public void CpuPercent_ZeroOrNegativeWallDeltaFails()
        {
            Assert.IsFalse(PerformanceMetrics.TryComputeCpuPercent(0.5, 0.0, 4, out double p));
            Assert.AreEqual(0.0, p);
            Assert.IsFalse(PerformanceMetrics.TryComputeCpuPercent(0.5, -1.0, 4, out _));
        }

        [Test]
        public void CpuPercent_NonFiniteInputsFail()
        {
            Assert.IsFalse(PerformanceMetrics.TryComputeCpuPercent(double.NaN, 1.0, 4, out _));
            Assert.IsFalse(PerformanceMetrics.TryComputeCpuPercent(double.PositiveInfinity, 1.0, 4, out _));
            Assert.IsFalse(PerformanceMetrics.TryComputeCpuPercent(0.5, double.NaN, 4, out _));
            Assert.IsFalse(PerformanceMetrics.TryComputeCpuPercent(0.5, double.PositiveInfinity, 4, out _));
        }
    }
}
