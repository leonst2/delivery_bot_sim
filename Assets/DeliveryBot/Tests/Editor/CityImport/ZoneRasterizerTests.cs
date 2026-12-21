using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class ZoneRasterizerTests
    {
        // 1 m cells, 20 x 20 window at the origin.
        private static readonly ZoneWindow Window = new ZoneWindow(0, 0, 1.0, 20, 20);

        private static MapPolygon Rect(double x0, double y0, double x1, double y1)
        {
            return new MapPolygon(new List<MapPoint>
            {
                new MapPoint(x0, y0), new MapPoint(x1, y0), new MapPoint(x1, y1), new MapPoint(x0, y1)
            });
        }

        private static SurfacePiece Piece(MapPolygon polygon, CityClass cls, double top, string key = "way/1", bool marked = false, string kind = "k")
        {
            double minX = polygon.Outer.Min(p => p.X), maxX = polygon.Outer.Max(p => p.X);
            double minY = polygon.Outer.Min(p => p.Y), maxY = polygon.Outer.Max(p => p.Y);
            return new SurfacePiece
            {
                Class = cls, Marked = marked, TopHeight = top, OsmKey = key, Kind = kind, Polygon = polygon,
                Bounds = new MapRect(minX, minY, maxX, maxY)
            };
        }

        private static byte[] Run(params SurfacePiece[] pieces) { return ZoneRasterizer.Rasterize(pieces, null, Window); }

        private static byte At(byte[] cells, int col, int row) { return cells[row * Window.Width + col]; }

        private static int Count(byte[] cells, byte code) { return cells.Count(c => c == code); }

        [Test]
        public void OnePolygonFillsExpectedCells()
        {
            byte[] cells = Run(Piece(Rect(2, 3, 7, 5), CityClass.Sidewalk, 0.1));
            Assert.AreEqual(10, Count(cells, ZoneCode.Sidewalk));
            Assert.AreEqual(ZoneCode.Sidewalk, At(cells, 2, 3));
            Assert.AreEqual(ZoneCode.Sidewalk, At(cells, 6, 4));
            Assert.AreEqual(ZoneCode.NoData, At(cells, 7, 4));
            Assert.AreEqual(ZoneCode.NoData, At(cells, 6, 5));
        }

        [Test]
        public void EdgeConvention_ShiftedByHalfCell()
        {
            // Edges at half-cell positions run through the centres: left/bottom inside, right/top outside.
            byte[] cells = Run(Piece(Rect(2.5, 3.5, 7.5, 5.5), CityClass.Sidewalk, 0.1));
            Assert.AreEqual(10, Count(cells, ZoneCode.Sidewalk));
            Assert.AreEqual(ZoneCode.Sidewalk, At(cells, 2, 3));
            Assert.AreEqual(ZoneCode.NoData, At(cells, 7, 3));
            Assert.AreEqual(ZoneCode.NoData, At(cells, 2, 5));
        }

        [Test]
        public void HoleStaysEmpty()
        {
            MapPolygon p = Rect(0, 0, 10, 10);
            p.Holes.Add(new List<MapPoint> { new MapPoint(3, 3), new MapPoint(3, 6), new MapPoint(6, 6), new MapPoint(6, 3) });
            byte[] cells = Run(Piece(p, CityClass.Sidewalk, 0.1));
            Assert.AreEqual(100 - 9, Count(cells, ZoneCode.Sidewalk));
            Assert.AreEqual(ZoneCode.NoData, At(cells, 4, 4));
        }

        [Test]
        public void HoleShowsPieceBelow()
        {
            MapPolygon p = Rect(0, 0, 10, 10);
            p.Holes.Add(new List<MapPoint> { new MapPoint(3, 3), new MapPoint(3, 6), new MapPoint(6, 6), new MapPoint(6, 3) });
            byte[] cells = Run(Piece(Rect(0, 0, 10, 10), CityClass.Ground, 0.0, "ground"), Piece(p, CityClass.Sidewalk, 0.1));
            Assert.AreEqual(ZoneCode.Ground, At(cells, 4, 4));
            Assert.AreEqual(ZoneCode.Sidewalk, At(cells, 1, 1));
        }

        [Test]
        public void HigherTopHeightWins()
        {
            byte[] cells = Run(Piece(Rect(0, 0, 10, 10), CityClass.Sidewalk, 0.15), Piece(Rect(0, 0, 10, 10), CityClass.Street, 0.0));
            Assert.AreEqual(100, Count(cells, ZoneCode.Sidewalk));
        }

        [Test]
        public void EqualHeightGoesToClassPriority()
        {
            byte[] cells = Run(Piece(Rect(0, 0, 10, 10), CityClass.Street, 0.0), Piece(Rect(0, 0, 10, 10), CityClass.Crosswalk, 0.0, "way/9", true));
            Assert.AreEqual(100, Count(cells, ZoneCode.CrosswalkMarked));
        }

        [Test]
        public void EqualPiecesGiveTheSameCode()
        {
            byte[] cells = Run(Piece(Rect(0, 0, 10, 10), CityClass.Street, 0.0, "way/1"), Piece(Rect(0, 0, 10, 10), CityClass.Street, 0.0, "way/2"));
            Assert.AreEqual(100, Count(cells, ZoneCode.Street));
            // Same code either way: the key tie-break only matters for different codes with the same priority, which cannot occur.
            byte[] sw = Run(Piece(Rect(0, 0, 10, 10), CityClass.Sidewalk, 0.0, "way/1"), Piece(Rect(0, 0, 10, 10), CityClass.Sidewalk, 0.0, "way/2", false, "other"));
            Assert.AreEqual(100, Count(sw, ZoneCode.Sidewalk));
        }

        [Test]
        public void InputOrderDoesNotMatter()
        {
            var pieces = new List<SurfacePiece>
            {
                Piece(Rect(0, 0, 20, 20), CityClass.Ground, 0.0, "ground"),
                Piece(Rect(0, 5, 20, 12), CityClass.Street, 0.0, "way/1"),
                Piece(Rect(0, 12, 20, 15), CityClass.Sidewalk, 0.12, "way/2"),
                Piece(Rect(8, 4, 11, 16), CityClass.Crosswalk, 0.0, "way/3", true),
                Piece(Rect(2, 2, 5, 18), CityClass.Meadow, 0.0, "way/4"),
            };
            byte[] reference = ZoneRasterizer.Rasterize(pieces, null, Window);
            var rng = new System.Random(7);
            for (int i = 0; i < 10; i++)
            {
                List<SurfacePiece> shuffled = pieces.OrderBy(_ => rng.Next()).ToList();
                CollectionAssert.AreEqual(reference, ZoneRasterizer.Rasterize(shuffled, null, Window));
            }
        }

        [Test]
        public void OutsideEveryPieceIsZero()
        {
            byte[] cells = Run(Piece(Rect(2, 2, 4, 4), CityClass.Sidewalk, 0.1));
            Assert.AreEqual(400 - 4, Count(cells, ZoneCode.NoData));
            // A piece wholly outside the window changes nothing.
            byte[] far = Run(Piece(Rect(100, 100, 110, 110), CityClass.Sidewalk, 0.1));
            Assert.AreEqual(400, Count(far, ZoneCode.NoData));
        }

        [Test]
        public void PieceAcrossChunkBorderHasNoSeam()
        {
            SurfacePiece piece = Piece(Rect(5.3, 2.2, 14.7, 17.9), CityClass.Sidewalk, 0.1);
            byte[] whole = ZoneRasterizer.Rasterize(new[] { piece }, null, Window);
            // Two windows split at x = 10 and y = 10 (4 chunks of 10 x 10 cells).
            for (int cr = 0; cr < 2; cr++)
            for (int cc = 0; cc < 2; cc++)
            {
                var sub = new ZoneWindow(cc * 10, cr * 10, 1.0, 10, 10);
                byte[] part = ZoneRasterizer.Rasterize(new[] { piece }, null, sub);
                for (int r = 0; r < 10; r++)
                for (int c = 0; c < 10; c++)
                    Assert.AreEqual(whole[(cr * 10 + r) * 20 + cc * 10 + c], part[r * 10 + c], "chunk " + cr + "," + cc + " cell " + c + "," + r);
            }
        }

        [Test]
        public void MarkedCrosswalkStaysWhereItOverlapsStreet()
        {
            byte[] cells = Run(
                Piece(Rect(0, 5, 20, 12), CityClass.Street, 0.0, "way/1"),
                Piece(Rect(8, 3, 11, 14), CityClass.Crosswalk, 0.0, "way/2", true));
            for (int row = 5; row < 12; row++) { Assert.AreEqual(ZoneCode.CrosswalkMarked, At(cells, 9, row), "row " + row); }
            Assert.AreEqual(ZoneCode.Street, At(cells, 5, 8));
        }

        [Test]
        public void BuildingFootprintOverridesPieces()
        {
            MapPolygon building = Rect(4, 4, 8, 8);
            building.Holes.Add(new List<MapPoint> { new MapPoint(5, 5), new MapPoint(5, 7), new MapPoint(7, 7), new MapPoint(7, 5) });
            byte[] cells = ZoneRasterizer.Rasterize(new[] { Piece(Rect(0, 0, 20, 20), CityClass.Sidewalk, 0.1) }, new[] { building }, Window);
            Assert.AreEqual(ZoneCode.Building, At(cells, 4, 4));
            Assert.AreEqual(ZoneCode.Sidewalk, At(cells, 5, 5));
            Assert.AreEqual(12, Count(cells, ZoneCode.Building));
        }

        // ------------------------------------------------------------------ tram bed (heights from the surface generator)

        private static SurfacePiece Bed() { return Piece(Rect(0, 0, 10, 10), CityClass.Tram, SurfaceHeights.TramBed, "way/70", false, "tram"); }

        [Test]
        public void TramBed_IsCode7OnAStreetAndOnGround()
        {
            byte[] onStreet = Run(Piece(Rect(0, 0, 20, 20), CityClass.Ground, SurfaceHeights.Ground, "ground"),
                Piece(Rect(0, 0, 20, 20), CityClass.Street, SurfaceHeights.Street, "way/1", false, "street"), Bed());
            Assert.AreEqual(100, Count(onStreet, ZoneCode.Tram));
            Assert.AreEqual(ZoneCode.Street, At(onStreet, 15, 15));
            byte[] onGround = Run(Piece(Rect(0, 0, 20, 20), CityClass.Ground, SurfaceHeights.Ground, "ground"), Bed());
            Assert.AreEqual(100, Count(onGround, ZoneCode.Tram));
        }

        [Test]
        public void PedestrianSurfaces_WinOverTheBed()
        {
            byte[] walk = Run(Bed(), Piece(Rect(0, 0, 10, 10), CityClass.Sidewalk, SurfaceHeights.SlabTop, "way/2", false, "sidewalk-line"));
            Assert.AreEqual(100, Count(walk, ZoneCode.Sidewalk));
            byte[] island = Run(Bed(), Piece(Rect(0, 0, 10, 10), CityClass.TrafficIsland, SurfaceHeights.SlabTop, "way/3", false, "traffic-island"));
            Assert.AreEqual(100, Count(island, ZoneCode.TrafficIsland));
        }

        [Test]
        public void CrosswalkOverTheBed_IsCode4WhenMarkedAnd5WhenNot()
        {
            byte[] marked = Run(Bed(), Piece(Rect(0, 0, 10, 10), CityClass.Crosswalk, SurfaceHeights.Crosswalk, "way/4", true, "crossing-way"));
            Assert.AreEqual(100, Count(marked, ZoneCode.CrosswalkMarked));
            byte[] unmarked = Run(Bed(), Piece(Rect(0, 0, 10, 10), CityClass.Crosswalk, SurfaceHeights.Crosswalk, "way/5", false, "crossing-way"));
            Assert.AreEqual(100, Count(unmarked, ZoneCode.CrosswalkUnmarked));
        }

        // ------------------------------------------------------------------ cutting under a bridge deck (heights from the surface generator)

        private const double CutDepth = 5.25;

        private static byte[] CuttingZones()
        {
            // Outline x 2..18, y 2..18: floor, lowered tram bed (x 9..12) and lowered footpath (x 4..6) run through it.
            // The deck (street, y 8..12) crosses at street height; a bed and a ground piece outside the outline stay flat.
            MapPolygon ground = Rect(0, 0, 20, 20);   // the chunk ground has the outline cut out
            ground.Holes.Add(new List<MapPoint> { new MapPoint(2, 2), new MapPoint(2, 18), new MapPoint(18, 18), new MapPoint(18, 2) });
            return Run(
                Piece(ground, CityClass.Ground, SurfaceHeights.Ground, "ground", false, "chunk-ground"),
                Piece(Rect(2, 2, 18, 18), CityClass.Ground, SurfaceHeights.Ground - CutDepth, "way/9", false, "cutting-floor"),
                Piece(Rect(9, 2, 12, 18), CityClass.Tram, SurfaceHeights.TramBed - CutDepth, "way/70", false, "tram"),
                Piece(Rect(4, 2, 6, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop - CutDepth, "way/71", false, "sidewalk-line"),
                Piece(Rect(9, 0, 12, 2), CityClass.Tram, SurfaceHeights.TramBed, "way/70", false, "tram"),
                Piece(Rect(0, 8, 20, 12), CityClass.Street, SurfaceHeights.Street, "way/1", false, "street"));
        }

        [Test]
        public void CuttingUnderADeck_ZoneUnderTheDeckIsTheDecks()
        {
            byte[] cells = CuttingZones();
            Assert.AreEqual(ZoneCode.Street, At(cells, 10, 10), "tram bed under the deck");
            Assert.AreEqual(ZoneCode.Street, At(cells, 5, 10), "footpath under the deck");
            Assert.AreEqual(ZoneCode.Street, At(cells, 15, 10), "floor under the deck");
        }

        [Test]
        public void CuttingUnderADeck_OutsideTheDeckTheLoweredPieceKeepsItsOwnZone()
        {
            byte[] cells = CuttingZones();
            Assert.AreEqual(ZoneCode.Tram, At(cells, 10, 4));
            Assert.AreEqual(ZoneCode.Tram, At(cells, 10, 15));
            Assert.AreEqual(ZoneCode.Sidewalk, At(cells, 5, 4));
            Assert.AreEqual(ZoneCode.Sidewalk, At(cells, 5, 15));
            Assert.AreEqual(ZoneCode.Ground, At(cells, 15, 4), "cutting floor");
            Assert.AreEqual(ZoneCode.Tram, At(cells, 10, 1), "flat bed beyond the outline");
            Assert.AreEqual(ZoneCode.Ground, At(cells, 1, 4), "ground beyond the outline");
        }

        [Test]
        public void CuttingUnderADeck_InputOrderDoesNotMatter()
        {
            byte[] reference = CuttingZones();
            var pieces = new List<SurfacePiece>
            {
                Piece(Rect(2, 2, 18, 18), CityClass.Ground, SurfaceHeights.Ground - CutDepth, "way/9", false, "cutting-floor"),
                Piece(Rect(9, 2, 12, 18), CityClass.Tram, SurfaceHeights.TramBed - CutDepth, "way/70", false, "tram"),
                Piece(Rect(0, 8, 20, 12), CityClass.Street, SurfaceHeights.Street, "way/1", false, "street"),
            };
            var rng = new System.Random(3);
            for (int i = 0; i < 6; i++)
            {
                byte[] cells = ZoneRasterizer.Rasterize(pieces.OrderBy(_ => rng.Next()).ToList(), null, Window);
                Assert.AreEqual(ZoneCode.Street, cells[10 * Window.Width + 10]);
                Assert.AreEqual(ZoneCode.Tram, cells[4 * Window.Width + 10]);
            }
            Assert.AreEqual(ZoneCode.Street, reference[10 * Window.Width + 10]);
        }

        // ---- FindHiddenAllowed (T9) ----

        private static SurfacePiece Deck(MapPolygon polygon, string key = "way/1")
        {
            SurfacePiece d = Piece(polygon, CityClass.Street, SurfaceHeights.Street, key, false, "street");
            d.IsBridge = true;
            return d;
        }

        private static List<ZoneRasterizer.HiddenAllowedPiece> Find(params SurfacePiece[] pieces)
        {
            return ZoneRasterizer.FindHiddenAllowed(pieces, Window, ZoneCode.DefaultAllowed);
        }

        [Test]
        public void HiddenAllowed_PathUnderADeckIsReported()
        {
            // Lowered footpath x 4..6, y 2..18; deck y 8..12 over it.
            var path = Piece(Rect(4, 2, 6, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop - CutDepth, "way/71", false, "sidewalk-line");
            var list = Find(path, Deck(Rect(0, 8, 20, 12)));
            var under = list.Where(r => r.Reason == ZoneRasterizer.HiddenReason.UnderDeck).ToList();
            Assert.AreEqual(1, under.Count);
            Assert.AreEqual("way/71", under[0].Key);
            Assert.AreEqual(ZoneCode.Sidewalk, under[0].Zone);
            Assert.AreEqual(8, under[0].Cells);
            Assert.AreEqual(8.0, under[0].Area, 1e-9);
            Assert.AreEqual(32, under[0].PieceCells);
            Assert.AreEqual(4.5, under[0].X, 1e-9);
            Assert.AreEqual(8.5, under[0].Y, 1e-9);
        }

        [Test]
        public void HiddenAllowed_LoweredPathOutsideTheDeckIsReportedSeparately()
        {
            var path = Piece(Rect(4, 2, 6, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop - CutDepth, "way/71", false, "sidewalk-line");
            var list = Find(path, Deck(Rect(0, 8, 20, 12)));
            var lowered = list.Where(r => r.Reason == ZoneRasterizer.HiddenReason.Lowered).ToList();
            Assert.AreEqual(1, lowered.Count);
            Assert.AreEqual(24, lowered[0].Cells);
            Assert.AreEqual(2.5, lowered[0].Y, 1e-9);
            Assert.AreEqual(0, ZoneRasterizer.FindHiddenAllowed(new[] { path, Deck(Rect(0, 8, 20, 12)) }, Window,
                ZoneCode.DefaultAllowed, false).Count(r => r.Reason == ZoneRasterizer.HiddenReason.Lowered));
        }

        [Test]
        public void HiddenAllowed_PathBesideTheDeckIsNotReported()
        {
            var path = Piece(Rect(4, 14, 6, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop, "way/72");
            Assert.AreEqual(0, Find(path, Deck(Rect(0, 8, 20, 12))).Count);
        }

        [Test]
        public void HiddenAllowed_NormalSidewalkUnderNothingIsNotReported()
        {
            Assert.AreEqual(0, Find(Piece(Rect(4, 2, 6, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop)).Count);
        }

        [Test]
        public void HiddenAllowed_LoweredNonAllowedZoneIsNotReported()
        {
            var tram = Piece(Rect(9, 2, 12, 18), CityClass.Tram, SurfaceHeights.TramBed - CutDepth, "way/70", false, "tram");
            Assert.AreEqual(0, Find(tram, Deck(Rect(0, 8, 20, 12))).Count);
        }

        [Test]
        public void HiddenAllowed_HigherNonBridgeStreetDoesNotCount()
        {
            var path = Piece(Rect(4, 2, 6, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop, "way/72");
            var street = Piece(Rect(0, 8, 20, 12), CityClass.Street, SurfaceHeights.SlabTop + 1, "way/1");
            Assert.AreEqual(0, Find(path, street).Count);
        }

        [Test]
        public void HiddenAllowed_InputOrderDoesNotMatter()
        {
            var pieces = new List<SurfacePiece>
            {
                Piece(Rect(4, 2, 6, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop - CutDepth, "way/71", false, "sidewalk-line"),
                Piece(Rect(14, 2, 16, 18), CityClass.Sidewalk, SurfaceHeights.SlabTop - CutDepth, "way/73", false, "sidewalk-line"),
                Piece(Rect(9, 2, 12, 18), CityClass.Tram, SurfaceHeights.TramBed - CutDepth, "way/70", false, "tram"),
                Deck(Rect(0, 8, 20, 12)),
            };
            var reference = ZoneRasterizer.FindHiddenAllowed(pieces, Window, ZoneCode.DefaultAllowed);
            Assert.AreEqual(4, reference.Count);
            var rng = new System.Random(5);
            for (int i = 0; i < 6; i++)
            {
                var again = ZoneRasterizer.FindHiddenAllowed(pieces.OrderBy(_ => rng.Next()).ToList(), Window, ZoneCode.DefaultAllowed);
                Assert.AreEqual(reference.Count, again.Count);
                for (int k = 0; k < reference.Count; k++)
                {
                    Assert.AreEqual(reference[k].Key, again[k].Key);
                    Assert.AreEqual(reference[k].Reason, again[k].Reason);
                    Assert.AreEqual(reference[k].Cells, again[k].Cells);
                    Assert.AreEqual(reference[k].X, again[k].X);
                    Assert.AreEqual(reference[k].Y, again[k].Y);
                }
            }
        }
    }
}
