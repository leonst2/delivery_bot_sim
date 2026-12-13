using NUnit.Framework;

namespace DeliveryBot.CitySurfaces.Tests
{
    public class SurfaceTilingTests
    {
        [Test]
        public void Street_plane_cobblestone_tiling_is_125()
        {
            Assert.AreEqual(125f, SurfaceTiling.TilingFor(SurfaceTiling.StreetPlaneSize, SurfaceTiling.CobblestoneTileWorldSize), 1e-3f);
        }

        [Test]
        public void Block_top_paving_tiling_is_about_27_97()
        {
            Assert.AreEqual(27.96875f, SurfaceTiling.TilingFor(SurfaceTiling.BlockTopSize, SurfaceTiling.PavingTileWorldSize), 1e-3f);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void Non_positive_tile_size_gives_one(float tileWorldSize)
        {
            Assert.AreEqual(1f, SurfaceTiling.TilingFor(50f, tileWorldSize));
        }
    }
}
