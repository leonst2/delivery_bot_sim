using UnityEngine;

namespace DeliveryBot.CitySurfaces
{
    /// <summary>Generated pixel data of one tileable surface. Row 0 is the bottom row (Unity texture order).</summary>
    public sealed class SurfaceTexture
    {
        public int Size;
        /// <summary>Height field in 0..1 (joints low, stone faces high).</summary>
        public float[] Height;
        public Color32[] Albedo;
        /// <summary>Unit tangent-space normals (x right, y up in texture space, z out of the surface).</summary>
        public Vector3[] Normals;
        /// <summary>Normals encoded as RGB (n * 0.5 + 0.5), ready for a normal map texture.</summary>
        public Color32[] NormalMap;
    }

    /// <summary>
    /// Deterministic, seamlessly tileable surface patterns. Same size and seed always give the same bytes.
    /// Both patterns wrap around at the edges, so repeating the texture shows no seams.
    /// </summary>
    public static class SurfacePatterns
    {
        private const float SlabNormalStrength = 0.8f;      // nearly flat faces, joints as shallow grooves
        private const float AsphaltNormalStrength = 0.5f;   // only the fine grain shows

        public const int SlabDefaultSize = 1024;
        public const int AsphaltDefaultSize = 512;
        private const int SlabsPerSide = 2;                 // 2 x 2 slabs of 1.5 m per 3 m tile

        /// <summary>
        /// Large light-grey concrete slabs (2 x 2 per tile, 1.5 m each over a 3 m tile) with thin dark joints, per-slab tone,
        /// fine grain and faint stains. Nearly flat: the normals only show the joints as shallow grooves. size should be even.
        /// </summary>
        public static SurfaceTexture GenerateConcreteSlabs(int size = SlabDefaultSize, int seed = 1)
        {
            var tex = new SurfaceTexture { Size = size };
            tex.Height = new float[size * size];
            tex.Albedo = new Color32[size * size];

            float slab = size / (float)SlabsPerSide;
            float jointPx = size * (0.01f / 3f);           // ~1 cm joint over a 3 m tile
            float jointHalf = jointPx * 0.5f;
            float bevel = Mathf.Max(1f, jointPx * 0.5f);
            var joint = new Color(0.30f, 0.29f, 0.28f);

            for (int y = 0; y < size; y++)
            {
                int row = Mathf.Min((int)(y / slab), SlabsPerSide - 1);
                float vy = y + 0.5f - row * slab;
                for (int x = 0; x < size; x++)
                {
                    int col = Mathf.Min((int)(x / slab), SlabsPerSide - 1);
                    float ux = x + 0.5f - col * slab;
                    float edge = Mathf.Min(Mathf.Min(ux, slab - ux), Mathf.Min(vy, slab - vy));
                    float h = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - jointHalf) / bevel));

                    float slabTone = 1f + 0.08f * (Hash01(col, row, seed + 3) - 0.5f);        // +-4 %
                    float grain = 1f + 0.06f * (Hash01(x, y, seed + 11) - 0.5f);               // +-3 %
                    float mid = 1f + 0.04f * (ValueNoise(x, y, size, 32, seed + 17) - 0.5f);   // +-2 %
                    float stain = 1f - 0.05f * Mathf.SmoothStep(0.55f, 0.95f, ValueNoise(x, y, size, 6, seed + 23));
                    float slow = 1f + 0.04f * (ValueNoise(x, y, size, 3, seed + 29) - 0.5f);

                    var face = Shade(new Color(0.74f, 0.72f, 0.69f), slabTone * grain * mid * stain * slow);

                    float bump = 0.01f * (Hash01(x, y, seed + 37) - 0.5f) + 0.02f * (ValueNoise(x, y, size, 16, seed + 41) - 0.5f);
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(0.3f + 0.55f * h + bump * h);
                    tex.Albedo[i] = Color.Lerp(joint, face, h);
                }
            }
            FinishNormals(tex, SlabNormalStrength);
            return tex;
        }

        /// <summary>
        /// One continuous dark-grey asphalt surface: fine light and dark aggregate grains, soft low-frequency tone patches and a
        /// small height unevenness. No joints or cells. Every noise layer has an integer period dividing the tile, so it wraps.
        /// </summary>
        public static SurfaceTexture GenerateAsphalt(int size = AsphaltDefaultSize, int seed = 1)
        {
            var tex = new SurfaceTexture { Size = size };
            tex.Height = new float[size * size];
            tex.Albedo = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float patch = ValueNoise(x, y, size, 3, seed + 5) * 0.55f + ValueNoise(x, y, size, 8, seed + 9) * 0.45f;
                    float tone = 1f + 0.22f * (patch - 0.5f);                                    // +-5.5 %
                    float fine = 1f + 0.16f * (ValueNoise(x, y, size, size / 4, seed + 13) - 0.5f);
                    float g = Hash01(x, y, seed + 19);
                    float grain = 1f + 0.22f * (g - 0.5f);

                    var c = Shade(new Color(0.245f, 0.248f, 0.255f), tone * fine * grain);
                    float speck = Hash01(x, y, seed + 43);
                    if (speck > 0.965f) c = Color.Lerp(c, new Color(0.55f, 0.55f, 0.56f, 1f), 0.45f + 0.4f * Hash01(x, y, seed + 47));
                    else if (speck < 0.03f) c = Shade(c, 0.6f);

                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(0.5f + 0.10f * (patch - 0.5f) + 0.10f * (g - 0.5f)
                        + (speck > 0.965f ? 0.06f : 0f));
                    tex.Albedo[i] = c;
                }
            }
            FinishNormals(tex, AsphaltNormalStrength);
            return tex;
        }

        public const int SettDefaultSize = 512;
        public const int GrassDefaultSize = 256;
        public const int GroundDefaultSize = 256;
        public const int WaterDefaultSize = 256;
        public const int FacadeDefaultSize = 256;
        public const int RoofDefaultSize = 256;
        private const int SettRows = 16;                    // 16 rows of ~12.5 cm stones over a 2 m tile

        private static SurfaceTexture NewTexture(int size)
        {
            return new SurfaceTexture { Size = size, Height = new float[size * size], Albedo = new Color32[size * size] };
        }

        /// <summary>
        /// Small granite setts in offset rows (16 rows over the 2 m tile) with dark joints, per-stone tone and domed tops.
        /// size must be a multiple of 16. Wraps: the row count is even, so the half-stone offset of odd rows closes.
        /// </summary>
        public static SurfaceTexture GenerateSett(int size = SettDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            float rowH = size / (float)SettRows;
            int cols = SettRows;                            // roughly square stones
            float colW = size / (float)cols;
            float jointHalf = Mathf.Max(0.75f, rowH * 0.07f);
            float bevel = Mathf.Max(1f, rowH * 0.25f);
            var joint = new Color(0.20f, 0.19f, 0.18f);
            for (int y = 0; y < size; y++)
            {
                int row = Mathf.Min((int)(y / rowH), SettRows - 1);
                float vy = y + 0.5f - row * rowH;
                float offset = (row & 1) == 1 ? colW * 0.5f : 0f;
                for (int x = 0; x < size; x++)
                {
                    float xs = (x + 0.5f + offset) % size;
                    int col = Mathf.Min((int)(xs / colW), cols - 1);
                    float ux = xs - col * colW;
                    float edge = Mathf.Min(Mathf.Min(ux, colW - ux), Mathf.Min(vy, rowH - vy));
                    float h = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - jointHalf) / bevel));
                    float stoneTone = 1f + 0.30f * (Hash01(col, row, seed + 3) - 0.5f);
                    float grain = 1f + 0.10f * (Hash01(x, y, seed + 11) - 0.5f);
                    float slow = 1f + 0.08f * (ValueNoise(x, y, size, 4, seed + 17) - 0.5f);
                    var face = Shade(Hash01(col, row, seed + 5) > 0.7f ? new Color(0.50f, 0.45f, 0.42f) : new Color(0.52f, 0.52f, 0.51f),
                        stoneTone * grain * slow);
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(0.15f + 0.8f * h);
                    tex.Albedo[i] = Color.Lerp(joint, face, h);
                }
            }
            FinishNormals(tex, 0.8f);
            return tex;
        }

        /// <summary>Mown grass: green blades as fine noise plus soft lighter and darker patches. Very low relief.</summary>
        public static SurfaceTexture GenerateGrass(int size = GrassDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float patch = ValueNoise(x, y, size, 4, seed + 5) * 0.6f + ValueNoise(x, y, size, 16, seed + 9) * 0.4f;
                    float blade = Hash01(x, y, seed + 13);
                    float tone = 1f + 0.35f * (patch - 0.5f);
                    var c = Shade(new Color(0.24f, 0.40f, 0.14f), tone * (1f + 0.30f * (blade - 0.5f)));
                    c = Color.Lerp(c, new Color(0.45f, 0.50f, 0.20f, 1f), 0.25f * ValueNoise(x, y, size, 8, seed + 21));
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(0.5f + 0.4f * (blade - 0.5f) + 0.2f * (patch - 0.5f));
                    tex.Albedo[i] = c;
                }
            }
            FinishNormals(tex, 0.4f);
            return tex;
        }

        /// <summary>Compacted ground / fine gravel: brown-grey with light and dark pebbles and soft tone patches.</summary>
        public static SurfaceTexture GenerateGround(int size = GroundDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float patch = ValueNoise(x, y, size, 4, seed + 5) * 0.5f + ValueNoise(x, y, size, 12, seed + 9) * 0.5f;
                    float g = Hash01(x, y, seed + 13);
                    var c = Shade(new Color(0.48f, 0.42f, 0.34f), (1f + 0.30f * (patch - 0.5f)) * (1f + 0.25f * (g - 0.5f)));
                    float speck = Hash01(x, y, seed + 43);
                    if (speck > 0.94f) c = Color.Lerp(c, new Color(0.70f, 0.67f, 0.62f, 1f), 0.6f);
                    else if (speck < 0.04f) c = Shade(c, 0.55f);
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(0.4f + 0.3f * (g - 0.5f) + (speck > 0.94f ? 0.25f : 0f));
                    tex.Albedo[i] = c;
                }
            }
            FinishNormals(tex, 0.6f);
            return tex;
        }

        /// <summary>Dark blue-green water with broad ripples. Visual only (the water has no collider).</summary>
        public static SurfaceTexture GenerateWater(int size = WaterDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float ripple = ValueNoise(x, y, size, 8, seed + 5) * 0.6f + ValueNoise(x, y, size, 32, seed + 9) * 0.4f;
                    var c = Color.Lerp(new Color(0.10f, 0.25f, 0.33f), new Color(0.20f, 0.40f, 0.48f), ripple);
                    int i = y * size + x;
                    tex.Height[i] = ripple;
                    tex.Albedo[i] = new Color(c.r, c.g, c.b, 1f);
                }
            }
            FinishNormals(tex, 0.5f);
            return tex;
        }

        /// <summary>Light plaster facade: warm off-white with faint storey bands (4 per tile) and stains.</summary>
        public static SurfaceTexture GenerateFacade(int size = FacadeDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            float band = size / 4f;
            for (int y = 0; y < size; y++)
            {
                float by = (y % band) / band;
                float line = by < 0.02f ? 0.88f : 1f;
                for (int x = 0; x < size; x++)
                {
                    float grain = 1f + 0.08f * (Hash01(x, y, seed + 11) - 0.5f);
                    float stain = 1f - 0.12f * Mathf.SmoothStep(0.5f, 0.95f, ValueNoise(x, y, size, 5, seed + 23));
                    float slow = 1f + 0.06f * (ValueNoise(x, y, size, 3, seed + 29) - 0.5f);
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(0.5f * line + 0.1f * (Hash01(x, y, seed + 37) - 0.5f));
                    tex.Albedo[i] = Shade(new Color(0.80f, 0.76f, 0.68f), line * grain * stain * slow);
                }
            }
            FinishNormals(tex, 0.4f);
            return tex;
        }

        /// <summary>Red-brown roof tiles in 8 rows per tile, per-tile tone, darker gaps between the rows.</summary>
        public static SurfaceTexture GenerateRoof(int size = RoofDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            const int rows = 8;
            float rowH = size / (float)rows;
            float colW = size / 8f;
            for (int y = 0; y < size; y++)
            {
                int row = Mathf.Min((int)(y / rowH), rows - 1);
                float vy = (y + 0.5f) / rowH - row;
                float offset = (row & 1) == 1 ? colW * 0.5f : 0f;
                for (int x = 0; x < size; x++)
                {
                    float xs = (x + 0.5f + offset) % size;
                    int col = Mathf.Min((int)(xs / colW), 7);
                    float ux = xs / colW - col;
                    float gap = Mathf.Min(Mathf.Min(ux, 1f - ux) * 4f, vy * 3f);
                    float h = Mathf.Clamp01(gap);
                    float tone = 1f + 0.25f * (Hash01(col, row, seed + 3) - 0.5f);
                    float grain = 1f + 0.08f * (Hash01(x, y, seed + 11) - 0.5f);
                    int i = y * size + x;
                    tex.Height[i] = 0.2f + 0.7f * h * (0.6f + 0.4f * vy);
                    tex.Albedo[i] = Shade(new Color(0.46f, 0.22f, 0.17f), (0.5f + 0.5f * h) * tone * grain);
                }
            }
            FinishNormals(tex, 0.7f);
            return tex;
        }

        public const int TramBodyDefaultSize = 512;
        public const int TramRoofDefaultSize = 256;
        public const int TramBedDefaultSize = 256;
        public const int RailDefaultSize = 128;

        /// <summary>
        /// One tram module side (u = along the module, v = floor to roof). Generic two-tone design: dark lower skirt, light body, a
        /// coloured livery stripe, a dark window band with thin frames and two door panels with seams. Every feature is horizontally
        /// periodic and keeps clear of the left and right edges, so abutting modules read as one vehicle.
        /// </summary>
        public static SurfaceTexture GenerateTramBody(int size = TramBodyDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    Color baseCol;
                    float h = 0.5f;
                    if (v < 0.13f)
                    {
                        baseCol = new Color(0.16f, 0.17f, 0.19f);                       // dark skirt
                        h = 0.45f;
                    }
                    else if (v < 0.36f)
                    {
                        baseCol = new Color(0.86f, 0.87f, 0.86f);                       // light lower body
                    }
                    else if (v < 0.42f)
                    {
                        baseCol = new Color(0.12f, 0.38f, 0.62f);                       // livery stripe
                    }
                    else if (v < 0.47f)
                    {
                        baseCol = new Color(0.86f, 0.87f, 0.86f);
                    }
                    else if (v < 0.75f)
                    {
                        // window band: dark glass, frames every 1/8 of the module
                        float cell = (u * 8f) % 1f;
                        bool frame = cell < 0.05f || cell > 0.95f;
                        baseCol = frame ? new Color(0.30f, 0.31f, 0.33f) : new Color(0.07f, 0.10f, 0.14f);
                        h = frame ? 0.55f : 0.42f;
                        if (!frame)
                        {
                            float refl = Mathf.Clamp01((v - 0.47f) / 0.28f);
                            baseCol = Color.Lerp(baseCol, new Color(0.17f, 0.24f, 0.31f), refl * 0.5f);
                        }
                    }
                    else
                    {
                        baseCol = new Color(0.90f, 0.91f, 0.90f);                       // upper body towards the roof
                    }

                    // two door panels with vertical seams (centres at u = 0.25 and 0.75)
                    float seam = 1f;
                    if (v > 0.13f && v < 0.75f)
                    {
                        float du = Mathf.Abs(((u * 2f) % 1f) - 0.5f);                   // 0 at door centre, periodic
                        if (du < 0.16f)
                        {
                            if (Mathf.Abs(du - 0.16f) < 0.006f) { seam = 0.55f; h = 0.3f; }
                            else if (v > 0.47f) baseCol = Color.Lerp(baseCol, new Color(0.10f, 0.14f, 0.18f), 0.4f);
                        }
                    }
                    // horizontal panel seams
                    if (Mathf.Abs(v - 0.80f) < 0.004f || Mathf.Abs(v - 0.125f) < 0.003f) { seam *= 0.7f; h = 0.35f; }

                    float grain = 1f + 0.05f * (Hash01(x, y, seed + 11) - 0.5f);
                    float grime = 1f - 0.18f * (1f - v) * Mathf.SmoothStep(0.35f, 0.9f, ValueNoise(x, y, size, 8, seed + 23));
                    float slow = 1f + 0.05f * (ValueNoise(x, y, size, 4, seed + 31) - 0.5f);
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(h + 0.03f * (Hash01(x, y, seed + 37) - 0.5f));
                    tex.Albedo[i] = Shade(baseCol, seam * grain * grime * slow);
                }
            }
            FinishNormals(tex, 0.35f);
            return tex;
        }

        /// <summary>Pale roof sheet: panel seams (4 x 4 per tile) with a few darker vent patches and light grime. Wraps both ways.</summary>
        public static SurfaceTexture GenerateTramRoof(int size = TramRoofDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            float cell = size / 4f;
            for (int y = 0; y < size; y++)
            {
                float fy = (y + 0.5f) % cell / cell;
                int cy = Mathf.Min((int)(y / cell), 3);
                for (int x = 0; x < size; x++)
                {
                    float fx = (x + 0.5f) % cell / cell;
                    int cx = Mathf.Min((int)(x / cell), 3);
                    float edge = Mathf.Min(Mathf.Min(fx, 1f - fx), Mathf.Min(fy, 1f - fy));
                    float tone = 1f + 0.06f * (Hash01(cx, cy, seed + 3) - 0.5f);
                    var c = Shade(new Color(0.72f, 0.74f, 0.75f), tone);
                    float h = 0.5f;
                    if (Hash01(cx, cy, seed + 7) > 0.7f && fx > 0.3f && fx < 0.7f && fy > 0.3f && fy < 0.7f)
                    {
                        c = Shade(c, 0.6f);                                             // vent
                        h = 0.7f;
                    }
                    if (edge < 0.012f) { c = Shade(c, 0.7f); h = 0.3f; }
                    float grain = 1f + 0.06f * (Hash01(x, y, seed + 11) - 0.5f);
                    float grime = 1f - 0.12f * Mathf.SmoothStep(0.5f, 0.95f, ValueNoise(x, y, size, 5, seed + 23));
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(h + 0.04f * (Hash01(x, y, seed + 37) - 0.5f));
                    tex.Albedo[i] = Shade(c, grain * grime);
                }
            }
            FinishNormals(tex, 0.4f);
            return tex;
        }

        /// <summary>
        /// Worn dark concrete panel for the tram bed: fine grain, soft tone patches and one shallow expansion joint cross. No directional
        /// features (the bed UVs follow the world axes). Slightly warmer and darker than the road asphalt. Wraps both ways.
        /// </summary>
        public static SurfaceTexture GenerateTramBed(int size = TramBedDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            int j = Mathf.Max(1, size / 128);
            int mid = size / 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float patch = ValueNoise(x, y, size, 3, seed + 5) * 0.55f + ValueNoise(x, y, size, 8, seed + 9) * 0.45f;
                    float tone = 1f + 0.26f * (patch - 0.5f);
                    float fine = 1f + 0.14f * (ValueNoise(x, y, size, size / 4, seed + 13) - 0.5f);
                    float g = Hash01(x, y, seed + 19);
                    float grain = 1f + 0.20f * (g - 0.5f);
                    var c = Shade(new Color(0.190f, 0.178f, 0.170f), tone * fine * grain);
                    float speck = Hash01(x, y, seed + 43);
                    if (speck > 0.97f) c = Color.Lerp(c, new Color(0.42f, 0.40f, 0.38f), 0.4f + 0.4f * Hash01(x, y, seed + 47));
                    float h = 0.5f + 0.10f * (patch - 0.5f) + 0.10f * (g - 0.5f);
                    if ((x >= mid && x < mid + j) || (y >= mid && y < mid + j))
                    {
                        c = Shade(c, 0.7f);
                        h -= 0.15f;
                    }
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(h);
                    tex.Albedo[i] = c;
                }
            }
            FinishNormals(tex, 0.5f);
            return tex;
        }

        /// <summary>Isotropic worn steel for the rails: fine grain, light wear and a faint rust hint. Wraps both ways.</summary>
        public static SurfaceTexture GenerateRail(int size = RailDefaultSize, int seed = 1)
        {
            var tex = NewTexture(size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float wear = ValueNoise(x, y, size, 4, seed + 5);
                    float fine = Hash01(x, y, seed + 13);
                    float rust = Mathf.SmoothStep(0.62f, 0.9f, ValueNoise(x, y, size, 8, seed + 17));
                    var steel = Shade(new Color(0.50f, 0.52f, 0.55f), 1f + 0.25f * (wear - 0.5f) + 0.12f * (fine - 0.5f));
                    var c = Color.Lerp(steel, new Color(0.36f, 0.22f, 0.15f), rust * 0.35f);
                    int i = y * size + x;
                    tex.Height[i] = Mathf.Clamp01(0.5f + 0.1f * (fine - 0.5f) + 0.1f * (wear - 0.5f));
                    tex.Albedo[i] = c;
                }
            }
            FinishNormals(tex, 0.3f);
            return tex;
        }

        /// <summary>Wrapped value noise in 0..1: period lattice cells per tile (must divide into the tile), smooth interpolation.</summary>
        private static float ValueNoise(int x, int y, int size, int period, int seed)
        {
            float fx = (x + 0.5f) / size * period;
            float fy = (y + 0.5f) / size * period;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = Mathf.SmoothStep(0f, 1f, fx - x0), ty = Mathf.SmoothStep(0f, 1f, fy - y0);
            int xa = Wrap(x0, period), xb = Wrap(x0 + 1, period);
            int ya = Wrap(y0, period), yb = Wrap(y0 + 1, period);
            float a = Mathf.Lerp(Hash01(xa, ya, seed), Hash01(xb, ya, seed), tx);
            float b = Mathf.Lerp(Hash01(xa, yb, seed), Hash01(xb, yb, seed), tx);
            return Mathf.Lerp(a, b, ty);
        }

        /// <summary>Derives unit normals (wrap-around central differences) and their RGB encoding from the height field.</summary>
        private static void FinishNormals(SurfaceTexture tex, float strength)
        {
            int size = tex.Size;
            tex.Normals = new Vector3[size * size];
            tex.NormalMap = new Color32[size * size];
            float scale = strength * size / 64f;
            for (int y = 0; y < size; y++)
            {
                int yu = Wrap(y + 1, size), yd = Wrap(y - 1, size);
                for (int x = 0; x < size; x++)
                {
                    int xr = Wrap(x + 1, size), xl = Wrap(x - 1, size);
                    float dx = (tex.Height[y * size + xr] - tex.Height[y * size + xl]) * 0.5f;
                    float dy = (tex.Height[yu * size + x] - tex.Height[yd * size + x]) * 0.5f;
                    var n = new Vector3(-dx * scale, -dy * scale, 1f).normalized;
                    int i = y * size + x;
                    tex.Normals[i] = n;
                    tex.NormalMap[i] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);
                }
            }
        }

        /// <summary>Scales RGB only, so alpha stays 1.</summary>
        private static Color Shade(Color c, float f)
        {
            return new Color(c.r * f, c.g * f, c.b * f, 1f);
        }

        private static int Wrap(int v, int n)
        {
            return ((v % n) + n) % n;
        }

        /// <summary>Seeded integer hash of a 2D cell, mapped to 0..1. No shared state.</summary>
        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 747796405u + 2891336453u;
                h ^= (uint)x * 0x9E3779B1u;
                h = (h ^ (h >> 15)) * 0x85EBCA6Bu;
                h ^= (uint)y * 0xC2B2AE35u;
                h = (h ^ (h >> 13)) * 0xC2B2AE35u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777216f;
            }
        }
    }
}
