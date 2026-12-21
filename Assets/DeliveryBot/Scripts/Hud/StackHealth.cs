using System;
using System.Collections.Generic;
using System.Text;

namespace DeliveryBot.Hud
{
    /// <summary>Severity of the whole stack, worst entry wins.</summary>
    public enum HealthClass
    {
        Unknown,
        Ok,
        Warn,
        Error,
    }

    /// <summary>One <c>/health</c> entry (diagnostic_msgs/DiagnosticStatus: level 0 OK, 1 WARN, 2 ERROR, 3 STALE).</summary>
    public readonly struct HealthEntry
    {
        public readonly int Level;
        public readonly string Name;
        public readonly string Message;

        public HealthEntry(int level, string name, string message)
        {
            Level = level;
            Name = name;
            Message = message;
        }
    }

    /// <summary>Reduces <c>/health</c> entries to a short deterministic summary and checks for a silent monitor.</summary>
    public static class StackHealth
    {
        public const int MaxNames = 4;
        public const double DefaultTimeoutSeconds = 5.0;

        const int k_Ok = 0;
        const int k_Warn = 1;
        const int k_Stale = 3;

        // Display order: ERROR, STALE, WARN.
        static readonly string[] s_Labels = { "ERROR", "STALE", "WARN" };

        /// <summary>Level 0-3 as is, anything else counts as ERROR (2).</summary>
        public static int NormalizeLevel(int level) => level >= 0 && level <= 3 ? level : 2;

        public static string Summarize(IReadOnlyList<HealthEntry> entries, out HealthClass severity)
        {
            if (entries == null || entries.Count == 0)
            {
                severity = HealthClass.Unknown;
                return "no nodes";
            }

            var names = new List<string>[3];
            for (int i = 0; i < entries.Count; i++)
            {
                int level = NormalizeLevel(entries[i].Level);
                if (level == k_Ok) continue;
                int slot = level == 2 ? 0 : level == k_Stale ? 1 : 2;
                (names[slot] ??= new List<string>()).Add(string.IsNullOrEmpty(entries[i].Name) ? "?" : entries[i].Name);
            }

            if (names[0] == null && names[1] == null && names[2] == null)
            {
                severity = HealthClass.Ok;
                return "OK (" + entries.Count + (entries.Count == 1 ? " node)" : " nodes)");
            }

            severity = names[0] != null ? HealthClass.Error : names[1] != null ? HealthClass.Error : HealthClass.Warn;

            int total = 0;
            for (int s = 0; s < 3; s++) total += names[s]?.Count ?? 0;

            var sb = new StringBuilder();
            int shown = 0;
            for (int s = 0; s < 3; s++)
            {
                var list = names[s];
                if (list == null) continue;
                list.Sort(StringComparer.Ordinal);
                int take = Math.Min(list.Count, MaxNames - shown);
                if (take <= 0) break;
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(s_Labels[s]).Append(": ");
                for (int i = 0; i < take; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(list[i]);
                }
                shown += take;
            }
            if (total > shown) sb.Append(" +").Append(total - shown).Append(" more");
            return sb.ToString();
        }

        /// <summary>True when more than <paramref name="timeoutSeconds"/> passed since the last message.</summary>
        public static bool IsStale(double lastReceive, double now, double timeoutSeconds = DefaultTimeoutSeconds)
        {
            return now - lastReceive > timeoutSeconds;
        }
    }
}
