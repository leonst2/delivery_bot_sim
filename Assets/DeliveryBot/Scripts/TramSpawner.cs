using System.Collections.Generic;
using DeliveryBot.Mission;
using DeliveryBot.Trams;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>Registry of the scene's <see cref="TramSpawner"/> (same pattern as <see cref="DynamicObjectSpawners"/>).</summary>
    public static class TramSpawners
    {
        public static TramSpawner Current { get; private set; }

        public static void Register(TramSpawner spawner) => Current = spawner;

        public static void Unregister(TramSpawner spawner)
        {
            if (Current == spawner) Current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => Current = null;
    }

    /// <summary>
    /// Sends simulated trams along the tram network of the city (<see cref="TramNetworkAsset"/>). <see cref="Begin"/>
    /// draws one value per route from a stream seeded by the run seed and builds a <see cref="TramSchedule"/>; the
    /// first departure of a route is that draw times the headway, then one per headway. It has no update loop of its
    /// own: <see cref="DynamicObjectSpawner"/> calls <see cref="Step"/> once per physics step, after the ground truth,
    /// so the order is fixed. With trams off or without a network nothing spawns.
    /// </summary>
    public class TramSpawner : MonoBehaviour
    {
        /// <summary>Ground-truth ids of tram modules start here, apart from the cyclists (1..n).</summary>
        public const uint FirstModuleId = 1000;

        public const string StreamName = "trams";

        readonly List<TramAgent> m_Agents = new List<TramAgent>();
        readonly List<TramDeparture> m_Due = new List<TramDeparture>();
        IReadOnlyList<CityImport.TramRoute> m_Routes;
        TramSchedule m_Schedule;
        Material m_Material;
        readonly HashSet<int> m_BlockedLogged = new HashSet<int>();
        long m_Steps;
        uint m_NextId = FirstModuleId;

        /// <summary>The trams currently on the network.</summary>
        public IReadOnlyList<TramAgent> Agents => m_Agents;

        /// <summary>True between <see cref="Begin"/> with trams on and <see cref="Clear"/>.</summary>
        public bool Running => m_Schedule != null;

        void OnEnable() => TramSpawners.Register(this);

        void OnDisable()
        {
            TramSpawners.Unregister(this);
            Clear();
        }

        void OnDestroy()
        {
            if (m_Material != null) Destroy(m_Material);
        }

        /// <summary>Clears, then starts the schedule when trams are on and the city has a network.</summary>
        public void Begin(TramSettings settings, uint seed)
        {
            Clear();
            if (!settings.Enabled) return;
            TramNetworkAsset asset = FindFirstObjectByType<TramNetworkAsset>();
            if (asset == null || asset.Routes.Count == 0)
            {
                Debug.LogWarning("[Trams] No tram network in the scene (re-import the city); no trams will run.");
                return;
            }
            if (DynamicObjectSpawners.Current == null)
                Debug.LogWarning("[Trams] No DynamicObjectSpawner in the scene: trams are not advanced.");

            m_Routes = asset.Routes;
            // One draw per route, in route order, from a stream of its own: other random streams are unaffected.
            var rng = new System.Random(SimRandom.StreamSeed(seed, StreamName));
            var draws = new double[m_Routes.Count];
            for (int i = 0; i < draws.Length; i++) draws[i] = rng.NextDouble();
            m_Schedule = new TramSchedule(draws, TramSettings.ValidateHeadway(settings.HeadwaySeconds));
        }

        /// <summary>Removes every tram and stops the schedule.</summary>
        public void Clear()
        {
            for (int i = 0; i < m_Agents.Count; i++)
                if (m_Agents[i] != null) Remove(m_Agents[i]);
            m_Agents.Clear();
            m_BlockedLogged.Clear();
            m_Schedule = null;
            m_Routes = null;
            m_Steps = 0;
            m_NextId = FirstModuleId;
        }

        /// <summary>One physics step: spawns the trams that are due and advances all of them.</summary>
        public void Step(float dt)
        {
            if (m_Schedule == null) return;
            double from = m_Steps * (double)dt;
            m_Steps++;
            double to = m_Steps * (double)dt;

            m_Due.Clear();
            m_Schedule.Departures(from, to, m_Due);
            for (int i = 0; i < m_Due.Count; i++)
            {
                TramDeparture d = m_Due[i];
                TramAgent fresh = TramAgent.Create(transform, m_NextId, m_Routes[d.Route], GetMaterial());
                if (fresh.FreeDistance() < TramMotion.Margin)
                {
                    // The start is occupied (the robot, or a stuck tram): skip this departure.
                    Remove(fresh);
                    if (m_BlockedLogged.Add(d.Route))
                        Debug.Log($"[Trams] Departure on route {d.Route} skipped: the start of the route is blocked.");
                    continue;
                }
                m_Agents.Add(fresh);
                m_NextId += (uint)TramPlacement.ModuleCount;
            }

            for (int i = m_Agents.Count - 1; i >= 0; i--)
            {
                TramAgent agent = m_Agents[i];
                if (agent == null) { m_Agents.RemoveAt(i); continue; }
                if (!agent.Step(dt))
                {
                    Remove(agent);
                    m_Agents.RemoveAt(i);
                }
            }
        }

        // Deactivates first so the colliders vanish at once (Destroy only acts at the end of the frame).
        static void Remove(TramAgent agent)
        {
            agent.gameObject.SetActive(false);
            Destroy(agent.gameObject);
        }

        Material GetMaterial()
        {
            if (m_Material != null) return m_Material;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            m_Material = new Material(shader) { name = "TramRuntime", color = new Color(0.85f, 0.15f, 0.12f, 1f) };
            return m_Material;
        }
    }
}
