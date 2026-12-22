using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class AreaMaskTests
    {
        private static MapPoint P(double x, double y)
        {
            return new MapPoint(x, y);
        }

        private static List<MapPoint> Box(double x0, double y0, double x1, double y1)
        {
            return new List<MapPoint> { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };
        }

        private static ChunkGrid Grid200()
        {
            return new ChunkGrid(new MapRect(0, 0, 200, 200));
        }

        private static AreaMask Make(IReadOnlyList<MapPoint> polygon, ChunkGrid grid = null)
        {
            return new AreaMask(polygon, grid ?? Grid200());
        }

        /// <summary>Square 200 x 200 m: everything included.</summary>
        private static AreaMask FullSquare()
        {
            return Make(Box(0, 0, 200, 200));
        }

        /// <summary>L shape on the 4 x 4 grid: rows 0-1 full, rows 2-3 only columns 0-1 (12 cells, 2 rects).</summary>
        private static AreaMask LShape()
        {
            return Make(new List<MapPoint> { P(0, 0), P(200, 0), P(200, 100), P(100, 100), P(100, 200), P(0, 200) });
        }

        /// <summary>U shape: notch x 50..150, y 100..200 excluded (12 cells, 3 rects).</summary>
        private static AreaMask UShape()
        {
            return Make(new List<MapPoint>
            {
                P(0, 0), P(200, 0), P(200, 200), P(150, 200), P(150, 100), P(50, 100), P(50, 200), P(0, 200),
            });
        }

        private static AreaMask Triangle()
        {
            return Make(new List<MapPoint> { P(0, 0), P(200, 0), P(200, 200) });
        }

        private static double Area(IReadOnlyList<MapPoint> ring)
        {
            double s = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                MapPoint a = ring[i];
                MapPoint b = ring[(i + 1) % ring.Count];
                s += a.X * b.Y - b.X * a.Y;
            }
            return Math.Abs(0.5 * s);
        }

        private static double TotalArea(List<List<MapPoint>> pieces)
        {
            double sum = 0;
            foreach (List<MapPoint> p in pieces) { sum += Area(p); }
            return sum;
        }

        private static void AssertSamePoints(IReadOnlyList<MapPoint> expected, IReadOnlyList<MapPoint> actual)
        {
            Assert.AreEqual(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.AreEqual(expected[i].X, actual[i].X);
                Assert.AreEqual(expected[i].Y, actual[i].Y);
            }
        }

        private static void AssertCounts(AreaMask m)
        {
            Assert.AreEqual(m.Rows * m.Cols, m.IncludedCount + m.ExcludedCount);
            Assert.AreEqual(m.IncludedCount, m.IncludedChunks.Count);
            Assert.GreaterOrEqual(m.CutCount, 0);
            Assert.LessOrEqual(m.CutCount, m.ExcludedCount);
        }

        // ---- inclusion rule ----

        [Test]
        public void FullSquare_IncludesEveryCell()
        {
            AreaMask m = FullSquare();
            Assert.AreEqual(4, m.Rows);
            Assert.AreEqual(4, m.Cols);
            Assert.AreEqual(16, m.IncludedCount);
            Assert.AreEqual(0, m.ExcludedCount);
            Assert.AreEqual(0, m.CutCount);
            Assert.AreEqual(40000.0, m.PolygonArea, 1e-6);
            Assert.AreEqual(1, m.Rects.Count);
            Assert.AreEqual(0, m.Rects[0].MinX);
            Assert.AreEqual(200, m.Rects[0].MaxX);
            Assert.AreEqual(200, m.Rects[0].MaxY);
            AssertCounts(m);
        }

        [Test]
        public void LShape_StaircaseIncludesOnlyCellsInside()
        {
            AreaMask m = LShape();
            Assert.AreEqual(12, m.IncludedCount);
            Assert.AreEqual(4, m.ExcludedCount);
            Assert.AreEqual(0, m.CutCount);
            for (int c = 0; c < 4; c++)
            {
                Assert.IsTrue(m.IsIncluded(0, c));
                Assert.IsTrue(m.IsIncluded(1, c));
            }
            Assert.IsTrue(m.IsIncluded(2, 0));
            Assert.IsTrue(m.IsIncluded(3, 1));
            Assert.IsFalse(m.IsIncluded(2, 2));
            Assert.IsFalse(m.IsIncluded(3, 3));
            Assert.AreEqual(2, m.Rects.Count);
            AssertCounts(m);
        }

        [Test]
        public void DiagonalEdge_ExcludesCellsTheEdgeTouches()
        {
            AreaMask m = Triangle();
            Assert.AreEqual(4, m.CutCount);
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(m.IsCut(i, i));
                Assert.IsFalse(m.IsIncluded(i, i));
            }
            // Cells that meet the diagonal only at a corner are inside and not cut.
            Assert.IsTrue(m.IsIncluded(0, 1));
            Assert.IsFalse(m.IsCut(0, 1));
            Assert.IsTrue(m.IsIncluded(2, 3));
            Assert.IsFalse(m.IsIncluded(1, 0));
            Assert.AreEqual(6, m.IncludedCount);
            Assert.AreEqual(10, m.ExcludedCount);
            AssertCounts(m);
        }

        [Test]
        public void ConcaveNotch_ExcludesNotchCells()
        {
            AreaMask m = UShape();
            Assert.AreEqual(12, m.IncludedCount);
            Assert.AreEqual(0, m.CutCount);
            Assert.IsFalse(m.IsIncluded(2, 1));
            Assert.IsFalse(m.IsIncluded(3, 2));
            Assert.IsTrue(m.IsIncluded(3, 0));
            Assert.IsTrue(m.IsIncluded(3, 3));
            Assert.AreEqual(3, m.Rects.Count);
            Assert.AreEqual(100.0, m.Rects[0].MaxY);
            Assert.AreEqual(0, m.Rects[1].MinX);
            Assert.AreEqual(50, m.Rects[1].MaxX);
            Assert.AreEqual(150, m.Rects[2].MinX);
            AssertCounts(m);
        }

        [Test]
        public void EdgesExactlyOnCellBorders_DoNotCut()
        {
            AreaMask m = Make(Box(0, 0, 100, 100));
            Assert.AreEqual(4, m.IncludedCount);
            Assert.AreEqual(0, m.CutCount);
            Assert.IsFalse(m.IsCut(0, 2));
            Assert.IsFalse(m.IsIncluded(0, 2));
            Assert.IsTrue(m.IsIncluded(1, 1));
        }

        [Test]
        public void EdgeSlightlyInsideCell_Cuts()
        {
            AreaMask m = Make(Box(0, 0, 100.01, 100));
            Assert.IsTrue(m.IsCut(0, 2));
            Assert.IsFalse(m.IsIncluded(0, 2));
            Assert.AreEqual(4, m.IncludedCount);
        }

        [Test]
        public void NegativeCoordinates_UseRelativeIndices()
        {
            var grid = new ChunkGrid(new MapRect(-120, -30, 80, 20));
            AreaMask m = Make(Box(-100, -50, 50, 50), grid);
            Assert.AreEqual(2, m.Rows);
            Assert.AreEqual(5, m.Cols);
            Assert.AreEqual(6, m.IncludedCount);
            Assert.IsFalse(m.IsIncluded(0, 0));
            Assert.IsTrue(m.IsIncluded(0, 1));
            Assert.IsTrue(m.IsIncluded(1, 3));
            Assert.IsFalse(m.IsIncluded(0, 4));
            Assert.IsTrue(m.IsIncludedAt(-100, 0));
            Assert.IsFalse(m.IsIncludedAt(-120, 0));
            Assert.AreEqual(1, m.Rects.Count);
            Assert.AreEqual(-100, m.Rects[0].MinX);
            Assert.AreEqual(-50, m.Rects[0].MinY);
            Assert.AreEqual(50, m.Rects[0].MaxX);
            Assert.AreEqual(50, m.Rects[0].MaxY);
        }

        // ---- construction ----

        [Test]
        public void Constructor_FewerThanThreePoints_Throws()
        {
            Assert.Throws<ArgumentException>(() => Make(new List<MapPoint> { P(0, 0), P(100, 0) }));
            // Two distinct points plus a closing point are still only two.
            Assert.Throws<ArgumentException>(() => Make(new List<MapPoint> { P(0, 0), P(100, 0), P(0, 0) }));
            Assert.Throws<ArgumentNullException>(() => new AreaMask(null, Grid200()));
            Assert.Throws<ArgumentNullException>(() => new AreaMask(Box(0, 0, 1, 1), null));
        }

        [Test]
        public void Constructor_DropsClosingPoint()
        {
            var closed = Box(0, 0, 100, 100);
            closed.Add(P(0, 0));
            AreaMask m = Make(closed);
            Assert.AreEqual(4, m.Polygon.Count);
            Assert.AreEqual(10000.0, m.PolygonArea, 1e-6);
            Assert.AreEqual(Make(Box(0, 0, 100, 100)).IncludedCount, m.IncludedCount);
        }

        // ---- queries ----

        [Test]
        public void IsIncluded_OutOfRange_IsFalse()
        {
            AreaMask m = FullSquare();
            Assert.IsFalse(m.IsIncluded(-1, 0));
            Assert.IsFalse(m.IsIncluded(0, -1));
            Assert.IsFalse(m.IsIncluded(4, 0));
            Assert.IsFalse(m.IsIncluded(0, 4));
            Assert.IsFalse(m.IsCut(-1, -1));
        }

        [Test]
        public void IsIncludedAt_InsideOutsideAndBorders()
        {
            AreaMask m = LShape();
            Assert.IsTrue(m.IsIncludedAt(25, 25));
            Assert.IsFalse(m.IsIncludedAt(125, 125));
            Assert.IsTrue(m.IsIncludedAt(100, 100), "corner shared with included cells");
            Assert.IsTrue(m.IsIncludedAt(100, 150), "border belongs to the included neighbour");
            Assert.IsTrue(m.IsIncludedAt(200, 25), "grid edge belongs to the cell before it");
            Assert.IsFalse(m.IsIncludedAt(200, 200));
            Assert.IsFalse(m.IsIncludedAt(-1, 10));
            Assert.IsFalse(m.IsIncludedAt(250, 10));
        }

        [Test]
        public void Rects_AndIncludedChunks_AreDeterministicAndRowMajor()
        {
            foreach (Func<AreaMask> make in new Func<AreaMask>[] { LShape, UShape, Triangle })
            {
                AreaMask a = make();
                AreaMask b = make();
                Assert.AreEqual(a.Rects.Count, b.Rects.Count);
                for (int i = 0; i < a.Rects.Count; i++)
                {
                    Assert.AreEqual(a.Rects[i], b.Rects[i]);
                }
                Assert.AreEqual(a.IncludedChunks.Count, b.IncludedChunks.Count);
                for (int i = 0; i < a.IncludedChunks.Count; i++)
                {
                    Assert.AreEqual(a.IncludedChunks[i].Row, b.IncludedChunks[i].Row);
                    Assert.AreEqual(a.IncludedChunks[i].Col, b.IncludedChunks[i].Col);
                    if (i > 0)
                    {
                        ChunkIndex p = a.IncludedChunks[i - 1];
                        ChunkIndex q = a.IncludedChunks[i];
                        Assert.IsTrue(q.Row > p.Row || (q.Row == p.Row && q.Col > p.Col), "row-major order");
                    }
                }
                // The rects cover exactly the included cells.
                double rectArea = 0;
                foreach (MapRect r in a.Rects) { rectArea += r.Width * r.Height; }
                Assert.AreEqual(a.IncludedCount * 2500.0, rectArea, 1e-6);
                AssertCounts(a);
            }
        }

        // ---- border edges ----

        [Test]
        public void BorderEdges_PerCell_AreCcwWithIncludedSideOnTheLeft()
        {
            AreaMask m = Make(Box(0, 0, 100, 100));
            IReadOnlyList<MaskEdge> e = m.BorderEdges();
            Assert.AreEqual(8, e.Count);
            // Cell (0,0): South then West.
            Assert.AreEqual(MaskSide.South, e[0].Side);
            Assert.AreEqual(0, e[0].A.X);
            Assert.AreEqual(50, e[0].B.X);
            Assert.AreEqual(MaskSide.West, e[1].Side);
            Assert.AreEqual(50, e[1].A.Y);
            Assert.AreEqual(0, e[1].B.Y);
            // Cell (0,1): South then East.
            Assert.AreEqual(MaskSide.South, e[2].Side);
            Assert.AreEqual(MaskSide.East, e[3].Side);
            Assert.AreEqual(1, e[3].Col);
            foreach (MaskEdge edge in e)
            {
                Assert.AreEqual(50.0, edge.Length, 1e-9);
            }
            AssertLeftIsIncluded(m, e);
        }

        [Test]
        public void BorderEdges_Merged_JoinsCollinearRuns()
        {
            AreaMask m = Make(Box(0, 0, 100, 100));
            IReadOnlyList<MaskEdge> e = m.BorderEdges(true);
            Assert.AreEqual(4, e.Count);
            Assert.AreEqual(MaskSide.South, e[0].Side);
            Assert.AreEqual(MaskSide.East, e[1].Side);
            Assert.AreEqual(MaskSide.North, e[2].Side);
            Assert.AreEqual(MaskSide.West, e[3].Side);
            Assert.AreEqual(P(0, 0), e[0].A);
            Assert.AreEqual(P(100, 0), e[0].B);
            Assert.AreEqual(P(100, 0), e[1].A);
            Assert.AreEqual(P(100, 100), e[1].B);
            Assert.AreEqual(P(100, 100), e[2].A);
            Assert.AreEqual(P(0, 100), e[2].B);
            Assert.AreEqual(P(0, 100), e[3].A);
            Assert.AreEqual(P(0, 0), e[3].B);
            AssertLeftIsIncluded(m, e);
        }

        [Test]
        public void BorderEdges_LShape_MergedAndUnmergedCoverTheSameLength()
        {
            AreaMask m = LShape();
            IReadOnlyList<MaskEdge> cells = m.BorderEdges();
            IReadOnlyList<MaskEdge> merged = m.BorderEdges(true);
            double lenCells = 0;
            double lenMerged = 0;
            foreach (MaskEdge e in cells) { lenCells += e.Length; }
            foreach (MaskEdge e in merged) { lenMerged += e.Length; }
            // Perimeter of the L: 200 + 100 + 100 + 100 + 100 + 200.
            Assert.AreEqual(800.0, lenCells, 1e-9);
            Assert.AreEqual(800.0, lenMerged, 1e-9);
            Assert.AreEqual(16, cells.Count);
            Assert.AreEqual(6, merged.Count);
            AssertLeftIsIncluded(m, cells);
            AssertLeftIsIncluded(m, merged);
            Assert.AreSame(cells, m.BorderEdges(), "cached");
        }

        [Test]
        public void BorderEdges_GridEdgeCountsAsBorder_AndOrderIsDeterministic()
        {
            AreaMask a = UShape();
            AreaMask b = UShape();
            IReadOnlyList<MaskEdge> ea = a.BorderEdges(true);
            IReadOnlyList<MaskEdge> eb = b.BorderEdges(true);
            Assert.AreEqual(ea.Count, eb.Count);
            for (int i = 0; i < ea.Count; i++)
            {
                Assert.AreEqual(ea[i].Side, eb[i].Side);
                Assert.AreEqual(ea[i].A, eb[i].A);
                Assert.AreEqual(ea[i].B, eb[i].B);
            }
            double len = 0;
            foreach (MaskEdge e in ea) { len += e.Length; }
            // Outer 800 minus the 100 m notch opening on top, plus 3 x 100 notch walls.
            Assert.AreEqual(1000.0, len, 1e-9);
        }

        private static void AssertLeftIsIncluded(AreaMask m, IReadOnlyList<MaskEdge> edges)
        {
            foreach (MaskEdge e in edges)
            {
                double dx = e.B.X - e.A.X;
                double dy = e.B.Y - e.A.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                double nx = -dy / len;
                double ny = dx / len;
                double mx = 0.5 * (e.A.X + e.B.X);
                double my = 0.5 * (e.A.Y + e.B.Y);
                Assert.IsTrue(m.IsIncludedAt(mx + nx, my + ny), $"left of {e.Side} edge is included");
                Assert.IsFalse(m.IsIncludedAt(mx - nx, my - ny), $"right of {e.Side} edge is not included");
            }
        }

        // ---- border / cut segments ----

        [Test]
        public void IsBorderSegment_TrueOnBorder_FalseOnSeam()
        {
            AreaMask m = LShape();
            Assert.IsTrue(m.IsBorderSegment(P(100, 100), P(100, 200)), "vertical mask border");
            Assert.IsTrue(m.IsBorderSegment(P(100, 100), P(200, 100)), "horizontal mask border");
            Assert.IsTrue(m.IsBorderSegment(P(0, 0), P(200, 0)), "grid edge side");
            Assert.IsTrue(m.IsBorderSegment(P(200, 100), P(200, 0)), "reversed direction");
            Assert.IsFalse(m.IsBorderSegment(P(100, 0), P(100, 100)), "seam between included cells");
            Assert.IsFalse(m.IsBorderSegment(P(0, 100), P(100, 100)), "seam between rects");
            Assert.IsFalse(m.IsBorderSegment(P(100, 50), P(100, 150)), "mixed seam and border");
            Assert.IsFalse(m.IsBorderSegment(P(150, 150), P(200, 150)), "between excluded cells");
            Assert.IsFalse(m.IsBorderSegment(P(10, 10), P(60, 10)), "not on a grid line");
            Assert.IsFalse(m.IsBorderSegment(P(0, 0), P(100, 100)), "diagonal");
        }

        [Test]
        public void IsOnMaskCut_TrueOnBorderAndSeam()
        {
            AreaMask m = LShape();
            Assert.IsTrue(m.IsOnMaskCut(P(100, 100), P(100, 200)), "border");
            Assert.IsTrue(m.IsOnMaskCut(P(100, 0), P(100, 100)), "seam");
            Assert.IsTrue(m.IsOnMaskCut(P(0, 100), P(100, 100)), "seam between rects");
            Assert.IsTrue(m.IsOnMaskCut(P(100, 50), P(100, 150)), "mixed");
            Assert.IsFalse(m.IsOnMaskCut(P(150, 150), P(200, 150)), "between excluded cells");
            Assert.IsFalse(m.IsOnMaskCut(P(10, 10), P(60, 10)), "not on a grid line");
        }

        // ---- ClipPolygon ----

        [Test]
        public void ClipPolygon_InsideUnion_IsReturnedUnchangedEvenAcrossRectSeam()
        {
            AreaMask m = LShape();
            Assert.AreEqual(2, m.Rects.Count);
            // Spans the seam y = 100 between the two greedy rects.
            List<MapPoint> ring = Box(20, 80, 80, 120);
            List<List<MapPoint>> r = m.ClipPolygon(ring, out bool clipped);
            Assert.IsFalse(clipped);
            Assert.AreEqual(1, r.Count);
            AssertSamePoints(ring, r[0]);
            Assert.AreNotSame(ring, r[0], "a copy");
            Assert.AreEqual(1, m.ClipPolygon(ring).Count);
        }

        [Test]
        public void ClipPolygon_FlushAgainstMaskBorder_IsUnchanged()
        {
            AreaMask m = LShape();
            foreach (List<MapPoint> ring in new[] { Box(0, 0, 100, 100), Box(0, 0, 200, 100), Box(0, 100, 100, 200) })
            {
                List<List<MapPoint>> r = m.ClipPolygon(ring, out bool clipped);
                Assert.IsFalse(clipped);
                Assert.AreEqual(1, r.Count);
                AssertSamePoints(ring, r[0]);
            }
        }

        [Test]
        public void ClipPolygon_SpanningIncludedAndExcludedCell_IsClipped()
        {
            AreaMask m = LShape();
            List<List<MapPoint>> r = m.ClipPolygon(Box(50, 50, 150, 150), out bool clipped);
            Assert.IsTrue(clipped);
            Assert.AreEqual(2, r.Count);
            // 100 x 50 in the wide rect plus 50 x 50 in the narrow one.
            Assert.AreEqual(7500.0, TotalArea(r), 1e-6);
            foreach (List<MapPoint> piece in r)
            {
                foreach (MapPoint p in piece)
                {
                    Assert.IsTrue(m.IsIncludedAt(p.X, p.Y));
                }
            }
            // The seam edge of the pieces is a mask cut, the new edge on x = 100 is the border.
            Assert.IsTrue(m.IsOnMaskCut(P(50, 100), P(100, 100)));
            Assert.IsTrue(m.IsBorderSegment(P(100, 100), P(100, 150)));
        }

        [Test]
        public void ClipPolygon_ContainingWholeExcludedCell_IsClipped()
        {
            AreaMask m = UShape();
            // No ring edge enters the notch cells; they are inside the ring.
            List<List<MapPoint>> r = m.ClipPolygon(Box(0, 0, 200, 200), out bool clipped);
            Assert.IsTrue(clipped);
            Assert.AreEqual(3, r.Count);
            Assert.AreEqual(12 * 2500.0, TotalArea(r), 1e-6);
        }

        [Test]
        public void ClipPolygon_BboxTouchingExcludedCellAtCorner_StaysUnchanged()
        {
            AreaMask m = LShape();
            List<MapPoint> ring = Box(60, 60, 100, 100);
            List<List<MapPoint>> r = m.ClipPolygon(ring, out bool clipped);
            Assert.IsFalse(clipped);
            Assert.AreEqual(1, r.Count);
            AssertSamePoints(ring, r[0]);
            // Bbox reaching the excluded cell (2,2) only at its corner (100,100).
            List<MapPoint> tri = new List<MapPoint> { P(50, 50), P(100, 50), P(100, 100) };
            r = m.ClipPolygon(tri, out clipped);
            Assert.IsFalse(clipped);
            Assert.AreEqual(1, r.Count);
        }

        [Test]
        public void ClipPolygon_OutsideMask_GivesEmptyResultNotClipped()
        {
            AreaMask m = LShape();
            List<List<MapPoint>> r = m.ClipPolygon(Box(110, 110, 140, 140), out bool clipped);
            Assert.AreEqual(0, r.Count);
            Assert.IsFalse(clipped);

            // Degenerate ring on the grid line y = 150 between two excluded cells.
            var degenerate = new List<MapPoint> { P(110, 150), P(190, 150), P(150, 150) };
            r = m.ClipPolygon(degenerate, out clipped);
            Assert.AreEqual(0, r.Count);
            Assert.IsFalse(clipped);
        }

        [Test]
        public void ClipPolygon_LeavingTheGrid_IsClipped()
        {
            AreaMask m = FullSquare();
            List<List<MapPoint>> r = m.ClipPolygon(Box(-10, 10, 60, 60), out bool clipped);
            Assert.IsTrue(clipped);
            Assert.AreEqual(1, r.Count);
            Assert.AreEqual(60.0 * 50.0, TotalArea(r), 1e-6);
            foreach (MapPoint p in r[0]) { Assert.GreaterOrEqual(p.X, 0.0); }
        }

        [Test]
        public void ClipPolygon_NullOrTooShortRing_IsEmpty()
        {
            AreaMask m = FullSquare();
            Assert.AreEqual(0, m.ClipPolygon(null, out bool clipped).Count);
            Assert.IsFalse(clipped);
            Assert.AreEqual(0, m.ClipPolygon(new List<MapPoint> { P(1, 1), P(2, 2) }).Count);
        }

        // ---- ClipPolyline ----

        [Test]
        public void ClipPolyline_InsideMask_IsUnchanged()
        {
            AreaMask m = LShape();
            var line = new List<MapPoint> { P(10, 10), P(90, 90) };
            List<List<MapPoint>> parts = m.ClipPolyline(line);
            Assert.AreEqual(1, parts.Count);
            AssertSamePoints(line, parts[0]);
        }

        [Test]
        public void ClipPolyline_InsideOneColumnAcrossRectSeam_IsUnchanged()
        {
            AreaMask m = LShape();
            List<List<MapPoint>> parts = m.ClipPolyline(new List<MapPoint> { P(60, 30), P(60, 170) });
            Assert.AreEqual(1, parts.Count);
            Assert.AreEqual(60.0, parts[0][0].X, 1e-9);
            Assert.AreEqual(30.0, parts[0][0].Y, 1e-9);
            MapPoint last = parts[0][parts[0].Count - 1];
            Assert.AreEqual(170.0, last.Y, 1e-9);
        }

        [Test]
        public void ClipPolyline_RunningAcrossRectSeam_MergesSpansIntoOnePart()
        {
            AreaMask m = LShape();
            // Rect 0 covers t 0..0.5, rect 1 covers t 0.5..0.7: the spans touch and merge.
            List<List<MapPoint>> parts = m.ClipPolyline(new List<MapPoint> { P(30, 50), P(130, 150) });
            Assert.AreEqual(1, parts.Count);
            Assert.AreEqual(2, parts[0].Count);
            Assert.AreEqual(30.0, parts[0][0].X, 1e-9);
            Assert.AreEqual(50.0, parts[0][0].Y, 1e-9);
            Assert.AreEqual(100.0, parts[0][1].X, 1e-9);
            Assert.AreEqual(120.0, parts[0][1].Y, 1e-9);
        }

        [Test]
        public void ClipPolyline_LeavingMask_IsCutAtBorder_AndMarginReachesOut()
        {
            AreaMask m = LShape();
            var line = new List<MapPoint> { P(10, 125), P(190, 125) };
            List<List<MapPoint>> parts = m.ClipPolyline(line);
            Assert.AreEqual(1, parts.Count);
            Assert.AreEqual(10.0, parts[0][0].X, 1e-9);
            Assert.AreEqual(100.0, parts[0][parts[0].Count - 1].X, 1e-9);

            // Pre-filter: with a stroke margin the part reaches that far into the excluded cell.
            parts = m.ClipPolyline(line, 5.0);
            Assert.AreEqual(1, parts.Count);
            Assert.AreEqual(105.0, parts[0][parts[0].Count - 1].X, 1e-9);
        }

        [Test]
        public void ClipPolyline_ReEnteringMask_GivesTwoParts()
        {
            AreaMask m = UShape();
            List<List<MapPoint>> parts = m.ClipPolyline(new List<MapPoint> { P(10, 130), P(190, 130) });
            Assert.AreEqual(2, parts.Count);
            Assert.AreEqual(50.0, parts[0][parts[0].Count - 1].X, 1e-9);
            Assert.AreEqual(150.0, parts[1][0].X, 1e-9);
            Assert.AreEqual(190.0, parts[1][parts[1].Count - 1].X, 1e-9);
        }

        [Test]
        public void ClipPolyline_OutsideMaskOrTooShort_IsEmpty()
        {
            AreaMask m = LShape();
            Assert.AreEqual(0, m.ClipPolyline(new List<MapPoint> { P(110, 110), P(140, 140) }).Count);
            Assert.AreEqual(0, m.ClipPolyline(new List<MapPoint> { P(10, 10) }).Count);
            Assert.AreEqual(0, m.ClipPolyline(null).Count);
        }
    }
}
