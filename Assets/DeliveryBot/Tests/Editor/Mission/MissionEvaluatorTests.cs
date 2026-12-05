using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MissionEvaluatorTests
    {
        const double Dt = 0.02;
        static readonly Vector2 Goal = new Vector2(10f, 5f);

        MissionEvaluator m_Eval;

        [SetUp]
        public void SetUp()
        {
            m_Eval = new MissionEvaluator();
            m_Eval.Start(Goal);
        }

        // Feeds count samples at fixed position; returns the index (0-based, relative) of the first non-Running
        // status or -1. Time of sample i is t0 + i * Dt.
        int FeedStill(double t0, Vector2 pos, int count)
        {
            for (int i = 0; i < count; i++)
                if (m_Eval.Sample(t0 + i * Dt, pos) != MissionStatus.Running) return i;
            return -1;
        }

        [Test]
        public void NewEvaluator_IsIdle()
        {
            var e = new MissionEvaluator();
            Assert.AreEqual(MissionStatus.Idle, e.Status);
            Assert.AreEqual(MissionStatus.Idle, e.Sample(0.0, Vector2.zero));
        }

        [Test]
        public void Start_SetsRunningAndClearsState()
        {
            Assert.AreEqual(MissionStatus.Running, m_Eval.Status);
            Assert.AreEqual(Goal, m_Eval.Goal);
            Assert.IsTrue(float.IsPositiveInfinity(m_Eval.DistanceToGoal));
            Assert.AreEqual(0.0, m_Eval.Elapsed);
            Assert.AreEqual(0f, m_Eval.Speed);
            Assert.AreEqual(0.0, m_Eval.RestDuration);
        }

        [Test]
        public void RestingAtGoal_ReachedOnThe26thSample_Not25th()
        {
            // Samples 0..24 are at t = 0..0.48 s (rest duration < 0.5 s); sample 25 is at t = 0.5 s.
            int idx = FeedStill(0.0, Goal, 100);
            Assert.AreEqual(25, idx);
            Assert.AreEqual(MissionStatus.Reached, m_Eval.Status);
        }

        [Test]
        public void PassingThroughGoalAtSpeed_NeverReached()
        {
            // 1 m per 0.02 s = 50 m/s, straight through the goal.
            for (int i = 0; i < 1000; i++)
            {
                var pos = new Vector2(Goal.x - 5f + i, Goal.y);
                Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(i * Dt, pos), $"sample {i}");
            }
        }

        [Test]
        public void RestingOutsideTolerance_NeverReached()
        {
            Assert.AreEqual(-1, FeedStill(0.0, Goal + new Vector2(2f, 0f), 500));
            Assert.Greater(m_Eval.RestDuration, 5.0);
        }

        [Test]
        public void MovingAgain_ResetsRestTimer()
        {
            // Dyadic step (1/64 s) so the sums are exact; RestTime 0.5 s = 32 steps.
            const double step = 1.0 / 64.0;
            for (int k = 0; k < 20; k++)
                Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(k * step, Goal), $"sample {k}");
            Assert.Greater(m_Eval.RestDuration, 0.29);

            // Jump 0.25 m in one step (still inside the tolerance) at sample 20 -> moving.
            var moved = Goal + new Vector2(0.25f, 0f);
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(20 * step, moved));
            Assert.AreEqual(0.0, m_Eval.RestDuration);

            // Rest again: 0.5 s after the move sample is needed, not 0.5 s after the first rest.
            for (int k = 21; k < 52; k++)
                Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(k * step, moved), $"sample {k}");
            Assert.AreEqual(MissionStatus.Reached, m_Eval.Sample(52 * step, moved));
        }

        [Test]
        public void GoalTolerance_BoundaryInclusive()
        {
            Assert.AreEqual(MissionStatus.Reached, ReachAt(Goal + new Vector2(MissionEvaluator.DefaultGoalTolerance, 0f)));
        }

        [Test]
        public void GoalTolerance_JustOutside_NotReached()
        {
            Assert.AreEqual(MissionStatus.Running, ReachAt(Goal + new Vector2(MissionEvaluator.DefaultGoalTolerance + 1e-3f, 0f)));
        }

        MissionStatus ReachAt(Vector2 pos)
        {
            m_Eval.Start(Goal);
            for (int i = 0; i < 100; i++) m_Eval.Sample(i * Dt, pos);
            return m_Eval.Status;
        }

        [Test]
        public void RestSpeed_ExactlyAtThreshold_IsNotResting()
        {
            // Oscillate 0.5 m per 1 s step around the goal -> speed == RestSpeed, which is not "< RestSpeed".
            m_Eval.RestSpeed = 0.5f;
            m_Eval.RestTime = 2f;
            m_Eval.GoalTolerance = 1f;
            for (int i = 0; i < 20; i++)
                m_Eval.Sample(i, Goal + new Vector2((i % 2) * 0.5f, 0f));
            Assert.AreEqual(MissionStatus.Running, m_Eval.Status);
            Assert.AreEqual(0.5f, m_Eval.Speed);
        }

        [Test]
        public void RestSpeed_JustBelowThreshold_IsResting()
        {
            m_Eval.RestSpeed = 0.5f;
            m_Eval.RestTime = 2f;
            m_Eval.GoalTolerance = 1f;
            for (int i = 0; i < 20; i++)
                m_Eval.Sample(i, Goal + new Vector2((i % 2) * 0.49f, 0f));
            Assert.AreEqual(MissionStatus.Reached, m_Eval.Status);
        }

        [Test]
        public void Timeout_FiresExactlyAtTimeout_NotBefore()
        {
            m_Eval.Timeout = 10f;
            var far = Goal + new Vector2(50f, 0f);
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(0.0, far));
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(9.98, far));
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(9.999, far));
            Assert.AreEqual(MissionStatus.TimedOut, m_Eval.Sample(10.0, far));
            Assert.AreEqual(10.0, m_Eval.Elapsed, 1e-9);
        }

        [Test]
        public void Timeout_ClockStartsAtFirstSample()
        {
            m_Eval.Timeout = 10f;
            var far = Goal + new Vector2(50f, 0f);
            Assert.AreEqual(0.0, m_Eval.Elapsed);
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(100.0, far));
            Assert.AreEqual(0.0, m_Eval.Elapsed);
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(109.9, far));
            Assert.AreEqual(MissionStatus.TimedOut, m_Eval.Sample(110.0, far));
        }

        [Test]
        public void Reached_WinsOverTimedOut_OnSameSample()
        {
            m_Eval.Timeout = 10f;
            m_Eval.RestTime = 10f;
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(0.0, Goal));
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(5.0, Goal));
            Assert.AreEqual(MissionStatus.Reached, m_Eval.Sample(10.0, Goal));
        }

        [Test]
        public void ReachedIsSticky_UntilStart()
        {
            FeedStill(0.0, Goal, 100);
            Assert.AreEqual(MissionStatus.Reached, m_Eval.Status);
            Assert.AreEqual(MissionStatus.Reached, m_Eval.Sample(1000.0, Goal + new Vector2(99f, 0f)));

            m_Eval.Start(Goal);
            Assert.AreEqual(MissionStatus.Running, m_Eval.Status);
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(0.0, Goal + new Vector2(99f, 0f)));
        }

        [Test]
        public void TimedOutIsSticky_UntilStart()
        {
            m_Eval.Timeout = 1f;
            var far = Goal + new Vector2(50f, 0f);
            m_Eval.Sample(0.0, far);
            Assert.AreEqual(MissionStatus.TimedOut, m_Eval.Sample(1.0, far));
            // Even resting at the goal afterwards does not flip it.
            Assert.AreEqual(MissionStatus.TimedOut, FeedStillStatus(2.0, Goal, 100));

            m_Eval.Start(Goal);
            Assert.AreEqual(MissionStatus.Running, m_Eval.Status);
        }

        MissionStatus FeedStillStatus(double t0, Vector2 pos, int count)
        {
            var s = m_Eval.Status;
            for (int i = 0; i < count; i++) s = m_Eval.Sample(t0 + i * Dt, pos);
            return s;
        }

        [Test]
        public void Cancel_GoesIdle_AndIgnoresSamples()
        {
            m_Eval.Sample(0.0, Goal);
            m_Eval.Cancel();
            Assert.AreEqual(MissionStatus.Idle, m_Eval.Status);
            Assert.AreEqual(MissionStatus.Idle, FeedStillStatus(0.02, Goal, 100));
            Assert.AreEqual(MissionStatus.Idle, m_Eval.Status);
        }

        [Test]
        public void NonPositiveDt_SampleIgnoredForSpeedAndRest()
        {
            m_Eval.Sample(1.0, Goal);
            // Same time, different position: no speed (division by zero) and no rest.
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(1.0, Goal + new Vector2(5f, 0f)));
            Assert.AreEqual(0f, m_Eval.Speed);
            Assert.AreEqual(0.0, m_Eval.RestDuration);
            Assert.IsFalse(float.IsNaN(m_Eval.Speed) || float.IsInfinity(m_Eval.Speed));

            // Time going backwards is ignored the same way.
            Assert.AreEqual(MissionStatus.Running, m_Eval.Sample(0.5, Goal));
            Assert.AreEqual(0f, m_Eval.Speed);
            Assert.AreEqual(0.0, m_Eval.RestDuration);
        }

        [Test]
        public void Speed_ComesFromPositionDelta()
        {
            m_Eval.Sample(0.0, Vector2.zero);
            m_Eval.Sample(0.5, new Vector2(1f, 0f));
            Assert.AreEqual(2f, m_Eval.Speed, 1e-5f);
        }

        [Test]
        public void DistanceToGoal_TracksLatestSample()
        {
            m_Eval.Sample(0.0, Goal + new Vector2(3f, 4f));
            Assert.AreEqual(5f, m_Eval.DistanceToGoal, 1e-5f);
        }
    }
}
