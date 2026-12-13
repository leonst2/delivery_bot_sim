using System;

namespace DeliveryBot.Performance
{
    /// <summary>
    /// Exponential smoothing for a performance counter. The first valid sample initialises the
    /// value; invalid (NaN, infinite or negative) samples are ignored.
    /// </summary>
    public struct SmoothedValue
    {
        private double value;
        private bool hasValue;

        public bool HasValue => hasValue;
        public double Value => value;

        /// <summary>Adds a sample. <paramref name="alpha"/> is the weight of the new sample (0-1].</summary>
        public void Add(double sample, double alpha)
        {
            if (double.IsNaN(sample) || double.IsInfinity(sample) || sample < 0.0)
            {
                return;
            }

            if (!hasValue)
            {
                value = sample;
                hasValue = true;
                return;
            }

            if (double.IsNaN(alpha) || alpha <= 0.0)
            {
                return;
            }

            if (alpha > 1.0)
            {
                alpha = 1.0;
            }

            value += alpha * (sample - value);
        }

        public void Reset()
        {
            value = 0.0;
            hasValue = false;
        }
    }

    public static class PerformanceMetrics
    {
        /// <summary>
        /// Process CPU load in percent (0-100, of all processors) from the deltas of processor time
        /// and wall-clock time, both in seconds. Returns false when no value can be computed.
        /// </summary>
        public static bool TryComputeCpuPercent(double processorTimeDelta, double wallTimeDelta,
            int processorCount, out double percent)
        {
            percent = 0.0;
            if (double.IsNaN(processorTimeDelta) || double.IsInfinity(processorTimeDelta)
                || double.IsNaN(wallTimeDelta) || double.IsInfinity(wallTimeDelta)
                || wallTimeDelta <= 0.0)
            {
                return false;
            }

            int cores = processorCount < 1 ? 1 : processorCount;
            double value = processorTimeDelta / (wallTimeDelta * cores) * 100.0;
            percent = Math.Min(100.0, Math.Max(0.0, value));
            return true;
        }
    }
}
