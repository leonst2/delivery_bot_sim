using System;
using DeliveryBot.Mission;
using RosMessageTypes.DeliveryBotInterfaces;
using RosMessageTypes.Std;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// ROS client of the core mission manager (delivery_bot_core#22): calls <c>/mission/start</c>
    /// (<c>delivery_bot_interfaces/StartMission</c>) and <c>/mission/cancel</c> (<c>std_srvs/Trigger</c>) and follows
    /// the latched <c>/mission/state</c> JSON (<c>std_msgs/String</c>). Modelled on <see cref="SimMapLoader"/>: the
    /// services are registered once, while connected. Never publishes a topic. Both calls are refused at once (the
    /// callback runs synchronously with a message) while <see cref="RosBridgeStatus.IsConnected"/> is false; a missing
    /// response is the caller's timeout to handle, a late callback still arrives and the caller must ignore it.
    /// </summary>
    public class MissionFlowClient : MonoBehaviour
    {
        const string k_StartService = "/mission/start";
        const string k_CancelService = "/mission/cancel";

        [SerializeField] string stateTopic = "/mission/state";

        ROSConnection m_Ros;
        bool m_Registered;

        /// <summary>The newest parsed <c>/mission/state</c> document, null until one arrived.</summary>
        public MissionStateDoc LatestDoc { get; private set; }

        /// <summary>Raised for every parsed state document, on the main thread.</summary>
        public event Action<MissionStateDoc> StateReceived;

        void Awake()
        {
            // Subscribed once at scene load (the endpoint subscribes volatile, so the latched sample can be missed:
            // the controller only needs the updates after its own start). ROSConnection has no Unsubscribe.
            ROSConnection.GetOrCreateInstance().Subscribe<StringMsg>(stateTopic, OnState);
        }

        void OnState(StringMsg msg)
        {
            if (msg == null || !MissionStateDoc.TryParse(msg.data, out MissionStateDoc doc)) return;
            LatestDoc = doc;
            StateReceived?.Invoke(doc);
        }

        bool EnsureRegistered()
        {
            if (!RosBridgeStatus.IsConnected) return false;
            m_Ros = ROSConnection.GetOrCreateInstance();
            if (!m_Registered)
            {
                m_Ros.RegisterRosService<StartMissionRequest, StartMissionResponse>(k_StartService);
                m_Ros.RegisterRosService<TriggerRequest, TriggerResponse>(k_CancelService);
                m_Registered = true;
            }
            return true;
        }

        /// <summary>
        /// Calls <c>/mission/start</c> with an inline mission. The callback gets (accepted, message, missionId); it runs
        /// at once with accepted = false when ROS is not connected.
        /// </summary>
        public void StartMission(string missionJson, Action<bool, string, string> callback)
        {
            if (!EnsureRegistered())
            {
                callback?.Invoke(false, "ROS is not connected", string.Empty);
                return;
            }
            var request = new StartMissionRequest(string.Empty, missionJson ?? string.Empty);
            m_Ros.SendServiceMessage<StartMissionResponse>(k_StartService, request, response =>
            {
                if (response == null) callback?.Invoke(false, "no response", string.Empty);
                else callback?.Invoke(response.accepted, response.message ?? string.Empty, response.mission_id ?? string.Empty);
            });
        }

        /// <summary>
        /// Calls <c>/mission/cancel</c>. The callback gets (success, message); success is false without a running mission.
        /// It runs at once with success = false when ROS is not connected.
        /// </summary>
        public void Cancel(Action<bool, string> callback)
        {
            if (!EnsureRegistered())
            {
                callback?.Invoke(false, "ROS is not connected");
                return;
            }
            m_Ros.SendServiceMessage<TriggerResponse>(k_CancelService, new TriggerRequest(), response =>
            {
                if (response == null) callback?.Invoke(false, "no response");
                else callback?.Invoke(response.success, response.message ?? string.Empty);
            });
        }
    }
}
