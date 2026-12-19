using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class LineBufferTests
    {
        private static List<MapPoint> Line(params double[] xy)
        {
            var points = new List<MapPoint>();
            for (int i = 0; i + 1 < xy.Length; i += 2) { points.Add(new MapPoint(xy[i], xy[i + 1])); }
            return points;
        }

        private static MapRect BoundsOf(IReadOnlyList<MapPoint> ring)
        {
            return PolygonClip.Bounds(ring);
        }

        [Test]
        public void Buffer_StraightLine_IsARectangleOfTheWidth()
        {
            List<MapPoint> ring = LineBuffer.Buffer(Line(0, 0, 10, 0), 4);
            Assert.IsNotNull(ring);
            Assert.AreEqual(40.0, MapRing.ComputeSignedArea(ring), 1e-9);     // counter-clockwise: positive
            MapRect b = BoundsOf(ring);
            Assert.AreEqual(0, b.MinX, 1e-9);
            Assert.AreEqual(10, b.MaxX, 1e-9);
            Assert.AreEqual(-2, b.MinY, 1e-9);
            Assert.AreEqual(2, b.MaxY, 1e-9);
        }

        [Test]
        public void Buffer_EndsAreFlat()
        {
            List<MapPoint> ring = LineBuffer.Buffer(Line(0, 0, 5, 0, 10, 0), 3);
            foreach (MapPoint p in ring)
            {
                Assert.GreaterOrEqual(p.X, -1e-9);
                Assert.LessOrEqual(p.X, 10 + 1e-9);
            }
        }

        [Test]
        public void Buffer_DiagonalLine_KeepsWidth()
        {
            List<MapPoint> ring = LineBuffer.Buffer(Line(0, 0, 30, 40), 2);      // length 50
            Assert.AreEqual(100.0, MapRing.ComputeSignedArea(ring), 1e-9);
        }

        [Test]
        public void Buffer_NonPositiveWidthOrShortLine_IsNull()
        {
            Assert.IsNull(LineBuffer.Buffer(Line(0, 0, 10, 0), 0));
            Assert.IsNull(LineBuffer.Buffer(Line(0, 0, 10, 0), -1));
            Assert.IsNull(LineBuffer.Buffer(Line(1, 1), 2));
            Assert.IsNull(LineBuffer.Buffer(Line(1, 1, 1, 1.001), 2));      // closer than 1 cm: one point after cleaning
        }

        [Test]
        public void Buffer_RightAngleCorner_IsMitred()
        {
            List<MapPoint> ring = LineBuffer.Buffer(Line(0, 0, 10, 0, 10, 10), 2);
            // [0,11]x[-1,1] plus [9,11]x[1,10] = 22 + 18.
            Assert.AreEqual(40.0, MapRing.ComputeSignedArea(ring), 1e-9);
            MapRect b = BoundsOf(ring);
            Assert.AreEqual(11, b.MaxX, 1e-9);
            Assert.AreEqual(-1, b.MinY, 1e-9);
            Assert.IsTrue(PolygonClip.IsSimple(ring));
        }

        [Test]
        public void Buffer_SharpCorner_IsBevelledBeyondTheMitreLimit()
        {
            // Turn of about 163 degrees: the mitre tip would reach 6.7 m beyond the corner.
            List<MapPoint> line = Line(0, 0, 10, 0, 0, 3);
            List<MapPoint> bevelled = LineBuffer.Buffer(line, 2);
            Assert.LessOrEqual(BoundsOf(bevelled).MaxX, 10 + 2.0 + 1e-9);        // default limit 2 x half width
            List<MapPoint> mitred = LineBuffer.Buffer(line, 2, 100.0);
            Assert.Greater(BoundsOf(mitred).MaxX, 12.0);
        }

        [Test]
        public void Offset_ShiftsSidewaysAndKeepsLength()
        {
            List<MapPoint> left = LineBuffer.Offset(Line(0, 0, 10, 0), 3);
            Assert.AreEqual(2, left.Count);
            Assert.AreEqual(3, left[0].Y, 1e-9);
            Assert.AreEqual(3, left[1].Y, 1e-9);
            List<MapPoint> right = LineBuffer.Offset(Line(0, 0, 10, 0), -3);
            Assert.AreEqual(-3, right[0].Y, 1e-9);
            Assert.IsNull(LineBuffer.Offset(Line(2, 2), 1));
        }

        [Test]
        public void BufferPieces_AreConvexCounterClockwiseQuadsAndWedges()
        {
            List<List<MapPoint>> pieces = LineBuffer.BufferPieces(Line(0, 0, 10, 0, 10, 10), 2);
            Assert.AreEqual(3, pieces.Count);      // two quads and one bevel wedge
            foreach (List<MapPoint> piece in pieces)
            {
                Assert.Greater(MapRing.ComputeSignedArea(piece), 0);
                Assert.IsTrue(IsConvex(piece));
            }
            Assert.IsNull(LineBuffer.BufferPieces(Line(0, 0), 2));
        }

        [Test]
        public void UTurn_Hairpin_BufferPiecesCoverTheStrokeAndNothingElse()
        {
            // Two runs 1 m apart with a 2 m stroke: the buffer ring folds over itself, the pieces stay valid.
            List<MapPoint> line = Line(0, 0, 10, 0, 10, 1, 0, 1);
            List<List<MapPoint>> pieces = LineBuffer.BufferPieces(line, 2);
            Assert.IsNotNull(pieces);
            double sum = 0;
            foreach (List<MapPoint> piece in pieces)
            {
                Assert.Greater(MapRing.ComputeSignedArea(piece), 0);
                Assert.IsTrue(IsConvex(piece));
                sum += MapRing.ComputeSignedArea(piece);
                MapRect b = BoundsOf(piece);
                Assert.GreaterOrEqual(b.MinX, -1e-9);
                Assert.LessOrEqual(b.MaxX, 11 + 1e-9);
                Assert.GreaterOrEqual(b.MinY, -1 - 1e-9);
                Assert.LessOrEqual(b.MaxY, 2 + 1e-9);
            }
            // The union is about 11 x 3 = 33 m2; the pieces overlap on the inside, so the sum is larger but not absurd.
            Assert.GreaterOrEqual(sum, 33.0 - 1.0);
            Assert.LessOrEqual(sum, 60.0);

            Assert.IsTrue(Covered(pieces, 5, -0.5));
            Assert.IsTrue(Covered(pieces, 5, 0.5));
            Assert.IsTrue(Covered(pieces, 5, 1.5));
            Assert.IsTrue(Covered(pieces, 10.5, 0.5));
            Assert.IsFalse(Covered(pieces, 5, 3));
            Assert.IsFalse(Covered(pieces, 5, -1.5));
            Assert.IsFalse(Covered(pieces, -0.5, 0.5));       // flat end
        }

        [Test]
        public void UTurn_WideLoop_BufferRingAreaIsSensible()
        {
            // Runs 4 m apart: [0,11]x[-1,1] + [0,11]x[3,5] + [9,11]x[1,3] = 48 m2.
            List<MapPoint> ring = LineBuffer.Buffer(Line(0, 0, 10, 0, 10, 4, 0, 4), 2);
            Assert.AreEqual(48.0, MapRing.ComputeSignedArea(ring), 0.5);
        }

        [Test]
        public void ClipPolyline_SplitsAtTheRectangle()
        {
            var rect = new MapRect(0, 0, 10, 10);
            List<List<MapPoint>> parts = LineBuffer.ClipPolyline(Line(-5, 5, 15, 5), rect);
            Assert.AreEqual(1, parts.Count);
            Assert.AreEqual(0, parts[0][0].X, 1e-9);
            Assert.AreEqual(10, parts[0][parts[0].Count - 1].X, 1e-9);

            // Leaves and re-enters: two parts.
            parts = LineBuffer.ClipPolyline(Line(1, 5, 5, 5, 5, 20, 8, 20, 8, 5), rect);
            Assert.AreEqual(2, parts.Count);

            Assert.AreEqual(0, LineBuffer.ClipPolyline(Line(20, 20, 30, 30), rect).Count);
        }

        [Test]
        public void Trim_ShortensBothEnds()
        {
            List<MapPoint> trimmed = LineBuffer.Trim(Line(0, 0, 10, 0), 2, 3);
            Assert.AreEqual(5.0, LineBuffer.Length(trimmed), 1e-9);
            Assert.AreEqual(2, trimmed[0].X, 1e-9);
            Assert.IsNull(LineBuffer.Trim(Line(0, 0, 10, 0), 6, 6));
        }

        [Test]
        public void Sample_IncludesBothEndsAndKeepsTheSpacing()
        {
            List<MapPoint> samples = LineBuffer.Sample(Line(0, 0, 10, 0), 2.5);
            Assert.AreEqual(5, samples.Count);
            Assert.AreEqual(0, samples[0].X, 1e-9);
            Assert.AreEqual(10, samples[samples.Count - 1].X, 1e-9);
        }

        private static bool Covered(List<List<MapPoint>> pieces, double x, double y)
        {
            foreach (List<MapPoint> piece in pieces)
            {
                if (PolygonClip.PointInPolygon(new MapPoint(x, y), piece)) { return true; }
            }
            return false;
        }

        private static bool IsConvex(List<MapPoint> ring)
        {
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                MapPoint a = ring[i], b = ring[(i + 1) % n], c = ring[(i + 2) % n];
                double cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
                if (cross < -1e-9) { return false; }
            }
            return true;
        }
    }
}
