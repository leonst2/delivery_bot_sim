using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Drive.Tests
{
    public class PayloadMassTests
    {
        private const float Tol = 1e-4f;

        private static readonly Vector3 BoxSize = new Vector3(0.6f, 0.4f, 0.2f);

        private static void AssertVector(Vector3 expected, Vector3 actual)
        {
            Assert.AreEqual(expected.x, actual.x, Tol, "x");
            Assert.AreEqual(expected.y, actual.y, Tol, "y");
            Assert.AreEqual(expected.z, actual.z, Tol, "z");
        }

        [Test]
        public void ZeroPayload_ReturnsTheBaseUnchanged()
        {
            var r = PayloadMass.Combine(10f, new Vector3(0.1f, 0.2f, 0.3f), new Vector3(1f, 2f, 3f),
                0f, PayloadMass.CargoCenter, PayloadMass.CargoSize);
            Assert.AreEqual(10f, r.Mass);
            Assert.AreEqual(new Vector3(0.1f, 0.2f, 0.3f), r.CenterOfMass);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), r.Diagonal);
            Assert.AreEqual(Vector3.zero, r.Products);
        }

        [Test]
        public void NegativePayload_IsTreatedAsZero()
        {
            var r = PayloadMass.Combine(10f, new Vector3(0.1f, 0.2f, 0.3f), new Vector3(1f, 2f, 3f),
                -5f, PayloadMass.CargoCenter, PayloadMass.CargoSize);
            Assert.AreEqual(10f, r.Mass);
            Assert.AreEqual(new Vector3(0.1f, 0.2f, 0.3f), r.CenterOfMass);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), r.Diagonal);
            Assert.AreEqual(Vector3.zero, r.Products);
        }

        [Test]
        public void Mass_AddsUp()
        {
            var r = PayloadMass.Combine(10f, Vector3.zero, new Vector3(1f, 2f, 3f),
                4f, PayloadMass.CargoCenter, PayloadMass.CargoSize);
            Assert.AreEqual(14f, r.Mass, Tol);
        }

        [Test]
        public void CenterOfMass_IsTheMassWeightedMean()
        {
            // (10 * (0, 0, 0.2) + 30 * (1, 0.4, 0)) / 40 = (0.75, 0.3, 0.05)
            var r = PayloadMass.Combine(10f, new Vector3(0f, 0f, 0.2f), new Vector3(1f, 1f, 1f),
                30f, new Vector3(1f, 0.4f, 0f), BoxSize);
            AssertVector(new Vector3(0.75f, 0.3f, 0.05f), r.CenterOfMass);
        }

        [Test]
        public void Inertia_IsBasePlusBoxPlusParallelAxis()
        {
            // 10 kg at the origin, 10 kg box at (1, 0, 0): combined COM (0.5, 0, 0), both offsets 0.5 m along x.
            // Box own inertia (k = 10/12): Ixx = k(0.4^2 + 0.2^2), Iyy = k(0.6^2 + 0.2^2), Izz = k(0.6^2 + 0.4^2).
            // Parallel axis: 10 * 0.25 per body about y and z, nothing about x.
            var r = PayloadMass.Combine(10f, Vector3.zero, new Vector3(1f, 2f, 3f),
                10f, new Vector3(1f, 0f, 0f), BoxSize);
            AssertVector(new Vector3(0.5f, 0f, 0f), r.CenterOfMass);
            AssertVector(new Vector3(1f + 0.166667f, 2f + 0.333333f + 5f, 3f + 0.433333f + 5f), r.Diagonal);
            AssertVector(Vector3.zero, r.Products);
        }

        [Test]
        public void PayloadAtTheBaseCenterOfMass_LeavesTheCenterOfMassUnchanged()
        {
            var com = new Vector3(0.05f, -0.02f, 0.3f);
            var r = PayloadMass.Combine(8f, com, new Vector3(1f, 2f, 3f), 5f, com, BoxSize);
            AssertVector(com, r.CenterOfMass);
            // No parallel-axis terms: base inertia plus the box's own.
            AssertVector(new Vector3(1f + 5f / 12f * 0.2f, 2f + 5f / 12f * 0.4f, 3f + 5f / 12f * 0.52f), r.Diagonal);
            AssertVector(Vector3.zero, r.Products);
        }

        [Test]
        public void Products_FollowTheUrdfSign_ForOffsetsInXAndY()
        {
            // 10 kg at (1, 2, 0), 10 kg box at (3, 0, 0): COM (2, 1, 0). Offsets (-1, 1, 0) and (1, -1, 0).
            // Ixy = -sum(m * dx * dy) = -(10 * -1 + 10 * -1) = +20; the other products stay zero.
            var r = PayloadMass.Combine(10f, new Vector3(1f, 2f, 0f), new Vector3(1f, 2f, 3f),
                10f, new Vector3(3f, 0f, 0f), BoxSize);
            AssertVector(new Vector3(2f, 1f, 0f), r.CenterOfMass);
            AssertVector(new Vector3(20f, 0f, 0f), r.Products);
            AssertVector(new Vector3(1f + 0.166667f + 20f, 2f + 0.333333f + 20f, 3f + 0.433333f + 40f), r.Diagonal);
        }

        [Test]
        public void CalledTwiceFromTheSameBase_GivesIdenticalResults()
        {
            var a = PayloadMass.Combine(10f, new Vector3(0.1f, 0.2f, 0.3f), new Vector3(1f, 2f, 3f),
                6f, PayloadMass.CargoCenter, PayloadMass.CargoSize);
            var b = PayloadMass.Combine(10f, new Vector3(0.1f, 0.2f, 0.3f), new Vector3(1f, 2f, 3f),
                6f, PayloadMass.CargoCenter, PayloadMass.CargoSize);
            Assert.AreEqual(a.Mass, b.Mass);
            Assert.AreEqual(a.CenterOfMass, b.CenterOfMass);
            Assert.AreEqual(a.Diagonal, b.Diagonal);
            Assert.AreEqual(a.Products, b.Products);
        }
    }
}
