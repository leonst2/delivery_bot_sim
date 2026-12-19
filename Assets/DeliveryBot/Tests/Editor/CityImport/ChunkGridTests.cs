using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class ChunkGridTests
    {
        private const string AreaJson = "{\"city\":\"augsburg\",\"bbox\":{\"south\":48.35765152070968,\"west\":10.89730455771246,"
            + "\"north\":48.360250266915216,\"east\":10.905677519162737},\"origin\":{\"lat\":48.35895,\"lon\":10.90149}}";

        [Test]
        public void NegativeCoordinates_GetFloorIndices()
        {
            var grid = new ChunkGrid(new MapRect(-120, -30, 80, 20));
            Assert.AreEqual(-3, grid.MinCol);
            Assert.AreEqual(-1, grid.MinRow);
            Assert.AreEqual(5, grid.Cols);
            Assert.AreEqual(2, grid.Rows);
            Assert.AreEqual(10, grid.Count);
            Assert.AreEqual(-3, ChunkGrid.FloorIndex(-120));
            Assert.AreEqual(-1, ChunkGrid.FloorIndex(-0.001));
            Assert.AreEqual(0, ChunkGrid.FloorIndex(0));
            Assert.AreEqual(-2, ChunkGrid.CeilIndex(-100.5));
        }

        [Test]
        public void ChunkOf_UsesRelativeIndicesAndClampsOutside()
        {
            var grid = new ChunkGrid(new MapRect(-120, -30, 80, 20));
            grid.ChunkOf(-1, -1, out int row, out int col);
            Assert.AreEqual(0, row);
            Assert.AreEqual(2, col);
            grid.ChunkOf(0.5, 0.5, out row, out col);
            Assert.AreEqual(1, row);
            Assert.AreEqual(3, col);
            grid.ChunkOf(-5000, 5000, out row, out col);
            Assert.AreEqual(1, row);
            Assert.AreEqual(0, col);
        }

        [Test]
        public void ExactMultiplesOf50_DoNotAddAChunk()
        {
            var grid = new ChunkGrid(new MapRect(0, 0, 100, 100));
            Assert.AreEqual(2, grid.Cols);
            Assert.AreEqual(2, grid.Rows);
            var shifted = new ChunkGrid(new MapRect(50, -50, 100, 0));
            Assert.AreEqual(1, shifted.MinCol);
            Assert.AreEqual(-1, shifted.MinRow);
            Assert.AreEqual(1, shifted.Cols);
            Assert.AreEqual(1, shifted.Rows);
        }

        [Test]
        public void PointOnChunkBorder_BelongsToTheUpperChunk()
        {
            var grid = new ChunkGrid(new MapRect(0, 0, 100, 100));
            grid.ChunkOf(50, 50, out int row, out int col);
            Assert.AreEqual(1, row);
            Assert.AreEqual(1, col);
            grid.ChunkOf(49.999, 49.999, out row, out col);
            Assert.AreEqual(0, row);
            Assert.AreEqual(0, col);
        }

        [Test]
        public void DegenerateSection_HasOneChunk()
        {
            var grid = new ChunkGrid(new MapRect(10, 10, 10, 10));
            Assert.AreEqual(1, grid.Cols);
            Assert.AreEqual(1, grid.Rows);
        }

        [Test]
        public void ChunkBounds_AreFullCells_ClippedBoundsAreCutToTheSection()
        {
            var grid = new ChunkGrid(new MapRect(-120, -30, 80, 20));
            MapRect full = grid.ChunkBounds(0, 0);
            Assert.AreEqual(-150, full.MinX);
            Assert.AreEqual(-50, full.MinY);
            Assert.AreEqual(-100, full.MaxX);
            Assert.AreEqual(0, full.MaxY);

            MapRect clipped = grid.ClippedBounds(0, 0);
            Assert.AreEqual(-120, clipped.MinX);
            Assert.AreEqual(-30, clipped.MinY);
            Assert.AreEqual(-100, clipped.MaxX);
            Assert.AreEqual(0, clipped.MaxY);

            // Inner chunk: unchanged. Last chunk: cut at the north-east corner.
            Assert.AreEqual(50, grid.ClippedBounds(1, 3).Width);
            MapRect last = grid.ClippedBounds(1, 4);
            Assert.AreEqual(50, last.MinX);
            Assert.AreEqual(80, last.MaxX);
            Assert.AreEqual(0, last.MinY);
            Assert.AreEqual(20, last.MaxY);
        }

        [Test]
        public void ClippedBounds_TileTheSectionExactly()
        {
            var grid = new ChunkGrid(new MapRect(-120, -30, 80, 20));
            double sum = 0;
            for (int r = 0; r < grid.Rows; r++)
            {
                for (int c = 0; c < grid.Cols; c++)
                {
                    sum += grid.ClippedBounds(r, c).Width * grid.ClippedBounds(r, c).Height;
                }
            }
            Assert.AreEqual(200.0 * 50.0, sum, 1e-9);
        }

        [Test]
        public void Names_AreZeroPaddedAndRoundTrip()
        {
            Assert.AreEqual("r00_c00", ChunkGrid.Name(0, 0));
            Assert.AreEqual("r03_c12", ChunkGrid.Name(3, 12));
            Assert.AreEqual("r123_c04", ChunkGrid.Name(123, 4));
            foreach (int row in new[] { 0, 5, 9, 10, 99, 100 })
            {
                foreach (int col in new[] { 0, 1, 13, 99, 250 })
                {
                    Assert.IsTrue(ChunkGrid.TryParseName(ChunkGrid.Name(row, col), out int r, out int c), ChunkGrid.Name(row, col));
                    Assert.AreEqual(row, r);
                    Assert.AreEqual(col, c);
                }
            }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("r01_c")]
        [TestCase("r01_c-1")]
        [TestCase("r-1_c02")]
        [TestCase("x01_c02")]
        [TestCase("r01c02")]
        [TestCase("r_c001")]
        [TestCase("r01_cxx")]
        [TestCase("rAB_c01")]
        [TestCase(" r01_c02")]
        [TestCase("r01_c02 ")]
        [TestCase("r01_c+2")]
        public void BadNames_AreRejected(string name)
        {
            Assert.IsFalse(ChunkGrid.TryParseName(name, out int row, out int col));
        }

        [Test]
        public void FromArea_RealSection_HasSixRowsAndFourteenColumns()
        {
            AreaDefinition area = AreaDefinition.Parse(AreaJson);
            var projection = new GeoProjection(area.OriginLat, area.OriginLon);
            ChunkGrid grid = ChunkGrid.FromArea(area, projection);
            Assert.AreEqual(6, grid.Rows);
            Assert.AreEqual(14, grid.Cols);
            Assert.AreEqual(84, grid.Count);

            // The section is about 620 x 290 m.
            Assert.AreEqual(620, grid.Section.Width, 15);
            Assert.AreEqual(290, grid.Section.Height, 15);
            Assert.AreEqual(grid.Section.MinX, grid.ClippedBounds(0, 0).MinX, 1e-9);
            Assert.AreEqual(grid.Section.MaxY, grid.ClippedBounds(grid.Rows - 1, grid.Cols - 1).MaxY, 1e-9);
        }
    }
}
