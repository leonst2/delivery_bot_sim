using System;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// The 10 Hz sensor grid (#53): sim times that are whole multiples of 0.1 s. Pure helpers, so the grid test
    /// "is this fixed step on the grid" lives in one place and is testable without Play mode.
    /// </summary>
    public static class SensorGrid
    {
        public const double Rate = 10.0; // Hz
        public const double Tolerance = 1e-3; // in grid ticks, as in SimDeterminismProbe

        /// <summary>True if <paramref name="fixedTime"/> (sim seconds) lies on the 10 Hz grid within the tolerance.</summary>
        public static bool IsOnGrid(double fixedTime)
        {
            double ticks = fixedTime * Rate;
            return Math.Abs(ticks - Math.Round(ticks)) <= Tolerance;
        }

        /// <summary>
        /// Number of fixed steps of length <paramref name="fixedDeltaTime"/> from <paramref name="fixedTime"/> until the
        /// next grid point. 0 if the time is on the grid already. -1 if the grid is never hit exactly (for example a
        /// step that does not divide 0.1 s), so a caller can tell "wait N steps" from "never".
        /// </summary>
        public static int StepsUntilGrid(double fixedTime, double fixedDeltaTime)
        {
            if (fixedDeltaTime <= 0.0) return -1;
            const int maxSteps = 100000;
            double t = fixedTime;
            for (int n = 0; n < maxSteps; n++)
            {
                if (IsOnGrid(t)) return n;
                t = fixedTime + (n + 1) * fixedDeltaTime;
            }
            return -1;
        }
    }
}
