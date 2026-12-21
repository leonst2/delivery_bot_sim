using System;

namespace DeliveryBot.Hud
{
    /// <summary>Colour class of a safety state.</summary>
    public enum SafetyClass
    {
        Unknown,
        Ok,
        Slow,
        Stop,
    }

    /// <summary>Parses the <c>/safety/state</c> string (<c>STATE[: detail]</c>).</summary>
    public static class SafetyState
    {
        /// <summary>Splits <paramref name="raw"/> into the upper-case state name and the detail (empty if none).</summary>
        public static void Parse(string raw, out string name, out string detail)
        {
            name = string.Empty;
            detail = string.Empty;
            if (string.IsNullOrWhiteSpace(raw)) return;

            int colon = raw.IndexOf(':');
            string head = colon >= 0 ? raw.Substring(0, colon) : raw;
            name = head.Trim().ToUpperInvariant();
            if (colon >= 0) detail = raw.Substring(colon + 1).Trim();
        }

        public static SafetyClass Classify(string raw)
        {
            Parse(raw, out string name, out _);
            switch (name)
            {
                case "FORWARDING":
                    return SafetyClass.Ok;
                case "SLOWING":
                    return SafetyClass.Slow;
                case "STOPPED_LATCHED":
                case "WATCHDOG_STOP":
                case "BLOCKED":
                case "NO_SCAN":
                    return SafetyClass.Stop;
                default:
                    return SafetyClass.Unknown;
            }
        }

        /// <summary>Status text, e.g. <c>Safety: SLOWING (obstacle 0.8 m)</c>. Empty input gives <paramref name="placeholder"/>.</summary>
        public static string Format(string raw, string placeholder)
        {
            Parse(raw, out string name, out string detail);
            if (name.Length == 0) return placeholder;
            return detail.Length == 0 ? "Safety: " + name : "Safety: " + name + " (" + detail + ")";
        }
    }
}
