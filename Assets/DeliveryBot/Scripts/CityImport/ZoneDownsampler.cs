using System;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// Reduces a zone grid (row-major, row 0 = lowest y) by an integer factor, for the coarse map (5 cm to 0.25 m is factor 5).
    /// <para>Rule per block: if any fine cell holds an allowed code, the coarse cell takes the allowed code with the best
    /// <see cref="ZoneCode.DownsamplePriority"/> (so a 2 m marked crosswalk stays open at coarse resolution; "forbidden if any
    /// cell is forbidden" would close its edges). Otherwise it takes the most frequent non-zero code, ties to the lower code.
    /// A block of only 0 stays 0. A partial block at the far edge (size not a multiple of the factor) is evaluated over the
    /// cells that exist; the missing cells count as 0 and never vote.</para>
    /// </summary>
    public static class ZoneDownsampler
    {
        public static byte[] Downsample(byte[] cells, int width, int height, int factor, out int coarseWidth, out int coarseHeight,
            Func<byte, bool> isAllowed = null)
        {
            if (factor < 1) { throw new ArgumentException("Factor must be at least 1."); }
            if (cells.Length != width * height) { throw new ArgumentException("Cell count does not match the size."); }
            if (isAllowed == null) { isAllowed = ZoneCode.IsAllowed; }
            coarseWidth = (width + factor - 1) / factor;
            coarseHeight = (height + factor - 1) / factor;
            var result = new byte[coarseWidth * coarseHeight];
            var counts = new int[256];
            for (int by = 0; by < coarseHeight; by++)
            for (int bx = 0; bx < coarseWidth; bx++)
            {
                int x0 = bx * factor, y0 = by * factor;
                int x1 = Math.Min(width, x0 + factor), y1 = Math.Min(height, y0 + factor);
                Array.Clear(counts, 0, counts.Length);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) { counts[cells[y * width + x]]++; }

                int bestAllowed = 0, bestRank = 0;
                int majority = 0, majorityCount = 0;
                for (int code = 1; code < 256; code++)
                {
                    int n = counts[code];
                    if (n == 0) { continue; }
                    if (isAllowed((byte)code))
                    {
                        int rank = ZoneCode.DownsamplePriority((byte)code);
                        if (bestAllowed == 0 || rank > bestRank) { bestAllowed = code; bestRank = rank; }
                    }
                    if (n > majorityCount) { majority = code; majorityCount = n; } // ascending codes: a tie keeps the lower one
                }
                result[by * coarseWidth + bx] = (byte)(bestAllowed != 0 ? bestAllowed : majority);
            }
            return result;
        }
    }
}
