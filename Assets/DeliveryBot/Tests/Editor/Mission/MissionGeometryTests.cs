using System;
using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class MissionGeometryTests
    {
        const double Eps = 1e-9;
        const double Gap = MissionGeometry.InterpolationGap;

        // Footprint spans x in [-0.085, 0.575] and y in [-0.27, 0.27] in base_link at yaw 0.

        [Test]
        public void FootprintDistance_InsideIsZero()
        {
            Assert.AreEqual(0.0, MissionGeometry.FootprintDistance(0, 0, 0, 0.245, 0), Eps);
            Assert.AreEqual(0.0, MissionGeometry.FootprintDistance(0, 0, 0, 0.5, 0.2), Eps);
            Assert.AreEqual(0.0, MissionGeometry.FootprintDistance(0, 0, 0, 0.0, 0.0), Eps);
        }

        [Test]
        public void FootprintDistance_Ahead()
        {
            // Front edge at x = 0.575.
            Assert.AreEqual(0.425, MissionGeometry.FootprintDistance(0, 0, 0, 1.0, 0), Eps);
        }

        [Test]
        public void FootprintDistance_Behind()
        {
            // Rear edge at x = -0.085.
            Assert.AreEqual(0.415, MissionGeometry.FootprintDistance(0, 0, 0, -0.5, 0), Eps);
        }

        [Test]
        public void FootprintDistance_Side()
        {
            Assert.AreEqual(0.73, MissionGeometry.FootprintDistance(0, 0, 0, 0.245, 1.0), Eps);
            Assert.AreEqual(0.73, MissionGeometry.FootprintDistance(0, 0, 0, 0.245, -1.0), Eps);
        }

        [Test]
        public void FootprintDistance_Corner()
        {
            // Front-left corner (0.575, 0.27); point offset (0.3, 0.4) from it.
            Assert.AreEqual(0.5, MissionGeometry.FootprintDistance(0, 0, 0, 0.875, 0.67), Eps);
        }

        [Test]
        public void FootprintDistance_RotatedYaw90()
        {
            double yaw = Math.PI / 2.0;
            // Heading is +y: front edge at y = 0.575, point at y = 1.0.
            Assert.AreEqual(0.425, MissionGeometry.FootprintDistance(0, 0, yaw, 0, 1.0), 1e-9);
            // Footprint side now points along world x.
            Assert.AreEqual(0.73, MissionGeometry.FootprintDistance(0, 0, yaw, 1.0, 0.245), 1e-9);
            // A point that is ahead of an unrotated robot is beside the rotated one.
            Assert.AreEqual(0.73, MissionGeometry.FootprintDistance(0, 0, yaw, -1.0, 0.245), 1e-9);
            // Inside after rotation.
            Assert.AreEqual(0.0, MissionGeometry.FootprintDistance(0, 0, yaw, 0, 0.5), 1e-9);
        }

        [Test]
        public void FootprintDistance_TranslatedBase()
        {
            Assert.AreEqual(0.425, MissionGeometry.FootprintDistance(5, -3, 0, 6.0, -3.0), Eps);
        }

        [Test]
        public void FootprintClearance_IsDistanceMinusRadius()
        {
            Assert.AreEqual(0.325, MissionGeometry.FootprintClearance(0, 0, 0, 1.0, 0, 0.1), Eps);
        }

        [Test]
        public void FootprintClearance_OverlapIsNegative()
        {
            // Circle centre inside the footprint.
            Assert.AreEqual(-0.3, MissionGeometry.FootprintClearance(0, 0, 0, 0.245, 0, 0.3), Eps);
            // Circle centre outside but radius reaches into the footprint.
            Assert.AreEqual(-0.075, MissionGeometry.FootprintClearance(0, 0, 0, 0.75, 0, 0.25), Eps);
        }

        [Test]
        public void Wrap_KeepsValuesInRange()
        {
            Assert.AreEqual(0.0, MissionGeometry.Wrap(0.0), Eps);
            Assert.AreEqual(1.0, MissionGeometry.Wrap(1.0), Eps);
            Assert.AreEqual(-1.0, MissionGeometry.Wrap(-1.0), Eps);
        }

        [Test]
        public void Wrap_AtPi()
        {
            // Range is [-pi, pi): +pi maps to -pi, -pi stays.
            Assert.AreEqual(-Math.PI, MissionGeometry.Wrap(Math.PI), Eps);
            Assert.AreEqual(-Math.PI, MissionGeometry.Wrap(-Math.PI), Eps);
        }

        [Test]
        public void Wrap_Multiples()
        {
            Assert.AreEqual(0.0, MissionGeometry.Wrap(2.0 * Math.PI), Eps);
            Assert.AreEqual(0.0, MissionGeometry.Wrap(-2.0 * Math.PI), Eps);
            Assert.AreEqual(0.0, MissionGeometry.Wrap(10.0 * Math.PI), 1e-8);
            Assert.AreEqual(0.5, MissionGeometry.Wrap(0.5 + 4.0 * Math.PI), 1e-8);
            Assert.AreEqual(-0.5, MissionGeometry.Wrap(-0.5 - 6.0 * Math.PI), 1e-8);
            Assert.AreEqual(-Math.PI + 0.1, MissionGeometry.Wrap(Math.PI + 0.1), Eps);
            Assert.AreEqual(Math.PI - 0.1, MissionGeometry.Wrap(-Math.PI - 0.1), Eps);
        }

        [Test]
        public void Interpolate_Midpoint()
        {
            bool ok = MissionGeometry.TryInterpolatePose(
                0.0, 0.0, 0.0, 0.0,
                0.0625, 1.0, 2.0, 0.4,
                0.03125, Gap, out double x, out double y, out double yaw);
            Assert.IsTrue(ok);
            Assert.AreEqual(0.5, x, 1e-9);
            Assert.AreEqual(1.0, y, 1e-9);
            Assert.AreEqual(0.2, yaw, 1e-9);
        }

        [Test]
        public void Interpolate_YawAcrossPi_TakesShortestArc()
        {
            // 3.0 -> -3.0 rad is a 0.283 rad turn through pi, not a 6 rad turn back through 0.
            bool ok = MissionGeometry.TryInterpolatePose(
                0.0, 0.0, 0.0, 3.0,
                0.1, 0.0, 0.0, -3.0,
                0.05, Gap, out _, out _, out double yaw);
            Assert.IsTrue(ok);
            Assert.AreEqual(-Math.PI, yaw, 1e-9);
        }

        [Test]
        public void Interpolate_YawAcrossPi_OtherDirection()
        {
            bool ok = MissionGeometry.TryInterpolatePose(
                0.0, 0.0, 0.0, -3.0,
                0.1, 0.0, 0.0, 3.0,
                0.025, Gap, out _, out _, out double yaw);
            Assert.IsTrue(ok);
            double expected = MissionGeometry.Wrap(-3.0 - 0.25 * (2.0 * Math.PI - 6.0));
            Assert.AreEqual(expected, yaw, 1e-9);
            Assert.Less(Math.Abs(MissionGeometry.Wrap(yaw - -3.0)), 0.1);
        }

        [Test]
        public void Interpolate_ExactHitOnEndpoints()
        {
            bool ok0 = MissionGeometry.TryInterpolatePose(
                2.0, 1.0, 2.0, 0.3,
                2.1, 3.0, 4.0, 0.6,
                2.0, Gap, out double x0, out double y0, out double yaw0);
            Assert.IsTrue(ok0);
            Assert.AreEqual(1.0, x0, 0.0);
            Assert.AreEqual(2.0, y0, 0.0);
            Assert.AreEqual(0.3, yaw0, 0.0);

            bool ok1 = MissionGeometry.TryInterpolatePose(
                2.0, 1.0, 2.0, 0.3,
                2.1, 3.0, 4.0, 0.6,
                2.1, Gap, out double x1, out double y1, out double yaw1);
            Assert.IsTrue(ok1);
            Assert.AreEqual(3.0, x1, 0.0);
            Assert.AreEqual(4.0, y1, 0.0);
            Assert.AreEqual(0.6, yaw1, 0.0);
        }

        [Test]
        public void Interpolate_ExactHit_IgnoresGap()
        {
            bool ok = MissionGeometry.TryInterpolatePose(
                0.0, 1.0, 2.0, 0.3,
                5.0, 3.0, 4.0, 0.6,
                5.0, Gap, out double x, out double y, out double yaw);
            Assert.IsTrue(ok);
            Assert.AreEqual(3.0, x, 0.0);
            Assert.AreEqual(4.0, y, 0.0);
            Assert.AreEqual(0.6, yaw, 0.0);
        }

        [Test]
        public void Interpolate_GapRule()
        {
            // Exactly at maxGap still interpolates.
            Assert.IsTrue(MissionGeometry.TryInterpolatePose(
                0.0, 0.0, 0.0, 0.0,
                0.1, 1.0, 0.0, 0.0,
                0.05, 0.1, out _, out _, out _));
            // Beyond maxGap fails and outputs 0.
            bool ok = MissionGeometry.TryInterpolatePose(
                0.0, 1.0, 1.0, 1.0,
                0.2, 2.0, 2.0, 2.0,
                0.1, 0.1, out double x, out double y, out double yaw);
            Assert.IsFalse(ok);
            Assert.AreEqual(0.0, x);
            Assert.AreEqual(0.0, y);
            Assert.AreEqual(0.0, yaw);
        }

        [Test]
        public void Interpolate_OutOfRange_Fails()
        {
            bool before = MissionGeometry.TryInterpolatePose(
                1.0, 1.0, 1.0, 1.0,
                1.1, 2.0, 2.0, 2.0,
                0.9, Gap, out double x, out double y, out double yaw);
            Assert.IsFalse(before);
            Assert.AreEqual(0.0, x);
            Assert.AreEqual(0.0, y);
            Assert.AreEqual(0.0, yaw);

            Assert.IsFalse(MissionGeometry.TryInterpolatePose(
                1.0, 1.0, 1.0, 1.0,
                1.1, 2.0, 2.0, 2.0,
                1.2, Gap, out _, out _, out _));
        }

        [Test]
        public void Interpolate_DegenerateInterval_Fails()
        {
            // t1 < t0
            Assert.IsFalse(MissionGeometry.TryInterpolatePose(
                1.1, 1.0, 1.0, 1.0,
                1.0, 2.0, 2.0, 2.0,
                1.05, Gap, out double x, out double y, out double yaw));
            Assert.AreEqual(0.0, x);
            Assert.AreEqual(0.0, y);
            Assert.AreEqual(0.0, yaw);

            // t1 == t0 and t strictly different: no division by zero, fails.
            Assert.IsFalse(MissionGeometry.TryInterpolatePose(
                1.0, 1.0, 1.0, 1.0,
                1.0, 2.0, 2.0, 2.0,
                1.05, Gap, out _, out _, out _));
        }
    }
}
