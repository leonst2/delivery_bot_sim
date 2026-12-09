using DeliveryBot.CameraFollow;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryBot
{
    /// <summary>
    /// Third-person follow camera for the 3D view (#72). Put it on the scene's main camera: in follow mode it sits
    /// behind and above the robot along its heading and looks slightly ahead of it, smoothed in LateUpdate, snapping
    /// after a teleport (sim reset) and pulled in front of buildings. <see cref="toggleKey"/> switches to the camera's
    /// original fixed pose and back. Display only: it doesn't touch physics, sensors or ROS. It stays the same camera
    /// object, so <c>Camera.main</c> users (CameraPanel's stand-in view) keep working.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FollowCamera : MonoBehaviour
    {
        const float k_SearchInterval = 1f; // s between searches for the robot

        [Tooltip("Follow the robot (true) or keep the camera's original fixed pose.")]
        public bool follow = true;
        public Key toggleKey = Key.C;

        [Header("Pose (m)")]
        public float distance = 4f;
        public float height = 2f;
        [Tooltip("The camera looks at a point this far ahead of the robot …")]
        public float lookAhead = 1.5f;
        [Tooltip("… and this high above the ground.")]
        public float lookHeight = 0.5f;
        [Tooltip("Horizontal screen position of the robot (0 = left, 0.5 = centre). The default is the middle of the free "
                 + "strip between the HUD's left panels (to 27 % of the width) and the camera column (from 76 %).")]
        [Range(0f, 1f)] public float robotViewportX = 0.51f;

        [Header("Motion")]
        [Tooltip("Smoothing time constant (s); 0 = rigidly attached.")]
        public float timeConstant = 0.25f;
        [Tooltip("A robot jump larger than this (m) between frames is a teleport: the camera snaps.")]
        public float maxJump = 5f;

        [Header("Obstacles")]
        [Tooltip("Radius of the sphere cast from the robot to the camera position (m).")]
        public float collisionRadius = 0.3f;
        [Tooltip("The camera never comes closer to the robot than this (m).")]
        public float minDistance = 1f;
        [Tooltip("Layers that don't block the camera, in addition to Robot, Dynamic and UI.")]
        public LayerMask excludedLayers;

        DeliveryBotDrive m_Robot;
        float m_NextSearch;
        Vector3 m_FixedPosition;
        Quaternion m_FixedRotation;
        bool m_HasPose;
        Vector3 m_Position, m_Look, m_LastTarget;
        int m_ObstacleMask;
        Camera m_Camera;

        void Awake()
        {
            m_Camera = GetComponent<Camera>();
            m_FixedPosition = transform.position;
            m_FixedRotation = transform.rotation;
            m_ObstacleMask = ~(LayerBit("Robot") | LayerBit("Dynamic") | LayerBit("UI") | excludedLayers.value);
        }

        static int LayerBit(string layer)
        {
            int index = LayerMask.NameToLayer(layer);
            return index >= 0 ? 1 << index : 0;
        }

        public void SetFollow(bool on)
        {
            follow = on;
            m_HasPose = false; // snap when following starts again
            if (!on) transform.SetPositionAndRotation(m_FixedPosition, m_FixedRotation);
        }

        void LateUpdate()
        {
            var keyboard = HudInput.KeyboardBlocked ? null : Keyboard.current;
            if (keyboard != null && keyboard[toggleKey].wasPressedThisFrame) SetFollow(!follow);
            if (!follow) return;

            if ((m_Robot == null || m_Robot.Root == null) && Time.unscaledTime >= m_NextSearch)
            {
                m_NextSearch = Time.unscaledTime + k_SearchInterval;
                m_Robot = FindFirstObjectByType<DeliveryBotDrive>();
            }
            if (m_Robot == null || m_Robot.Root == null) return; // no robot: stay where we are

            Transform robot = m_Robot.Root.transform;
            Vector3 target = robot.position;
            Vector3 heading = FollowMath.Heading(robot.forward);
            Vector3 look = FollowMath.LookAt(target, heading, lookAhead, lookHeight);
            Vector3 desired = KeepClear(target + Vector3.up * lookHeight,
                FollowMath.DesiredPosition(target, heading, distance, height));

            if (!m_HasPose || FollowMath.IsTeleport(m_LastTarget, target, maxJump))
            {
                m_Position = desired;
                m_Look = look;
                m_HasPose = true;
            }
            else
            {
                float a = FollowMath.SmoothingFactor(Time.deltaTime, timeConstant);
                m_Position = Vector3.Lerp(m_Position, desired, a);
                m_Look = Vector3.Lerp(m_Look, look, a);
            }
            m_LastTarget = target;

            Vector3 view = m_Look - m_Position;
            if (view.sqrMagnitude < 1e-6f) return;
            // Turn sideways so the robot shows at robotViewportX instead of behind a HUD panel.
            float yaw = FollowMath.YawForViewportX(robotViewportX, m_Camera.fieldOfView, m_Camera.aspect);
            transform.SetPositionAndRotation(m_Position,
                Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.LookRotation(view, Vector3.up));
        }

        /// <summary>The camera position, pulled towards the robot if a static collider is in between.</summary>
        Vector3 KeepClear(Vector3 origin, Vector3 desired)
        {
            Vector3 ray = desired - origin;
            float wanted = ray.magnitude;
            if (wanted < 1e-4f) return desired;
            Vector3 direction = ray / wanted;
            if (!Physics.SphereCast(origin, collisionRadius, direction, out RaycastHit hit, wanted, m_ObstacleMask,
                    QueryTriggerInteraction.Ignore))
                return desired;
            return origin + direction * FollowMath.ClearDistance(wanted, hit.distance, minDistance);
        }
    }
}
