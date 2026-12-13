namespace DeliveryBot.CitySurfaces
{
    /// <summary>Material tiling factors so the generated patterns have a realistic world scale.</summary>
    public static class SurfaceTiling
    {
        /// <summary>World size in metres that one paving texture covers (8 x 16 bricks of 0.2 x 0.1 m).</summary>
        public const float PavingTileWorldSize = 1.6f;

        /// <summary>World size in metres that one cobblestone texture covers (8 x 8 setts of about 0.1 m).</summary>
        public const float CobblestoneTileWorldSize = 0.8f;

        /// <summary>World size in metres that one concrete slab texture covers (2 x 2 slabs of 1.5 m).</summary>
        public const float ConcreteSlabTileWorldSize = 3f;

        /// <summary>World size in metres that one asphalt texture covers.</summary>
        public const float AsphaltTileWorldSize = 3f;

        /// <summary>Unity's built-in Plane spans 10 units, scaled to 100 m in the city.</summary>
        public const float StreetPlaneSize = 100f;

        /// <summary>Top face of a city block in metres.</summary>
        public const float BlockTopSize = 44.75f;

        /// <summary>Number of texture repeats needed to cover a surface of surfaceSize metres.</summary>
        public static float TilingFor(float surfaceSize, float tileWorldSize)
        {
            return tileWorldSize > 0f ? surfaceSize / tileWorldSize : 1f;
        }
    }
}
