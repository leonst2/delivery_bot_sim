using RosMessageTypes.DeliveryBotInterfaces;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// Tells the ROS map server which map belongs to this scene: once the bridge is connected it calls
    /// <c>/load_map</c> with <see cref="mapName"/>, once per connection (again after a reconnect). The map name is
    /// also the scene's city id, which filters the scenarios in the mission setup panel.
    /// </summary>
    public class SimMapLoader : MonoBehaviour
    {
        const string k_LoadMapService = "/load_map";

        /// <summary>The active loader, or null if the scene has none.</summary>
        public static SimMapLoader Current { get; private set; }

        [SerializeField] string mapName = "city";

        ROSConnection m_Ros;
        bool m_Registered;
        bool m_SentThisConnection;
        bool m_LoadedThisConnection;

        /// <summary>Map name, which doubles as the city id of scenario definitions.</summary>
        public string MapName => mapName;

        /// <summary>True once <c>/load_map</c> was answered successfully on the current connection.</summary>
        public bool LoadedThisConnection => m_LoadedThisConnection;

        /// <summary>
        /// Sends <c>/load_map</c> again on the current connection (from the next <c>Update</c>). The map server then
        /// republishes its latched grids, which a late subscriber (for example /map/zones, #109) would otherwise miss.
        /// Idempotent on the server side.
        /// </summary>
        public void RequestReload() => m_SentThisConnection = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        void Update()
        {
            if (!RosBridgeStatus.IsConnected)
            {
                m_SentThisConnection = false;
                m_LoadedThisConnection = false;
                return;
            }
            if (m_SentThisConnection || string.IsNullOrEmpty(mapName)) return;

            m_Ros = ROSConnection.GetOrCreateInstance();
            if (!m_Registered)
            {
                m_Ros.RegisterRosService<LoadMapRequest, LoadMapResponse>(k_LoadMapService);
                m_Registered = true;
            }
            m_SentThisConnection = true;
            string requested = mapName;
            m_Ros.SendServiceMessage<LoadMapResponse>(k_LoadMapService, new LoadMapRequest(requested), response =>
            {
                if (response != null && response.success)
                {
                    m_LoadedThisConnection = true;
                    Debug.Log($"SimMapLoader: /load_map '{requested}' ok: {response.message}");
                }
                else
                    Debug.LogWarning($"SimMapLoader: /load_map '{requested}' failed: {response?.message}");
            });
        }
    }
}
