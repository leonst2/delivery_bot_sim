using System;
using System.Collections.Generic;

namespace DeliveryBot.Mission
{
    /// <summary>A planar circle (map frame, metres), for example a cyclist.</summary>
    public readonly struct PlanarCircle
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Radius;

        public PlanarCircle(double x, double y, double radius)
        {
            X = x;
            Y = y;
            Radius = radius;
        }
    }

    /// <summary>
    /// Accumulates the run statistics of one mission (#55) and writes them into a <see cref="MissionResult"/>. Pure
    /// C#: no ROS types, no scene access, no file I/O. It is fed plain values (planar ground-truth samples once per
    /// fixed step, collisions, grid counters, cyclist circles, /pose samples). Everything except
    /// <see cref="WallDuration"/> is deterministic. Formulas follow delivery_bot_evaluation (metrics.py).
    /// </summary>
    public class MissionStats
    {
        /// <summary>Trajectory point spacing in m.</summary>
        public const double TrajectoryStep = 0.25;

        /// <summary>Contacts with the same object at most this long (s) after its previous contact are merged into one collision.</summary>
        public const double CollisionMergeWindow = 0.5;

        /// <summary>Tolerance (s) for the merge boundary, because sim-time differences can land at 0.5 +- 1e-16.</summary>
        public const double CollisionMergeEpsilon = 1e-6;

        /// <summary>Path efficiency is 0 below this driven distance (m).</summary>
        public const double MinDrivenForEfficiency = 0.01;

        /// <summary>Maximum number of ground-truth samples kept for interpolating /pose stamps.</summary>
        public const int HistoryCapacity = 128;

        struct Sample
        {
            public double T;
            public double X;
            public double Y;
            public double Yaw;
        }

        // Ground truth.
        bool m_HasSample;
        double m_OriginX, m_OriginY, m_OriginT;
        double m_LastX, m_LastY, m_LastT;
        double m_Driven;
        double m_MaxSpeed;
        readonly List<TrajectoryPoint> m_Trajectory = new List<TrajectoryPoint>();
        double m_TrajX, m_TrajY;
        readonly List<Sample> m_History = new List<Sample>();

        // Collisions.
        readonly Dictionary<string, double> m_LastContact = new Dictionary<string, double>();
        int m_Collisions;
        int m_CollisionEvents;
        double m_MaxImpulse;

        // Grid counters.
        bool m_HasGrid;
        int m_Steps, m_Replans, m_Yields;

        // Clearance.
        bool m_HasClearance;
        double m_MinClearance;

        // Localization.
        int m_LocCount;
        double m_LocPosSum, m_LocPosMax, m_LocYawSum, m_LocYawMax;

        /// <summary>
        /// Real (wall-clock) seconds of the mission, set by the caller before <see cref="ApplyTo"/>. Report only and
        /// non-deterministic: nothing else depends on it.
        /// </summary>
        public double WallDuration;

        /// <summary>True once at least one ground-truth sample was accepted.</summary>
        public bool HasSamples => m_HasSample;

        /// <summary>Clears everything for a new mission.</summary>
        public void Reset()
        {
            m_HasSample = false;
            m_OriginX = m_OriginY = m_OriginT = 0.0;
            m_LastX = m_LastY = m_LastT = 0.0;
            m_Driven = 0.0;
            m_MaxSpeed = 0.0;
            m_Trajectory.Clear();
            m_TrajX = m_TrajY = 0.0;
            m_History.Clear();
            m_LastContact.Clear();
            m_Collisions = 0;
            m_CollisionEvents = 0;
            m_MaxImpulse = 0.0;
            m_HasGrid = false;
            m_Steps = m_Replans = m_Yields = 0;
            m_HasClearance = false;
            m_MinClearance = 0.0;
            m_LocCount = 0;
            m_LocPosSum = m_LocPosMax = m_LocYawSum = m_LocYawMax = 0.0;
            WallDuration = 0.0;
        }

        /// <summary>
        /// Adds one ground-truth sample (sim time, map-frame position in m, yaw in rad, ROS convention). The first
        /// sample is the origin. Every later delta adds to the driven distance (no threshold, like core).
        /// </summary>
        public void AddSample(double simTime, double x, double y, double yaw)
        {
            if (!IsFinite(simTime) || !IsFinite(x) || !IsFinite(y) || !IsFinite(yaw))
            {
                return;
            }

            if (!m_HasSample)
            {
                m_HasSample = true;
                m_OriginX = x;
                m_OriginY = y;
                m_OriginT = simTime;
                m_TrajX = x;
                m_TrajY = y;
                m_Trajectory.Add(new TrajectoryPoint((float)x, (float)y));
            }
            else
            {
                double dx = x - m_LastX;
                double dy = y - m_LastY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                m_Driven += d;
                double dt = simTime - m_LastT;
                if (dt > 0.0)
                {
                    m_MaxSpeed = Math.Max(m_MaxSpeed, d / dt);
                }

                double tx = x - m_TrajX;
                double ty = y - m_TrajY;
                if (Math.Sqrt(tx * tx + ty * ty) >= TrajectoryStep)
                {
                    m_Trajectory.Add(new TrajectoryPoint((float)x, (float)y));
                    m_TrajX = x;
                    m_TrajY = y;
                }
            }

            m_LastX = x;
            m_LastY = y;
            m_LastT = simTime;

            if (m_History.Count >= HistoryCapacity)
            {
                m_History.RemoveAt(0);
            }
            m_History.Add(new Sample { T = simTime, X = x, Y = y, Yaw = yaw });
        }

        /// <summary>
        /// Adds a collision event. A contact at most <see cref="CollisionMergeWindow"/> s after that object's
        /// previous contact is merged into one collision (sliding window: every contact moves the window). Calls with a
        /// non-finite simTime are ignored (neither counted nor in the window).
        /// </summary>
        public void AddCollision(double simTime, string objectId, double impulse)
        {
            if (!IsFinite(simTime))
            {
                return;
            }
            string key = objectId ?? string.Empty;
            m_CollisionEvents++;
            if (IsFinite(impulse))
            {
                m_MaxImpulse = Math.Max(m_MaxImpulse, impulse);
            }
            if (!m_LastContact.TryGetValue(key, out double previous) || simTime - previous > CollisionMergeWindow + CollisionMergeEpsilon)
            {
                m_Collisions++;
            }
            m_LastContact[key] = simTime;
        }

        /// <summary>
        /// Records the grid-step counters. The caller filters (goal, timing); the largest value seen of each is kept.
        /// </summary>
        public void SetGridCounters(int steps, int replans, int yields)
        {
            if (!m_HasGrid)
            {
                m_HasGrid = true;
                m_Steps = steps;
                m_Replans = replans;
                m_Yields = yields;
                return;
            }
            m_Steps = Math.Max(m_Steps, steps);
            m_Replans = Math.Max(m_Replans, replans);
            m_Yields = Math.Max(m_Yields, yields);
        }

        /// <summary>
        /// Updates the minimum clearance between the robot footprint and the given circles (negative = overlap).
        /// Does nothing for an empty list.
        /// </summary>
        public void UpdateClearance(double robotX, double robotY, double robotYaw, IReadOnlyList<PlanarCircle> circles)
        {
            if (circles == null)
            {
                return;
            }
            for (int i = 0; i < circles.Count; i++)
            {
                PlanarCircle c = circles[i];
                double clearance = MissionGeometry.FootprintClearance(robotX, robotY, robotYaw, c.X, c.Y, c.Radius);
                if (!IsFinite(clearance))
                {
                    continue;
                }
                if (!m_HasClearance || clearance < m_MinClearance)
                {
                    m_MinClearance = clearance;
                    m_HasClearance = true;
                }
            }
        }

        /// <summary>
        /// Adds one localization sample: the /pose estimate (map frame) stamped at <paramref name="stamp"/>,
        /// compared with the ground truth interpolated at that stamp. Skipped when the stamp is outside the history
        /// or the neighbouring samples are more than <see cref="MissionGeometry.InterpolationGap"/> apart.
        /// Returns whether it was used.
        /// </summary>
        public bool AddLocalization(double stamp, double x, double y, double yaw)
        {
            if (!IsFinite(stamp) || !IsFinite(x) || !IsFinite(y) || !IsFinite(yaw))
            {
                return false;
            }

            // Last history sample with time <= stamp (history is ordered by time).
            int i = -1;
            for (int k = m_History.Count - 1; k >= 0; k--)
            {
                if (m_History[k].T <= stamp)
                {
                    i = k;
                    break;
                }
            }
            if (i < 0)
            {
                return false;
            }
            Sample a = m_History[i];
            Sample b = i + 1 < m_History.Count ? m_History[i + 1] : a;

            if (!MissionGeometry.TryInterpolatePose(
                    a.T, a.X, a.Y, a.Yaw, b.T, b.X, b.Y, b.Yaw, stamp, MissionGeometry.InterpolationGap,
                    out double gx, out double gy, out double gyaw))
            {
                return false;
            }

            double dx = x - gx;
            double dy = y - gy;
            double pos = Math.Sqrt(dx * dx + dy * dy);
            double yawErr = Math.Abs(MissionGeometry.Wrap(yaw - gyaw));
            m_LocCount++;
            m_LocPosSum += pos;
            m_LocYawSum += yawErr;
            m_LocPosMax = Math.Max(m_LocPosMax, pos);
            m_LocYawMax = Math.Max(m_LocYawMax, yawErr);
            return true;
        }

        /// <summary>
        /// Copies the statistics into <paramref name="result"/> (the identity, outcome and SimDuration fields are
        /// the caller's). All written values are finite; a non-finite <c>FinalDistanceToGoal</c> (+Infinity when no
        /// sample was taken) is replaced by 0.
        /// </summary>
        public void ApplyTo(MissionResult result)
        {
            if (result == null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            double straight = 0.0;
            if (m_HasSample)
            {
                double dx = m_LastX - m_OriginX;
                double dy = m_LastY - m_OriginY;
                straight = Math.Sqrt(dx * dx + dy * dy);
            }
            double duration = m_HasSample ? m_LastT - m_OriginT : 0.0;

            result.driven_m = Safe(m_Driven);
            result.straight_m = Safe(straight);
            result.path_efficiency = m_Driven < MinDrivenForEfficiency ? 0f : Safe(straight / m_Driven);
            result.avg_speed_mps = duration > 0.0 ? Safe(m_Driven / duration) : 0f;
            result.max_speed_mps = Safe(m_MaxSpeed);
            result.wall_duration_s = IsFinite(WallDuration) ? WallDuration : 0.0;

            result.collisions = m_Collisions;
            result.collision_events = m_CollisionEvents;
            result.max_collision_impulse = Safe(m_MaxImpulse);

            result.has_clearance_data = m_HasClearance;
            result.dynamic_min_m = m_HasClearance ? Safe(m_MinClearance) : 0f;

            result.has_grid_data = m_HasGrid;
            result.steps = m_HasGrid ? m_Steps : 0;
            result.replans = m_HasGrid ? m_Replans : 0;
            result.yields = m_HasGrid ? m_Yields : 0;

            result.has_localization_data = m_LocCount > 0;
            result.localization_count = m_LocCount;
            result.mean_position_error_m = m_LocCount > 0 ? Safe(m_LocPosSum / m_LocCount) : 0f;
            result.max_position_error_m = Safe(m_LocPosMax);
            result.mean_yaw_error_rad = m_LocCount > 0 ? Safe(m_LocYawSum / m_LocCount) : 0f;
            result.max_yaw_error_rad = Safe(m_LocYawMax);

            if (!IsFinite(result.FinalDistanceToGoal))
            {
                result.FinalDistanceToGoal = 0f;
            }

            // Thinned trajectory plus the last sample.
            result.trajectory = new List<TrajectoryPoint>(m_Trajectory);
            if (m_HasSample && (m_TrajX != m_LastX || m_TrajY != m_LastY))
            {
                result.trajectory.Add(new TrajectoryPoint((float)m_LastX, (float)m_LastY));
            }
        }

        static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        static float Safe(double v)
        {
            if (!IsFinite(v))
            {
                return 0f;
            }
            float f = (float)v;
            return IsFinite(f) ? f : 0f;
        }
    }
}
