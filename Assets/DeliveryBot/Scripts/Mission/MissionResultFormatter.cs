using System.Globalization;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Turns a <see cref="MissionResult"/> into display strings for the result panel (#56). Pure functions, no
    /// scene or file access. All methods tolerate a null result and never throw.
    /// </summary>
    public static class MissionResultFormatter
    {
        public const string NoStatsText = "No statistics recorded";
        public const string NoResultText = "No result";
        public const string UnknownOutcomeText = "Unknown outcome";

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Human-readable outcome label.</summary>
        public static string OutcomeLabel(MissionOutcome outcome)
        {
            switch (outcome)
            {
                case MissionOutcome.Reached: return "Goal reached";
                case MissionOutcome.TimedOut: return "Timed out";
                case MissionOutcome.Aborted: return "Aborted";
                case MissionOutcome.Failed: return "Failed";
                case MissionOutcome.Partial: return "Partly done (bricks skipped)";
                default: return UnknownOutcomeText;
            }
        }

        public static string OutcomeLabel(MissionResult r)
        {
            return r == null ? NoResultText : OutcomeLabel(r.Outcome);
        }

        /// <summary>"spawn -> goal", with "?" for a missing id.</summary>
        public static string Route(MissionResult r)
        {
            if (r == null)
            {
                return "?";
            }
            return Id(r.SpawnId) + " -> " + Id(r.GoalId);
        }

        /// <summary>Sim duration as "m:ss" (or "h:mm:ss" from one hour), for example "2:05".</summary>
        public static string Duration(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            {
                seconds = 0;
            }
            long total = (long)(seconds + 0.5);
            long h = total / 3600;
            long m = total % 3600 / 60;
            long s = total % 60;
            return h > 0
                ? h.ToString(Inv) + ":" + m.ToString("00", Inv) + ":" + s.ToString("00", Inv)
                : m.ToString(Inv) + ":" + s.ToString("00", Inv);
        }

        /// <summary>Sim duration of the result, see <see cref="Duration(double)"/>.</summary>
        public static string SimDuration(MissionResult r)
        {
            return r == null ? "-" : Duration(r.SimDuration);
        }

        /// <summary>Driven distance, for example "12.3 m".</summary>
        public static string DrivenDistance(MissionResult r)
        {
            return r == null ? "-" : Meters(r.driven_m);
        }

        /// <summary>Path efficiency as a percentage, for example "87 %". "-" when nothing was driven.</summary>
        public static string PathEfficiency(MissionResult r)
        {
            if (r == null || r.driven_m <= 0f)
            {
                return "-";
            }
            return (r.path_efficiency * 100f).ToString("0", Inv) + " %";
        }

        /// <summary>Average speed, for example "0.85 m/s".</summary>
        public static string AverageSpeed(MissionResult r)
        {
            return r == null ? "-" : Speed(r.avg_speed_mps);
        }

        /// <summary>Maximum speed, for example "1.20 m/s".</summary>
        public static string MaxSpeed(MissionResult r)
        {
            return r == null ? "-" : Speed(r.max_speed_mps);
        }

        public static string Collisions(MissionResult r)
        {
            return r == null ? "-" : r.collisions.ToString(Inv);
        }

        /// <summary>True when the result carries no run statistics (all core values are zero), for example an old record.</summary>
        public static bool HasNoStats(MissionResult r)
        {
            return r == null
                || (r.driven_m == 0f && r.avg_speed_mps == 0f && r.max_speed_mps == 0f && r.collisions == 0
                    && r.collision_events == 0 && r.wall_duration_s == 0
                    && !r.has_clearance_data && !r.has_grid_data && !r.has_localization_data && !r.has_zone_data);
        }

        /// <summary>Short text for the optional blocks while there are no statistics at all, otherwise null.</summary>
        public static string NoStatsNote(MissionResult r)
        {
            return HasNoStats(r) ? NoStatsText : null;
        }

        /// <summary>Clearance block, for example "Min. clearance to dynamic obstacles: 0.85 m"; a note when not measured.</summary>
        public static string ClearanceBlock(MissionResult r)
        {
            if (r == null || !r.has_clearance_data)
            {
                return "Clearance: not measured";
            }
            return "Min. clearance to dynamic obstacles: " + Meters(r.dynamic_min_m, 2);
        }

        /// <summary>Grid-step block, for example "Steps: 24, replans: 3, yields: 1"; a note when not measured.</summary>
        public static string GridBlock(MissionResult r)
        {
            if (r == null || !r.has_grid_data)
            {
                return "Grid steps: not measured";
            }
            return "Steps: " + r.steps.ToString(Inv) + ", replans: " + r.replans.ToString(Inv)
                + ", yields: " + r.yields.ToString(Inv);
        }

        /// <summary>Localization block (mean and max position and yaw error); a note when not measured.</summary>
        public static string LocalizationBlock(MissionResult r)
        {
            if (r == null || !r.has_localization_data)
            {
                return "Localization: not measured";
            }
            return "Position error mean " + Meters(r.mean_position_error_m, 2) + ", max " + Meters(r.max_position_error_m, 2)
                + "\nYaw error mean " + Degrees(r.mean_yaw_error_rad) + ", max " + Degrees(r.max_yaw_error_rad);
        }

        /// <summary>Headline zone line, for example "Outside zones: 1.2 m, 3.4 s (2 x)"; a note when not measured (#109).</summary>
        public static string ZoneLine(MissionResult r)
        {
            if (r == null || !r.has_zone_data)
            {
                return "Outside zones: not measured";
            }
            return "Outside zones: " + Meters(r.zone_outside_m) + ", " + Seconds(r.zone_outside_s)
                + " (" + r.zone_excursions.ToString(Inv) + " x)";
        }

        /// <summary>Zone detail for the optional block (centre check, unknown time); a note when not measured.</summary>
        public static string ZoneBlock(MissionResult r)
        {
            if (r == null || !r.has_zone_data)
            {
                return "Zones: not measured";
            }
            return "Zones: centre outside " + Meters(r.zone_centre_outside_m) + ", " + Seconds(r.zone_centre_outside_s)
                + "; unknown " + Seconds(r.zone_unknown_s);
        }

        /// <summary>
        /// Compact history row: "Reached | 1:23 | 12.3 m | 87 % | 0 coll." Runs without statistics show only outcome and duration.
        /// </summary>
        public static string HistoryRow(MissionResult r)
        {
            if (r == null)
            {
                return NoResultText;
            }
            string head = OutcomeShort(r.Outcome) + " | " + Duration(r.SimDuration);
            if (HasNoStats(r))
            {
                return head + HistoryRowSuffix(r) + TramSuffix(r);
            }
            string row = head + " | " + Meters(r.driven_m) + " | " + PathEfficiency(r) + " | "
                + r.collisions.ToString(Inv) + " coll.";
            if (r.has_zone_data)
            {
                row += " | off " + Meters(r.zone_outside_m);
            }
            return row + HistoryRowSuffix(r) + TramSuffix(r);
        }

        static string OutcomeShort(MissionOutcome outcome)
        {
            switch (outcome)
            {
                case MissionOutcome.Reached: return "Reached";
                case MissionOutcome.TimedOut: return "Timed out";
                case MissionOutcome.Aborted: return "Aborted";
                case MissionOutcome.Failed: return "Failed";
                case MissionOutcome.Partial: return "Partial";
                default: return "Unknown";
            }
        }

        /// <summary>
        /// One leg of a flow result: "1. goto Goal_B | succeeded | 0:42 | 18.4 m". A wait shows its duration only;
        /// a leg without a target id shows the type alone. Tolerates a null leg.
        /// </summary>
        public static string LegRow(MissionLeg leg)
        {
            if (leg == null)
            {
                return NoResultText;
            }
            string what = LegTypeLabel(leg.type);
            if (!string.IsNullOrEmpty(leg.target_id))
            {
                what += " " + leg.target_id;
            }
            string row = (leg.index + 1).ToString(Inv) + ". " + what + " | "
                + (string.IsNullOrEmpty(leg.status) ? "?" : leg.status) + " | " + Duration(leg.sim_duration_s);
            if (leg.type != "wait")
            {
                row += " | " + Meters(leg.driven_m);
            }
            return row;
        }

        /// <summary>Type of a leg as shown in a row: Go to, Wait, Return to start; other strings pass through.</summary>
        public static string LegTypeLabel(string type)
        {
            switch (type)
            {
                case "goto": return "Go to";
                case "wait": return "Wait";
                case "return_to_start": return "Return to start";
                default: return string.IsNullOrEmpty(type) ? "?" : type;
            }
        }

        /// <summary>
        /// Suffix for a history row of a flow result: " | 3 legs" (empty for a result without legs, so classic rows are
        /// unchanged).
        /// </summary>
        public static string HistoryRowSuffix(MissionResult r)
        {
            if (r == null || r.legs == null || r.legs.Count == 0)
            {
                return string.Empty;
            }
            return " | " + r.legs.Count.ToString(Inv) + (r.legs.Count == 1 ? " leg" : " legs");
        }

        /// <summary>"Trams: off" or "Trams: every 120 s"; a null result reads as off.</summary>
        public static string TramsLine(MissionResult r)
        {
            if (r == null || !r.trams_enabled)
            {
                return "Trams: off";
            }
            return "Trams: every " + TramSettings.ValidateHeadway(r.tram_headway).ToString(Inv) + " s";
        }

        /// <summary>History row suffix " | trams 120 s", empty when trams were off.</summary>
        static string TramSuffix(MissionResult r)
        {
            return r.trams_enabled ? " | trams " + TramSettings.ValidateHeadway(r.tram_headway).ToString(Inv) + " s" : string.Empty;
        }

        static string Id(string id)
        {
            return string.IsNullOrEmpty(id) ? "?" : id;
        }

        static string Meters(float value, int decimals = 1)
        {
            return Finite(value).ToString(decimals == 2 ? "0.00" : "0.0", Inv) + " m";
        }

        static string Seconds(float value)
        {
            return Finite(value).ToString("0.0", Inv) + " s";
        }

        static string Speed(float value)
        {
            return Finite(value).ToString("0.00", Inv) + " m/s";
        }

        static string Degrees(float radians)
        {
            return (Finite(radians) * 57.29578f).ToString("0.0", Inv) + "\u00b0";
        }

        static float Finite(float v)
        {
            return float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;
        }
    }
}
