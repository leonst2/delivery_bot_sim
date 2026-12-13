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
        public const int DefaultSize = 512;

        private const int BrickColumns = 8;      // bricks per row, 0.2 m each over 1.6 m
        private const int BrickRows = 16;        // rows, 0.1 m each over 1.6 m
        private const int SettCells = 8;         // Voronoi cells per side, about 0.1 m over 0.8 m

        private const float NormalStrength = 3f;
        private const float SlabNormalStrength = 0.8f;      // nearly flat faces, joints as shallow grooves
        private const float AsphaltNormalStrength = 0.5f;   // only the fine grain shows

        public const int SlabDefaultSize = 1024;
        public const int AsphaltDefaultSize = 512;
        private const int SlabsPerSide = 2;                 // 2 x 2 slabs of 1.5 m per 3 m tile

        /// <summary>Paving bricks in running bond with mortar joints and per-brick tint. size should be a multiple of 16.</summary>
        public static SurfaceTexture GeneratePavingBricks(int size = DefaultSize, int seed = 1)
        {
            var tex = new SurfaceTexture { Size = size };
            tex.Height = new float[size * size];
            tex.Albedo = new Color32[size * size];

            float brickW = size / (float)BrickColumns;
            float brickH = size / (float)BrickRows;
            float joint = size * 0.006f;          // mortar half-width in pixels (~0.96 cm; the joint is ~1.9 cm wide plus the bevel)
            float bevel = size * 0.012f;
            var mortar = new Color(0.52f, 0.5f, 0.47f);

            for (int y = 0; y < size; y++)
            {
                int row = Mathf.Min((int)(y / brickH), BrickRows - 1);
                float shift = (row & 1) == 1 ? brickW * 0.5f : 0f;
                float vy = y + 0.5f - row * brickH;
                for (int x = 0; x < size; x++)
                {
                    float sx = Mod(x + 0.5f + shift, size);
                    int col = Mathf.Min((int)(sx / brickW), BrickColumns - 1);
                    float ux = sx - col * brickW;
                    float edge = Mathf.Min(Mathf.Min(ux, brickW - ux), Mathf.Min(vy, brickH - vy));

                    float h = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - joint) / bevel));
                    float tint = Hash01(col, row, seed);
                    var brick = new Color(
                        0.55f + 0.20f * tint,
                        0.25f + 0.10f * Hash01(col, row, seed + 7),
                        0.17f + 0.06f * tint);
                    brick = Shade(brick, 0.9f + 0.2f * Hash01(col, row, seed + 13));

                    int i = y * size + x;
                    tex.Height[i] = h;
                    tex.Albedo[i] = Color.Lerp(mortar, brick, h);
                }
            }
            FinishNormals(tex);
            return tex;
        }

        /// <summary>Irregular cobblestone setts (jittered Voronoi cells) with joints and per-stone tint.</summary>
        public static SurfaceTexture GenerateCobblestone(int size = DefaultSize, int seed = 1)
        {
            var tex = new SurfaceTexture { Size = size };
            tex.Height = new float[size * size];
            tex.Albedo = new Color32[size * size];

            var joint = new Color(0.20f, 0.19f, 0.18f);

            for (int y = 0; y < size; y++)
            {
                float py = (y + 0.5f) / size * SettCells;
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) / size * SettCells;
                    int cx0 = Mathf.FloorToInt(px);
                    int cy0 = Mathf.FloorToInt(py);

                    float d1 = float.MaxValue, d2 = float.MaxValue;
                    int nearX = 0, nearY = 0;
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int cx = cx0 + ox, cy = cy0 + oy;
                            int wx = Wrap(cx, SettCells), wy = Wrap(cy, SettCells);
                            float fx = cx + 0.2f + 0.6f * Hash01(wx, wy, seed + 101);
                            float fy = cy + 0.2f + 0.6f * Hash01(wx, wy, seed + 202);
                            float dx = px - fx, dy = py - fy;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            if (d < d1)
                            {
                                d2 = d1;
                                d1 = d;
                                nearX = wx;
                                nearY = wy;
                            }
                            else if (d < d2)
                            {
                                d2 = d;
                            }
                        }
                    }

                    float edge = d2 - d1;                       // distance to the joint, in cells
                    float h = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - 0.05f) / 0.25f));
                    float tint = Hash01(nearX, nearY, seed + 31);
                    float grey = 0.38f + 0.22f * tint;
                    var stone = new Color(grey * 1.02f, grey, grey * 0.96f);
                    stone = Shade(stone, 0.92f + 0.16f * Hash01(x / 4, y / 4, seed + 57));   // fine grain

                    int i = y * size + x;
                    tex.Height[i] = h;
                    tex.Albedo[i] = Color.Lerp(joint, stone, h);
                }
            }
            FinishNormals(tex);
            return tex;
        }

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
        private static void FinishNormals(SurfaceTexture tex, float strength = NormalStrength)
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

        private static float Mod(float v, float n)
        {
            return v - Mathf.Floor(v / n) * n;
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
