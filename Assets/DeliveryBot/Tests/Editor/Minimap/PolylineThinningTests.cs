using DeliveryBot.Minimap;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Minimap.Tests
{
    public class PolylineThinningTests
    {
        static Vector2[] Line(int count, float step)
        {
            var p = new Vector2[count];
            for (int i = 0; i < count; i++) p[i] = new Vector2(i * step, 0f);
            return p;
        }

        [Test]
        public void DenseStraightLine_IsThinnedToTheSpacing()
        {
            Vector2[] pts = Line(1001, 0.125f); // 125 units long, exact in binary
            Vector2[] output = null;
            int n = PolylineThinning.Thin(pts, pts.Length, 1f, 100000, ref output);

            Assert.That(n, Is.EqualTo(126));
            for (int i = 1; i < n - 1; i++)
                Assert.That((output[i] - output[i - 1]).magnitude, Is.GreaterThanOrEqualTo(1f - 1e-4f));
        }

        [Test]
        public void FirstAndLast_AreAlwaysKept_AlsoWhenLastIsCloserThanTheSpacing()
        {
            var pts = new[] { new Vector2(0f, 0f), new Vector2(5f, 0f), new Vector2(5.1f, 0f) };
            Vector2[] output = null;
            int n = PolylineThinning.Thin(pts, pts.Length, 1f, 100, ref output);

            Assert.That(n, Is.EqualTo(3));
            Assert.That(output[0], Is.EqualTo(pts[0]));
            Assert.That(output[n - 1], Is.EqualTo(pts[2]));
        }

        [Test]
        public void Output_NeverExceedsTheCap()
        {
            Vector2[] pts = Line(100000, 0.01f);
            Vector2[] output = null;
            foreach (int cap in new[] { 2, 3, 7, 100, 3000 })
            {
                int n = PolylineThinning.Thin(pts, pts.Length, 0f, cap, ref output);
                Assert.That(n, Is.LessThanOrEqualTo(cap), "cap " + cap);
                Assert.That(n, Is.GreaterThanOrEqualTo(2));
                Assert.That(output[0], Is.EqualTo(pts[0]));
                Assert.That(output[n - 1], Is.EqualTo(pts[pts.Length - 1]));
            }
        }

        [Test]
        public void Corner_FartherThanTheSpacing_Survives()
        {
            var pts = new[]
            {
                new Vector2(0f, 0f), new Vector2(0.2f, 0f), new Vector2(3f, 0f), // corner
                new Vector2(3f, 0.2f), new Vector2(3f, 3f),
            };
            Vector2[] output = null;
            int n = PolylineThinning.Thin(pts, pts.Length, 1f, 100, ref output);

            Assert.That(n, Is.EqualTo(3));
            Assert.That(output[1], Is.EqualTo(new Vector2(3f, 0f)));
        }

        [Test]
        public void DegenerateInputs_AreDefined()
        {
            Vector2[] output = null;
            Assert.That(PolylineThinning.Thin(null, 5, 1f, 10, ref output), Is.EqualTo(0));
            Assert.That(PolylineThinning.Thin(new Vector2[3], 0, 1f, 10, ref output), Is.EqualTo(0));

            var one = new[] { new Vector2(4f, 2f) };
            Assert.That(PolylineThinning.Thin(one, 1, 1f, 10, ref output), Is.EqualTo(1));
            Assert.That(output[0], Is.EqualTo(one[0]));

            // Non-positive spacing keeps every point.
            Vector2[] pts = Line(10, 0.01f);
            Assert.That(PolylineThinning.Thin(pts, pts.Length, 0f, 100, ref output), Is.EqualTo(10));
            Assert.That(PolylineThinning.Thin(pts, pts.Length, -1f, 100, ref output), Is.EqualTo(10));

            // A cap below 2 is treated as 2: first and last.
            Assert.That(PolylineThinning.Thin(pts, pts.Length, 0f, 0, ref output), Is.EqualTo(2));
            Assert.That(output[0], Is.EqualTo(pts[0]));
            Assert.That(output[1], Is.EqualTo(pts[9]));

            // A count above the array length is clamped to it.
            Assert.That(PolylineThinning.Thin(pts, 50, 0f, 100, ref output), Is.EqualTo(10));
        }

        [Test]
        public void SameInput_GivesTheSameOutput()
        {
            Vector2[] pts = Line(5000, 0.07f);
            Vector2[] a = null, b = null;
            int na = PolylineThinning.Thin(pts, pts.Length, 0.5f, 100, ref a);
            int nb = PolylineThinning.Thin(pts, pts.Length, 0.5f, 100, ref b);

            Assert.That(nb, Is.EqualTo(na));
            for (int i = 0; i < na; i++) Assert.That(b[i], Is.EqualTo(a[i]));
        }

        [Test]
        public void OutputBuffer_IsReused_WhenLargeEnough()
        {
            Vector2[] pts = Line(1000, 0.1f);
            var output = new Vector2[2000];
            Vector2[] before = output;
            PolylineThinning.Thin(pts, pts.Length, 1f, 50, ref output);
            Assert.That(output, Is.SameAs(before));

            Vector2[] small = new Vector2[3];
            PolylineThinning.Thin(pts, pts.Length, 1f, 50, ref small);
            Assert.That(small.Length, Is.GreaterThanOrEqualTo(50));
        }
    }
}
