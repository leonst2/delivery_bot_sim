using DeliveryBot.Minimap;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;

namespace DeliveryBot.Minimap.Tests
{
    public class MinimapGeometryTests
    {
        const float Cell = 0.05f; // m, resolution of the city map / global costmap

        static readonly MinimapView CityView = MinimapView.Fit(new Vector2(-50f, -50f), new Vector2(50f, 50f), 2f);

        [Test]
        public void MapAxes_FollowRosFlu()
        {
            // map x = Unity +Z (forward), map y = Unity −X (left).
            Assert.That(MinimapGeometry.UnityToMap(new Vector3(0f, 3f, 2f)), Is.EqualTo(new Vector2(2f, 0f)));
            Assert.That(MinimapGeometry.UnityToMap(new Vector3(-4f, 0f, 0f)), Is.EqualTo(new Vector2(0f, 4f)));
            Assert.That(MinimapGeometry.MapToUnity(new Vector2(2f, 4f), 1f), Is.EqualTo(new Vector3(-4f, 1f, 2f)));
            Assert.That(MinimapGeometry.UnityDirectionToYaw(Vector3.forward), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(MinimapGeometry.UnityDirectionToYaw(Vector3.left), Is.EqualTo(Mathf.PI / 2f).Within(1e-6f));
        }

        [Test]
        public void Fit_PadsAndWidensToAspect()
        {
            Assert.That(CityView.min, Is.EqualTo(new Vector2(-52f, -52f)));
            Assert.That(CityView.size, Is.EqualTo(new Vector2(104f, 104f)));

            var wide = MinimapView.Fit(new Vector2(0f, 0f), new Vector2(10f, 10f), 0f, 2f);
            Assert.That(wide.size.x, Is.EqualTo(20f).Within(1e-4f));
            Assert.That(wide.size.y, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(wide.Center, Is.EqualTo(new Vector2(5f, 5f)));
        }

        [Test]
        public void ClickRoundTrip_IsWithinOneCell()
        {
            // A click is turned into normalised view coordinates and back; the goal must land in the clicked cell.
            for (float x = -49.975f; x < 50f; x += 7.3f)
            for (float y = -49.975f; y < 50f; y += 5.9f)
            {
                var map = new Vector2(x, y);
                Vector2 back = CityView.NormalizedToMap(CityView.MapToNormalized(map));
                Assert.That((back - map).magnitude, Is.LessThan(Cell), $"at {map}");
            }
        }

        [Test]
        public void TopDownCamera_ImageMatchesView()
        {
            // The city image and the costmap overlay use the same view transform; the camera must agree with it to
            // well within one cell, otherwise the overlay is offset from the rendered city.
            var go = new GameObject("MinimapTestCamera");
            try
            {
                var cam = go.AddComponent<Camera>();
                var view = MinimapView.Fit(CityView.min, CityView.Max, 0f, 1024f / 1024f);
                MinimapGeometry.PlaceTopDownCamera(cam, view, 20f, -1f);
                foreach (var map in new[]
                         {
                             new Vector2(-50f, -50f), new Vector2(50f, 50f), new Vector2(-50f, 50f),
                             new Vector2(12.3f, -31.7f), new Vector2(0f, 0f),
                         })
                {
                    Vector3 viewport = cam.WorldToViewportPoint(MinimapGeometry.MapToUnity(map, 0.3f));
                    Vector2 expected = view.MapToNormalized(map);
                    float errorMetres = Vector2.Scale(new Vector2(viewport.x, viewport.y) - expected, view.size).magnitude;
                    Assert.That(errorMetres, Is.LessThan(0.1f * Cell), $"at {map}: viewport {viewport}, expected {expected}");
                    Assert.That(viewport.z, Is.GreaterThan(cam.nearClipPlane).And.LessThan(cam.farClipPlane));
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GoalYaw_DragThenRobotThenZero()
        {
            var goal = new Vector2(10f, 0f);
            Assert.That(MinimapGeometry.GoalYaw(goal, new Vector2(10f, 5f), new Vector2(0f, 0f), 0.5f),
                Is.EqualTo(Mathf.PI / 2f).Within(1e-5f), "drag sets the heading");
            Assert.That(MinimapGeometry.GoalYaw(goal, new Vector2(10.1f, 0f), new Vector2(10f, -4f), 0.5f),
                Is.EqualTo(Mathf.PI / 2f).Within(1e-5f), "short drag: from the robot towards the goal");
            Assert.That(MinimapGeometry.GoalYaw(goal, null, null, 0.5f), Is.EqualTo(0f));

            var q = MinimapGeometry.QuaternionFromYaw(1.2);
            Assert.That(MinimapGeometry.YawFromQuaternion(q.x, q.y, q.z, q.w), Is.EqualTo(1.2f).Within(1e-5f));
        }

        [Test]
        public void LocalToNormalized_IsTheSameOnSmallAndMaximizedMaps()
        {
            // A small panel (~400 px) and the maximised one (~970 px), both centred like a RectTransform's rect.
            foreach (var size in new[] { new Vector2(400f, 400f), new Vector2(972f, 972f) })
            {
                var rect = new Rect(-0.5f * size, size);
                Assert.That(MinimapGeometry.LocalToNormalized(rect, rect.min, out var n), Is.True);
                Assert.That(n, Is.EqualTo(Vector2.zero));
                Assert.That(MinimapGeometry.LocalToNormalized(rect, rect.max, out n), Is.True);
                Assert.That(n, Is.EqualTo(Vector2.one));
                Assert.That(MinimapGeometry.LocalToNormalized(rect, Vector2.zero, out n), Is.True);
                Assert.That(n, Is.EqualTo(new Vector2(0.5f, 0.5f)));
                Assert.That(MinimapGeometry.LocalToNormalized(rect, rect.max + Vector2.one, out _), Is.False);
                Assert.That(MinimapGeometry.LocalToNormalized(rect, rect.min - Vector2.one, out _), Is.False);
            }
            Assert.That(MinimapGeometry.LocalToNormalized(new Rect(0f, 0f, 0f, 10f), Vector2.zero, out _), Is.False,
                "an empty rect maps nothing");
        }

        [Test]
        public void ClickRoundTrip_WithinHalfAPixelAtBothSizes()
        {
            var goal = new Vector2(12.34f, -27.5f);
            foreach (var size in new[] { new Vector2(400f, 400f), new Vector2(972f, 972f) })
            {
                var rect = new Rect(-0.5f * size, size);
                // The pixel the goal is drawn at (rounded like a mouse position), and back to the map.
                Vector2 n = CityView.MapToNormalized(goal);
                Vector2 local = rect.min + Vector2.Scale(n, rect.size);
                local = new Vector2(Mathf.Round(local.x), Mathf.Round(local.y));
                Assert.That(MinimapGeometry.LocalToNormalized(rect, local, out var back), Is.True);
                float error = (CityView.NormalizedToMap(back) - goal).magnitude;
                float metresPerPixel = CityView.size.x / size.x;
                // A click is exact to half a pixel per axis: ~0.19 m on the small map, ~0.08 m maximised (1080p).
                Assert.That(error, Is.LessThanOrEqualTo(0.71f * metresPerPixel + 1e-4f), $"{size.x} px");
            }
        }

        [Test]
        public void MaximizedSize_IsASquareOfTheShorterSide()
        {
            Assert.That(MinimapGeometry.MaximizedSize(new Vector2(1920f, 1080f), 0.9f), Is.EqualTo(new Vector2(972f, 972f)));
            Assert.That(MinimapGeometry.MaximizedSize(new Vector2(1440f, 1080f), 0.9f), Is.EqualTo(new Vector2(972f, 972f)));
            Assert.That(MinimapGeometry.MaximizedSize(new Vector2(1080f, 1920f), 0.9f), Is.EqualTo(new Vector2(972f, 972f)));
            Assert.That(MinimapGeometry.MaximizedSize(new Vector2(1920f, 1080f), 2f), Is.EqualTo(new Vector2(1080f, 1080f)),
                "the fraction is clamped to 1");
        }

        [Test]
        public void PositionSigma_UsesLargerAxis()
        {
            var cov = new double[36];
            cov[0] = 0.04;
            cov[7] = 0.25;
            Assert.That(MinimapGeometry.PositionSigma(cov), Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(MinimapGeometry.PositionSigma(null), Is.EqualTo(0f));
        }

        [Test]
        public void Palette_MapsCostValues()
        {
            var lut = CostmapPalette.BuildLut();
            Assert.That(lut[0].a, Is.EqualTo(0), "free is transparent");
            Assert.That(lut[255], Is.EqualTo(CostmapPalette.Unknown));
            Assert.That(lut[100], Is.EqualTo(CostmapPalette.Lethal));
            Assert.That(lut[99].a, Is.GreaterThan(lut[1].a), "higher cost is more opaque");

            var cells = new sbyte[] { 0, 50, 100, -1 };
            using var pixels = new NativeArray<Color32>(6, Allocator.Temp);
            CostmapPalette.Fill(cells, lut, pixels);
            Assert.That(pixels[2], Is.EqualTo(CostmapPalette.Lethal));
            Assert.That(pixels[3], Is.EqualTo(CostmapPalette.Unknown));
            Assert.That(pixels[5], Is.EqualTo(CostmapPalette.Invalid), "missing cells are flagged");
        }

        static readonly MinimapView Bounds = new MinimapView(new Vector2(-100f, -50f), new Vector2(200f, 100f));

        [Test]
        public void ZoomAbout_KeepsAnchorPointFixedAndAspect()
        {
            var view = new MinimapView(new Vector2(-40f, -20f), new Vector2(80f, 40f));
            foreach (var anchor in new[] { new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.25f, 0.75f) })
            {
                Vector2 before = view.NormalizedToMap(anchor);
                foreach (float factor in new[] { 0.5f, 0.8f })
                {
                    var z = view.ZoomAbout(anchor, factor, 5f, Bounds);
                    Assert.That(z.size.x, Is.EqualTo(view.size.x * factor).Within(1e-3f));
                    Assert.That(z.Aspect, Is.EqualTo(view.Aspect).Within(1e-4f));
                    Assert.That((z.NormalizedToMap(anchor) - before).magnitude, Is.LessThan(1e-3f), $"{anchor} x{factor}");
                }
            }
        }

        [Test]
        public void ZoomAbout_StopsAtMinSpanAndBounds()
        {
            var view = new MinimapView(new Vector2(-40f, -20f), new Vector2(80f, 40f));
            var tiny = view.ZoomAbout(new Vector2(0.5f, 0.5f), 0.001f, 10f, Bounds);
            Assert.That(Mathf.Min(tiny.size.x, tiny.size.y), Is.EqualTo(10f).Within(1e-3f));
            Assert.That(tiny.Aspect, Is.EqualTo(2f).Within(1e-4f));
            var big = view.ZoomAbout(new Vector2(0.5f, 0.5f), 100f, 10f, Bounds);
            Assert.That(big.size.y, Is.LessThanOrEqualTo(Bounds.size.y + 1e-3f));
            Assert.That(big.size.x, Is.LessThanOrEqualTo(Bounds.size.x + 1e-3f));
            Assert.That(big.size, Is.EqualTo(Bounds.size), "the bounds have the same aspect, so zooming out ends at the whole map");
        }

        [Test]
        public void ZoomAbout_ClampsInsideBounds()
        {
            var view = new MinimapView(new Vector2(-100f, -50f), new Vector2(100f, 50f)); // bottom-left quarter
            var z = view.ZoomAbout(new Vector2(0f, 0f), 1.5f, 10f, Bounds);
            Assert.That(z.min.x, Is.GreaterThanOrEqualTo(Bounds.min.x - 1e-3f));
            Assert.That(z.min.y, Is.GreaterThanOrEqualTo(Bounds.min.y - 1e-3f));
            Assert.That(z.Max.x, Is.LessThanOrEqualTo(Bounds.Max.x + 1e-3f));
            Assert.That(z.Max.y, Is.LessThanOrEqualTo(Bounds.Max.y + 1e-3f));
            // Zooming out about the right edge must not push the window past the right border.
            var right = new MinimapView(new Vector2(60f, -10f), new Vector2(40f, 20f));
            var out2 = right.ZoomAbout(new Vector2(0.5f, 0.5f), 2f, 10f, Bounds);
            Assert.That(out2.Max.x, Is.LessThanOrEqualTo(Bounds.Max.x + 1e-3f));
        }

        [Test]
        public void Pan_MovesAndClampsToBounds()
        {
            var view = new MinimapView(new Vector2(-10f, -10f), new Vector2(20f, 20f));
            var moved = view.Pan(new Vector2(5f, -3f), Bounds);
            Assert.That(moved.min, Is.EqualTo(new Vector2(-5f, -13f)));
            Assert.That(moved.size, Is.EqualTo(view.size));
            Assert.That(view.Pan(new Vector2(-1000f, -1000f), Bounds).min, Is.EqualTo(Bounds.min));
            Assert.That(view.Pan(new Vector2(1000f, 1000f), Bounds).Max, Is.EqualTo(Bounds.Max));
            var whole = Bounds.Pan(new Vector2(30f, 30f), Bounds);
            Assert.That(whole.min, Is.EqualTo(Bounds.min), "a window as large as the bounds stays centred on them");
        }

        [Test]
        public void MaximizedSize_FollowsContentAspectAndChrome()
        {
            var canvas = new Vector2(1920f, 1080f);
            var chrome = new Vector2(20f, 60f);
            var wide = MinimapGeometry.MaximizedSize(canvas, 0.9f, chrome, 1.5f); // height limited: inner h = 972 - 60
            Assert.That(wide.y, Is.EqualTo(972f).Within(1e-2f));
            Assert.That((wide.x - chrome.x) / (wide.y - chrome.y), Is.EqualTo(1.5f).Within(1e-4f));
            var tall = MinimapGeometry.MaximizedSize(canvas, 0.9f, chrome, 0.5f);
            Assert.That(tall.y, Is.EqualTo(972f).Within(1e-2f));
            Assert.That((tall.x - chrome.x) / (tall.y - chrome.y), Is.EqualTo(0.5f).Within(1e-4f));
            var veryWide = MinimapGeometry.MaximizedSize(canvas, 0.9f, chrome, 4f); // width limited
            Assert.That(veryWide.x, Is.EqualTo(0.9f * 1920f).Within(1e-2f));
            Assert.That((veryWide.x - chrome.x) / (veryWide.y - chrome.y), Is.EqualTo(4f).Within(1e-4f));
            Assert.That(MinimapGeometry.MaximizedSize(canvas, 0.9f, chrome, 0f), Is.EqualTo(new Vector2(972f, 972f)), "no aspect falls back to the square");
            var degenerate = MinimapGeometry.MaximizedSize(new Vector2(10f, 10f), 0.9f, chrome, 1f);
            Assert.That(degenerate.x, Is.GreaterThanOrEqualTo(0f));
            Assert.That(degenerate.y, Is.GreaterThanOrEqualTo(0f));
        }

        [Test]
        public void Follow_CentresAndKeepsAspect()
        {
            var v = MinimapView.Follow(new Vector2(10f, 5f), 40f, 2f, Bounds);
            Assert.That(v.size, Is.EqualTo(new Vector2(80f, 40f)));
            Assert.That(v.Center, Is.EqualTo(new Vector2(10f, 5f)));
            Assert.That(v.Aspect, Is.EqualTo(2f).Within(1e-5f));
            var tall = MinimapView.Follow(Vector2.zero, 40f, 0.5f, Bounds);
            Assert.That(tall.size, Is.EqualTo(new Vector2(40f, 80f)));
        }

        [Test]
        public void Follow_ClampsAtEachEdge()
        {
            var left = MinimapView.Follow(new Vector2(-500f, 0f), 20f, 1f, Bounds);
            Assert.That(left.min.x, Is.EqualTo(-100f));
            var right = MinimapView.Follow(new Vector2(500f, 0f), 20f, 1f, Bounds);
            Assert.That(right.Max.x, Is.EqualTo(100f));
            var bottom = MinimapView.Follow(new Vector2(0f, -500f), 20f, 1f, Bounds);
            Assert.That(bottom.min.y, Is.EqualTo(-50f));
            var top = MinimapView.Follow(new Vector2(0f, 500f), 20f, 1f, Bounds);
            Assert.That(top.Max.y, Is.EqualTo(50f));
            Assert.That(top.size, Is.EqualTo(new Vector2(20f, 20f)));
        }

        [Test]
        public void Follow_BoundsSmallerThanWindow_KeepsSizeAndCentresOnBounds()
        {
            // One dimension: the bounds are 100 m tall, the window 150 m tall; x still follows.
            var oneDim = MinimapView.Follow(new Vector2(0f, 0f), 150f, 1f, Bounds);
            Assert.That(oneDim.size, Is.EqualTo(new Vector2(150f, 150f)));
            Assert.That(oneDim.Center.y, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(oneDim.Center.x, Is.EqualTo(0f).Within(1e-4f));

            // Both dimensions: the window stays 500 m and sits on the bounds' centre.
            var both = MinimapView.Follow(new Vector2(30f, 30f), 500f, 1f, Bounds);
            Assert.That(both.size, Is.EqualTo(new Vector2(500f, 500f)));
            Assert.That(both.Center, Is.EqualTo(Bounds.Center));
        }

        [Test]
        public void Follow_Square_StaysSquareInWideBounds()
        {
            var v = MinimapView.Follow(new Vector2(90f, 40f), 150f, 1f, Bounds);
            Assert.That(v.Aspect, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(v.size, Is.EqualTo(new Vector2(150f, 150f)));
            Assert.That(v.Center.y, Is.EqualTo(Bounds.Center.y).Within(1e-4f));
            Assert.That(v.Max.x, Is.EqualTo(100f).Within(1e-4f));
        }

        [Test]
        public void UvRectIn_GivesInnerViewInOuterCoordinates()
        {
            var inner = new MinimapView(new Vector2(-50f, -25f), new Vector2(100f, 50f));
            var uv = MinimapView.UvRectIn(inner, Bounds);
            Assert.That(uv.x, Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(uv.y, Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(uv.width, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(uv.height, Is.EqualTo(0.5f).Within(1e-6f));
            var full = MinimapView.UvRectIn(Bounds, Bounds);
            Assert.That(full, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
        }
    }
}
