using System.Linq;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class ZoneDownsamplerTests
    {
        private static byte[] Run(byte[] cells, int w, int h, int factor, out int cw, out int ch)
        {
            return ZoneDownsampler.Downsample(cells, w, h, factor, out cw, out ch);
        }

        [Test]
        public void NarrowCrosswalkStaysConnectedBand()
        {
            // 5 cm cells: a 6 m street (120 rows) with sidewalks 2 m each side; a 2 m (40 col) crosswalk at cols 100..139.
            const int w = 300, h = 160;
            var cells = new byte[w * h];
            for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
            {
                byte code = r < 20 || r >= 140 ? ZoneCode.Sidewalk : ZoneCode.Street;
                if (code == ZoneCode.Street && c >= 102 && c < 142) { code = ZoneCode.CrosswalkMarked; } // not aligned to the blocks
                cells[r * w + c] = code;
            }
            byte[] coarse = Run(cells, w, h, 5, out int cw, out int ch);
            Assert.AreEqual(60, cw);
            Assert.AreEqual(32, ch);
            // Some column is allowed in every coarse row: the band connects the sidewalks.
            for (int r = 0; r < ch; r++)
            {
                int allowed = 0;
                for (int c = 0; c < cw; c++) { if (ZoneCode.IsAllowed(coarse[r * cw + c]) && (r >= 4 && r < 28)) { allowed++; } }
                if (r >= 4 && r < 28) { Assert.GreaterOrEqual(allowed, 7, "row " + r); }
            }
        }

        [Test]
        public void OneAllowedCellOpensTheBlock()
        {
            var cells = Enumerable.Repeat(ZoneCode.Street, 25).ToArray();
            cells[13] = ZoneCode.Sidewalk;
            byte[] coarse = Run(cells, 5, 5, 5, out _, out _);
            Assert.AreEqual(new[] { ZoneCode.Sidewalk }, coarse);
        }

        [Test]
        public void TwoAllowedCodesPickThePriorityOne()
        {
            var cells = Enumerable.Repeat(ZoneCode.Street, 25).ToArray();
            cells[0] = ZoneCode.Sidewalk;
            cells[1] = ZoneCode.Sidewalk;
            cells[24] = ZoneCode.CrosswalkMarked;
            Assert.AreEqual(new[] { ZoneCode.CrosswalkMarked }, Run(cells, 5, 5, 5, out _, out _));
        }

        [Test]
        public void AllForbiddenTakesMajorityWithLowerCodeTieBreak()
        {
            var cells = Enumerable.Repeat(ZoneCode.Street, 25).ToArray();
            for (int i = 0; i < 12; i++) { cells[i] = ZoneCode.Meadow; }
            cells[12] = ZoneCode.Ground;
            Assert.AreEqual(new[] { ZoneCode.Street }, Run(cells, 5, 5, 5, out _, out _)); // 12 street, 12 meadow, 1 ground: tie, lower code
            cells[12] = ZoneCode.Meadow;
            Assert.AreEqual(new[] { ZoneCode.Meadow }, Run(cells, 5, 5, 5, out _, out _));
        }

        [Test]
        public void ZerosStayZeroAndDoNotVote()
        {
            var cells = new byte[25];
            Assert.AreEqual(new byte[] { 0 }, Run(cells, 5, 5, 5, out _, out _));
            cells[7] = ZoneCode.Water;
            Assert.AreEqual(new[] { ZoneCode.Water }, Run(cells, 5, 5, 5, out _, out _));
        }

        [Test]
        public void PartialBlockAtTheEdgeIsEvaluatedOverExistingCells()
        {
            // 7 x 6 grid, factor 5: coarse 2 x 2; the partial blocks use the cells that exist.
            var cells = new byte[7 * 6];
            cells[0 * 7 + 6] = ZoneCode.Sidewalk; // block (1, 0)
            cells[5 * 7 + 6] = ZoneCode.Street;   // block (1, 1), one row only
            byte[] coarse = Run(cells, 7, 6, 5, out int cw, out int ch);
            Assert.AreEqual(2, cw);
            Assert.AreEqual(2, ch);
            Assert.AreEqual(new byte[] { 0, ZoneCode.Sidewalk, 0, ZoneCode.Street }, coarse);
        }
    }
}
