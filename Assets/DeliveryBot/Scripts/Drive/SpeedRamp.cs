using UnityEngine;

namespace DeliveryBot.Drive
{
    /// <summary>
    /// Hub-motor style speed ramp: limits how fast the rear-axle-centre speed may change.
    /// Pure and stateless, so it is deterministic and unit-testable.
    /// </summary>
    public static class SpeedRamp
    {
        /// <summary>
        /// Moves <paramref name="current"/> toward <paramref name="target"/> (m/s).
        /// A shrinking |speed| or a sign change is limited by <paramref name="maxDeceleration"/>. While that
        /// limit is active, the step that crosses zero stops at 0 (acceleration the other way starts with the
        /// next step); with no limit the target is reached directly.
        /// A growing |speed| is limited by <paramref name="maxAcceleration"/>. A limit &lt;= 0 means
        /// unlimited in that direction. <paramref name="dt"/> &lt;= 0 returns <paramref name="current"/>.
        /// </summary>
        public static float Step(float current, float target, float maxAcceleration, float maxDeceleration, float dt)
        {
            if (dt <= 0f) return current;

            // Moving away from 0 in the direction of the target (same sign, growing magnitude).
            bool accelerating = (current * target > 0f && Mathf.Abs(target) > Mathf.Abs(current))
                                || (current == 0f && target != 0f);
            float limit = accelerating ? maxAcceleration : maxDeceleration;

            if (limit <= 0f) return target; // unlimited: reach the target directly, no zero stop

            float next = Mathf.MoveTowards(current, target, limit * dt);

            // Stop at 0 in the step that crosses it.
            if (current != 0f && next != 0f && Mathf.Sign(current) != Mathf.Sign(next)) next = 0f;
            return next;
        }

        /// <summary>
        /// Steer-before-drive start gate. Returns true (keep the ramp target at 0) while the ramped speed
        /// <paramref name="current"/> is exactly 0, a speed is commanded, and <paramref name="steeringError"/> (deg,
        /// largest front wheel error) exceeds <paramref name="tolerance"/>. Starting to move while the steering
        /// still swings between locks lets the tyre forces overpower the servo (research.md). The wait lasts at
        /// most <paramref name="maxHold"/> seconds, counted in <paramref name="heldTime"/> (reset whenever the
        /// gate isn't waiting), so a wheel that can't reach its target never blocks the robot.
        /// <paramref name="tolerance"/> &lt;= 0 disables the gate.
        /// </summary>
        public static bool HoldStart(float current, float target, float steeringError, float tolerance,
            float maxHold, float dt, ref float heldTime)
        {
            bool waiting = tolerance > 0f && current == 0f && target != 0f && steeringError > tolerance;
            if (!waiting)
            {
                heldTime = 0f;
                return false;
            }
            if (heldTime >= maxHold) return false;
            heldTime += dt;
            return true;
        }
    }
}
