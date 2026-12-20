using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MapLocationIdTests
    {
        [Test]
        public void Format_UsesPrefixAndOneDecimal()
        {
            Assert.AreEqual("map:12.3,-4.6,90", MapLocationId.Format(new Vector2(12.3f, -4.6f), 90f));
        }

        [Test]
        public void Format_RoundsPositionToTenthAndYawToDegree()
        {
            Assert.AreEqual("map:1.2,3.5,46", MapLocationId.Format(new Vector2(1.24f, 3.46f), 45.6f));
        }

        [Test]
        public void Format_NormalizesYawIntoZeroTo360()
        {
            Assert.AreEqual("map:0.0,0.0,270", MapLocationId.Format(Vector2.zero, -90f));
            Assert.AreEqual("map:0.0,0.0,10", MapLocationId.Format(Vector2.zero, 370f));
            Assert.AreEqual("map:0.0,0.0,0", MapLocationId.Format(Vector2.zero, 360f));
            Assert.AreEqual("map:0.0,0.0,0", MapLocationId.Format(Vector2.zero, 359.6f));
            Assert.AreEqual("map:0.0,0.0,0", MapLocationId.Format(Vector2.zero, -0.2f));
        }

        [Test]
        public void Format_NegativeZeroPrintsPlain()
        {
            Assert.AreEqual("map:0.0,0.0,0", MapLocationId.Format(new Vector2(-0.01f, -0.04f), 0f));
        }

        [Test]
        public void RoundTrip_ReturnsRoundedPose()
        {
            string id = MapLocationId.Format(new Vector2(-123.4f, 56.7f), 181f);
            Assert.IsTrue(MapLocationId.TryParse(id, out Vector2 p, out float yaw));
            Assert.AreEqual(-123.4f, p.x, 1e-4f);
            Assert.AreEqual(56.7f, p.y, 1e-4f);
            Assert.AreEqual(181f, yaw, 1e-4f);
        }

        [Test]
        public void Format_AndParse_AreCultureIndependent()
        {
            CultureInfo previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                string id = MapLocationId.Format(new Vector2(1.5f, -2.5f), 30f);
                Assert.AreEqual("map:1.5,-2.5,30", id);
                Assert.IsTrue(MapLocationId.TryParse(id, out Vector2 p, out float yaw));
                Assert.AreEqual(1.5f, p.x, 1e-4f);
                Assert.AreEqual(-2.5f, p.y, 1e-4f);
                Assert.AreEqual(30f, yaw, 1e-4f);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void IsMapId_DistinguishesMapAndNamedIds()
        {
            Assert.IsTrue(MapLocationId.IsMapId("map:1.0,2.0,3"));
            Assert.IsFalse(MapLocationId.IsMapId("depot"));
            Assert.IsFalse(MapLocationId.IsMapId("Map:1,2,3"));
            Assert.IsFalse(MapLocationId.IsMapId(""));
            Assert.IsFalse(MapLocationId.IsMapId(null));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("depot")]
        [TestCase("map:")]
        [TestCase("map:1,2")]
        [TestCase("map:1,2,3,4")]
        [TestCase("map:a,2,3")]
        [TestCase("map:1,,3")]
        [TestCase("map:1,2,x")]
        [TestCase("map:NaN,2,3")]
        [TestCase("map:1,Infinity,3")]
        [TestCase("map:1;2;3")]
        public void TryParse_RejectsMalformedAndNamedIds(string id)
        {
            Assert.IsFalse(MapLocationId.TryParse(id, out Vector2 p, out float yaw));
            Assert.AreEqual(Vector2.zero, p);
            Assert.AreEqual(0f, yaw);
        }
    }
}
