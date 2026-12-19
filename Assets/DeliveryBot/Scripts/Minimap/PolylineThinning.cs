using System;
using UnityEngine;

namespace DeliveryBot.Minimap
{
    /// <summary>
    /// Thins a polyline before it is drawn as a UI mesh, so a long route can't exceed the 65,000-vertex limit of one
    /// mesh (#121). Points closer than a minimum spacing to the last kept point are dropped, and a hard cap bounds the
    /// result whatever the input. Pure and deterministic: the same input gives the same output.
    /// </summary>
    public static class PolylineThinning
    {
        /// <summary>
        /// Thins <paramref name="count"/> points of <paramref name="points"/> into <paramref name="output"/> and returns
        /// the number of points written.
        /// <list type="bullet">
        /// <item>A point is kept only if it is at least <paramref name="minSpacing"/> from the last kept point; a
        /// non-positive spacing disables this rule.</item>
        /// <item>The first and the last input point are always kept, even if the last is closer than the spacing.</item>
        /// <item>If more than <paramref name="maxPoints"/> would remain, every n-th remaining point is taken with a
        /// fixed stride (first and last still kept). A cap below 2 is treated as 2.</item>
        /// <item>Count 0 (or less, or a null array) returns 0; count 1 returns that point.</item>
        /// </list>
        /// <paramref name="output"/> is caller-owned and reused. It is only reallocated (to the needed size) when it is
        /// null or shorter than the number of input points, so a warm buffer allocates nothing.
        /// </summary>
        public static int Thin(Vector2[] points, int count, float minSpacing, int maxPoints, ref Vector2[] output)
        {
            if (points == null) return 0;
            count = Mathf.Min(count, points.Length);
            if (count <= 0) return 0;
            if (output == null || output.Length < count) output = new Vector2[count];
            if (maxPoints < 2) maxPoints = 2;

            // Pass 1: minimum spacing.
            int n = 0;
            output[n++] = points[0];
            if (count == 1) return 1;

            float minSqr = minSpacing > 0f ? minSpacing * minSpacing : 0f;
            Vector2 last = points[0];
            for (int i = 1; i < count - 1; i++)
            {
                Vector2 p = points[i];
                if (minSqr > 0f && (p - last).sqrMagnitude < minSqr) continue;
                output[n++] = p;
                last = p;
            }
            output[n++] = points[count - 1];

            if (n <= maxPoints) return n;

            // Pass 2: fixed stride over the remaining points, in place (the write index never passes the read index).
            int stride = (n - 2) / (maxPoints - 1) + 1; // ceil((n - 1) / (maxPoints - 1))
            Vector2 end = output[n - 1];
            int w = 1;
            for (int r = stride; r < n - 1; r += stride) output[w++] = output[r];
            output[w++] = end;
            return w;
        }
    }
}
