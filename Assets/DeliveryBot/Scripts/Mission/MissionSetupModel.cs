using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>One selectable spawn or goal: a stable id, a display name and the planar map position (metres).</summary>
    public readonly struct SetupLocation
    {
        public readonly string Id;
        public readonly string Name;
        public readonly Vector2 Position;

        public SetupLocation(string id, string name, Vector2 position)
        {
            Id = id;
            Name = name;
            Position = position;
        }
    }

    /// <summary>
    /// The rules behind the mission setup overlay (#54), free of UI and of SimLocations. It is fed plain lists
    /// (spawns, goals, scenario names) and holds the current choice: defaults are the first spawn, the first goal,
    /// the scenario <see cref="NoScenario"/> (or the first entry if absent) and seed <see cref="DefaultSeed"/>. The
    /// seed text is parsed strictly (ASCII decimal digits only, within the uint range). Start is allowed only with a
    /// valid seed, a spawn and a goal chosen, and a goal farther than <see cref="GoalTolerance"/> from the spawn
    /// (planar distance). Refilling a list keeps the previous choice by id (scenarios by name) and falls back to the
    /// default when it vanished. A map pick (<c>map:</c> id) is
    /// checked against <see cref="MinSeparation"/> like a named point. Deterministic, no exceptions in normal use.
    /// </summary>
    public class MissionSetupModel
    {
        public const string NoScenario = "none";
        public const uint DefaultSeed = 42;

        /// <summary>Spawn and goal closer than this (planar, metres) are refused, whatever the goal tolerance.</summary>
        public const float MinSeparation = 1f;

        static readonly List<SetupLocation> k_EmptyLocations = new List<SetupLocation>();

        List<SetupLocation> m_Spawns = new List<SetupLocation>();
        List<SetupLocation> m_Goals = new List<SetupLocation>();
        List<string> m_Scenarios = new List<string>();
        int m_SpawnIndex = -1;
        int m_GoalIndex = -1;
        int m_ScenarioIndex = -1;
        SetupLocation m_MapSpawn;
        SetupLocation m_MapGoal;
        bool m_HasMapSpawn;
        bool m_HasMapGoal;
        bool m_TramsEnabled;
        int m_TramIntervalIndex = TramSettings.IndexOfHeadway(TramSettings.DefaultHeadway);
        string m_SeedText = DefaultSeed.ToString(CultureInfo.InvariantCulture);

        /// <summary>Goal tolerance in metres; the goal must be farther than this from the spawn.</summary>
        public float GoalTolerance = MissionEvaluator.DefaultGoalTolerance;

        public IReadOnlyList<SetupLocation> Spawns => m_Spawns;
        public IReadOnlyList<SetupLocation> Goals => m_Goals;
        public IReadOnlyList<string> Scenarios => m_Scenarios;

        /// <summary>Selected spawn index, -1 if there is none.</summary>
        public int SpawnIndex => m_SpawnIndex;

        /// <summary>Selected goal index, -1 if there is none.</summary>
        public int GoalIndex => m_GoalIndex;

        /// <summary>Selected scenario index, -1 if there is none.</summary>
        public int ScenarioIndex => m_ScenarioIndex;

        public bool HasSpawn => m_HasMapSpawn || m_SpawnIndex >= 0;
        public bool HasGoal => m_HasMapGoal || m_GoalIndex >= 0;

        /// <summary>True while the spawn is a pose picked on the map (<see cref="SpawnIndex"/> is -1 then).</summary>
        public bool IsMapSpawn => m_HasMapSpawn;

        /// <summary>True while the goal is a pose picked on the map (<see cref="GoalIndex"/> is -1 then).</summary>
        public bool IsMapGoal => m_HasMapGoal;

        /// <summary>Selected spawn. Only valid when <see cref="HasSpawn"/>.</summary>
        public SetupLocation Spawn => m_HasMapSpawn ? m_MapSpawn : m_SpawnIndex >= 0 ? m_Spawns[m_SpawnIndex] : default;

        /// <summary>Selected goal. Only valid when <see cref="HasGoal"/>.</summary>
        public SetupLocation Goal => m_HasMapGoal ? m_MapGoal : m_GoalIndex >= 0 ? m_Goals[m_GoalIndex] : default;

        /// <summary>Selected scenario name, "none" if the list is empty.</summary>
        public string Scenario => m_ScenarioIndex >= 0 ? m_Scenarios[m_ScenarioIndex] : NoScenario;

        /// <summary>Whether simulated trams run. Off by default; never blocks Start.</summary>
        public bool TramsEnabled
        {
            get => m_TramsEnabled;
            set => m_TramsEnabled = value;
        }

        /// <summary>The selectable tram headways in seconds.</summary>
        public IReadOnlyList<int> TramIntervals => TramSettings.Headways;

        /// <summary>Selected tram interval index into <see cref="TramIntervals"/>.</summary>
        public int TramIntervalIndex => m_TramIntervalIndex;

        /// <summary>The trams choice for a request.</summary>
        public TramSettings Trams => new TramSettings(m_TramsEnabled, TramSettings.Headways[m_TramIntervalIndex]);

        /// <summary>Selects a tram interval by index; out-of-range values are ignored. Returns whether it was applied.</summary>
        public bool SelectTramInterval(int index)
        {
            if (index < 0 || index >= TramSettings.Headways.Count)
                return false;
            m_TramIntervalIndex = index;
            return true;
        }

        /// <summary>The seed field text as typed.</summary>
        public string SeedText
        {
            get => m_SeedText;
            set => m_SeedText = value ?? string.Empty;
        }

        /// <summary>True when <see cref="SeedText"/> is a valid seed.</summary>
        public bool SeedValid => TryParseSeed(m_SeedText, out _);

        /// <summary>The parsed seed; <see cref="DefaultSeed"/> while the text is invalid (check <see cref="SeedValid"/>).</summary>
        public uint Seed => TryParseSeed(m_SeedText, out uint seed) ? seed : DefaultSeed;

        /// <summary>Message for an invalid seed, empty when the seed is valid.</summary>
        public string SeedError => SeedErrorFor(m_SeedText);

        /// <summary>Planar distance spawn to goal in metres; +Infinity while one of them is missing.</summary>
        public float SpawnGoalDistance =>
            HasSpawn && HasGoal ? Vector2.Distance(Spawn.Position, Goal.Position) : float.PositiveInfinity;

        /// <summary>Whether Start is allowed. The reason it is not is in <see cref="Hint"/>.</summary>
        public bool CanStart => Hint.Length == 0;

        /// <summary>Reason Start is disabled, empty when it is allowed. The seed error is reported first.</summary>
        public string Hint
        {
            get
            {
                string seedError = SeedError;
                if (seedError.Length > 0)
                    return seedError;
                if (!HasSpawn)
                    return "No spawn available.";
                if (!HasGoal)
                    return "No goal available.";
                if (SpawnGoalDistance < MinSeparation)
                    return string.Format(CultureInfo.InvariantCulture,
                        "Spawn and goal must be at least {0:0.##} m apart.", MinSeparation);
                if (!(SpawnGoalDistance > GoalTolerance))
                    return string.Format(CultureInfo.InvariantCulture,
                        "Goal is too close to the spawn (needs more than {0:0.##} m).", GoalTolerance);
                return string.Empty;
            }
        }

        /// <summary>Replaces the spawn list; keeps the chosen id, else falls back to the first entry.</summary>
        public void SetSpawns(IReadOnlyList<SetupLocation> spawns)
        {
            string keep = m_SpawnIndex >= 0 ? m_Spawns[m_SpawnIndex].Id : null;
            m_Spawns = Copy(spawns);
            m_SpawnIndex = m_HasMapSpawn ? -1 : IndexOfId(m_Spawns, keep);
        }

        /// <summary>Replaces the goal list; keeps the chosen id, else falls back to the first entry.</summary>
        public void SetGoals(IReadOnlyList<SetupLocation> goals)
        {
            string keep = m_GoalIndex >= 0 ? m_Goals[m_GoalIndex].Id : null;
            m_Goals = Copy(goals);
            m_GoalIndex = m_HasMapGoal ? -1 : IndexOfId(m_Goals, keep);
        }

        /// <summary>
        /// Replaces the scenario names; keeps the chosen name, else falls back to "none" (or the first entry when
        /// "none" is absent).
        /// </summary>
        public void SetScenarios(IReadOnlyList<string> scenarios)
        {
            string keep = m_ScenarioIndex >= 0 ? m_Scenarios[m_ScenarioIndex] : null;
            m_Scenarios = new List<string>();
            if (scenarios != null)
                for (int i = 0; i < scenarios.Count; i++)
                    m_Scenarios.Add(scenarios[i] ?? string.Empty);

            m_ScenarioIndex = m_Scenarios.Count == 0 ? -1 : 0;
            int wanted = keep != null ? m_Scenarios.IndexOf(keep) : -1;
            if (wanted < 0)
                wanted = m_Scenarios.IndexOf(NoScenario);
            if (wanted >= 0)
                m_ScenarioIndex = wanted;
        }

        /// <summary>
        /// Filters scenario names for a city. <paramref name="cities"/> is parallel to <paramref name="names"/> (the
        /// scenario's city, null or empty if it applies everywhere). <see cref="NoScenario"/> and scenarios without a
        /// city stay, scenarios of another city go. The order is kept. A missing or empty <paramref name="city"/> keeps
        /// everything. Feed the result to <see cref="SetScenarios"/>, which keeps the previous choice by name.
        /// </summary>
        public static List<string> FilterScenarios(IReadOnlyList<string> names, IReadOnlyList<string> cities, string city)
        {
            var result = new List<string>();
            if (names == null)
                return result;
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i] ?? string.Empty;
                string scenarioCity = cities != null && i < cities.Count ? cities[i] : null;
                if (name == NoScenario || string.IsNullOrEmpty(scenarioCity) || string.IsNullOrEmpty(city)
                    || scenarioCity == city)
                    result.Add(name);
            }
            return result;
        }

        /// <summary>Selects a spawn by index; out-of-range values are ignored. Returns whether it was applied.</summary>
        public bool SelectSpawn(int index)
        {
            if (index < 0 || index >= m_Spawns.Count)
                return false;
            m_SpawnIndex = index;
            m_HasMapSpawn = false;
            return true;
        }

        /// <summary>Selects a goal by index; out-of-range values are ignored. Returns whether it was applied.</summary>
        public bool SelectGoal(int index)
        {
            if (index < 0 || index >= m_Goals.Count)
                return false;
            m_GoalIndex = index;
            m_HasMapGoal = false;
            return true;
        }

        /// <summary>
        /// Uses a pose picked on the map as the spawn, replacing the dropdown choice. The id is
        /// <see cref="MapLocationId.Format"/> (position rounded to 0.1 m, yaw to 1 degree). Selecting a named spawn
        /// again clears the pick. Returns false for a non-finite position.
        /// </summary>
        public bool SetMapSpawn(Vector2 position, float yawDeg)
        {
            if (!MakeMapLocation(position, yawDeg, out m_MapSpawn))
                return false;
            m_HasMapSpawn = true;
            m_SpawnIndex = -1;
            return true;
        }

        /// <summary>Uses a pose picked on the map as the goal. Same rules as <see cref="SetMapSpawn"/>.</summary>
        public bool SetMapGoal(Vector2 position, float yawDeg)
        {
            if (!MakeMapLocation(position, yawDeg, out m_MapGoal))
                return false;
            m_HasMapGoal = true;
            m_GoalIndex = -1;
            return true;
        }

        static bool MakeMapLocation(Vector2 position, float yawDeg, out SetupLocation location)
        {
            location = default;
            if (float.IsNaN(position.x) || float.IsInfinity(position.x) || float.IsNaN(position.y)
                || float.IsInfinity(position.y) || float.IsNaN(yawDeg) || float.IsInfinity(yawDeg))
                return false;
            string id = MapLocationId.Format(position, yawDeg);
            if (!MapLocationId.TryParse(id, out Vector2 rounded, out _))
                return false;
            string name = string.Format(CultureInfo.InvariantCulture, "map ({0:0.0}, {1:0.0})", rounded.x, rounded.y);
            location = new SetupLocation(id, name, rounded);
            return true;
        }

        /// <summary>Selects a scenario by index; out-of-range values are ignored. Returns whether it was applied.</summary>
        public bool SelectScenario(int index)
        {
            if (index < 0 || index >= m_Scenarios.Count)
                return false;
            m_ScenarioIndex = index;
            return true;
        }

        /// <summary>
        /// Parses a seed: one to ten ASCII decimal digits with a value up to <see cref="uint.MaxValue"/>. No sign,
        /// whitespace, separators or decimal point.
        /// </summary>
        public static bool TryParseSeed(string text, out uint seed)
        {
            seed = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 10)
                return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                    return false;
            }
            return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out seed);
        }

        /// <summary>Message for an invalid seed text, empty when it parses.</summary>
        public static string SeedErrorFor(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "Seed is empty.";
            if (TryParseSeed(text, out _))
                return string.Empty;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                    return "Seed must be a whole number (digits only).";
            }
            return "Seed is too large (max " + uint.MaxValue.ToString(CultureInfo.InvariantCulture) + ").";
        }

        static List<SetupLocation> Copy(IReadOnlyList<SetupLocation> source)
        {
            if (source == null)
                return new List<SetupLocation>(k_EmptyLocations);
            var list = new List<SetupLocation>(source.Count);
            for (int i = 0; i < source.Count; i++)
                list.Add(source[i]);
            return list;
        }

        static int IndexOfId(List<SetupLocation> list, string id)
        {
            if (list.Count == 0)
                return -1;
            if (id != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Id == id)
                        return i;
                }
            }
            return 0;
        }
    }
}
