using System.Collections.Generic;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class TriangulatorTests
    {
        private static List<MapPoint> Ring(params double[] xy)
        {
            var points = new List<MapPoint>();
            for (int i = 0; i + 1 < xy.Length; i += 2) { points.Add(new MapPoint(xy[i], xy[i + 1])); }
            return points;
        }

        private static double TriangleArea(TriangleMesh m, int t)
        {
            MapPoint a = m.Vertices[m.Indices[3 * t]], b = m.Vertices[m.Indices[3 * t + 1]], c = m.Vertices[m.Indices[3 * t + 2]];
            return 0.5 * ((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y));
        }

        private static double MeshArea(TriangleMesh m)
        {
            double sum = 0;
            for (int t = 0; t < m.TriangleCount; t++) { sum += TriangleArea(m, t); }
            return sum;
        }

        private static void AssertValid(MapPolygon polygon, TriangleMesh mesh)
        {
            Assert.IsTrue(mesh.Success, mesh.Problem);
            Assert.AreEqual(polygon.Area, MeshArea(mesh), 1e-6);
            for (int t = 0; t < mesh.TriangleCount; t++)
            {
                Assert.Greater(TriangleArea(mesh, t), 0, "triangle " + t + " is not counter-clockwise");
            }
            foreach (int index in mesh.Indices)
            {
                Assert.GreaterOrEqual(index, 0);
                Assert.Less(index, mesh.Vertices.Count);
            }
        }

        private static bool CentroidInside(TriangleMesh mesh, int t, List<MapPoint> ring)
        {
            MapPoint a = mesh.Vertices[mesh.Indices[3 * t]], b = mesh.Vertices[mesh.Indices[3 * t + 1]], c = mesh.Vertices[mesh.Indices[3 * t + 2]];
            return PolygonClip.PointInPolygon(new MapPoint((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3), ring);
        }

        [Test]
        public void Square_AreaPreserved()
        {
            var polygon = new MapPolygon(Ring(0, 0, 10, 0, 10, 10, 0, 10));
            TriangleMesh mesh = Triangulator.Triangulate(polygon);
            AssertValid(polygon, mesh);
            Assert.AreEqual(2, mesh.TriangleCount);
            Assert.AreEqual(100.0, MeshArea(mesh), 1e-9);
        }

        [Test]
        public void ConcavePolygon_AreaPreserved()
        {
            // L shape, area 75.
            var polygon = new MapPolygon(Ring(0, 0, 10, 0, 10, 5, 5, 5, 5, 10, 0, 10));
            TriangleMesh mesh = Triangulator.Triangulate(polygon);
            AssertValid(polygon, mesh);
            Assert.AreEqual(75.0, MeshArea(mesh), 1e-9);
        }

        [Test]
        public void ClockwiseInput_IsStillWoundCounterClockwise()
        {
            var polygon = new MapPolygon(Ring(0, 0, 0, 10, 10, 10, 10, 0));
            AssertValid(polygon, Triangulator.Triangulate(polygon));
        }

        [Test]
        public void ClosingPointAndDuplicates_AreDropped()
        {
            var polygon = new MapPolygon(Ring(0, 0, 10, 0, 10, 0, 10, 10, 0, 10, 0, 0));
            TriangleMesh mesh = Triangulator.Triangulate(polygon);
            Assert.IsTrue(mesh.Success, mesh.Problem);
            Assert.AreEqual(100.0, MeshArea(mesh), 1e-9);
        }

        [Test]
        public void CollinearPoints_AreHarmless()
        {
            var polygon = new MapPolygon(Ring(0, 0, 5, 0, 10, 0, 10, 5, 10, 10, 5, 10, 0, 10, 0, 5));
            TriangleMesh mesh = Triangulator.Triangulate(polygon);
            AssertValid(polygon, mesh);
            Assert.AreEqual(100.0, MeshArea(mesh), 1e-9);
        }

        [Test]
        public void OneHole_LeavesTheHoleEmpty()
        {
            var polygon = new MapPolygon(Ring(0, 0, 20, 0, 20, 20, 0, 20));
            var hole = Ring(5, 5, 5, 10, 10, 10, 10, 5);       // clockwise
            polygon.Holes.Add(hole);
            TriangleMesh mesh = Triangulator.Triangulate(polygon);
            AssertValid(polygon, mesh);
            Assert.AreEqual(375.0, MeshArea(mesh), 1e-6);
            for (int t = 0; t < mesh.TriangleCount; t++) { Assert.IsFalse(CentroidInside(mesh, t, hole), "triangle " + t + " lies in the hole"); }
        }

        [Test]
        public void TwoHoles_LeaveBothEmpty()
        {
            var polygon = new MapPolygon(Ring(0, 0, 40, 0, 40, 20, 0, 20));
            var holeA = Ring(5, 5, 5, 15, 15, 15, 15, 5);
            var holeB = Ring(25, 5, 25, 12, 33, 12, 33, 5);
            polygon.Holes.Add(holeA);
            polygon.Holes.Add(holeB);
            TriangleMesh mesh = Triangulator.Triangulate(polygon);
            AssertValid(polygon, mesh);
            Assert.AreEqual(800.0 - 100.0 - 56.0, MeshArea(mesh), 1e-6);
            for (int t = 0; t < mesh.TriangleCount; t++)
            {
                Assert.IsFalse(CentroidInside(mesh, t, holeA));
                Assert.IsFalse(CentroidInside(mesh, t, holeB));
            }
        }

        [Test]
        public void HoleOrderInTheInput_DoesNotChangeTheCoveredArea()
        {
            var holeA = Ring(5, 5, 5, 15, 15, 15, 15, 5);
            var holeB = Ring(25, 5, 25, 12, 33, 12, 33, 5);
            var p1 = new MapPolygon(Ring(0, 0, 40, 0, 40, 20, 0, 20));
            p1.Holes.Add(holeA);
            p1.Holes.Add(holeB);
            var p2 = new MapPolygon(Ring(0, 0, 40, 0, 40, 20, 0, 20));
            p2.Holes.Add(holeB);
            p2.Holes.Add(holeA);
            Assert.AreEqual(MeshArea(Triangulator.Triangulate(p1)), MeshArea(Triangulator.Triangulate(p2)), 1e-6);
        }

        [Test]
        public void RepeatedRun_GivesIdenticalOutput()
        {
            MapPolygon Make()
            {
                var polygon = new MapPolygon(Ring(0, 0, 40, 0, 40, 20, 20, 25, 0, 20));
                polygon.Holes.Add(Ring(5, 5, 5, 15, 15, 15, 15, 5));
                polygon.Holes.Add(Ring(25, 5, 25, 12, 33, 12, 33, 5));
                return polygon;
            }
            TriangleMesh a = Triangulator.Triangulate(Make());
            TriangleMesh b = Triangulator.Triangulate(Make());
            Assert.IsTrue(a.Success);
            CollectionAssert.AreEqual(a.Indices, b.Indices);
            Assert.AreEqual(a.Vertices.Count, b.Vertices.Count);
            for (int i = 0; i < a.Vertices.Count; i++)
            {
                Assert.AreEqual(a.Vertices[i].X, b.Vertices[i].X);
                Assert.AreEqual(a.Vertices[i].Y, b.Vertices[i].Y);
            }
        }

        [Test]
        public void DegenerateInput_IsReportedNotThrown()
        {
            TriangleMesh tooFew = null;
            Assert.DoesNotThrow(() => tooFew = Triangulator.Triangulate(new MapPolygon(Ring(0, 0, 10, 0))));
            Assert.IsFalse(tooFew.Success);
            Assert.IsNotEmpty(tooFew.Problem);

            TriangleMesh collinear = Triangulator.Triangulate(new MapPolygon(Ring(0, 0, 5, 0, 10, 0)));
            Assert.IsFalse(collinear.Success);
            Assert.IsNotEmpty(collinear.Problem);

            TriangleMesh empty = Triangulator.Triangulate(new MapPolygon(new List<MapPoint>()));
            Assert.IsFalse(empty.Success);
            Assert.IsNotEmpty(empty.Problem);
        }

        [Test]
        public void SelfIntersectingRing_IsReportedNotThrown()
        {
            // Bowtie.
            TriangleMesh mesh = null;
            Assert.DoesNotThrow(() => mesh = Triangulator.Triangulate(new MapPolygon(Ring(0, 0, 10, 10, 10, 0, 0, 10))));
            Assert.IsFalse(mesh.Success);
            Assert.IsNotEmpty(mesh.Problem);
        }

        [Test]
        public void AppendConvexFan_AddsCounterClockwiseTriangles()
        {
            var mesh = new TriangleMesh();
            Triangulator.AppendConvexFan(Ring(0, 0, 0, 4, 6, 4, 6, 0), mesh);       // clockwise input
            Assert.AreEqual(2, mesh.TriangleCount);
            Assert.AreEqual(24.0, MeshArea(mesh), 1e-9);
        }
    }
}
