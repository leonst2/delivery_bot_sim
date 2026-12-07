using System;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Pure planar geometry for the run statistics. No ROS types and no scene access. The formulas match
    /// delivery_bot_evaluation (geometry.py: Footprint.distance, Trajectory.at, wrap).
    /// </summary>
    public static class MissionGeometry
    {
        /// <summary>Footprint length along base_link x in m (URDF base_link collision box).</summary>
        public const double FootprintLength = 0.66;

        /// <summary>Footprint width along base_link y in m.</summary>
        public const double FootprintWidth = 0.54;

        /// <summary>Footprint centre ahead of base_link along the heading, in m.</summary>
        public const double FootprintCenterX = 0.245;

        /// <summary>Largest gap between two samples that is still interpolated across, in s.</summary>
        public const double InterpolationGap = 0.1;

        /// <summary>Wraps an angle into [-pi, pi).</summary>
        public static double Wrap(double angle)
        {
            double twoPi = 2.0 * Math.PI;
            double r = (angle + Math.PI) % twoPi;
            if (r < 0.0)
            {
                r += twoPi;
            }
            return r - Math.PI;
        }

        /// <summary>
        /// Distance in m from the robot footprint to a point, 0 when the point is inside. The pose is the planar
        /// base_link position and yaw (counter-clockwise from the map x axis, ROS convention).
        /// </summary>
        public static double FootprintDistance(double baseX, double baseY, double yaw, double pointX, double pointY)
        {
            double c = Math.Cos(yaw);
            double s = Math.Sin(yaw);
            double dx = pointX - baseX;
            double dy = pointY - baseY;
            double lx = c * dx + s * dy - FootprintCenterX;
            double ly = -s * dx + c * dy;
            double ox = Math.Max(Math.Abs(lx) - 0.5 * FootprintLength, 0.0);
            double oy = Math.Max(Math.Abs(ly) - 0.5 * FootprintWidth, 0.0);
            return Math.Sqrt(ox * ox + oy * oy);
        }

        /// <summary>
        /// Clearance in m from the footprint to a circle: the distance to its centre minus its radius,
        /// negative when they overlap.
        /// </summary>
        public static double FootprintClearance(double baseX, double baseY, double yaw,
            double circleX, double circleY, double circleRadius)
        {
            return FootprintDistance(baseX, baseY, yaw, circleX, circleY) - circleRadius;
        }

        /// <summary>
        /// Pose at <paramref name="t"/> between two timed samples: linear in position, shortest arc in yaw.
        /// Returns false when t lies outside [t0, t1] or the samples are more than <paramref name="maxGap"/>
        /// apart (an exact hit on a sample time always succeeds, like core).
        /// </summary>
        public static bool TryInterpolatePose(
            double t0, double x0, double y0, double yaw0,
            double t1, double x1, double y1, double yaw1,
            double t, double maxGap,
            out double x, out double y, out double yaw)
        {
            if (t == t0)
            {
                x = x0; y = y0; yaw = yaw0;
                return true;
            }
            if (t == t1)
            {
                x = x1; y = y1; yaw = yaw1;
                return true;
            }
            x = 0.0; y = 0.0; yaw = 0.0;
            if (t1 <= t0 || t < t0 || t > t1 || t1 - t0 > maxGap)
            {
                return false;
            }
            double f = (t - t0) / (t1 - t0);
            x = x0 + f * (x1 - x0);
            y = y0 + f * (y1 - y0);
            yaw = Wrap(yaw0 + f * Wrap(yaw1 - yaw0));
            return true;
        }
    }
}
