using System.Globalization;
using System.Threading;
using NUnit.Framework;

namespace DeliveryBot.Performance.Tests
{
    public class PerformanceFormatTests
    {
        private CultureInfo previousCulture;

        [SetUp]
        public void SetUp()
        {
            previousCulture = Thread.CurrentThread.CurrentCulture;
        }

        [TearDown]
        public void TearDown()
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
        }

        [Test]
        public void NotAvailable_IsNa()
        {
            Assert.AreEqual("n/a", PerformanceFormat.NotAvailable);
        }

        [Test]
        public void Fps_RoundsToWholeNumber()
        {
            Assert.AreEqual("60", PerformanceFormat.Fps(60.0));
            Assert.AreEqual("60", PerformanceFormat.Fps(59.6));
            Assert.AreEqual("59", PerformanceFormat.Fps(59.4));
            Assert.AreEqual("0", PerformanceFormat.Fps(0.0));
        }

        [Test]
        public void Milliseconds_OneDecimalWithUnit()
        {
            Assert.AreEqual("16.7 ms", PerformanceFormat.Milliseconds(16.666));
            Assert.AreEqual("0.0 ms", PerformanceFormat.Milliseconds(0.0));
            Assert.AreEqual("2.0 ms", PerformanceFormat.Milliseconds(1.96));
        }

        [Test]
        public void Percent_RoundsWithUnit()
        {
            Assert.AreEqual("43 %", PerformanceFormat.Percent(42.6));
            Assert.AreEqual("100 %", PerformanceFormat.Percent(100.0));
            Assert.AreEqual("0 %", PerformanceFormat.Percent(0.0));
        }

        [Test]
        public void InvalidFlagGivesNa()
        {
            Assert.AreEqual("n/a", PerformanceFormat.Fps(60.0, false));
            Assert.AreEqual("n/a", PerformanceFormat.Milliseconds(5.0, false));
            Assert.AreEqual("n/a", PerformanceFormat.Percent(5.0, false));
        }

        [Test]
        public void NonFiniteOrNegativeGivesNa()
        {
            foreach (double v in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1.0 })
            {
                Assert.AreEqual("n/a", PerformanceFormat.Fps(v), "fps " + v);
                Assert.AreEqual("n/a", PerformanceFormat.Milliseconds(v), "ms " + v);
                Assert.AreEqual("n/a", PerformanceFormat.Percent(v), "percent " + v);
            }
        }

        [Test]
        public void UsesInvariantCultureUnderGerman()
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            Assert.AreEqual("16.7 ms", PerformanceFormat.Milliseconds(16.66));
            Assert.AreEqual("1235", PerformanceFormat.Fps(1234.6));
            Assert.AreEqual("43 %", PerformanceFormat.Percent(42.6));
        }
    }
}
