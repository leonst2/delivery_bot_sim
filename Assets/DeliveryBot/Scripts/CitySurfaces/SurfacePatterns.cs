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

        /// <summary>Derives unit normals (wrap-around central differences) and their RGB encoding from the height field.</summary>
        private static void FinishNormals(SurfaceTexture tex)
        {
            int size = tex.Size;
            tex.Normals = new Vector3[size * size];
            tex.NormalMap = new Color32[size * size];
            float scale = NormalStrength * size / 64f;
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
