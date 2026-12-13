using System.Globalization;

namespace DeliveryBot.Performance
{
    /// <summary>Text formatting for the performance card. A missing counter shows "n/a".</summary>
    public static class PerformanceFormat
    {
        public const string NotAvailable = "n/a";

        public static string Fps(double fps, bool valid = true)
        {
            return valid && IsFinite(fps) && fps >= 0.0
                ? fps.ToString("0", CultureInfo.InvariantCulture)
                : NotAvailable;
        }

        public static string Milliseconds(double ms, bool valid = true)
        {
            return valid && IsFinite(ms) && ms >= 0.0
                ? ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms"
                : NotAvailable;
        }

        public static string Percent(double percent, bool valid = true)
        {
            return valid && IsFinite(percent) && percent >= 0.0
                ? percent.ToString("0", CultureInfo.InvariantCulture) + " %"
                : NotAvailable;
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
