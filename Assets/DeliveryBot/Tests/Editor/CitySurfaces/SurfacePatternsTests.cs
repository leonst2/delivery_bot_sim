using System;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CitySurfaces.Tests
{
    public class SurfacePatternsTests
    {
        private const int Size = 128;

        public delegate SurfaceTexture Generator(int size, int seed);

        public static readonly Generator[] Generators =
        {
            (s, seed) => SurfacePatterns.GeneratePavingBricks(s, seed),
            (s, seed) => SurfacePatterns.GenerateCobblestone(s, seed),
        };

        private static bool SameBytes(SurfaceTexture a, SurfaceTexture b)
        {
            for (int i = 0; i < a.Albedo.Length; i++)
            {
                if (!a.Albedo[i].Equals(b.Albedo[i]) || !a.NormalMap[i].Equals(b.NormalMap[i]) || a.Height[i] != b.Height[i])
                {
                    return false;
                }
            }
            return true;
        }

        [Test]
        public void Same_seed_is_identical([ValueSource(nameof(Generators))] Generator gen)
        {
            Assert.IsTrue(SameBytes(gen(Size, 5), gen(Size, 5)));
        }

        [Test]
        public void Different_seeds_differ([ValueSource(nameof(Generators))] Generator gen)
        {
            Assert.IsFalse(SameBytes(gen(Size, 1), gen(Size, 2)));
        }

        [Test]
        public void Arrays_have_size_squared_entries([ValueSource(nameof(Generators))] Generator gen)
        {
            var t = gen(Size, 1);
            Assert.AreEqual(Size, t.Size);
            Assert.AreEqual(Size * Size, t.Height.Length);
            Assert.AreEqual(Size * Size, t.Albedo.Length);
            Assert.AreEqual(Size * Size, t.Normals.Length);
            Assert.AreEqual(Size * Size, t.NormalMap.Length);
        }

        // Mean absolute height step across the wrap-around edge must not exceed that of ordinary interior steps
        // by a large factor. A seam would make the wrap step a full-height jump along a long stretch of the edge.
        [Test]
        public void Height_wraps_seamlessly([ValueSource(nameof(Generators))] Generator gen)
        {
            var t = gen(Size, 1);
            double interiorX = 0, wrapX = 0, interiorY = 0, wrapY = 0;
            for (int a = 0; a < Size; a++)
            {
                for (int b = 0; b < Size - 1; b++)
                {
                    interiorX += Math.Abs(t.Height[a * Size + b + 1] - t.Height[a * Size + b]);
                    interiorY += Math.Abs(t.Height[(b + 1) * Size + a] - t.Height[b * Size + a]);
                }
                wrapX += Math.Abs(t.Height[a * Size] - t.Height[a * Size + Size - 1]);
                wrapY += Math.Abs(t.Height[a] - t.Height[(Size - 1) * Size + a]);
            }
            interiorX /= Size * (Size - 1);
            interiorY /= Size * (Size - 1);
            wrapX /= Size;
            wrapY /= Size;
            Assert.LessOrEqual(wrapX, interiorX * 3.0 + 0.01, "left/right seam");
            Assert.LessOrEqual(wrapY, interiorY * 3.0 + 0.01, "top/bottom seam");
        }

        [Test]
        public void Normals_are_unit_and_point_up([ValueSource(nameof(Generators))] Generator gen)
        {
            var t = gen(Size, 1);
            double sumZ = 0;
            foreach (var n in t.Normals)
            {
                Assert.AreEqual(1f, n.magnitude, 1e-3f);
                Assert.Greater(n.z, 0f);
                sumZ += n.z;
            }
            Assert.Greater(sumZ / t.Normals.Length, 0.5);
        }

        [Test]
        public void NormalMap_encodes_normals([ValueSource(nameof(Generators))] Generator gen)
        {
            var t = gen(Size, 1);
            for (int i = 0; i < t.Normals.Length; i++)
            {
                var n = t.Normals[i];
                var c = t.NormalMap[i];
                Assert.AreEqual((n.x * 0.5f + 0.5f) * 255f, c.r, 0.51f);
                Assert.AreEqual((n.y * 0.5f + 0.5f) * 255f, c.g, 0.51f);
                Assert.AreEqual((n.z * 0.5f + 0.5f) * 255f, c.b, 0.51f);
                Assert.AreEqual(255, c.a);
            }
        }

        private static void MeanLuminance(SurfaceTexture t, out double joint, out double face)
        {
            double jointSum = 0, faceSum = 0;
            int jointN = 0, faceN = 0;
            for (int i = 0; i < t.Height.Length; i++)
            {
                var c = t.Albedo[i];
                double lum = 0.299 * c.r + 0.587 * c.g + 0.114 * c.b;
                if (t.Height[i] < 0.1f) { jointSum += lum; jointN++; }
                else if (t.Height[i] > 0.9f) { faceSum += lum; faceN++; }
            }
            Assert.Greater(jointN, 0);
            Assert.Greater(faceN, 0);
            joint = jointSum / jointN;
            face = faceSum / faceN;
        }

        [Test]
        public void Cobblestone_joints_are_darker_than_stones()
        {
            MeanLuminance(SurfacePatterns.GenerateCobblestone(Size, 1), out double joint, out double face);
            Assert.Less(joint, face);
        }

        // The mortar is light grey and the bricks are red-brown, so the joints are lighter than the faces here.
        [Test]
        public void Paving_joints_differ_from_brick_faces()
        {
            MeanLuminance(SurfacePatterns.GeneratePavingBricks(Size, 1), out double joint, out double face);
            Assert.Greater(Math.Abs(joint - face), 10.0);
        }

        [Test]
        public void Albedo_alpha_is_opaque([ValueSource(nameof(Generators))] Generator gen)
        {
            foreach (var c in gen(Size, 1).Albedo)
            {
                Assert.AreEqual(255, c.a);
            }
        }
    }
}
