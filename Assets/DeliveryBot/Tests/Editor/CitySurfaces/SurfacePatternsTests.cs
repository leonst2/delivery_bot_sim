using System;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CitySurfaces.Tests
{
    public class SurfacePatternsTests
    {
        // Small sizes keep the tests fast. The slab size must be even; asphalt has a size/4 noise period, so it needs >= 64.
        private const int Size = 128;
        // The 1 cm joint is below one pixel at 128, so the joint tests need a larger slab texture.
        private const int JointSize = 512;

        public delegate SurfaceTexture Generator(int size, int seed);

        public static readonly Generator[] Generators =
        {
            (s, seed) => SurfacePatterns.GenerateConcreteSlabs(s, seed),
            (s, seed) => SurfacePatterns.GenerateAsphalt(s, seed),
            (s, seed) => SurfacePatterns.GenerateTramBody(s, seed),
            (s, seed) => SurfacePatterns.GenerateTramRoof(s, seed),
            (s, seed) => SurfacePatterns.GenerateTramBed(s, seed),
            (s, seed) => SurfacePatterns.GenerateRail(s, seed),
        };

        // The tram body only wraps horizontally (floor and roof differ), every other generator wraps both ways.
        public static readonly Generator[] VerticalWrapGenerators =
        {
            (s, seed) => SurfacePatterns.GenerateConcreteSlabs(s, seed),
            (s, seed) => SurfacePatterns.GenerateAsphalt(s, seed),
            (s, seed) => SurfacePatterns.GenerateTramRoof(s, seed),
            (s, seed) => SurfacePatterns.GenerateTramBed(s, seed),
            (s, seed) => SurfacePatterns.GenerateRail(s, seed),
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

        private static double Luminance(Color32 c)
        {
            return 0.299 * c.r + 0.587 * c.g + 0.114 * c.b;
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

        // Mean absolute step across the wrap-around edge must not exceed that of ordinary interior steps by a large
        // factor. A seam would make the wrap step a full jump along a long stretch of the edge.
        private static void AssertWraps(Func<int, float> valueAt, string what, bool vertical = true)
        {
            double interiorX = 0, wrapX = 0, interiorY = 0, wrapY = 0;
            for (int a = 0; a < Size; a++)
            {
                for (int b = 0; b < Size - 1; b++)
                {
                    interiorX += Math.Abs(valueAt(a * Size + b + 1) - valueAt(a * Size + b));
                    interiorY += Math.Abs(valueAt((b + 1) * Size + a) - valueAt(b * Size + a));
                }
                wrapX += Math.Abs(valueAt(a * Size) - valueAt(a * Size + Size - 1));
                wrapY += Math.Abs(valueAt(a) - valueAt((Size - 1) * Size + a));
            }
            interiorX /= Size * (Size - 1);
            interiorY /= Size * (Size - 1);
            wrapX /= Size;
            wrapY /= Size;
            Assert.LessOrEqual(wrapX, interiorX * 3.0 + 0.01, what + " left/right seam");
            if (vertical) Assert.LessOrEqual(wrapY, interiorY * 3.0 + 0.01, what + " top/bottom seam");
        }

        [Test]
        public void Height_wraps_seamlessly([ValueSource(nameof(VerticalWrapGenerators))] Generator gen)
        {
            var t = gen(Size, 1);
            AssertWraps(i => t.Height[i], "height");
        }

        [Test]
        public void Albedo_wraps_seamlessly([ValueSource(nameof(VerticalWrapGenerators))] Generator gen)
        {
            var t = gen(Size, 1);
            AssertWraps(i => (float)(Luminance(t.Albedo[i]) / 255.0), "albedo");
        }

        [Test]
        public void Tram_body_wraps_horizontally()
        {
            var t = SurfacePatterns.GenerateTramBody(Size, 1);
            AssertWraps(i => t.Height[i], "body height", vertical: false);
            AssertWraps(i => (float)(Luminance(t.Albedo[i]) / 255.0), "body albedo", vertical: false);
        }

        private static Color32 MeanRow(SurfaceTexture t, float v)
        {
            int y = Mathf.Clamp((int)(v * t.Size), 0, t.Size - 1);
            double r = 0, g = 0, b = 0;
            for (int x = 0; x < t.Size; x++)
            {
                Color32 c = t.Albedo[y * t.Size + x];
                r += c.r; g += c.g; b += c.b;
            }
            return new Color32((byte)(r / t.Size), (byte)(g / t.Size), (byte)(b / t.Size), 255);
        }

        [Test]
        public void Tram_body_window_band_is_darker_than_the_body()
        {
            var t = SurfacePatterns.GenerateTramBody(Size, 1);
            Assert.Less(Luminance(MeanRow(t, 0.62f)) + 60.0, Luminance(MeanRow(t, 0.9f)));
            Assert.Less(Luminance(MeanRow(t, 0.62f)) + 60.0, Luminance(MeanRow(t, 0.28f)));
        }

        [Test]
        public void Tram_body_stripe_has_a_different_hue_than_the_body()
        {
            var t = SurfacePatterns.GenerateTramBody(Size, 1);
            Color32 stripe = MeanRow(t, 0.39f), body = MeanRow(t, 0.28f);
            Assert.Greater(stripe.b - stripe.r, 40, "stripe is clearly blue");
            Assert.Less(Math.Abs(body.b - body.r), 10, "body is neutral");
        }

        [Test]
        public void Tram_bed_is_darker_than_asphalt()
        {
            var bed = SurfacePatterns.GenerateTramBed(Size, 1);
            var asphalt = SurfacePatterns.GenerateAsphalt(Size, 1);
            double b = 0, a = 0;
            for (int i = 0; i < bed.Albedo.Length; i++)
            {
                b += Luminance(bed.Albedo[i]);
                a += Luminance(asphalt.Albedo[i]);
            }
            Assert.Less(b, a);
        }

        // Both surfaces are nearly flat (shallow joints, fine grain), so the mean normal stays close to straight up.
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
            Assert.Greater(sumZ / t.Normals.Length, 0.9);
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

        [Test]
        public void Albedo_alpha_is_opaque([ValueSource(nameof(Generators))] Generator gen)
        {
            foreach (var c in gen(Size, 1).Albedo)
            {
                Assert.AreEqual(255, c.a);
            }
        }

        [Test]
        public void Slab_joints_are_darker_than_slab_faces()
        {
            var t = SurfacePatterns.GenerateConcreteSlabs(JointSize, 1);
            double jointSum = 0, faceSum = 0;
            int jointN = 0, faceN = 0;
            for (int i = 0; i < t.Height.Length; i++)
            {
                double lum = Luminance(t.Albedo[i]);
                if (t.Height[i] < 0.4f) { jointSum += lum; jointN++; }
                else if (t.Height[i] > 0.8f) { faceSum += lum; faceN++; }
            }
            Assert.Greater(jointN, 0, "no joint pixels");
            Assert.Greater(faceN, 0, "no face pixels");
            Assert.Less(jointSum / jointN, faceSum / faceN);
        }

        // Along a row through the middle of a slab row there are two joints per tile (2 x 2 slabs), counted circularly.
        [Test]
        public void Slabs_form_a_two_by_two_pitch()
        {
            var t = SurfacePatterns.GenerateConcreteSlabs(JointSize, 1);
            int size = JointSize;
            int y = size / 4;
            int runs = 0;
            for (int x = 0; x < size; x++)
            {
                bool low = t.Height[y * size + x] < 0.4f;
                bool prevLow = t.Height[y * size + (x + size - 1) % size] < 0.4f;
                if (low && !prevLow) runs++;
            }
            Assert.AreEqual(2, runs);
        }

        [Test]
        public void Asphalt_has_no_joints()
        {
            var t = SurfacePatterns.GenerateAsphalt(Size, 1);
            float min = float.MaxValue, max = float.MinValue;
            foreach (float h in t.Height)
            {
                min = Mathf.Min(min, h);
                max = Mathf.Max(max, h);
            }
            Assert.Less(max - min, 0.4f, "height range");
            Assert.Greater(min, 0.3f, "no low-height network");
        }
    }
}
