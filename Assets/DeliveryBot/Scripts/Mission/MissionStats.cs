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

        // Zones (#109). The window is a reference (no copy), swapped between samples by the caller.
        sbyte[] m_ZoneData;
        double m_ZoneOriginX, m_ZoneOriginY, m_ZoneResolution;
        int m_ZoneWidth, m_ZoneHeight;
        readonly bool[] m_ZoneAllowed = new bool[128];
        bool m_ZoneHasData;
        bool m_ZonePrevOutside;
        double m_ZoneOutsideS, m_ZoneOutsideM;
        double m_ZoneCentreOutsideS, m_ZoneCentreOutsideM;
        double m_ZoneUnknownS;
        int m_ZoneExcursions;

        // Legs of a brick flow (delivery_bot_core#22). Empty for a classic one-leg mission.
        sealed class LegAcc
        {
            public int Index;
            public string Type = string.Empty;
            public string TargetId = string.Empty;
            public bool HasTarget;
            public double TargetX, TargetY;
            public bool HasStart;
            public double StartT, EndT;
            public double Driven;
            public double FinalDistance;
            public bool Closed;
            public string Status = string.Empty;
            public string Message = string.Empty;
            public bool HasCounters;
            public int Steps, Replans, Yields;
        }

        readonly List<LegAcc> m_Legs = new List<LegAcc>();
        LegAcc m_OpenLeg;

        /// <summary>
        /// Real (wall-clock) seconds of the mission, set by the caller before <see cref="ApplyTo"/>. Report only and
        /// non-deterministic: nothing else depends on it.
        /// </summary>
        public double WallDuration;

        /// <summary>Number of legs begun so far (0 for a classic mission).</summary>
        public int LegCount => m_Legs.Count;

        /// <summary>Index of the open leg, -1 when none is open.</summary>
        public int OpenLegIndex => m_OpenLeg != null ? m_OpenLeg.Index : -1;

        /// <summary>True once at least one ground-truth sample was accepted.</summary>
        public bool HasSamples => m_HasSample;

        /// <summary>Seconds with any footprint cell on a forbidden zone code (#109).</summary>
        public double ZoneOutsideSeconds => m_ZoneOutsideS;

        /// <summary>Ground-truth metres driven with any footprint cell on a forbidden zone code.</summary>
        public double ZoneOutsideMeters => m_ZoneOutsideM;

        /// <summary>Number of transitions from not-outside to outside (a start outside counts 1).</summary>
        public int ZoneExcursions => m_ZoneExcursions;

        /// <summary>Seconds with the footprint centre on a forbidden zone code.</summary>
        public double ZoneCentreOutsideSeconds => m_ZoneCentreOutsideS;

        /// <summary>Metres driven with the footprint centre on a forbidden zone code.</summary>
        public double ZoneCentreOutsideMeters => m_ZoneCentreOutsideM;

        /// <summary>Seconds without a usable centre code (no window, centre outside the window, or code 0).</summary>
        public double ZoneUnknownSeconds => m_ZoneUnknownS;

        /// <summary>True once at least one sample had a centre code other than 0 inside the window.</summary>
        public bool HasZoneData => m_ZoneHasData;

        /// <summary>
        /// Sets the zone window used by the following samples: row-major codes (row 0 = lowest y, cell (c, r) covers
        /// [origin + c * resolution, origin + (c + 1) * resolution)), kept by reference without a copy. Pass null (or
        /// width 0) for "no window". Does not clear the totals.
        /// </summary>
        public void SetZoneWindow(sbyte[] data, double originX, double originY, double resolution, int width, int height)
        {
            bool valid = data != null && width > 0 && height > 0 && resolution > 0.0
                && IsFinite(originX) && IsFinite(originY) && IsFinite(resolution)
                && (long)width * height <= data.Length;
            m_ZoneData = valid ? data : null;
            m_ZoneOriginX = originX;
            m_ZoneOriginY = originY;
            m_ZoneResolution = resolution;
            m_ZoneWidth = valid ? width : 0;
            m_ZoneHeight = valid ? height : 0;
        }

        /// <summary>
        /// Sets the allowed zone codes (plain data, because this assembly has no references). Codes 0 (no data) and
        /// above 127 are never violations. The caller passes ZoneCode.DefaultAllowed, which must equal core's zones.allowed.
        /// </summary>
        public void SetZoneAllowed(IReadOnlyList<byte> codes)
        {
            Array.Clear(m_ZoneAllowed, 0, m_ZoneAllowed.Length);
            if (codes == null)
            {
                return;
            }
            for (int i = 0; i < codes.Count; i++)
            {
                if (codes[i] < m_ZoneAllowed.Length)
                {
                    m_ZoneAllowed[codes[i]] = true;
                }
            }
        }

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
            m_Legs.Clear();
            m_OpenLeg = null;
            m_HasClearance = false;
            m_MinClearance = 0.0;
            m_LocCount = 0;
            m_LocPosSum = m_LocPosMax = m_LocYawSum = m_LocYawMax = 0.0;
            // Zone totals reset; the window and the allowed set stay.
            m_ZoneHasData = false;
            m_ZonePrevOutside = false;
            m_ZoneOutsideS = m_ZoneOutsideM = 0.0;
            m_ZoneCentreOutsideS = m_ZoneCentreOutsideM = 0.0;
            m_ZoneUnknownS = 0.0;
            m_ZoneExcursions = 0;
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

            // Interval to the previous sample, attributed to this (the later) sample like driven_m.
            double zoneD = 0.0;
            double zoneDt = 0.0;
            if (m_HasSample)
            {
                double zx = x - m_LastX;
                double zy = y - m_LastY;
                zoneD = Math.Sqrt(zx * zx + zy * zy);
                zoneDt = Math.Max(simTime - m_LastT, 0.0);
            }
            AddZoneSample(x, y, yaw, zoneD, zoneDt);

            if (!m_HasSample)
            {
                m_HasSample = true;
                m_OriginX = x;
                m_OriginY = y;
                m_OriginT = simTime;
                m_TrajX = x;
                m_TrajY = y;
                m_Trajectory.Add(new TrajectoryPoint((float)x, (float)y));
                if (m_OpenLeg != null && !m_OpenLeg.HasStart)
                {
                    m_OpenLeg.HasStart = true;
                    m_OpenLeg.StartT = simTime;
                }
            }
            else
            {
                double dx = x - m_LastX;
                double dy = y - m_LastY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                m_Driven += d;
                if (m_OpenLeg != null)
                {
                    m_OpenLeg.Driven += d;
                }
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

        void AddZoneSample(double x, double y, double yaw, double d, double dt)
        {
            bool centreOutside = false;
            bool unknown = true;
            bool outside = false;

            if (m_ZoneData != null)
            {
                double c = Math.Cos(yaw);
                double s = Math.Sin(yaw);
                double cx = x + c * MissionGeometry.FootprintCenterX;
                double cy = y + s * MissionGeometry.FootprintCenterX;

                int code;
                if (TryCode(cx, cy, out code) && code > 0)
                {
                    unknown = false;
                    m_ZoneHasData = true;
                    centreOutside = !IsZoneAllowed(code);
                }

                // Footprint: cells whose centre lies in the oriented rectangle (lower edge inclusive, upper exclusive).
                double hl = 0.5 * MissionGeometry.FootprintLength;
                double hw = 0.5 * MissionGeometry.FootprintWidth;
                double ex = Math.Abs(c) * hl + Math.Abs(s) * hw;
                double ey = Math.Abs(s) * hl + Math.Abs(c) * hw;
                double res = m_ZoneResolution;
                int c0 = Math.Max(FloorIndex((cx - ex - m_ZoneOriginX) / res), 0);
                int c1 = Math.Min(FloorIndex((cx + ex - m_ZoneOriginX) / res), m_ZoneWidth - 1);
                int r0 = Math.Max(FloorIndex((cy - ey - m_ZoneOriginY) / res), 0);
                int r1 = Math.Min(FloorIndex((cy + ey - m_ZoneOriginY) / res), m_ZoneHeight - 1);
                for (int row = r0; row <= r1 && !outside; row++)
                {
                    double py = m_ZoneOriginY + (row + 0.5) * res - cy;
                    for (int col = c0; col <= c1; col++)
                    {
                        double px = m_ZoneOriginX + (col + 0.5) * res - cx;
                        double lx = c * px + s * py;
                        double ly = -s * px + c * py;
                        if (lx < -hl || lx >= hl || ly < -hw || ly >= hw)
                        {
                            continue;
                        }
                        int v = m_ZoneData[row * m_ZoneWidth + col];
                        if (v > 0 && !IsZoneAllowed(v))
                        {
                            outside = true;
                            break;
                        }
                    }
                }
            }

            if (outside)
            {
                m_ZoneOutsideS += dt;
                m_ZoneOutsideM += d;
                if (!m_ZonePrevOutside)
                {
                    m_ZoneExcursions++;
                }
            }
            if (centreOutside)
            {
                m_ZoneCentreOutsideS += dt;
                m_ZoneCentreOutsideM += d;
            }
            if (unknown)
            {
                m_ZoneUnknownS += dt;
            }
            m_ZonePrevOutside = outside;
        }

        bool TryCode(double wx, double wy, out int code)
        {
            code = 0;
            int col = FloorIndex((wx - m_ZoneOriginX) / m_ZoneResolution);
            int row = FloorIndex((wy - m_ZoneOriginY) / m_ZoneResolution);
            if (col < 0 || row < 0 || col >= m_ZoneWidth || row >= m_ZoneHeight)
            {
                return false;
            }
            code = m_ZoneData[row * m_ZoneWidth + col];
            return true;
        }

        static int FloorIndex(double v)
        {
            return (int)Math.Max(Math.Min(Math.Floor(v), 1e9), -1e9);
        }

        bool IsZoneAllowed(int code)
        {
            return code >= 0 && code < m_ZoneAllowed.Length && m_ZoneAllowed[code];
        }

        /// <summary>
        /// Begins leg <paramref name="index"/> (closing the open one at the last sample). The leg starts at the last
        /// sample, or at the first one if none was taken yet, so legs that follow each other split the totals without
        /// gaps. A target position is optional (a wait has none). Calling it again for the open leg does nothing.
        /// </summary>
        public void BeginLeg(int index, string type, string targetId, bool hasTarget, double targetX, double targetY)
        {
            if (m_OpenLeg != null && m_OpenLeg.Index == index)
            {
                return;
            }
            CloseLeg();
            var leg = new LegAcc
            {
                Index = index,
                Type = type ?? string.Empty,
                TargetId = targetId ?? string.Empty,
                HasTarget = hasTarget && IsFinite(targetX) && IsFinite(targetY),
                TargetX = targetX,
                TargetY = targetY,
                HasStart = m_HasSample,
                StartT = m_LastT,
            };
            m_Legs.Add(leg);
            m_OpenLeg = leg;
        }

        /// <summary>Closes the open leg at the last sample and records its ground-truth distance to the target. No-op without one.</summary>
        public void CloseLeg()
        {
            LegAcc leg = m_OpenLeg;
            if (leg == null)
            {
                return;
            }
            leg.Closed = true;
            leg.EndT = m_HasSample ? m_LastT : leg.StartT;
            if (leg.HasTarget && m_HasSample)
            {
                double dx = m_LastX - leg.TargetX;
                double dy = m_LastY - leg.TargetY;
                leg.FinalDistance = Math.Sqrt(dx * dx + dy * dy);
            }
            m_OpenLeg = null;
        }

        /// <summary>
        /// Sets the status text, message and the core's counters (summed over attempts) of leg <paramref name="index"/>,
        /// open or closed. Returns false for an unknown leg.
        /// </summary>
        public bool SetLegInfo(int index, string status, string message, int steps, int replans, int yields)
        {
            for (int i = m_Legs.Count - 1; i >= 0; i--)
            {
                LegAcc leg = m_Legs[i];
                if (leg.Index != index)
                {
                    continue;
                }
                leg.Status = status ?? string.Empty;
                leg.Message = message ?? string.Empty;
                leg.Steps = Math.Max(steps, 0);
                leg.Replans = Math.Max(replans, 0);
                leg.Yields = Math.Max(yields, 0);
                leg.HasCounters = true;
                return true;
            }
            return false;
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

            CloseLeg();
            result.legs = new List<MissionLeg>(m_Legs.Count);
            int legSteps = 0, legReplans = 0, legYields = 0;
            bool legCounters = false;
            foreach (LegAcc leg in m_Legs)
            {
                result.legs.Add(new MissionLeg
                {
                    index = leg.Index,
                    type = leg.Type,
                    target_id = leg.TargetId,
                    status = leg.Status,
                    sim_duration_s = leg.HasStart ? Safe(Math.Max(leg.EndT - leg.StartT, 0.0)) : 0f,
                    driven_m = Safe(leg.Driven),
                    final_distance_m = Safe(leg.FinalDistance),
                    steps = leg.Steps,
                    replans = leg.Replans,
                    yields = leg.Yields,
                    message = leg.Message,
                    has_target = leg.HasTarget,
                    target_x = leg.HasTarget ? Safe(leg.TargetX) : 0f,
                    target_y = leg.HasTarget ? Safe(leg.TargetY) : 0f,
                });
                if (leg.HasCounters)
                {
                    legCounters = true;
                    legSteps += leg.Steps;
                    legReplans += leg.Replans;
                    legYields += leg.Yields;
                }
            }

            // A flow takes its counters from the state document, so the totals are the sums over the legs.
            bool grid = m_Legs.Count > 0 ? legCounters : m_HasGrid;
            result.has_grid_data = grid;
            result.steps = m_Legs.Count > 0 ? legSteps : (grid ? m_Steps : 0);
            result.replans = m_Legs.Count > 0 ? legReplans : (grid ? m_Replans : 0);
            result.yields = m_Legs.Count > 0 ? legYields : (grid ? m_Yields : 0);

            result.has_localization_data = m_LocCount > 0;
            result.localization_count = m_LocCount;
            result.mean_position_error_m = m_LocCount > 0 ? Safe(m_LocPosSum / m_LocCount) : 0f;
            result.max_position_error_m = Safe(m_LocPosMax);
            result.mean_yaw_error_rad = m_LocCount > 0 ? Safe(m_LocYawSum / m_LocCount) : 0f;
            result.max_yaw_error_rad = Safe(m_LocYawMax);

            result.zone_outside_s = Safe(m_ZoneOutsideS);
            result.zone_outside_m = Safe(m_ZoneOutsideM);
            result.zone_excursions = m_ZoneExcursions;
            result.zone_centre_outside_s = Safe(m_ZoneCentreOutsideS);
            result.zone_centre_outside_m = Safe(m_ZoneCentreOutsideM);
            result.zone_unknown_s = Safe(m_ZoneUnknownS);
            result.has_zone_data = m_ZoneHasData;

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
