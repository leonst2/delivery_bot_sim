using System;
using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Coarse zone grid (row-major, cell (col, row) covers [origin + col * res, origin + (col + 1) * res), same convention as
    /// <see cref="MissionStats"/>) with footprint and snap queries. Cells outside the grid and no-data cells (negative) are not allowed.
    /// Holds a reference to the data, no copy.
    /// </summary>
    public sealed class ZoneGrid
    {
        readonly double m_OriginX;
        readonly double m_OriginY;
        readonly double m_Resolution;
        readonly int m_Width;
        readonly int m_Height;
        readonly sbyte[] m_Data;
        readonly bool[] m_Allowed = new bool[128];

        public int Width => m_Width;
        public int Height => m_Height;
        public double Resolution => m_Resolution;

        public ZoneGrid(double originX, double originY, double resolution, int width, int height, sbyte[] data, byte[] allowedCodes)
        {
            m_OriginX = originX;
            m_OriginY = originY;
            m_Resolution = resolution;
            m_Width = Math.Max(0, width);
            m_Height = Math.Max(0, height);
            m_Data = data ?? Array.Empty<sbyte>();
            if (allowedCodes != null)
            {
                foreach (byte code in allowedCodes)
                {
                    if (code < m_Allowed.Length)
                    {
                        m_Allowed[code] = true;
                    }
                }
            }
        }

        /// <summary>True when the grid is usable (positive resolution and data covering width x height).</summary>
        public bool IsValid => m_Resolution > 0.0 && m_Width > 0 && m_Height > 0 && m_Data.Length >= (long)m_Width * m_Height;

        /// <summary>The code of the cell at a map point. False outside the grid (or when the grid is invalid).</summary>
        public bool TryCode(double wx, double wy, out int code)
        {
            code = 0;
            if (!IsValid)
            {
                return false;
            }
            int col = FloorIndex((wx - m_OriginX) / m_Resolution);
            int row = FloorIndex((wy - m_OriginY) / m_Resolution);
            return TryCell(col, row, out code);
        }

        /// <summary>True when every cell overlapping the disc of the given radius around the point is allowed.</summary>
        public bool IsFootprintAllowed(Vector2 p, float radius)
        {
            if (!IsValid || !IsFinite(p.x) || !IsFinite(p.y) || !IsFinite(radius))
            {
                return false;
            }
            double r = Math.Max(0.0, radius);
            int c0 = FloorIndex((p.x - r - m_OriginX) / m_Resolution);
            int c1 = FloorIndex((p.x + r - m_OriginX) / m_Resolution);
            int r0 = FloorIndex((p.y - r - m_OriginY) / m_Resolution);
            int r1 = FloorIndex((p.y + r - m_OriginY) / m_Resolution);
            for (int row = r0; row <= r1; row++)
            {
                for (int col = c0; col <= c1; col++)
                {
                    // Distance from the point to the cell rectangle; cells that the disc does not touch are skipped.
                    double minX = m_OriginX + col * m_Resolution;
                    double minY = m_OriginY + row * m_Resolution;
                    double dx = Math.Max(Math.Max(minX - p.x, 0.0), p.x - (minX + m_Resolution));
                    double dy = Math.Max(Math.Max(minY - p.y, 0.0), p.y - (minY + m_Resolution));
                    if (dx * dx + dy * dy > r * r)
                    {
                        continue;
                    }
                    if (!TryCell(col, row, out int code) || !IsAllowed(code))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Snaps a point to the nearest allowed footprint position within <paramref name="maxDistance"/>. A point that already
        /// passes is returned unchanged (distance 0). Otherwise candidates are cell centres, searched in rings outward; the
        /// nearest wins, ties go to the lower row, then the lower column. Deterministic.
        /// </summary>
        public bool TrySnap(Vector2 p, float maxDistance, float footprintRadius, out Vector2 snapped, out float distance)
        {
            snapped = p;
            distance = 0f;
            if (!IsValid || !IsFinite(p.x) || !IsFinite(p.y) || !IsFinite(maxDistance) || maxDistance < 0f
                || maxDistance / m_Resolution > 1e6 || !IsFinite(footprintRadius))
            {
                return false;
            }
            if (IsFootprintAllowed(p, footprintRadius))
            {
                return true;
            }

            int pc = FloorIndex((p.x - m_OriginX) / m_Resolution);
            int pr = FloorIndex((p.y - m_OriginY) / m_Resolution);
            int maxRing = (int)Math.Ceiling(maxDistance / m_Resolution) + 1;
            bool found = false;
            double bestD2 = double.MaxValue;
            int bestRow = 0;
            int bestCol = 0;
            for (int ring = 0; ring <= maxRing; ring++)
            {
                // Every cell of this ring or beyond is at least (ring - 1) cells away from the point.
                double lower = (ring - 1) * m_Resolution;
                if (found && lower * lower > bestD2)
                {
                    break;
                }
                for (int row = pr - ring; row <= pr + ring; row++)
                {
                    bool edgeRow = row == pr - ring || row == pr + ring;
                    int step = edgeRow ? 1 : Math.Max(1, 2 * ring);
                    for (int col = pc - ring; col <= pc + ring; col += step)
                    {
                        double cx = m_OriginX + (col + 0.5) * m_Resolution;
                        double cy = m_OriginY + (row + 0.5) * m_Resolution;
                        double d2 = (cx - p.x) * (cx - p.x) + (cy - p.y) * (cy - p.y);
                        if (d2 > (double)maxDistance * maxDistance)
                        {
                            continue;
                        }
                        bool better = !found || d2 < bestD2
                            || (d2 == bestD2 && (row < bestRow || (row == bestRow && col < bestCol)));
                        if (!better)
                        {
                            continue;
                        }
                        if (IsFootprintAllowed(new Vector2((float)cx, (float)cy), footprintRadius))
                        {
                            found = true;
                            bestD2 = d2;
                            bestRow = row;
                            bestCol = col;
                        }
                    }
                }
            }
            if (!found)
            {
                return false;
            }
            snapped = new Vector2((float)(m_OriginX + (bestCol + 0.5) * m_Resolution), (float)(m_OriginY + (bestRow + 0.5) * m_Resolution));
            distance = (float)Math.Sqrt(bestD2);
            return true;
        }

        bool TryCell(int col, int row, out int code)
        {
            code = 0;
            if (col < 0 || row < 0 || col >= m_Width || row >= m_Height)
            {
                return false;
            }
            code = m_Data[row * m_Width + col];
            return true;
        }

        bool IsAllowed(int code)
        {
            return code >= 0 && code < m_Allowed.Length && m_Allowed[code];
        }

        static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        static int FloorIndex(double v)
        {
            return (int)Math.Max(Math.Min(Math.Floor(v), 1e9), -1e9);
        }
    }
}
