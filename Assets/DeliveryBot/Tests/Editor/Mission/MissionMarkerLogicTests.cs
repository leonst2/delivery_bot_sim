using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class MissionMarkerLogicTests
    {
        const float Eps = 1e-5f;

        static void AssertVis(MarkerVisibility v, bool spawn, bool goal, bool ring)
        {
            Assert.AreEqual(spawn, v.Spawn, "Spawn");
            Assert.AreEqual(goal, v.Goal, "Goal");
            Assert.AreEqual(ring, v.ToleranceRing, "ToleranceRing");
        }

        // ---- Evaluate ----

        [Test]
        public void Setup_OverlayOpen_ShowsSpawnGoalAndRing()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Setup, true, false, true, true), true, true, true);
        }

        [Test]
        public void Setup_WithoutGoal_ShowsOnlySpawn()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Setup, true, false, true, false), true, false, false);
        }

        [Test]
        public void Setup_WithoutSpawn_ShowsGoalAndRing()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Setup, true, false, false, true), false, true, true);
        }

        [Test]
        public void Setup_OverlayClosed_ShowsNothing()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Setup, false, false, true, true), false, false, false);
        }

        [Test]
        public void Setup_FreeDrive_ShowsNothing()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Setup, true, true, true, true), false, false, false);
        }

        [Test]
        public void Running_ShowsGoalAndRingButNoSpawn()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Running, false, false, true, true), false, true, true);
        }

        [Test]
        public void Running_WithoutGoal_ShowsNothing()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Running, false, false, true, false), false, false, false);
        }

        [Test]
        public void Finished_ShowsGoalAndRing_EvenWithFreeDriveOrOverlay()
        {
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Finished, false, false, true, true), false, true, true);
            AssertVis(MissionMarkerLogic.Evaluate(MissionState.Finished, true, true, true, true), false, true, true);
        }

        [Test]
        public void None_IsAllFalse()
        {
            AssertVis(MarkerVisibility.None, false, false, false);
        }

        // ---- LabelText ----

        [Test]
        public void LabelText_NameAndDistanceOnTwoLines()
        {
            Assert.AreEqual("Park\n12.3 m", MissionMarkerLogic.LabelText("Park", 12.34f));
        }

        [Test]
        public void LabelText_ZeroDistance()
        {
            Assert.AreEqual("Park\n0.0 m", MissionMarkerLogic.LabelText("Park", 0f));
        }

        [Test]
        public void LabelText_UnknownDistance_UsesPlaceholder()
        {
            Assert.AreEqual("Park\n--", MissionMarkerLogic.LabelText("Park", float.PositiveInfinity));
            Assert.AreEqual("Park\n--", MissionMarkerLogic.LabelText("Park", float.NaN));
            Assert.AreEqual("Park\n--", MissionMarkerLogic.LabelText("Park", -1f));
        }

        [Test]
        public void LabelText_EmptyOrNullName_FallsBackToGoal()
        {
            Assert.AreEqual("Goal\n5.0 m", MissionMarkerLogic.LabelText("", 5f));
            Assert.AreEqual("Goal\n5.0 m", MissionMarkerLogic.LabelText(null, 5f));
        }

        // ---- PulseFactor ----

        [Test]
        public void Pulse_IsZeroBeforeAndAfter()
        {
            Assert.AreEqual(0f, MissionMarkerLogic.PulseFactor(-0.1f), Eps);
            Assert.AreEqual(0f, MissionMarkerLogic.PulseFactor(0f), Eps);
            Assert.AreEqual(0f, MissionMarkerLogic.PulseFactor(MissionMarkerLogic.PulseDuration), Eps);
            Assert.AreEqual(0f, MissionMarkerLogic.PulseFactor(5f), Eps);
            Assert.AreEqual(0f, MissionMarkerLogic.PulseFactor(float.NaN), Eps);
        }

        [Test]
        public void Pulse_PeaksAtOneInTheMiddle()
        {
            Assert.AreEqual(1f, MissionMarkerLogic.PulseFactor(MissionMarkerLogic.PulseDuration * 0.5f), Eps);
        }

        [Test]
        public void Pulse_IsSymmetricAndWithinUnitRange()
        {
            float d = MissionMarkerLogic.PulseDuration;
            // sin(pi/6) = 0.5 at a sixth and five sixths of the duration.
            Assert.AreEqual(0.5f, MissionMarkerLogic.PulseFactor(d / 6f), 1e-4f);
            Assert.AreEqual(0.5f, MissionMarkerLogic.PulseFactor(d * 5f / 6f), 1e-4f);
            for (float t = 0.01f; t < d; t += 0.01f)
            {
                float p = MissionMarkerLogic.PulseFactor(t);
                Assert.GreaterOrEqual(p, 0f);
                Assert.LessOrEqual(p, 1f + Eps);
            }
        }
    }
}
