using NUnit.Framework;

namespace DeliveryBot.CitySurfaces.Tests
{
    public class SurfaceTilingTests
    {
        [Test]
        public void Street_plane_asphalt_tiling_is_33_33()
        {
            Assert.AreEqual(100f / 3f, SurfaceTiling.TilingFor(SurfaceTiling.StreetPlaneSize, SurfaceTiling.AsphaltTileWorldSize), 1e-3f);
        }

        [Test]
        public void Block_top_concrete_slab_tiling_is_about_14_92()
        {
            Assert.AreEqual(44.75f / 3f, SurfaceTiling.TilingFor(SurfaceTiling.BlockTopSize, SurfaceTiling.ConcreteSlabTileWorldSize), 1e-3f);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void Non_positive_tile_size_gives_one(float tileWorldSize)
        {
            Assert.AreEqual(1f, SurfaceTiling.TilingFor(50f, tileWorldSize));
        }
    }
}
