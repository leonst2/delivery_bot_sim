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

        /// <summary>Sensor tick index of a sim time, as in SensorCaptureClock: floor(t * rate + tolerance).</summary>
        static long TickOf(double fixedTime)
        {
            return (long)Math.Floor(fixedTime * Rate + Tolerance);
        }

        /// <summary>
        /// True if the fixed step at <paramref name="fixedTime"/> starts a new 10 Hz sensor tick compared with the
        /// previous step (<c>fixedTime - fixedDeltaTime</c>), which is the step on which the sensors capture. An exact
        /// grid hit is not required, so the logic also works if the project's Fixed Timestep is ever stored truncated
        /// (0.0199999921 s): the accumulated fixed time then drifts by about 8e-9 s per step and after a few minutes
        /// never lands on a multiple of 0.1 s again, yet the sensors still capture once every 5 steps.
        /// </summary>
        public static bool IsTickStart(double fixedTime, double fixedDeltaTime)
        {
            return TickOf(fixedTime) > TickOf(fixedTime - fixedDeltaTime);
        }

        /// <summary>
        /// Number of fixed steps of length <paramref name="fixedDeltaTime"/> from <paramref name="fixedTime"/> until the
        /// step on which the sensors capture a new 10 Hz tick (0 = this step), see <see cref="IsTickStart"/>. A tick
        /// boundary is always crossed within ceil(0.1 / dt) + 1 steps, so the result is -1 only for a non-positive step.
        /// </summary>
        public static int StepsUntilGrid(double fixedTime, double fixedDeltaTime)
        {
            if (fixedDeltaTime <= 0.0) return -1;
            int maxSteps = (int)Math.Ceiling(1.0 / Rate / fixedDeltaTime) + 1;
            for (int n = 0; n <= maxSteps; n++)
            {
                if (IsTickStart(fixedTime + n * fixedDeltaTime, fixedDeltaTime)) return n;
            }
            return -1;
        }
    }
}
