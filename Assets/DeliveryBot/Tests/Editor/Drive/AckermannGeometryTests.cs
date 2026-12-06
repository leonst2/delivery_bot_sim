using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Drive.Tests
{
    public class AckermannGeometryTests
    {
        private const float Wb = 0.49f;
        private const float Front = 0.485f;
        private const float Rear = 0.485f;
        private const float Tol = 1e-4f;

        [Test]
        public void Straight_GivesZeroAnglesAndUnitRatios()
        {
            AckermannGeometry.SteeringAngles(0f, Wb, Front, out float l, out float r);
            Assert.AreEqual(0f, l);
            Assert.AreEqual(0f, r);

            var ratios = AckermannGeometry.SpeedRatios(0f, 0f, Wb, Front, Rear);
            Assert.AreEqual(1f, ratios.RearLeft, Tol);
            Assert.AreEqual(1f, ratios.RearRight, Tol);
            Assert.AreEqual(1f, ratios.FrontLeft, Tol);
            Assert.AreEqual(1f, ratios.FrontRight, Tol);
            Assert.AreEqual(1f, WheelSpeedRatios.Straight.Max);
        }

        [Test]
        public void LeftLock_InnerWheelTurnsMore_AndMatchesFormula()
        {
            AckermannGeometry.SteeringAngles(20f, Wb, Front, out float l, out float r);
            Assert.Greater(l, r);
            Assert.Greater(r, 0f);

            float radius = Wb / Mathf.Tan(20f * Mathf.Deg2Rad);
            float hf = Front * 0.5f;
            Assert.AreEqual(Mathf.Atan(Wb / (radius - hf)) * Mathf.Rad2Deg, l, Tol);
            Assert.AreEqual(Mathf.Atan(Wb / (radius + hf)) * Mathf.Rad2Deg, r, Tol);
        }

        [Test]
        public void RightLock_IsMirrorOfLeft()
        {
            AckermannGeometry.SteeringAngles(20f, Wb, Front, out float l, out float r);
            AckermannGeometry.SteeringAngles(-20f, Wb, Front, out float ml, out float mr);
            Assert.AreEqual(-r, ml, Tol);
            Assert.AreEqual(-l, mr, Tol);
        }

        [Test]
        public void Curvature_OfConsistentAngles_EqualsBicycleCurvature()
        {
            foreach (float d in new[] { -25f, -20f, -10f, -3f, 3f, 10f, 20f, 25f })
            {
                AckermannGeometry.SteeringAngles(d, Wb, Front, out float l, out float r);
                float expected = Mathf.Tan(d * Mathf.Deg2Rad) / Wb;
                Assert.AreEqual(expected, AckermannGeometry.Curvature(l, r, Wb, Front), Tol, $"delta {d}");
            }
        }

        [Test]
        public void SpeedRatios_OfConsistentAngles_MatchClosedForm()
        {
            float hf = Front * 0.5f;
            float hr = Rear * 0.5f;
            foreach (float d in new[] { -20f, -10f, 10f, 20f })
            {
                AckermannGeometry.SteeringAngles(d, Wb, Front, out float l, out float r);
                var ratios = AckermannGeometry.SpeedRatios(l, r, Wb, Front, Rear);

                float R = Wb / Mathf.Tan(d * Mathf.Deg2Rad);
                float absR = Mathf.Abs(R);
                Assert.AreEqual(Mathf.Sqrt(Wb * Wb + (R - hf) * (R - hf)) / absR, ratios.FrontLeft, Tol, $"FL {d}");
                Assert.AreEqual(Mathf.Sqrt(Wb * Wb + (R + hf) * (R + hf)) / absR, ratios.FrontRight, Tol, $"FR {d}");
                Assert.AreEqual((R - hr) / R, ratios.RearLeft, Tol, $"RL {d}");
                Assert.AreEqual((R + hr) / R, ratios.RearRight, Tol, $"RR {d}");
            }
        }

        [Test]
        public void FrontWheelAtWrongAngle_GetsSpeedOfItsOwnHeading()
        {
            // Stall case from research.md: left lagging at +26 deg, right already at -24 deg (right lock).
            var ratios = AckermannGeometry.SpeedRatios(26f, -24f, Wb, Front, Rear);

            // The commanded right-lock (20 deg) geometry drives the left front (outer) wheel at
            // sqrt(wb^2 + (R - hf)^2) / |R| with R = -wb / tan(20 deg), about 1.235.
            float commandedR = -Wb / Mathf.Tan(20f * Mathf.Deg2Rad);
            float cmdHf = Front * 0.5f;
            float commanded = Mathf.Sqrt(Wb * Wb + (commandedR - cmdHf) * (commandedR - cmdHf)) / Mathf.Abs(commandedR);
            Assert.AreEqual(1.235f, commanded, 0.01f);
            Assert.Greater(Mathf.Abs(ratios.FrontLeft - commanded), 0.2f);
            Assert.Greater(ratios.FrontLeft, 0f);
            Assert.LessOrEqual(ratios.FrontLeft, 1.2f);

            // Its own heading projection, computed independently.
            float hf = Front * 0.5f;
            float tl = Mathf.Tan(26f * Mathf.Deg2Rad);
            float tr = Mathf.Tan(-24f * Mathf.Deg2Rad);
            float k = 0.5f * (tl / (Wb + hf * tl) + tr / (Wb - hf * tr));
            float expected = (1f - k * hf) * Mathf.Cos(26f * Mathf.Deg2Rad) + k * Wb * Mathf.Sin(26f * Mathf.Deg2Rad);
            Assert.AreEqual(expected, ratios.FrontLeft, Tol);
        }

        [Test]
        public void Max_ReturnsLargestRatio()
        {
            var r = new WheelSpeedRatios { RearLeft = 0.5f, RearRight = 1.1f, FrontLeft = 1.4f, FrontRight = 0.9f };
            Assert.AreEqual(1.4f, r.Max);
            r.RearRight = 2f;
            Assert.AreEqual(2f, r.Max);
        }

        [Test]
        public void SteeringRoll_SteeringRight_RollsLeftTyreForwardAndRightTyreBack()
        {
            // The robot's contact points sit 0.0445 m outboard of the steering axes; the servo slews at 401 deg/s.
            const float offset = 0.0445f;
            float left = AckermannGeometry.SteeringRollSpeed(-401f, offset);
            float right = AckermannGeometry.SteeringRollSpeed(-401f, -offset);
            Assert.AreEqual(401f * Mathf.Deg2Rad * offset, left, Tol); // about 0.31 m/s forward
            Assert.AreEqual(-left, right, Tol);
        }

        [Test]
        public void SteeringRoll_SteeringLeft_IsTheMirror()
        {
            Assert.AreEqual(-AckermannGeometry.SteeringRollSpeed(-100f, 0.0445f),
                AckermannGeometry.SteeringRollSpeed(100f, 0.0445f), Tol);
            Assert.Less(AckermannGeometry.SteeringRollSpeed(100f, 0.0445f), 0f);
        }

        [Test]
        public void SteeringRoll_IsZeroWithoutRateOrOffset()
        {
            Assert.AreEqual(0f, AckermannGeometry.SteeringRollSpeed(0f, 0.0445f), Tol);
            Assert.AreEqual(0f, AckermannGeometry.SteeringRollSpeed(250f, 0f), Tol);
        }
    }
}
