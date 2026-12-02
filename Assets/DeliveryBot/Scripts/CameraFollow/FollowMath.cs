using UnityEngine;

namespace DeliveryBot.CameraFollow
{
    /// <summary>
    /// Pose of the third-person follow camera (#72), in Unity world space: behind and above the robot along its
    /// horizontal heading, looking at a point slightly ahead of it. Pure functions, so they can be tested without a
    /// scene; <c>FollowCamera</c> applies them.
    /// </summary>
    public static class FollowMath
    {
        /// <summary>
        /// The robot's heading on the ground plane (unit length). Falls back to +Z when the forward vector is
        /// (nearly) vertical, e.g. a robot on its nose.
        /// </summary>
        public static Vector3 Heading(Vector3 forward)
        {
            var flat = new Vector3(forward.x, 0f, forward.z);
            return flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward;
        }

        /// <summary>Camera position: <paramref name="distance"/> m behind the robot and <paramref name="height"/> m above it.</summary>
        public static Vector3 DesiredPosition(Vector3 robot, Vector3 heading, float distance, float height) =>
            robot - heading * distance + Vector3.up * height;

        /// <summary>The point the camera looks at: <paramref name="ahead"/> m in front of the robot, <paramref name="height"/> m up.</summary>
        public static Vector3 LookAt(Vector3 robot, Vector3 heading, float ahead, float height) =>
            robot + heading * ahead + Vector3.up * height;

        /// <summary>
        /// Fraction of the remaining way to move in a frame of <paramref name="dt"/> seconds for exponential
        /// smoothing with <paramref name="timeConstant"/> seconds: frame-rate independent (two half frames move as far
        /// as one whole frame). 1 (no smoothing) for a time constant of 0.
        /// </summary>
        public static float SmoothingFactor(float dt, float timeConstant)
        {
            if (timeConstant <= 0f) return 1f;
            if (dt <= 0f) return 0f;
            return 1f - Mathf.Exp(-dt / timeConstant);
        }

        /// <summary>Whether the robot jumped (sim reset, teleport) instead of driving: the camera then snaps.</summary>
        public static bool IsTeleport(Vector3 previous, Vector3 current, float maxJump) =>
            (current - previous).sqrMagnitude > maxJump * maxJump;

        /// <summary>
        /// Yaw (degrees, positive = turn right) that puts a point straight ahead of the camera at horizontal viewport
        /// position <paramref name="viewportX"/> (0 = left edge, 0.5 = centre, 1 = right edge), for a camera with
        /// <paramref name="verticalFovDegrees"/> and <paramref name="aspect"/> (width / height). Used to show the
        /// robot in the gap between the HUD's panels instead of behind one.
        /// </summary>
        public static float YawForViewportX(float viewportX, float verticalFovDegrees, float aspect)
        {
            float tanHalfHorizontal = Mathf.Tan(0.5f * verticalFovDegrees * Mathf.Deg2Rad) * aspect;
            return Mathf.Atan((1f - 2f * Mathf.Clamp01(viewportX)) * tanHalfHorizontal) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Distance along a ray from the robot towards the camera that stays clear of an obstacle hit at
        /// <paramref name="hitDistance"/> (from a sphere cast), never closer than <paramref name="minDistance"/>.
        /// </summary>
        public static float ClearDistance(float wanted, float hitDistance, float minDistance) =>
            Mathf.Clamp(hitDistance, Mathf.Min(minDistance, wanted), wanted);
    }
}
