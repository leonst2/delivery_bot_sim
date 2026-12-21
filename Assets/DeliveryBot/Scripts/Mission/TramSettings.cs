using System;
using System.Globalization;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// The simulated-trams choice of a run: on or off and, when on, the headway (seconds between departures per
    /// route). Only the fixed headways in <see cref="Headways"/> exist; anything else falls back to
    /// <see cref="DefaultHeadway"/>. A plain value, so it can travel in a <see cref="MissionRequest"/>.
    /// </summary>
    [Serializable]
    public struct TramSettings : IEquatable<TramSettings>
    {
        public const int DefaultHeadway = 120;

        static readonly int[] k_Headways = { 60, 120, 300 };

        public bool Enabled;
        public int HeadwaySeconds;

        /// <summary>The selectable headways in seconds, ascending.</summary>
        public static System.Collections.Generic.IReadOnlyList<int> Headways => k_Headways;

        /// <summary>Trams off. The headway is the default so switching on later needs no second choice.</summary>
        public static TramSettings Off => new TramSettings(false, DefaultHeadway);

        public TramSettings(bool enabled, int headwaySeconds)
        {
            Enabled = enabled;
            HeadwaySeconds = ValidateHeadway(headwaySeconds);
        }

        /// <summary>The headway itself when it is one of the choices, else <see cref="DefaultHeadway"/>.</summary>
        public static int ValidateHeadway(int seconds)
        {
            return Array.IndexOf(k_Headways, seconds) >= 0 ? seconds : DefaultHeadway;
        }

        /// <summary>Index of a headway in <see cref="Headways"/>; the default's index for an invalid value.</summary>
        public static int IndexOfHeadway(int seconds)
        {
            return Array.IndexOf(k_Headways, ValidateHeadway(seconds));
        }

        /// <summary>Dropdown label of a headway, for example "Every 2 min".</summary>
        public static string HeadwayLabel(int seconds)
        {
            int s = ValidateHeadway(seconds);
            return s % 60 == 0
                ? string.Format(CultureInfo.InvariantCulture, "Every {0} min", s / 60)
                : string.Format(CultureInfo.InvariantCulture, "Every {0} s", s);
        }

        /// <summary>Label of this setting: "Off" or the headway label.</summary>
        public string Label => Enabled ? HeadwayLabel(HeadwaySeconds) : "Off";

        public bool Equals(TramSettings other)
        {
            return Enabled == other.Enabled && ValidateHeadway(HeadwaySeconds) == ValidateHeadway(other.HeadwaySeconds);
        }

        public override bool Equals(object obj) => obj is TramSettings other && Equals(other);

        public override int GetHashCode() => (Enabled ? 1 : 0) * 1000003 + ValidateHeadway(HeadwaySeconds);
    }
}
