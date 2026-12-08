using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>One run of the history list (#56).</summary>
    public sealed class MissionHistoryEntry
    {
        public MissionResult Result;

        /// <summary>True for the entry that is the run the panel was opened for.</summary>
        public bool IsCurrent;
    }

    /// <summary>
    /// Reads the run history for one spawn -> goal pair out of the text of missions.jsonl. Pure parsing, the panel
    /// reads the file. Never throws.
    /// </summary>
    public static class MissionHistory
    {
        public const int DefaultCount = 5;

        /// <summary>
        /// Parses <paramref name="jsonl"/> line by line (blank and corrupt lines are skipped), keeps runs with the given
        /// spawn and goal id, drops aborted runs and returns the newest <paramref name="count"/> in chronological order
        /// (oldest first). Entries come in file order, which is the order they were written.
        /// Current run: the newest kept entry whose Seed, Scenario, SimDuration and driven_m equal those of
        /// <paramref name="current"/> is marked <see cref="MissionHistoryEntry.IsCurrent"/>; none is marked when
        /// <paramref name="current"/> is null or not in the list. Numbers are compared with a small tolerance
        /// because of the JSON round trip.
        /// </summary>
        public static List<MissionHistoryEntry> Load(string jsonl, string spawnId, string goalId,
            MissionResult current = null, int count = DefaultCount)
        {
            var kept = new List<MissionHistoryEntry>();
            if (string.IsNullOrEmpty(jsonl) || count <= 0)
            {
                return new List<MissionHistoryEntry>();
            }

            string[] lines;
            try
            {
                lines = jsonl.Split('\n');
            }
            catch (Exception)
            {
                return kept;
            }

            foreach (string raw in lines)
            {
                string line = raw == null ? null : raw.Trim();
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }
                try
                {
                    var r = JsonUtility.FromJson<MissionResult>(line);
                    if (r == null || r.Outcome == MissionOutcome.Aborted
                        || r.SpawnId != spawnId || r.GoalId != goalId)
                    {
                        continue;
                    }
                    kept.Add(new MissionHistoryEntry { Result = r });
                }
                catch (Exception)
                {
                    // corrupt line
                }
            }

            if (current != null)
            {
                for (int i = kept.Count - 1; i >= 0; i--)
                {
                    if (IsSameRun(kept[i].Result, current))
                    {
                        kept[i].IsCurrent = true;
                        break;
                    }
                }
            }

            if (kept.Count > count)
            {
                kept.RemoveRange(0, kept.Count - count);
            }
            return kept;
        }

        /// <summary>Equality rule for the current run: same Seed, Scenario, SimDuration and driven_m.</summary>
        public static bool IsSameRun(MissionResult a, MissionResult b)
        {
            if (a == null || b == null)
            {
                return false;
            }
            return a.Seed == b.Seed && a.Scenario == b.Scenario
                && Math.Abs(a.SimDuration - b.SimDuration) < 1e-6
                && Math.Abs(a.driven_m - b.driven_m) < 1e-4f;
        }
    }
}
