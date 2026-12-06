using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Drive.Tests
{
    public class WheelContactTests
    {
        private const float Tol = 1e-5f;

        [Test]
        public void RobotWheel_GivesTheRimRadius()
        {
            // Importer collision child: unit cylinder mesh (extents 0.5, 1, 0.5; axis = local Y), scale (0.17, 0.03, 0.17).
            float local = WheelContact.SphereRadius(new Vector3(0.5f, 1f, 0.5f), new Vector3(0.17f, 0.03f, 0.17f), out float world);
            Assert.AreEqual(0.085f, world, Tol);
            // SphereCollider scales by the largest axis (0.17).
            Assert.AreEqual(0.085f, local * 0.17f, Tol);
        }

        [Test]
        public void AxisAlongAnotherDirection_StillPicksTheRim()
        {
            float local = WheelContact.SphereRadius(new Vector3(1f, 0.5f, 0.5f), new Vector3(0.03f, 0.17f, 0.17f), out float world);
            Assert.AreEqual(0.085f, world, Tol);
            Assert.AreEqual(0.085f, local * 0.17f, Tol);
        }

        [Test]
        public void NegativeScale_IsTreatedAsMagnitude()
        {
            WheelContact.SphereRadius(new Vector3(0.5f, 1f, 0.5f), new Vector3(-0.17f, 0.03f, 0.17f), out float world);
            Assert.AreEqual(0.085f, world, Tol);
        }

        [Test]
        public void ZeroScale_GivesZero()
        {
            Assert.AreEqual(0f, WheelContact.SphereRadius(new Vector3(0.5f, 1f, 0.5f), Vector3.zero, out float world));
            Assert.AreEqual(0f, world);
        }
    }
}
