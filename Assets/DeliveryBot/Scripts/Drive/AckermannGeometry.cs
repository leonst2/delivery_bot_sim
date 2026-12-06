using UnityEngine;

namespace DeliveryBot.Drive
{
    /// <summary>
    /// Wheel contact speed divided by the rear-axle-centre speed, per wheel.
    /// </summary>
    public struct WheelSpeedRatios
    {
        public float RearLeft, RearRight, FrontLeft, FrontRight;

        /// <summary>Largest of the four ratios.</summary>
        public float Max => Mathf.Max(Mathf.Max(RearLeft, RearRight), Mathf.Max(FrontLeft, FrontRight));

        /// <summary>All wheels at the centre speed (driving straight).</summary>
        public static WheelSpeedRatios Straight => new WheelSpeedRatios
        {
            RearLeft = 1f, RearRight = 1f, FrontLeft = 1f, FrontRight = 1f
        };
    }

    /// <summary>
    /// Ackermann steering geometry for a four-wheel robot with front steering. Angles in degrees at
    /// the API (+ = left), lengths in m, curvature in 1/m. Pure functions, no state.
    /// </summary>
    public static class AckermannGeometry
    {
        /// <summary>
        /// Left and right front wheel angles (degrees) for a bicycle-model steering angle (degrees).
        /// </summary>
        public static void SteeringAngles(float bicycleAngle, float wheelbase, float frontTrack,
            out float left, out float right)
        {
            float delta = bicycleAngle * Mathf.Deg2Rad;
            if (Mathf.Abs(delta) < 1e-4f)
            {
                left = right = 0f;
                return;
            }

            float radius = wheelbase / Mathf.Tan(delta); // signed, + = turning left
            float hf = frontTrack * 0.5f;
            left = Mathf.Atan(wheelbase / (radius - hf)) * Mathf.Rad2Deg;
            right = Mathf.Atan(wheelbase / (radius + hf)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Rear-axle-centre path curvature (1/m, + = left) implied by the two front wheel angles (degrees),
        /// as the mean of the curvatures each wheel angle gives on its own.
        /// </summary>
        public static float Curvature(float left, float right, float wheelbase, float frontTrack)
        {
            float hf = frontTrack * 0.5f;
            float tl = Mathf.Tan(left * Mathf.Deg2Rad);
            float tr = Mathf.Tan(right * Mathf.Deg2Rad);
            float kl = tl / (wheelbase + hf * tl);
            float kr = tr / (wheelbase - hf * tr);
            return 0.5f * (kl + kr);
        }

        /// <summary>
        /// Wheel speed ratios (contact speed / rear-axle-centre speed) from the MEASURED front angles (degrees).
        /// Front ratios use measured angles rather than the commanded geometry: a front motor driven at the
        /// commanded-geometry speed saturates while the steering lags, and its contact force, 4.45 cm outboard
        /// of the kingpin, overpowers the 5.9 N*m servo when reversing (research.md). Each front wheel here
        /// rolls along its own heading, so the motor never pushes against the wheel's actual direction.
        /// For consistent Ackermann angles this equals sqrt(wb^2 + (R -/+ hf)^2) / |R|.
        /// </summary>
        public static WheelSpeedRatios SpeedRatios(float left, float right, float wheelbase, float frontTrack,
            float rearTrack)
        {
            float k = Curvature(left, right, wheelbase, frontTrack);
            float hf = frontTrack * 0.5f;
            float hr = rearTrack * 0.5f;

            float dl = left * Mathf.Deg2Rad;
            float dr = right * Mathf.Deg2Rad;

            // Wheel at (wheelbase, y): velocity / v0 = (1 - k*y, k*wheelbase), projected on its heading.
            return new WheelSpeedRatios
            {
                RearLeft = 1f - k * hr,
                RearRight = 1f + k * hr,
                FrontLeft = (1f - k * hf) * Mathf.Cos(dl) + k * wheelbase * Mathf.Sin(dl),
                FrontRight = (1f + k * hf) * Mathf.Cos(dr) + k * wheelbase * Mathf.Sin(dr)
            };
        }

        /// <summary>
        /// Rolling speed (m/s, + = forward along the wheel heading) that a steering rotation forces on a wheel whose
        /// contact point sits <paramref name="lateralOffset"/> metres to the left (+) of its steering axis. Turning
        /// at <paramref name="steeringRate"/> (deg/s, + = left) moves the contact point at ω × r, whose component
        /// along the heading is −ω·offset. A velocity-controlled hub motor has to add this, or it brakes the
        /// steering: with the robot's 4.45 cm scrub offset that braking moment overpowers the servo (research.md).
        /// </summary>
        public static float SteeringRollSpeed(float steeringRate, float lateralOffset)
        {
            return -steeringRate * Mathf.Deg2Rad * lateralOffset;
        }
    }
}
