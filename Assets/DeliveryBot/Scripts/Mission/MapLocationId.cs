using System;
using System.Globalization;
using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Synthetic location id for a pose picked on the map: <c>map:&lt;x&gt;,&lt;y&gt;,&lt;yawDeg&gt;</c> (map frame, metres and degrees,
    /// invariant culture). Positions are rounded to 0.1 m, the yaw to 1 degree and normalised to [0, 360).
    /// </summary>
    public static class MapLocationId
    {
        public const string Prefix = "map:";

        public static bool IsMapId(string id)
        {
            return id != null && id.StartsWith(Prefix, StringComparison.Ordinal);
        }

        /// <summary>Formats a map pose as an id. Non-finite input yields zero for that component.</summary>
        public static string Format(Vector2 position, float yawDeg)
        {
            double x = Round(position.x, 10.0);
            double y = Round(position.y, 10.0);
            double yaw = Math.Round(Finite(yawDeg)) % 360.0;
            if (yaw < 0.0)
            {
                yaw += 360.0;
            }
            if (yaw >= 360.0)
            {
                yaw = 0.0;
            }
            if (yaw == 0.0)
            {
                yaw = 0.0; // replaces -0, so "-0" is never formatted
            }
            return Prefix
                + x.ToString("0.0", CultureInfo.InvariantCulture) + ","
                + y.ToString("0.0", CultureInfo.InvariantCulture) + ","
                + yaw.ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>Parses a map id. Returns false for named ids, a wrong field count and non-finite or non-numeric fields.</summary>
        public static bool TryParse(string id, out Vector2 position, out float yawDeg)
        {
            position = default;
            yawDeg = 0f;
            if (!IsMapId(id))
            {
                return false;
            }
            string[] parts = id.Substring(Prefix.Length).Split(',');
            if (parts.Length != 3)
            {
                return false;
            }
            const NumberStyles Style = NumberStyles.Float;
            if (!float.TryParse(parts[0], Style, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(parts[1], Style, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(parts[2], Style, CultureInfo.InvariantCulture, out float yaw)
                || float.IsNaN(x) || float.IsInfinity(x)
                || float.IsNaN(y) || float.IsInfinity(y)
                || float.IsNaN(yaw) || float.IsInfinity(yaw))
            {
                return false;
            }
            position = new Vector2(x, y);
            yawDeg = yaw;
            return true;
        }

        static double Finite(double v)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : v;
        }

        static double Round(double v, double scale)
        {
            double r = Math.Round(Finite(v) * scale) / scale;
            return r == 0.0 ? 0.0 : r; // avoid "-0.0"
        }
    }
}
