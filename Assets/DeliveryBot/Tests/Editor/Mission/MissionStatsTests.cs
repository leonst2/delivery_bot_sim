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

        // ---- Determinism and JSON ----

        static MissionResult Fill()
        {
            var s = new MissionStats();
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
        }
    }
}
