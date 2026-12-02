using DeliveryBot.CameraFollow;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CameraFollow.Tests
{
    public class FollowMathTests
    {
        const float Tol = 1e-5f;

        static void AssertNear(Vector3 actual, Vector3 expected) =>
            Assert.That((actual - expected).magnitude, Is.LessThan(Tol), $"{actual} != {expected}");

        [Test]
        public void Heading_IsFlattenedAndNormalized()
        {
            AssertNear(FollowMath.Heading(new Vector3(0f, 0.5f, 2f)), Vector3.forward);
            AssertNear(FollowMath.Heading(new Vector3(-3f, -1f, 0f)), Vector3.left);
            AssertNear(FollowMath.Heading(Vector3.up), Vector3.forward); // vertical: fallback
        }

        [Test]
        public void Camera_IsBehindAndAboveAndLooksAhead()
        {
            var robot = new Vector3(10f, 0f, -5f);
            // Robot facing +Z (map +x): camera 4 m behind (−Z), 2 m up; look 1.5 m ahead, 0.5 m up.
            AssertNear(FollowMath.DesiredPosition(robot, Vector3.forward, 4f, 2f), new Vector3(10f, 2f, -9f));
            AssertNear(FollowMath.LookAt(robot, Vector3.forward, 1.5f, 0.5f), new Vector3(10f, 0.5f, -3.5f));
            // Turned 90° left (facing −X): the camera swings round to stay behind (+X).
            AssertNear(FollowMath.DesiredPosition(robot, Vector3.left, 4f, 2f), new Vector3(14f, 2f, -5f));
        }

        [Test]
        public void Smoothing_IsFrameRateIndependent()
        {
            float whole = FollowMath.SmoothingFactor(0.02f, 0.25f);
            float half = FollowMath.SmoothingFactor(0.01f, 0.25f);
            // Two half frames: remaining (1 - half)², the same as one whole frame.
            Assert.That(1f - (1f - half) * (1f - half), Is.EqualTo(whole).Within(Tol));
            Assert.That(whole, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(FollowMath.SmoothingFactor(0.02f, 0f), Is.EqualTo(1f), "no smoothing");
            Assert.That(FollowMath.SmoothingFactor(0f, 0.25f), Is.EqualTo(0f), "no time, no motion");
        }

        [Test]
        public void Teleport_IsAJumpBeyondTheLimit()
        {
            Assert.That(FollowMath.IsTeleport(Vector3.zero, new Vector3(0.1f, 0f, 0f), 5f), Is.False, "driving");
            Assert.That(FollowMath.IsTeleport(Vector3.zero, new Vector3(30f, 0f, 2f), 5f), Is.True, "sim reset");
        }

        [Test]
        public void YawForViewportX_PutsTheRobotWhereAsked()
        {
            Assert.That(FollowMath.YawForViewportX(0.5f, 60f, 16f / 9f), Is.EqualTo(0f).Within(Tol), "centre");
            // Turning right by the yaw moves a straight-ahead point left, to viewport x.
            float yaw = FollowMath.YawForViewportX(0.385f, 60f, 16f / 9f);
            Assert.That(yaw, Is.GreaterThan(0f));
            float tanHalf = Mathf.Tan(30f * Mathf.Deg2Rad) * 16f / 9f;
            float x = 0.5f - 0.5f * Mathf.Tan(yaw * Mathf.Deg2Rad) / tanHalf;
            Assert.That(x, Is.EqualTo(0.385f).Within(Tol));
            Assert.That(FollowMath.YawForViewportX(0f, 60f, 16f / 9f), Is.EqualTo(Mathf.Atan(tanHalf) * Mathf.Rad2Deg).Within(1e-3f),
                "left edge: half the horizontal field of view");
        }

        [Test]
        public void ClearDistance_StopsBeforeObstacles()
        {
            Assert.That(FollowMath.ClearDistance(4.5f, 2f, 1f), Is.EqualTo(2f), "pulled in front of the wall");
            Assert.That(FollowMath.ClearDistance(4.5f, 0.2f, 1f), Is.EqualTo(1f), "never closer than the minimum");
            Assert.That(FollowMath.ClearDistance(4.5f, 9f, 1f), Is.EqualTo(4.5f), "nothing in the way");
            Assert.That(FollowMath.ClearDistance(0.5f, 0.2f, 1f), Is.EqualTo(0.5f), "minimum above the wanted distance");
        }
    }
}
