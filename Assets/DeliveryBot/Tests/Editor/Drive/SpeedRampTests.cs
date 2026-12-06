using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Drive.Tests
{
    public class SpeedRampTests
    {
        private const float Dt = 0.02f;
        private const float Accel = 1.5f;
        private const float Decel = 3.0f;

        private static float Run(float current, float target, int steps, float accel = Accel, float decel = Decel)
        {
            for (int i = 0; i < steps; i++) current = SpeedRamp.Step(current, target, accel, decel, Dt);
            return current;
        }

        [Test]
        public void Acceleration_IsLimited()
        {
            Assert.AreEqual(Accel * Dt, SpeedRamp.Step(0f, 1f, Accel, Decel, Dt), 1e-6f);
        }

        [Test]
        public void ZeroToOne_TakesCeilOfRequiredSteps()
        {
            int expected = (int)System.Math.Ceiling(1.0 / (Accel * Dt)); // 34
            float v = 0f;
            int steps = 0;
            while (v < 1f && steps < 1000)
            {
                v = SpeedRamp.Step(v, 1f, Accel, Decel, Dt);
                steps++;
            }
            Assert.AreEqual(expected, steps);
            Assert.AreEqual(1f, v);
        }

        [Test]
        public void Deceleration_UsesDecelRate()
        {
            Assert.AreEqual(1f - Decel * Dt, SpeedRamp.Step(1f, 0f, Accel, Decel, Dt), 1e-6f);
            Assert.AreEqual(-1f + Decel * Dt, SpeedRamp.Step(-1f, 0f, Accel, Decel, Dt), 1e-6f);
        }

        [Test]
        public void ReverseTarget_DeceleratesToZeroFirst_ThenAcceleratesNegative()
        {
            float v = 0.05f;
            v = SpeedRamp.Step(v, -1f, Accel, Decel, Dt); // 0.05 - 0.06 would cross zero
            Assert.AreEqual(0f, v);
            v = SpeedRamp.Step(v, -1f, Accel, Decel, Dt);
            Assert.AreEqual(-Accel * Dt, v, 1e-6f);
        }

        [Test]
        public void ReverseTarget_DecelerationPhaseUsesDecelLimit()
        {
            Assert.AreEqual(1f - Decel * Dt, SpeedRamp.Step(1f, -1f, Accel, Decel, Dt), 1e-6f);
        }

        [Test]
        public void ReverseTarget_MirroredDirection()
        {
            float v = -0.05f;
            v = SpeedRamp.Step(v, 1f, Accel, Decel, Dt);
            Assert.AreEqual(0f, v);
            v = SpeedRamp.Step(v, 1f, Accel, Decel, Dt);
            Assert.AreEqual(Accel * Dt, v, 1e-6f);
            Assert.AreEqual(-1f + Decel * Dt, SpeedRamp.Step(-1f, 1f, Accel, Decel, Dt), 1e-6f);
        }

        [Test]
        public void Target_IsReachedExactlyWithoutOvershoot()
        {
            Assert.AreEqual(0.01f, SpeedRamp.Step(0f, 0.01f, Accel, Decel, Dt));
            Assert.AreEqual(0.5f, SpeedRamp.Step(0.51f, 0.5f, Accel, Decel, Dt));
            Assert.AreEqual(-0.5f, SpeedRamp.Step(-0.49f, -0.5f, Accel, Decel, Dt));
            Assert.AreEqual(1f, Run(0f, 1f, 200));
            Assert.AreEqual(-0.7f, Run(0f, -0.7f, 200));
            Assert.AreEqual(0f, Run(1f, 0f, 200));
        }

        [Test]
        public void NonPositiveDt_ReturnsCurrent()
        {
            Assert.AreEqual(0.3f, SpeedRamp.Step(0.3f, 1f, Accel, Decel, 0f));
            Assert.AreEqual(0.3f, SpeedRamp.Step(0.3f, 1f, Accel, Decel, -0.02f));
        }

        [Test]
        public void ZeroAccelLimit_MeansImmediateAcceleration()
        {
            Assert.AreEqual(1f, SpeedRamp.Step(0f, 1f, 0f, Decel, Dt));
            Assert.AreEqual(1f, SpeedRamp.Step(0.5f, 1f, 0f, Decel, Dt));
            // Deceleration still limited.
            Assert.AreEqual(1f - Decel * Dt, SpeedRamp.Step(1f, 0f, 0f, Decel, Dt), 1e-6f);
        }

        [Test]
        public void ZeroDecelLimit_MeansImmediateDeceleration()
        {
            Assert.AreEqual(0f, SpeedRamp.Step(1f, 0f, Accel, 0f, Dt));
            // Unlimited: reaches the target directly, no zero stop.
            Assert.AreEqual(-1f, SpeedRamp.Step(1f, -1f, Accel, 0f, Dt));
            // Acceleration still limited.
            Assert.AreEqual(Accel * Dt, SpeedRamp.Step(0f, 1f, Accel, 0f, Dt), 1e-6f);
        }

        [Test]
        public void IsDeterministic()
        {
            Assert.AreEqual(Run(0.2f, -0.8f, 57), Run(0.2f, -0.8f, 57));
        }

        private const float Tolerance = 5f;
        private const float MaxHold = 0.5f;

        [Test]
        public void HoldStart_WaitsAtStandstillWhileSteeringIsOff()
        {
            float held = 0f;
            Assert.IsTrue(SpeedRamp.HoldStart(0f, -0.5f, 40f, Tolerance, MaxHold, Dt, ref held));
            Assert.AreEqual(Dt, held, 1e-6f);
        }

        [Test]
        public void HoldStart_ReleasesOnceAligned()
        {
            float held = 0.2f;
            Assert.IsFalse(SpeedRamp.HoldStart(0f, -0.5f, 3f, Tolerance, MaxHold, Dt, ref held));
            Assert.AreEqual(0f, held);
        }

        [Test]
        public void HoldStart_ReleasesAfterTheTimeout()
        {
            float held = 0f;
            int steps = 0;
            while (SpeedRamp.HoldStart(0f, 0.5f, 40f, Tolerance, MaxHold, Dt, ref held))
            {
                steps++;
                Assert.Less(steps, 1000);
            }
            Assert.AreEqual(Mathf.CeilToInt(MaxHold / Dt - 1e-3f), steps);
        }

        [Test]
        public void HoldStart_NeverHoldsWhileMovingOrWithoutCommandOrWhenDisabled()
        {
            float held = 0f;
            Assert.IsFalse(SpeedRamp.HoldStart(0.3f, 0.5f, 40f, Tolerance, MaxHold, Dt, ref held));
            Assert.IsFalse(SpeedRamp.HoldStart(0f, 0f, 40f, Tolerance, MaxHold, Dt, ref held));
            Assert.IsFalse(SpeedRamp.HoldStart(0f, 0.5f, 40f, 0f, MaxHold, Dt, ref held));
            Assert.AreEqual(0f, held);
        }
    }
}
