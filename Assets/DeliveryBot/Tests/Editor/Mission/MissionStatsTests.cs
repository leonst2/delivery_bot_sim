using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MissionStatsTests
    {
        const double Eps = 1e-6;
        const double Tick = 1.0 / 64.0; // exactly representable sample period

        static MissionResult Apply(MissionStats stats)
        {
            var r = new MissionResult();
            stats.ApplyTo(r);
            return r;
        }

        // ---- Samples ----

        [Test]
        public void FirstSample_IsOriginAndFirstTrajectoryPoint()
        {
            var s = new MissionStats();
            Assert.IsFalse(s.HasSamples);
            s.AddSample(1.0, 3.0, -2.0, 0.0);
            Assert.IsTrue(s.HasSamples);
            MissionResult r = Apply(s);
            Assert.AreEqual(1, r.trajectory.Count);
            Assert.AreEqual(3f, r.trajectory[0].x);
            Assert.AreEqual(-2f, r.trajectory[0].y);
        }

        [Test]
        public void SingleSample_AllDistancesZero()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 1.0, 1.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(0f, r.driven_m);
            Assert.AreEqual(0f, r.straight_m);
            Assert.AreEqual(0f, r.path_efficiency);
            Assert.AreEqual(0f, r.avg_speed_mps);
        }

        [Test]
        public void StraightRun_DrivenEqualsStraight_EfficiencyOne()
        {
            var s = new MissionStats();
            for (int k = 0; k <= 64; k++)
            {
                s.AddSample(k * Tick, k * 0.0625, 0.0, 0.0);
            }
            MissionResult r = Apply(s);
            Assert.AreEqual(4.0, r.driven_m, Eps);
            Assert.AreEqual(4.0, r.straight_m, Eps);
            Assert.AreEqual(1.0, r.path_efficiency, Eps);
        }

        [Test]
        public void LShapedPath_EfficiencyBelowOne()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 3.0, 0.0, 0.0);
            s.AddSample(2.0, 3.0, 4.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(7.0, r.driven_m, Eps);
            Assert.AreEqual(5.0, r.straight_m, Eps);
            Assert.AreEqual(5.0 / 7.0, r.path_efficiency, Eps);
        }

        [Test]
        public void UTurn_EfficiencyBelowOne()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 1.0, 0.0, 0.0);
            s.AddSample(2.0, 0.5, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(1.5, r.driven_m, Eps);
            Assert.AreEqual(0.5, r.straight_m, Eps);
            Assert.Less(r.path_efficiency, 1f);
            Assert.AreEqual(0.5 / 1.5, r.path_efficiency, Eps);
        }

        [Test]
        public void JitterIsAddedToDrivenWithoutThreshold()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 0.001, 0.0, 0.0);
            s.AddSample(2.0, 0.0, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(0.002, r.driven_m, 1e-7);
        }

        [Test]
        public void Efficiency_IsZeroBelowOneCentimetre()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 0.005, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(0.005, r.driven_m, 1e-7);
            Assert.AreEqual(0f, r.path_efficiency);
        }

        [Test]
        public void NonFiniteSamples_AreIgnored()
        {
            var s = new MissionStats();
            s.AddSample(double.NaN, 0.0, 0.0, 0.0);
            s.AddSample(0.0, double.PositiveInfinity, 0.0, 0.0);
            s.AddSample(0.0, 0.0, double.NaN, 0.0);
            s.AddSample(0.0, 0.0, 0.0, double.NegativeInfinity);
            Assert.IsFalse(s.HasSamples);

            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, double.NaN, 5.0, 0.0);
            s.AddSample(2.0, 1.0, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(1.0, r.driven_m, Eps);
            Assert.AreEqual(0.5, r.avg_speed_mps, Eps);
        }

        [Test]
        public void MaxSpeed_FromPositionDelta_IgnoresNonPositiveDt()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(0.5, 1.0, 0.0, 0.0);   // 2 m/s
            s.AddSample(0.5, 6.0, 0.0, 0.0);   // dt = 0: ignored for speed
            s.AddSample(0.25, 7.0, 0.0, 0.0);  // dt < 0: ignored for speed
            MissionResult r = Apply(s);
            Assert.AreEqual(2.0, r.max_speed_mps, Eps);
        }

        [Test]
        public void AvgSpeed_IsDrivenOverSampleSpan()
        {
            var s = new MissionStats();
            s.AddSample(1.0, 0.0, 0.0, 0.0);
            s.AddSample(2.0, 1.0, 0.0, 0.0);
            s.AddSample(3.0, 4.0, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(4.0 / 2.0, r.avg_speed_mps, Eps);
        }

        [Test]
        public void AvgSpeed_ZeroForZeroSpan()
        {
            var s = new MissionStats();
            s.AddSample(1.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 1.0, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(1.0, r.driven_m, Eps);
            Assert.AreEqual(0f, r.avg_speed_mps);
        }

        [Test]
        public void AvgSpeed_MatchesDrivenOverSimDuration()
        {
            var s = new MissionStats();
            double first = 10.0, last = 10.0;
            for (int k = 0; k <= 128; k++)
            {
                last = 10.0 + k * Tick;
                s.AddSample(last, k * 0.03125, 0.0, 0.0);
            }
            var r = new MissionResult { SimDuration = last - first };
            s.ApplyTo(r);
            Assert.AreEqual(r.driven_m / r.SimDuration, r.avg_speed_mps, 1e-5);
        }

        // ---- Trajectory ----

        [Test]
        public void Trajectory_SpacingAtLeastQuarterMetre_ExactCounts()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 0.125, 0.0, 0.0);  // too close
            s.AddSample(2.0, 0.25, 0.0, 0.0);   // exactly 0.25 counts
            s.AddSample(3.0, 0.375, 0.0, 0.0);  // 0.125 from last point
            s.AddSample(4.0, 0.5, 0.0, 0.0);    // 0.25 from last point
            MissionResult r = Apply(s);
            Assert.AreEqual(3, r.trajectory.Count);
            Assert.AreEqual(0f, r.trajectory[0].x);
            Assert.AreEqual(0.25f, r.trajectory[1].x);
            Assert.AreEqual(0.5f, r.trajectory[2].x);
        }

        [Test]
        public void Trajectory_LastSampleAppendedOnce()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 0.25, 0.0, 0.0);
            s.AddSample(2.0, 0.3125, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(3, r.trajectory.Count);
            Assert.AreEqual(0.3125f, r.trajectory[2].x);
        }

        [Test]
        public void Trajectory_NoDuplicateWhenLastAlreadyStored()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 0.25, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(2, r.trajectory.Count);
        }

        [Test]
        public void Trajectory_NoSamples_Empty()
        {
            MissionResult r = Apply(new MissionStats());
            Assert.AreEqual(0, r.trajectory.Count);
        }

        [Test]
        public void ApplyTo_ReturnsCopyOfTrajectory()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 1.0, 0.0, 0.0);
            s.AddSample(2.0, 1.1, 0.0, 0.0);

            var first = new MissionResult();
            s.ApplyTo(first);
            int count = first.trajectory.Count;
            first.trajectory.Clear();
            first.trajectory.Add(new TrajectoryPoint(99f, 99f));

            var second = new MissionResult();
            s.ApplyTo(second);
            var third = new MissionResult();
            s.ApplyTo(third);
            Assert.AreEqual(count, second.trajectory.Count);
            Assert.AreEqual(count, third.trajectory.Count);
            for (int i = 0; i < count; i++)
            {
                Assert.AreEqual(second.trajectory[i].x, third.trajectory[i].x);
                Assert.AreEqual(second.trajectory[i].y, third.trajectory[i].y);
            }
            Assert.AreNotEqual(99f, second.trajectory[0].x);
        }

        // ---- Collisions ----

        [Test]
        public void Collision_SameObjectWithinWindow_Merges()
        {
            var s = new MissionStats();
            s.AddCollision(1.0, "a", 1.0);
            s.AddCollision(1.25, "a", 1.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(1, r.collisions);
            Assert.AreEqual(2, r.collision_events);
        }

        [Test]
        public void Collision_SameObjectAfterWindow_CountsAgain()
        {
            var s = new MissionStats();
            s.AddCollision(1.0, "a", 1.0);
            s.AddCollision(1.625, "a", 1.0);
            Assert.AreEqual(2, Apply(s).collisions);
        }

        [Test]
        public void Collision_ExactlyHalfSecond_Merges()
        {
            var s = new MissionStats();
            s.AddCollision(1.0, "a", 1.0);
            s.AddCollision(1.5, "a", 1.0);
            Assert.AreEqual(1, Apply(s).collisions);
        }

        [Test]
        public void Collision_JustPastHalfSecond_CountsAgain()
        {
            var s = new MissionStats();
            s.AddCollision(1.0, "a", 1.0);
            s.AddCollision(1.5 + 2e-6, "a", 1.0);
            Assert.AreEqual(2, Apply(s).collisions);
        }

        [Test]
        public void Collision_SlidingWindow_ChainMerges()
        {
            var s = new MissionStats();
            s.AddCollision(0.0, "a", 1.0);
            s.AddCollision(0.375, "a", 1.0);
            s.AddCollision(0.75, "a", 1.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(1, r.collisions);
            Assert.AreEqual(3, r.collision_events);
        }

        [Test]
        public void Collision_DifferentObjects_Separate()
        {
            var s = new MissionStats();
            s.AddCollision(1.0, "a", 1.0);
            s.AddCollision(1.0, "b", 1.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(2, r.collisions);
            Assert.AreEqual(2, r.collision_events);
        }

        [Test]
        public void Collision_MaxImpulseKept_NaNImpulseIgnored()
        {
            var s = new MissionStats();
            s.AddCollision(1.0, "a", 2.5);
            s.AddCollision(5.0, "b", 1.0);
            s.AddCollision(9.0, "c", double.NaN);
            MissionResult r = Apply(s);
            Assert.AreEqual(2.5f, r.max_collision_impulse);
            Assert.AreEqual(3, r.collisions);
            Assert.AreEqual(3, r.collision_events);
        }

        [Test]
        public void Collision_NaNSimTime_IgnoredEntirely()
        {
            var s = new MissionStats();
            s.AddCollision(double.NaN, "a", 99.0);
            s.AddCollision(double.PositiveInfinity, "a", 99.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(0, r.collisions);
            Assert.AreEqual(0, r.collision_events);
            Assert.AreEqual(0f, r.max_collision_impulse);

            // No window was opened either: the next real contact counts.
            s.AddCollision(1.0, "a", 1.0);
            Assert.AreEqual(1, Apply(s).collisions);
        }

        // ---- Grid counters ----

        [Test]
        public void Grid_NoDataFlagUntilFirstCall()
        {
            var s = new MissionStats();
            MissionResult r = Apply(s);
            Assert.IsFalse(r.has_grid_data);
            Assert.AreEqual(0, r.steps);
            Assert.AreEqual(0, r.replans);
            Assert.AreEqual(0, r.yields);

            s.SetGridCounters(0, 0, 0);
            Assert.IsTrue(Apply(s).has_grid_data);
        }

        [Test]
        public void Grid_KeepsMax_IgnoresLowerLaterValue()
        {
            var s = new MissionStats();
            s.SetGridCounters(5, 2, 1);
            s.SetGridCounters(9, 1, 3);
            s.SetGridCounters(2, 0, 0);
            MissionResult r = Apply(s);
            Assert.AreEqual(9, r.steps);
            Assert.AreEqual(2, r.replans);
            Assert.AreEqual(3, r.yields);
        }

        // ---- Clearance ----

        [Test]
        public void Clearance_NullOrEmpty_NoData()
        {
            var s = new MissionStats();
            s.UpdateClearance(0, 0, 0, null);
            s.UpdateClearance(0, 0, 0, new List<PlanarCircle>());
            MissionResult r = Apply(s);
            Assert.IsFalse(r.has_clearance_data);
            Assert.AreEqual(0f, r.dynamic_min_m);
        }

        [Test]
        public void Clearance_MinOverCirclesAndCalls()
        {
            var s = new MissionStats();
            // Front edge at x = 0.575: clearances 0.425 - 0.1 and 1.425 - 0.1.
            s.UpdateClearance(0, 0, 0, new[]
            {
                new PlanarCircle(1.0, 0.0, 0.1),
                new PlanarCircle(2.0, 0.0, 0.1),
            });
            MissionResult r = Apply(s);
            Assert.IsTrue(r.has_clearance_data);
            Assert.AreEqual(0.325, r.dynamic_min_m, Eps);

            // A later, farther call does not raise the minimum.
            s.UpdateClearance(0, 0, 0, new[] { new PlanarCircle(5.0, 0.0, 0.1) });
            Assert.AreEqual(0.325, Apply(s).dynamic_min_m, Eps);

            // A later, closer call lowers it.
            s.UpdateClearance(0, 0, 0, new[] { new PlanarCircle(0.875, 0.0, 0.1) });
            Assert.AreEqual(0.2, Apply(s).dynamic_min_m, Eps);
        }

        [Test]
        public void Clearance_Overlap_IsNegative()
        {
            var s = new MissionStats();
            s.UpdateClearance(0, 0, 0, new[] { new PlanarCircle(0.3, 0.0, 0.2) });
            MissionResult r = Apply(s);
            Assert.IsTrue(r.has_clearance_data);
            Assert.AreEqual(-0.2, r.dynamic_min_m, Eps);
        }

        // ---- Localization ----

        static MissionStats WithHistory(int count)
        {
            var s = new MissionStats();
            for (int k = 0; k < count; k++)
            {
                s.AddSample(k * Tick, k * 0.0625, 1.0, 0.25);
            }
            return s;
        }

        [Test]
        public void Localization_NoData_FlagFalse()
        {
            MissionResult r = Apply(new MissionStats());
            Assert.IsFalse(r.has_localization_data);
            Assert.AreEqual(0, r.localization_count);
            Assert.AreEqual(0f, r.mean_position_error_m);
        }

        [Test]
        public void Localization_ExactMatch_ZeroError_IncludingNewestSample()
        {
            MissionStats s = WithHistory(4);
            Assert.IsTrue(s.AddLocalization(1 * Tick, 0.0625, 1.0, 0.25));
            Assert.IsTrue(s.AddLocalization(3 * Tick, 3 * 0.0625, 1.0, 0.25)); // newest
            MissionResult r = Apply(s);
            Assert.IsTrue(r.has_localization_data);
            Assert.AreEqual(2, r.localization_count);
            Assert.AreEqual(0f, r.mean_position_error_m);
            Assert.AreEqual(0f, r.max_position_error_m);
            Assert.AreEqual(0f, r.mean_yaw_error_rad);
            Assert.AreEqual(0f, r.max_yaw_error_rad);
        }

        [Test]
        public void Localization_ConstantOffset_IsMeanAndMax()
        {
            MissionStats s = WithHistory(4);
            for (int k = 0; k < 4; k++)
            {
                Assert.IsTrue(s.AddLocalization(k * Tick, k * 0.0625 + 0.5, 1.0, 0.25 + 0.125));
            }
            MissionResult r = Apply(s);
            Assert.AreEqual(4, r.localization_count);
            Assert.AreEqual(0.5, r.mean_position_error_m, Eps);
            Assert.AreEqual(0.5, r.max_position_error_m, Eps);
            Assert.AreEqual(0.125, r.mean_yaw_error_rad, Eps);
            Assert.AreEqual(0.125, r.max_yaw_error_rad, Eps);
        }

        [Test]
        public void Localization_MeanAndMaxDiffer()
        {
            MissionStats s = WithHistory(3);
            s.AddLocalization(0.0, 0.0 + 1.0, 1.0, 0.25);
            s.AddLocalization(Tick, 0.0625 + 3.0, 1.0, 0.25);
            MissionResult r = Apply(s);
            Assert.AreEqual(2.0, r.mean_position_error_m, Eps);
            Assert.AreEqual(3.0, r.max_position_error_m, Eps);
        }

        [Test]
        public void Localization_StampBetweenSamples_Interpolated()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(Tick, 1.0, 2.0, 0.0);
            // Ground truth at the mid-point is (0.5, 1.0); estimate is exactly that.
            Assert.IsTrue(s.AddLocalization(Tick / 2.0, 0.5, 1.0, 0.0));
            MissionResult r = Apply(s);
            Assert.AreEqual(0f, r.max_position_error_m, 1e-6f);

            // Estimate (0.5, 1.5): error 0.5 from the interpolated pose.
            Assert.IsTrue(s.AddLocalization(Tick / 2.0, 0.5, 1.5, 0.0));
            Assert.AreEqual(0.5, Apply(s).max_position_error_m, Eps);
        }

        [Test]
        public void Localization_YawInterpolatesAcrossWrap()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, Math.PI - 0.1);
            s.AddSample(Tick, 0.0, 0.0, -Math.PI + 0.1);
            // Mid-point yaw is +-pi, not 0.
            Assert.IsTrue(s.AddLocalization(Tick / 2.0, 0.0, 0.0, Math.PI - 0.05));
            MissionResult r = Apply(s);
            Assert.AreEqual(0.05, r.max_yaw_error_rad, 1e-5);
        }

        [Test]
        public void Localization_YawErrorWrapsAcrossPi()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, Math.PI - 0.1);
            Assert.IsTrue(s.AddLocalization(0.0, 0.0, 0.0, -Math.PI + 0.1));
            Assert.AreEqual(0.2, Apply(s).max_yaw_error_rad, 1e-5);
        }

        [Test]
        public void Localization_StampBeforeHistory_NotUsed()
        {
            var s = new MissionStats();
            s.AddSample(1.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0 + Tick, 0.1, 0.0, 0.0);
            Assert.IsFalse(s.AddLocalization(0.5, 0.0, 0.0, 0.0));
            Assert.AreEqual(0, Apply(s).localization_count);
        }

        [Test]
        public void Localization_StampAfterNewest_NotUsed()
        {
            var s = new MissionStats();
            s.AddSample(1.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0 + Tick, 0.1, 0.0, 0.0);
            Assert.IsFalse(s.AddLocalization(1.0 + 2 * Tick, 0.1, 0.0, 0.0));
            Assert.AreEqual(0, Apply(s).localization_count);
        }

        [Test]
        public void Localization_GapLargerThanInterpolationLimit_NotUsed()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(0.125, 1.0, 0.0, 0.0); // 0.125 s > 0.1 s
            Assert.IsFalse(s.AddLocalization(0.0625, 0.5, 0.0, 0.0));
            Assert.AreEqual(0, Apply(s).localization_count);
            // Exact hits on a sample are still fine.
            Assert.IsTrue(s.AddLocalization(0.125, 1.0, 0.0, 0.0));
        }

        [Test]
        public void Localization_NonFiniteInputs_NotUsed()
        {
            MissionStats s = WithHistory(3);
            Assert.IsFalse(s.AddLocalization(double.NaN, 0, 0, 0));
            Assert.IsFalse(s.AddLocalization(0.0, double.NaN, 0, 0));
            Assert.IsFalse(s.AddLocalization(0.0, 0, double.PositiveInfinity, 0));
            Assert.IsFalse(s.AddLocalization(0.0, 0, 0, double.NaN));
            Assert.AreEqual(0, Apply(s).localization_count);
        }

        [Test]
        public void Localization_HistoryEvictsBeyondCapacity()
        {
            int total = MissionStats.HistoryCapacity + 1;
            MissionStats s = WithHistory(total);
            // Sample 0 was evicted, sample 1 is the oldest one left.
            Assert.IsFalse(s.AddLocalization(0.0, 0.0, 1.0, 0.25));
            Assert.IsTrue(s.AddLocalization(1 * Tick, 0.0625, 1.0, 0.25));
            Assert.IsTrue(s.AddLocalization((total - 1) * Tick, (total - 1) * 0.0625, 1.0, 0.25));
            Assert.AreEqual(2, Apply(s).localization_count);
        }

        [Test]
        public void Localization_HistoryKeepsFullCapacity()
        {
            MissionStats s = WithHistory(MissionStats.HistoryCapacity);
            Assert.IsTrue(s.AddLocalization(0.0, 0.0, 1.0, 0.25));
        }

        // ---- ApplyTo / Reset ----

        static void AssertAllFloatsFinite(MissionResult r)
        {
            foreach (FieldInfo f in typeof(MissionResult).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.FieldType == typeof(float))
                {
                    Assert.IsTrue(float.IsFinite((float)f.GetValue(r)), f.Name);
                }
                else if (f.FieldType == typeof(double))
                {
                    Assert.IsTrue(double.IsFinite((double)f.GetValue(r)), f.Name);
                }
            }
        }

        [Test]
        public void ApplyTo_FreshInstance_ZerosAndFalseFlags()
        {
            MissionResult r = Apply(new MissionStats());
            Assert.AreEqual(0f, r.driven_m);
            Assert.AreEqual(0f, r.straight_m);
            Assert.AreEqual(0f, r.path_efficiency);
            Assert.AreEqual(0f, r.avg_speed_mps);
            Assert.AreEqual(0f, r.max_speed_mps);
            Assert.AreEqual(0.0, r.wall_duration_s);
            Assert.AreEqual(0, r.collisions);
            Assert.AreEqual(0, r.collision_events);
            Assert.AreEqual(0f, r.max_collision_impulse);
            Assert.AreEqual(0f, r.dynamic_min_m);
            Assert.IsFalse(r.has_clearance_data);
            Assert.IsFalse(r.has_grid_data);
            Assert.IsFalse(r.has_localization_data);
            Assert.AreEqual(0, r.localization_count);
            AssertAllFloatsFinite(r);
        }

        [Test]
        public void ApplyTo_Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new MissionStats().ApplyTo(null));
        }

        [Test]
        public void ApplyTo_FinalDistance_NonFiniteBecomesZero_FiniteUntouched()
        {
            var s = new MissionStats();
            var r = new MissionResult { FinalDistanceToGoal = float.PositiveInfinity };
            s.ApplyTo(r);
            Assert.AreEqual(0f, r.FinalDistanceToGoal);

            r.FinalDistanceToGoal = float.NaN;
            s.ApplyTo(r);
            Assert.AreEqual(0f, r.FinalDistanceToGoal);

            r.FinalDistanceToGoal = 3.5f;
            s.ApplyTo(r);
            Assert.AreEqual(3.5f, r.FinalDistanceToGoal);
        }

        [Test]
        public void ApplyTo_WallDuration_NaNBecomesZero_FiniteKept()
        {
            var s = new MissionStats { WallDuration = double.NaN };
            Assert.AreEqual(0.0, Apply(s).wall_duration_s);
            s.WallDuration = 12.5;
            Assert.AreEqual(12.5, Apply(s).wall_duration_s);
        }

        [Test]
        public void Reset_ClearsEverything()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 2.0, 0.0, 0.0);
            s.AddCollision(1.0, "a", 3.0);
            s.SetGridCounters(4, 5, 6);
            s.UpdateClearance(0, 0, 0, new[] { new PlanarCircle(1.0, 0.0, 0.1) });
            s.AddLocalization(0.0, 0.5, 0.0, 0.0);
            s.WallDuration = 7.0;

            s.Reset();

            Assert.IsFalse(s.HasSamples);
            MissionResult r = Apply(s);
            Assert.AreEqual(0f, r.driven_m);
            Assert.AreEqual(0f, r.max_speed_mps);
            Assert.AreEqual(0, r.trajectory.Count);
            Assert.AreEqual(0, r.collisions);
            Assert.AreEqual(0, r.collision_events);
            Assert.AreEqual(0f, r.max_collision_impulse);
            Assert.IsFalse(r.has_grid_data);
            Assert.IsFalse(r.has_clearance_data);
            Assert.IsFalse(r.has_localization_data);
            Assert.AreEqual(0, r.localization_count);
            Assert.AreEqual(0.0, r.wall_duration_s);

            // History is gone: a stamp that was valid before is not now.
            Assert.IsFalse(s.AddLocalization(0.0, 0.0, 0.0, 0.0));
            // Collision window is gone too.
            s.AddCollision(1.0, "a", 1.0);
            Assert.AreEqual(1, Apply(s).collisions);
        }

        // ---- Zones (#109) ----

        const double ZoneRes = 0.05;
        const int ZoneN = 200; // 10 m x 10 m window, origin (-5, -5)
        static readonly byte[] Allowed = { 3, 4, 6, 10 };

        static sbyte[] ZoneData(sbyte fill)
        {
            var d = new sbyte[ZoneN * ZoneN];
            for (int i = 0; i < d.Length; i++)
            {
                d[i] = fill;
            }
            return d;
        }

        // Sets the cells whose centre lies in [x0, x1) x [y0, y1).
        static void Rect(sbyte[] d, double x0, double x1, double y0, double y1, sbyte code)
        {
            for (int r = 0; r < ZoneN; r++)
            {
                double cy = -5.0 + (r + 0.5) * ZoneRes;
                for (int c = 0; c < ZoneN; c++)
                {
                    double cx = -5.0 + (c + 0.5) * ZoneRes;
                    if (cx >= x0 && cx < x1 && cy >= y0 && cy < y1)
                    {
                        d[r * ZoneN + c] = code;
                    }
                }
            }
        }

        static MissionStats ZoneStats(sbyte[] data)
        {
            var s = new MissionStats();
            s.SetZoneAllowed(Allowed);
            if (data != null)
            {
                s.SetZoneWindow(data, -5.0, -5.0, ZoneRes, ZoneN, ZoneN);
            }
            return s;
        }

        // Two samples one second apart, 1 m apart in x.
        static MissionStats Pair(sbyte[] data, double x0, double x1, double yaw = 0.0)
        {
            MissionStats s = ZoneStats(data);
            s.AddSample(0.0, x0, 0.0, yaw);
            s.AddSample(1.0, x1, 0.0, yaw);
            return s;
        }

        [Test]
        public void Zone_FootprintOnAllowedOnly_ZeroOutside()
        {
            MissionStats s = Pair(ZoneData(3), 0.0, 1.0);
            Assert.AreEqual(0.0, s.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(0.0, s.ZoneOutsideMeters, Eps);
            Assert.AreEqual(0, s.ZoneExcursions);
            Assert.AreEqual(0.0, s.ZoneCentreOutsideSeconds, Eps);
            Assert.AreEqual(0.0, s.ZoneUnknownSeconds, Eps);
            Assert.IsTrue(s.HasZoneData);
        }

        [Test]
        public void Zone_OverhangByOneCell_FootprintOutsideCentreNot()
        {
            sbyte[] d = ZoneData(3);
            // Cell centre y = 0.225 lies under the footprint (half width 0.27).
            Rect(d, -5.0, 5.0, 0.2, 0.25, 1);
            MissionStats s = Pair(d, 0.0, 0.0);
            Assert.AreEqual(1.0, s.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(1, s.ZoneExcursions);
            Assert.AreEqual(0.0, s.ZoneCentreOutsideSeconds, Eps);
            Assert.AreEqual(0.0, s.ZoneCentreOutsideMeters, Eps);
        }

        [Test]
        public void Zone_CellJustOutsideFootprint_NoViolation()
        {
            sbyte[] d = ZoneData(3);
            // Cell centre y = 0.275 lies beyond the half width.
            Rect(d, -5.0, 5.0, 0.25, 0.3, 1);
            MissionStats s = Pair(d, 0.0, 0.0);
            Assert.AreEqual(0.0, s.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(0, s.ZoneExcursions);
        }

        [Test]
        public void Zone_CentreOnForbidden_CountsInBoth()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 0.2, 0.3, -0.1, 0.1, 1); // around the footprint centre (0.245, 0)
            MissionStats s = Pair(d, 0.0, 0.0);
            Assert.AreEqual(1.0, s.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(1.0, s.ZoneCentreOutsideSeconds, Eps);
            Assert.AreEqual(0.0, s.ZoneUnknownSeconds, Eps);
        }

        [Test]
        public void Zone_CodeZeroUnderFootprint_IsIgnored()
        {
            sbyte[] d = ZoneData(0);
            MissionStats s = Pair(d, 0.0, 1.0);
            Assert.AreEqual(0.0, s.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(0, s.ZoneExcursions);
            Assert.AreEqual(1.0, s.ZoneUnknownSeconds, Eps);
            Assert.IsFalse(s.HasZoneData);
        }

        [Test]
        public void Zone_CentreOnZero_UnknownEvenWhenFootprintAllowed()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 0.2, 0.3, -0.1, 0.1, 0);
            MissionStats s = Pair(d, 0.0, 0.0);
            Assert.AreEqual(1.0, s.ZoneUnknownSeconds, Eps);
            Assert.AreEqual(0.0, s.ZoneOutsideSeconds, Eps);
        }

        [Test]
        public void Zone_CentreOutsideWindow_IsUnknown()
        {
            MissionStats s = Pair(ZoneData(3), 20.0, 20.0);
            Assert.AreEqual(1.0, s.ZoneUnknownSeconds, Eps);
            Assert.AreEqual(0.0, s.ZoneOutsideSeconds, Eps);
            Assert.IsFalse(s.HasZoneData);
        }

        [Test]
        public void Zone_NoWindow_IsUnknownNotViolation()
        {
            MissionStats s = Pair(null, 0.0, 1.0);
            Assert.AreEqual(1.0, s.ZoneUnknownSeconds, Eps);
            Assert.AreEqual(0.0, s.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(0, s.ZoneExcursions);
            Assert.IsFalse(s.HasZoneData);
        }

        [Test]
        public void Zone_EmptyWindow_IsNoWindow()
        {
            MissionStats s = ZoneStats(null);
            s.SetZoneWindow(new sbyte[0], 0.0, 0.0, ZoneRes, 0, 0);
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 1.0, 0.0, 0.0);
            Assert.AreEqual(1.0, s.ZoneUnknownSeconds, Eps);
            Assert.IsFalse(s.HasZoneData);
        }

        [Test]
        public void Zone_Interval_IsAttributedToTheLaterSample()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 1.0, 5.0, -5.0, 5.0, 1);
            // Allowed -> forbidden: the interval counts.
            MissionStats a = Pair(d, 0.0, 2.0);
            Assert.AreEqual(1.0, a.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(2.0, a.ZoneOutsideMeters, Eps);
            // Forbidden -> allowed: the interval does not count, but the start outside is an excursion.
            MissionStats b = Pair(d, 2.0, 0.0);
            Assert.AreEqual(0.0, b.ZoneOutsideSeconds, Eps);
            Assert.AreEqual(0.0, b.ZoneOutsideMeters, Eps);
            Assert.AreEqual(1, b.ZoneExcursions);
        }

        [Test]
        public void Zone_OutsideMeters_NeverExceedDriven()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 1.0, 5.0, -5.0, 5.0, 1);
            MissionStats s = ZoneStats(d);
            for (int k = 0; k <= 64; k++)
            {
                s.AddSample(k * Tick, k * 0.05, 0.0, 0.0);
            }
            MissionResult r = Apply(s);
            Assert.Greater(s.ZoneOutsideMeters, 0.0);
            Assert.LessOrEqual(s.ZoneOutsideMeters, r.driven_m + Eps);
            Assert.LessOrEqual(s.ZoneCentreOutsideMeters, s.ZoneOutsideMeters + Eps);
        }

        [Test]
        public void Zone_Excursions_CountTransitionsIntoOutside()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 1.0, 2.0, -5.0, 5.0, 1);
            MissionStats s = ZoneStats(d);
            double[] xs = { 0.0, 1.5, 1.5, 0.0, 1.5 };
            for (int k = 0; k < xs.Length; k++)
            {
                s.AddSample(k, xs[k], 0.0, 0.0);
            }
            Assert.AreEqual(2, s.ZoneExcursions);
            Assert.AreEqual(3.0, s.ZoneOutsideSeconds, Eps);
        }

        [Test]
        public void Zone_StartOutside_CountsOneExcursion()
        {
            MissionStats s = ZoneStats(ZoneData(1));
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 0.5, 0.0, 0.0);
            Assert.AreEqual(1, s.ZoneExcursions);
            Assert.AreEqual(1.0, s.ZoneOutsideSeconds, Eps);
        }

        [Test]
        public void Zone_WindowSwapWithSameCodes_SameTotals()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 1.0, 5.0, -5.0, 5.0, 1);
            sbyte[] copy = (sbyte[])d.Clone();

            MissionStats plain = ZoneStats(d);
            MissionStats swapped = ZoneStats(d);
            for (int k = 0; k <= 40; k++)
            {
                if (k == 20)
                {
                    swapped.SetZoneWindow(copy, -5.0, -5.0, ZoneRes, ZoneN, ZoneN);
                }
                plain.AddSample(k * Tick, k * 0.1, 0.0, 0.0);
                swapped.AddSample(k * Tick, k * 0.1, 0.0, 0.0);
            }
            Assert.AreEqual(plain.ZoneOutsideSeconds, swapped.ZoneOutsideSeconds);
            Assert.AreEqual(plain.ZoneOutsideMeters, swapped.ZoneOutsideMeters);
            Assert.AreEqual(plain.ZoneExcursions, swapped.ZoneExcursions);
            Assert.AreEqual(plain.ZoneUnknownSeconds, swapped.ZoneUnknownSeconds);
        }

        [Test]
        public void Zone_Rotated90_RectangleEdges()
        {
            double yaw = Math.PI / 2.0; // forward is +y, footprint spans y -0.085..0.575, x +-0.27
            sbyte[] ahead = ZoneData(3);
            Rect(ahead, -5.0, 5.0, 0.5, 0.55, 1); // centre y 0.525: inside
            Assert.AreEqual(1.0, Pair(ahead, 0.0, 0.0, yaw).ZoneOutsideSeconds, Eps);

            sbyte[] beyond = ZoneData(3);
            Rect(beyond, -5.0, 5.0, 0.6, 0.65, 1); // centre y 0.625: past the front
            Assert.AreEqual(0.0, Pair(beyond, 0.0, 0.0, yaw).ZoneOutsideSeconds, Eps);

            sbyte[] behind = ZoneData(3);
            Rect(behind, -5.0, 5.0, -0.1, -0.05, 1); // centre y -0.075: inside
            Assert.AreEqual(1.0, Pair(behind, 0.0, 0.0, yaw).ZoneOutsideSeconds, Eps);

            sbyte[] farBehind = ZoneData(3);
            Rect(farBehind, -5.0, 5.0, -0.15, -0.1, 1); // centre y -0.125: past the rear
            Assert.AreEqual(0.0, Pair(farBehind, 0.0, 0.0, yaw).ZoneOutsideSeconds, Eps);

            sbyte[] side = ZoneData(3);
            Rect(side, 0.2, 0.25, -5.0, 5.0, 1); // centre x 0.225: inside the width
            Assert.AreEqual(1.0, Pair(side, 0.0, 0.0, yaw).ZoneOutsideSeconds, Eps);

            sbyte[] beside = ZoneData(3);
            Rect(beside, 0.25, 0.3, -5.0, 5.0, 1); // centre x 0.275: outside
            Assert.AreEqual(0.0, Pair(beside, 0.0, 0.0, yaw).ZoneOutsideSeconds, Eps);
        }

        [Test]
        public void Zone_Rotated45_BoundingBoxCornerIsNotUnderFootprint()
        {
            sbyte[] d = ZoneData(3);
            // Inside the axis-aligned bounding box of the rotated rectangle, but beyond its front edge.
            Rect(d, 0.55, 0.6, 0.55, 0.6, 1);
            Assert.AreEqual(0.0, Pair(d, 0.0, 0.0, Math.PI / 4.0).ZoneOutsideSeconds, Eps);

            // Straight ahead along the diagonal, well inside.
            sbyte[] e = ZoneData(3);
            Rect(e, 0.3, 0.35, 0.3, 0.35, 1);
            Assert.AreEqual(1.0, Pair(e, 0.0, 0.0, Math.PI / 4.0).ZoneOutsideSeconds, Eps);
        }

        [Test]
        public void Zone_Reset_ClearsTotalsKeepsWindow()
        {
            MissionStats s = Pair(ZoneData(1), 0.0, 1.0);
            Assert.Greater(s.ZoneOutsideSeconds, 0.0);
            s.Reset();
            Assert.AreEqual(0.0, s.ZoneOutsideSeconds);
            Assert.AreEqual(0, s.ZoneExcursions);
            Assert.IsFalse(s.HasZoneData);
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.AddSample(1.0, 0.0, 0.0, 0.0);
            Assert.AreEqual(1.0, s.ZoneOutsideSeconds, Eps);
        }

        [Test]
        public void Zone_Determinism_SameSamples_SameTotals()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 0.5, 1.5, -5.0, 5.0, 1);
            MissionStats a = ZoneStats(d);
            MissionStats b = ZoneStats(d);
            for (int k = 0; k <= 100; k++)
            {
                double x = 0.03 * k;
                double yaw = 0.02 * k;
                a.AddSample(k * Tick, x, 0.1 * Math.Sin(k * 0.2), yaw);
                b.AddSample(k * Tick, x, 0.1 * Math.Sin(k * 0.2), yaw);
            }
            Assert.AreEqual(a.ZoneOutsideSeconds, b.ZoneOutsideSeconds);
            Assert.AreEqual(a.ZoneOutsideMeters, b.ZoneOutsideMeters);
            Assert.AreEqual(a.ZoneCentreOutsideMeters, b.ZoneCentreOutsideMeters);
            Assert.AreEqual(a.ZoneExcursions, b.ZoneExcursions);
        }

        // ---- Determinism and JSON ----

        static MissionResult Fill()
        {
            sbyte[] zones = ZoneData(3);
            Rect(zones, 1.0, 2.0, -5.0, 5.0, 1);
            MissionStats s = ZoneStats(zones);
            for (int k = 0; k <= 200; k++)
            {
                double t = k * Tick;
                s.AddSample(t, 0.05 * k, Math.Sin(k * 0.1), 0.01 * k);
                if (k % 7 == 0)
                {
                    s.AddLocalization(t, 0.05 * k + 0.02, Math.Sin(k * 0.1), 0.01 * k);
                }
            }
            s.AddCollision(1.0, "a", 1.5);
            s.AddCollision(1.25, "a", 2.5);
            s.AddCollision(4.0, "b", 0.5);
            s.SetGridCounters(10, 3, 2);
            s.UpdateClearance(0, 0, 0, new[] { new PlanarCircle(2.0, 1.0, 0.3) });
            s.WallDuration = 42.0;
            var r = new MissionResult { Outcome = MissionOutcome.Reached, SimDuration = 3.0, FinalDistanceToGoal = 0.25f };
            s.ApplyTo(r);
            return r;
        }

        [Test]
        public void Determinism_SameSamples_SameResult()
        {
            Assert.AreEqual(JsonUtility.ToJson(Fill()), JsonUtility.ToJson(Fill()));
        }

        [Test]
        public void Json_RoundTrip_SingleLine_NoNonFinite_KeepsTrajectory()
        {
            MissionResult r = Fill();
            string json = JsonUtility.ToJson(r);
            Assert.IsFalse(json.Contains("\n"));
            Assert.IsFalse(json.Contains("NaN"));
            Assert.IsFalse(json.Contains("Infinity"));
            AssertAllFloatsFinite(r);

            MissionResult back = JsonUtility.FromJson<MissionResult>(json);
            Assert.Greater(r.trajectory.Count, 2);
            Assert.AreEqual(r.trajectory.Count, back.trajectory.Count);
            Assert.AreEqual(r.driven_m, back.driven_m);
            Assert.AreEqual(r.collisions, back.collisions);
            Assert.AreEqual(r.localization_count, back.localization_count);
            Assert.Greater(r.zone_outside_m, 0f);
            Assert.AreEqual(r.zone_outside_s, back.zone_outside_s);
            Assert.AreEqual(r.zone_outside_m, back.zone_outside_m);
            Assert.AreEqual(r.zone_excursions, back.zone_excursions);
            Assert.AreEqual(r.zone_centre_outside_s, back.zone_centre_outside_s);
            Assert.AreEqual(r.zone_centre_outside_m, back.zone_centre_outside_m);
            Assert.AreEqual(r.zone_unknown_s, back.zone_unknown_s);
            Assert.IsTrue(back.has_zone_data);
        }

        [Test]
        public void Zone_ApplyTo_FillsFieldsAndFlag()
        {
            sbyte[] d = ZoneData(3);
            Rect(d, 1.0, 5.0, -5.0, 5.0, 1);
            MissionResult r = Apply(Pair(d, 0.0, 2.0));
            Assert.IsTrue(r.has_zone_data);
            Assert.AreEqual(1f, r.zone_outside_s, 1e-5);
            Assert.AreEqual(2f, r.zone_outside_m, 1e-5);
            Assert.AreEqual(1, r.zone_excursions);
            Assert.AreEqual(1f, r.zone_centre_outside_s, 1e-5);
            Assert.AreEqual(2f, r.zone_centre_outside_m, 1e-5);
            Assert.AreEqual(0f, r.zone_unknown_s, 1e-5);
            AssertAllFloatsFinite(r);
        }

        [Test]
        public void Zone_ApplyTo_NoWindow_NotMeasured()
        {
            MissionResult r = Apply(Pair(null, 0.0, 1.0));
            Assert.IsFalse(r.has_zone_data);
            Assert.AreEqual(0f, r.zone_outside_s);
            Assert.AreEqual(0f, r.zone_outside_m);
            Assert.AreEqual(0, r.zone_excursions);
            Assert.AreEqual(1f, r.zone_unknown_s, 1e-5);
            AssertAllFloatsFinite(r);
        }

        [Test]
        public void Zone_ApplyTo_OnlyCodeZero_NotMeasured()
        {
            MissionResult r = Apply(Pair(ZoneData(0), 0.0, 1.0));
            Assert.IsFalse(r.has_zone_data);
            Assert.AreEqual(0f, r.zone_outside_m);
            AssertAllFloatsFinite(r);
        }

        [Test]
        public void Zone_OldJsonLine_ParsesWithoutZoneFields()
        {
            const string old = "{\"driven_m\":3.5,\"collisions\":1,\"has_grid_data\":true,\"steps\":4}";
            MissionResult back = JsonUtility.FromJson<MissionResult>(old);
            Assert.AreEqual(3.5f, back.driven_m);
            Assert.IsFalse(back.has_zone_data);
            Assert.AreEqual(0f, back.zone_outside_m);
            Assert.AreEqual(0, back.zone_excursions);
        }

        // ---- legs (brick flows) ----

        static MissionStats Drive(MissionStats s, ref double t, ref double x, double dx, int samples)
        {
            for (int k = 0; k < samples; k++)
            {
                t += Tick;
                x += dx;
                s.AddSample(t, x, 0.0, 0.0);
            }
            return s;
        }

        [Test]
        public void Legs_SplitAtLegChange_SumToTotals()
        {
            var s = new MissionStats();
            double t = 0, x = 0;
            s.AddSample(t, x, 0.0, 0.0);
            s.BeginLeg(0, "goto", "g1", true, 4.0, 0.0);
            Drive(s, ref t, ref x, 0.0625, 64); // 4 m in 1 s
            s.BeginLeg(1, "wait", "", false, 0, 0);
            Drive(s, ref t, ref x, 0.0, 64);    // stands 1 s
            s.BeginLeg(2, "goto", "g2", true, 6.0, 0.0);
            Drive(s, ref t, ref x, 0.03125, 64); // 2 m in 1 s
            MissionResult r = Apply(s);

            Assert.AreEqual(3, r.legs.Count);
            Assert.AreEqual(4.0, r.legs[0].driven_m, 1e-4);
            Assert.AreEqual(0.0, r.legs[1].driven_m, 1e-4);
            Assert.AreEqual(2.0, r.legs[2].driven_m, 1e-4);
            Assert.AreEqual(1.0, r.legs[0].sim_duration_s, 1e-4);
            Assert.AreEqual(1.0, r.legs[1].sim_duration_s, 1e-4);
            Assert.AreEqual(1.0, r.legs[2].sim_duration_s, 1e-4);
            Assert.AreEqual(r.driven_m, r.legs[0].driven_m + r.legs[1].driven_m + r.legs[2].driven_m, 1e-4);
            Assert.AreEqual("goto", r.legs[0].type);
            Assert.AreEqual("g2", r.legs[2].target_id);
            Assert.IsTrue(r.legs[0].has_target);
            Assert.IsFalse(r.legs[1].has_target);
        }

        [Test]
        public void Legs_FinalDistanceToTarget()
        {
            var s = new MissionStats();
            double t = 0, x = 0;
            s.AddSample(t, x, 0.0, 0.0);
            s.BeginLeg(0, "goto", "g1", true, 5.0, 0.0);
            Drive(s, ref t, ref x, 0.0625, 64); // ends at x = 4
            s.BeginLeg(1, "wait", "", false, 0, 0);
            MissionResult r = Apply(s);
            Assert.AreEqual(1.0, r.legs[0].final_distance_m, 1e-4);
            Assert.AreEqual(0.0, r.legs[1].final_distance_m);
        }

        [Test]
        public void Legs_CountersFromInfoAndFlowTotalsAreSums()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.BeginLeg(0, "goto", "g1", true, 5.0, 0.0);
            s.BeginLeg(1, "goto", "g2", true, 9.0, 0.0);
            Assert.IsTrue(s.SetLegInfo(0, "succeeded", "ok", 10, 2, 1));
            Assert.IsTrue(s.SetLegInfo(1, "failed", "ERROR_BLOCKED", 3, 4, 0));
            Assert.IsFalse(s.SetLegInfo(7, "x", "", 0, 0, 0));
            s.SetGridCounters(99, 99, 99); // classic counters are replaced by the leg sums
            MissionResult r = Apply(s);
            Assert.IsTrue(r.has_grid_data);
            Assert.AreEqual(13, r.steps);
            Assert.AreEqual(6, r.replans);
            Assert.AreEqual(1, r.yields);
            Assert.AreEqual("failed", r.legs[1].status);
            Assert.AreEqual("ERROR_BLOCKED", r.legs[1].message);
            Assert.AreEqual(4, r.legs[1].replans);
        }

        [Test]
        public void Legs_BeginningTwiceForTheOpenLegIsIgnored()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.BeginLeg(0, "goto", "g1", true, 5.0, 0.0);
            s.BeginLeg(0, "goto", "g1", true, 5.0, 0.0);
            Assert.AreEqual(1, s.LegCount);
            Assert.AreEqual(0, s.OpenLegIndex);
            s.CloseLeg();
            Assert.AreEqual(-1, s.OpenLegIndex);
        }

        [Test]
        public void Legs_ResetClearsThem()
        {
            var s = new MissionStats();
            s.AddSample(0.0, 0.0, 0.0, 0.0);
            s.BeginLeg(0, "goto", "g1", true, 5.0, 0.0);
            s.Reset();
            Assert.AreEqual(0, s.LegCount);
            Assert.AreEqual(0, Apply(s).legs.Count);
        }

        [Test]
        public void Legs_ZeroLegMissionIsUnchanged()
        {
            var s = new MissionStats();
            s.SetGridCounters(5, 2, 1);
            for (int k = 0; k <= 64; k++)
                s.AddSample(k * Tick, k * 0.0625, 0.0, 0.0);
            MissionResult r = Apply(s);
            Assert.AreEqual(0, r.legs.Count);
            Assert.IsTrue(r.has_grid_data);
            Assert.AreEqual(5, r.steps);
            Assert.AreEqual(2, r.replans);
            Assert.AreEqual(1, r.yields);
            Assert.AreEqual(4.0, r.driven_m, Eps);
        }

        [Test]
        public void Legs_BeginBeforeFirstSample_StartsAtFirstSample()
        {
            var s = new MissionStats();
            s.BeginLeg(0, "goto", "g1", true, 5.0, 0.0);
            double t = 10, x = 0;
            s.AddSample(t, x, 0.0, 0.0);
            Drive(s, ref t, ref x, 0.0625, 64);
            MissionResult r = Apply(s);
            Assert.AreEqual(1.0, r.legs[0].sim_duration_s, 1e-4);
            Assert.AreEqual(4.0, r.legs[0].driven_m, 1e-4);
        }
    }
}
