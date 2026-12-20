using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MissionTraceGeometryTests
    {
        const float Eps = 1e-5f;

        static List<TrajectoryPoint> Traj(params float[] xy)
        {
            List<TrajectoryPoint> list = new List<TrajectoryPoint>();
            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                list.Add(new TrajectoryPoint(xy[i], xy[i + 1]));
            }
            return list;
        }

        static void AssertVec(float x, float y, Vector2 actual)
        {
            Assert.AreEqual(x, actual.x, Eps);
            Assert.AreEqual(y, actual.y, Eps);
        }

        static void AssertFinite(TraceLayout l)
        {
            foreach (Vector2 p in l.points)
            {
                AssertFinite(p);
            }
            AssertFinite(l.start);
            AssertFinite(l.goal);
        }

        static void AssertFinite(Vector2 v)
        {
            Assert.IsFalse(float.IsNaN(v.x) || float.IsInfinity(v.x));
            Assert.IsFalse(float.IsNaN(v.y) || float.IsInfinity(v.y));
        }

        // ---- MapToWindow ----

        [Test]
        public void MapToWindow_CornersAndCentre()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(Traj(0, 0, 10, 20, 5, 10), new Vector2(10, 20),
                0f, 0f, 10f, 20f);
            Assert.AreEqual(3, l.points.Count);
            AssertVec(0f, 0f, l.points[0]);
            AssertVec(1f, 1f, l.points[1]);
            AssertVec(0.5f, 0.5f, l.points[2]);
            AssertVec(1f, 1f, l.goal);
        }

        [Test]
        public void MapToWindow_OffsetWindow()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(Traj(-5, -5), new Vector2(5, 5), -5f, -5f, 20f, 10f);
            AssertVec(0f, 0f, l.points[0]);
            AssertVec(0.5f, 1f, l.goal);
        }

        [Test]
        public void MapToWindow_PointsOutsideAreNotClamped()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(Traj(-10, 40), new Vector2(0, 0), 0f, 0f, 10f, 20f);
            AssertVec(-1f, 2f, l.points[0]);
        }

        [Test]
        public void MapToWindow_InvalidSizeFallsBackToOne()
        {
            float[] bad = { 0f, -3f, float.NaN, float.PositiveInfinity };
            foreach (float s in bad)
            {
                TraceLayout l = MissionTraceGeometry.MapToWindow(Traj(2, 3), new Vector2(2, 3), 0f, 0f, s, s);
                AssertVec(2f, 3f, l.points[0]);
                AssertFinite(l);
            }
        }

        [Test]
        public void MapToWindow_NonFiniteInputsStayFinite()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(
                Traj(float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1f),
                new Vector2(float.NaN, float.PositiveInfinity), float.NaN, float.NegativeInfinity, 2f, 2f);
            Assert.AreEqual(2, l.points.Count);
            AssertFinite(l);
            // Non-finite coordinates count as 0, window min as 0.
            AssertVec(0f, 0f, l.points[0]);
            AssertVec(0f, 0.5f, l.points[1]);
            AssertVec(0f, 0f, l.goal);
        }

        [Test]
        public void MapToWindow_EmptyTrajectory_StartIsGoal()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(new List<TrajectoryPoint>(), new Vector2(5, 5),
                0f, 0f, 10f, 10f);
            Assert.AreEqual(0, l.points.Count);
            AssertVec(0.5f, 0.5f, l.goal);
            AssertVec(0.5f, 0.5f, l.start);
        }

        [Test]
        public void MapToWindow_NullTrajectory()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(null, new Vector2(5, 5), 0f, 0f, 10f, 10f);
            Assert.IsNotNull(l.points);
            Assert.AreEqual(0, l.points.Count);
            AssertVec(0.5f, 0.5f, l.start);
            AssertVec(0.5f, 0.5f, l.goal);
        }

        [Test]
        public void MapToWindow_StartIsFirstTrajectoryPoint()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(Traj(1, 2, 5, 5), new Vector2(8, 9), 0f, 0f, 10f, 10f);
            AssertVec(0.1f, 0.2f, l.start);
            AssertVec(l.points[0].x, l.points[0].y, l.start);
        }

        [Test]
        public void MapToWindow_StraightLineEndpoints()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(Traj(1, 2, 5, 5), new Vector2(8, 9), 0f, 0f, 10f, 10f);
            AssertVec(0.1f, 0.2f, l.LineStart);
            AssertVec(0.8f, 0.9f, l.LineEnd);
        }

        [Test]
        public void MapToWindow_StartEqualsGoal()
        {
            TraceLayout l = MissionTraceGeometry.MapToWindow(Traj(1, 1, 2, 2), new Vector2(1, 1), 0f, 0f, 10f, 10f);
            AssertVec(l.goal.x, l.goal.y, l.start);
            AssertVec(l.LineStart.x, l.LineStart.y, l.LineEnd);
        }

        // ---- FitToContent ----

        [Test]
        public void FitToContent_AspectOne_ContentCentredAndSquare()
        {
            // Content is 10 x 1 (extent y floored to MinContentSize); window becomes 10 x 10 centred on (5, 0).
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 0), new Vector2(10, 0), 0f, 1f);
            AssertVec(0f, 0.5f, l.points[0]);
            AssertVec(1f, 0.5f, l.points[1]);
            AssertVec(1f, 0.5f, l.goal);
        }

        [Test]
        public void FitToContent_WideAspect()
        {
            // Window 10 x 5 centred on (5, 0).
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 0), new Vector2(10, 0), 0f, 2f);
            AssertVec(0f, 0.5f, l.points[0]);
            AssertVec(1f, 0.5f, l.points[1]);
        }

        [Test]
        public void FitToContent_NarrowAspect()
        {
            // Window 10 x 20 centred on (5, 0).
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 0), new Vector2(10, 0), 0f, 0.5f);
            AssertVec(0f, 0.5f, l.points[0]);
            AssertVec(1f, 0.5f, l.points[1]);
        }

        [Test]
        public void FitToContent_TallContentGrowsWidth()
        {
            // Content 1 x 10 centred on (0, 5); window becomes 10 x 10.
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 0, 10), new Vector2(0, 10), 0f, 1f);
            AssertVec(0.5f, 0f, l.points[0]);
            AssertVec(0.5f, 1f, l.points[1]);
        }

        [Test]
        public void FitToContent_MarginPadsBothSides()
        {
            // pad = 0.1 * 10 = 1; window 12 x 12 with min (-1, -6).
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 0), new Vector2(10, 0), 0.1f, 1f);
            AssertVec(1f / 12f, 0.5f, l.points[0]);
            AssertVec(11f / 12f, 0.5f, l.points[1]);
        }

        [Test]
        public void FitToContent_ContentStaysInsideUnitSquare()
        {
            float[] aspects = { 0.25f, 0.5f, 1f, 2f, 4f };
            foreach (float a in aspects)
            {
                TraceLayout l = MissionTraceGeometry.FitToContent(Traj(-3, 2, 4, 7, 9, -1), new Vector2(9, -1),
                    0.05f, a);
                foreach (Vector2 p in l.points)
                {
                    Assert.GreaterOrEqual(p.x, -Eps);
                    Assert.LessOrEqual(p.x, 1f + Eps);
                    Assert.GreaterOrEqual(p.y, -Eps);
                    Assert.LessOrEqual(p.y, 1f + Eps);
                }
            }
        }

        [Test]
        public void FitToContent_InvalidAspectCountsAsOne()
        {
            TraceLayout expected = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 3), new Vector2(10, 3), 0.1f, 1f);
            float[] bad = { 0f, -2f, float.NaN, float.PositiveInfinity };
            foreach (float a in bad)
            {
                TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 3), new Vector2(10, 3), 0.1f, a);
                AssertFinite(l);
                AssertVec(expected.points[0].x, expected.points[0].y, l.points[0]);
                AssertVec(expected.points[1].x, expected.points[1].y, l.points[1]);
            }
        }

        [Test]
        public void FitToContent_InvalidMarginCountsAsZero()
        {
            TraceLayout expected = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 3), new Vector2(10, 3), 0f, 1f);
            float[] bad = { -0.5f, float.NaN, float.PositiveInfinity };
            foreach (float m in bad)
            {
                TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 3), new Vector2(10, 3), m, 1f);
                AssertFinite(l);
                AssertVec(expected.points[0].x, expected.points[0].y, l.points[0]);
                AssertVec(expected.points[1].x, expected.points[1].y, l.points[1]);
            }
        }

        [Test]
        public void FitToContent_EmptyAndNullTrajectory_CentreOnGoal()
        {
            TraceLayout empty = MissionTraceGeometry.FitToContent(new List<TrajectoryPoint>(), new Vector2(7, -3),
                0.1f, 1.5f);
            TraceLayout none = MissionTraceGeometry.FitToContent(null, new Vector2(7, -3), 0.1f, 1.5f);
            foreach (TraceLayout l in new[] { empty, none })
            {
                Assert.AreEqual(0, l.points.Count);
                AssertVec(0.5f, 0.5f, l.goal);
                AssertVec(0.5f, 0.5f, l.start);
            }
        }

        [Test]
        public void FitToContent_SinglePoint()
        {
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(3, 4), new Vector2(3, 4), 0f, 1f);
            Assert.AreEqual(1, l.points.Count);
            AssertVec(0.5f, 0.5f, l.points[0]);
            AssertVec(0.5f, 0.5f, l.start);
            AssertVec(0.5f, 0.5f, l.goal);
        }

        [Test]
        public void FitToContent_StartEqualsGoal_LineDegenerate()
        {
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(2, 2, 4, 3), new Vector2(2, 2), 0.1f, 1f);
            AssertVec(l.goal.x, l.goal.y, l.start);
            AssertVec(l.LineStart.x, l.LineStart.y, l.LineEnd);
        }

        [Test]
        public void FitToContent_LineEndpointsAreStartAndGoal()
        {
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(1, 2, 5, 5), new Vector2(8, 9), 0.1f, 1f);
            AssertVec(l.points[0].x, l.points[0].y, l.LineStart);
            AssertVec(l.goal.x, l.goal.y, l.LineEnd);
        }

        [Test]
        public void FitToContent_NonFinitePointsStayFinite()
        {
            TraceLayout l = MissionTraceGeometry.FitToContent(
                Traj(float.NaN, float.NaN, float.PositiveInfinity, float.NegativeInfinity, 2f, 2f),
                new Vector2(float.NaN, 1f), float.NaN, float.NaN);
            Assert.AreEqual(3, l.points.Count);
            AssertFinite(l);
        }

        // ---- ToNormalized ----

        [Test]
        public void ToNormalized_InvalidSizeAndNonFinitePoint()
        {
            Vector2 v = MissionTraceGeometry.ToNormalized(new Vector2(float.NaN, 4f), Vector2.zero,
                new Vector2(0f, float.NaN));
            AssertFinite(v);
            AssertVec(0f, 4f, v);
        }

        // ---- SquareWindow ----

        [Test]
        public void SquareWindow_LongRoute_SquareCenteredWithMargin()
        {
            MissionTraceGeometry.SquareWindow(Traj(0, 0, 200, 20), new Vector2(200, 20), 0.15f, 50f,
                out Vector2 min, out float side);
            Assert.AreEqual(200f * 1.3f, side, 1e-3f);
            AssertVec(100f - side / 2f, 10f - side / 2f, min);
        }

        [Test]
        public void SquareWindow_ShortRoute_UsesMinSide()
        {
            MissionTraceGeometry.SquareWindow(Traj(0, 0, 10, 5), new Vector2(10, 5), 0.15f, 50f,
                out Vector2 min, out float side);
            Assert.AreEqual(50f, side, Eps);
            AssertVec(5f - 25f, 2.5f - 25f, min);
        }

        [Test]
        public void SquareWindow_SinglePoint()
        {
            MissionTraceGeometry.SquareWindow(null, new Vector2(3, 4), 0.15f, 50f, out Vector2 min, out float side);
            Assert.AreEqual(50f, side, Eps);
            AssertVec(-22f, -21f, min);
        }

        [Test]
        public void SquareWindow_NonFiniteInput_StaysFinite()
        {
            MissionTraceGeometry.SquareWindow(Traj(float.NaN, 0, float.PositiveInfinity, 5), new Vector2(float.NaN, 1),
                float.NaN, float.NegativeInfinity, out Vector2 min, out float side);
            AssertFinite(min);
            Assert.IsTrue(side > 0f && !float.IsInfinity(side) && !float.IsNaN(side));
        }

        // ---- SquareWindow with several targets ----

        static void AssertInside(Vector2 p, Vector2 min, float side)
        {
            Assert.GreaterOrEqual(p.x, min.x - Eps);
            Assert.GreaterOrEqual(p.y, min.y - Eps);
            Assert.LessOrEqual(p.x, min.x + side + Eps);
            Assert.LessOrEqual(p.y, min.y + side + Eps);
        }

        [Test]
        public void SquareWindow_OneTargetList_MatchesSingleGoal()
        {
            List<TrajectoryPoint> t = Traj(0, 0, 200, 20);
            MissionTraceGeometry.SquareWindow(t, new Vector2(200, 20), 0.15f, 50f, out Vector2 min1, out float side1);
            MissionTraceGeometry.SquareWindow(t, new List<Vector2> { new Vector2(200, 20) }, 0.15f, 50f,
                out Vector2 min2, out float side2);
            Assert.AreEqual(side1, side2, Eps);
            AssertVec(min1.x, min1.y, min2);
        }

        [Test]
        public void SquareWindow_SeveralTargets_AllInside()
        {
            List<Vector2> targets = new List<Vector2> { new Vector2(10, 5), new Vector2(120, -40), new Vector2(60, 90) };
            MissionTraceGeometry.SquareWindow(Traj(0, 0, 10, 5), targets, 0.15f, 50f, out Vector2 min, out float side);
            foreach (Vector2 p in targets)
            {
                AssertInside(p, min, side);
            }
            AssertInside(new Vector2(0, 0), min, side);
        }

        [Test]
        public void SquareWindow_FarTargets_EnlargeWindow()
        {
            List<TrajectoryPoint> t = Traj(0, 0, 10, 5);
            MissionTraceGeometry.SquareWindow(t, new Vector2(10, 5), 0.15f, 50f, out _, out float near);
            MissionTraceGeometry.SquareWindow(t, new List<Vector2> { new Vector2(10, 5), new Vector2(300, 5) },
                0.15f, 50f, out Vector2 min, out float far);
            Assert.Greater(far, near);
            Assert.AreEqual(300f * 1.3f, far, 1e-3f);
            AssertInside(new Vector2(300, 5), min, far);
        }

        [Test]
        public void SquareWindow_Targets_KeepMinimumSide()
        {
            MissionTraceGeometry.SquareWindow(null, new List<Vector2> { new Vector2(1, 1), new Vector2(3, 2) }, 0.15f,
                50f, out Vector2 min, out float side);
            Assert.AreEqual(50f, side, Eps);
            AssertVec(2f - 25f, 1.5f - 25f, min);
        }

        [Test]
        public void SquareWindow_EmptyTargets_CoversTrajectoryOnly()
        {
            MissionTraceGeometry.SquareWindow(Traj(0, 0, 200, 20), new List<Vector2>(), 0.15f, 50f,
                out Vector2 min, out float side);
            Assert.AreEqual(200f * 1.3f, side, 1e-3f);
            AssertVec(100f - side / 2f, 10f - side / 2f, min);
            MissionTraceGeometry.SquareWindow(null, (List<Vector2>)null, 0.15f, 50f, out min, out side);
            Assert.AreEqual(50f, side, Eps);
            AssertFinite(min);
        }

        [Test]
        public void FitToContent_Targets_CoversAllAndGoalIsLast()
        {
            TraceLayout l = MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 0),
                new List<Vector2> { new Vector2(10, 0), new Vector2(10, 40) }, 0f, 1f);
            AssertFinite(l);
            Assert.GreaterOrEqual(l.goal.y, 0f);
            Assert.LessOrEqual(l.goal.y, 1f + Eps);
            Assert.AreEqual(l.goal.y, MissionTraceGeometry.FitToContent(Traj(0, 0, 10, 0),
                new List<Vector2> { new Vector2(10, 0), new Vector2(10, 40) }, 0f, 1f).goal.y, Eps);
        }
    }
}
