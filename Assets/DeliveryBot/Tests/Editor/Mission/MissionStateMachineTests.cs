using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MissionStateMachineTests
    {
        static readonly MissionRequest Req = new MissionRequest("spawnA", "goalB", "crossing", 42u);

        MissionStateMachine m_Sm;
        List<string> m_Events;
        List<MissionResult> m_Results;

        [SetUp]
        public void SetUp()
        {
            m_Sm = new MissionStateMachine();
            m_Events = new List<string>();
            m_Results = new List<MissionResult>();
            m_Sm.StateChanged += s => m_Events.Add("State:" + s);
            m_Sm.MissionFinished += r =>
            {
                m_Events.Add("Finished");
                m_Results.Add(r);
            };
        }

        void ToRunning()
        {
            Assert.IsTrue(m_Sm.BeginStart(Req));
            Assert.IsTrue(m_Sm.CompleteStart());
            m_Events.Clear();
        }

        void ToFinished(MissionOutcome outcome = MissionOutcome.Reached)
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Finish(outcome, 12.5, 0.4f));
            m_Events.Clear();
            m_Results.Clear();
        }

        [Test]
        public void NewMachine_IsSetupAndEmpty()
        {
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsFalse(m_Sm.IsStarting);
            Assert.IsFalse(m_Sm.HasRequest);
            Assert.IsNull(m_Sm.LastError);
            Assert.IsNull(m_Sm.LastResult);
        }

        [Test]
        public void BeginStart_StaysSetupAndIsStarting()
        {
            Assert.IsTrue(m_Sm.BeginStart(Req));
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsTrue(m_Sm.IsStarting);
            Assert.IsTrue(m_Sm.HasRequest);
            Assert.AreEqual(Req.SpawnId, m_Sm.Request.SpawnId);
            Assert.IsEmpty(m_Events);
        }

        [Test]
        public void CompleteStart_GoesRunningAndRaisesStateChanged()
        {
            m_Sm.BeginStart(Req);
            Assert.IsTrue(m_Sm.CompleteStart());
            Assert.AreEqual(MissionState.Running, m_Sm.State);
            Assert.IsFalse(m_Sm.IsStarting);
            CollectionAssert.AreEqual(new[] { "State:Running" }, m_Events);
        }

        [Test]
        public void BeginStart_Twice_IsRejected()
        {
            m_Sm.BeginStart(Req);
            Assert.IsFalse(m_Sm.BeginStart(new MissionRequest("x", "y", "z", 1u)));
            Assert.AreEqual("spawnA", m_Sm.Request.SpawnId);
            Assert.IsTrue(m_Sm.IsStarting);
        }

        [Test]
        public void BeginStart_FromRunningOrFinished_IsRejected()
        {
            ToRunning();
            Assert.IsFalse(m_Sm.BeginStart(Req));
            Assert.AreEqual(MissionState.Running, m_Sm.State);
            m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f);
            m_Events.Clear();
            Assert.IsFalse(m_Sm.BeginStart(Req));
            Assert.AreEqual(MissionState.Finished, m_Sm.State);
            Assert.IsFalse(m_Sm.IsStarting);
            Assert.IsEmpty(m_Events);
        }

        [Test]
        public void CompleteStartAndFailStart_WithoutBegin_AreRejected()
        {
            Assert.IsFalse(m_Sm.CompleteStart());
            Assert.IsFalse(m_Sm.FailStart("boom"));
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsNull(m_Sm.LastError);
            Assert.IsEmpty(m_Events);
        }

        [Test]
        public void CompleteStart_Twice_SecondIsRejected()
        {
            ToRunning();
            Assert.IsFalse(m_Sm.CompleteStart());
            Assert.AreEqual(MissionState.Running, m_Sm.State);
            Assert.IsEmpty(m_Events);
        }

        [Test]
        public void FailStart_StaysSetupSetsErrorAndRaisesNothing()
        {
            m_Sm.BeginStart(Req);
            Assert.IsTrue(m_Sm.FailStart("no such scenario"));
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsFalse(m_Sm.IsStarting);
            Assert.AreEqual("no such scenario", m_Sm.LastError);
            Assert.IsNull(m_Sm.LastResult);
            Assert.IsEmpty(m_Events);
            Assert.IsEmpty(m_Results);
        }

        [TestCase(null)]
        [TestCase("")]
        public void FailStart_EmptyError_UsesDefaultText(string error)
        {
            m_Sm.BeginStart(Req);
            m_Sm.FailStart(error);
            Assert.IsFalse(string.IsNullOrEmpty(m_Sm.LastError));
            Assert.AreEqual("start failed", m_Sm.LastError);
        }

        [Test]
        public void AfterFailStart_CanStartAgain()
        {
            m_Sm.BeginStart(Req);
            m_Sm.FailStart("x");
            Assert.IsTrue(m_Sm.BeginStart(Req));
            Assert.IsNull(m_Sm.LastError);
            Assert.IsTrue(m_Sm.CompleteStart());
            Assert.AreEqual(MissionState.Running, m_Sm.State);
        }

        [Test]
        public void BeginStart_ClearsLastErrorAndLastResult()
        {
            ToFinished();
            Assert.IsNotNull(m_Sm.LastResult);
            m_Sm.ReturnToSetup();
            m_Sm.BeginStart(Req);
            m_Sm.FailStart("err");
            Assert.AreEqual("err", m_Sm.LastError);
            m_Sm.BeginStart(Req);
            Assert.IsNull(m_Sm.LastError);
            Assert.IsNull(m_Sm.LastResult);
        }

        [Test]
        public void Finish_FromSetupOrStarting_IsRejected()
        {
            Assert.IsFalse(m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f));
            Assert.IsFalse(m_Sm.Abort(1.0, 0f));
            m_Sm.BeginStart(Req);
            Assert.IsFalse(m_Sm.Finish(MissionOutcome.TimedOut, 1.0, 0f));
            Assert.IsFalse(m_Sm.Abort(1.0, 0f));
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsNull(m_Sm.LastResult);
            Assert.IsEmpty(m_Events);
        }

        [TestCase(MissionOutcome.Reached)]
        [TestCase(MissionOutcome.TimedOut)]
        [TestCase(MissionOutcome.Aborted)]
        public void Finish_RaisesMissionFinishedOnceWithPayload(MissionOutcome outcome)
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Finish(outcome, 12.5, 0.4f));
            Assert.AreEqual(MissionState.Finished, m_Sm.State);
            Assert.AreEqual(1, m_Results.Count);
            var r = m_Results[0];
            Assert.AreSame(r, m_Sm.LastResult);
            Assert.AreEqual(outcome, r.Outcome);
            Assert.AreEqual("spawnA", r.SpawnId);
            Assert.AreEqual("goalB", r.GoalId);
            Assert.AreEqual("crossing", r.Scenario);
            Assert.AreEqual(42u, r.Seed);
            Assert.AreEqual(12.5, r.SimDuration);
            Assert.AreEqual(0.4f, r.FinalDistanceToGoal);
        }

        [Test]
        public void Finish_EventOrder_MissionFinishedThenStateChanged()
        {
            ToRunning();
            m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f);
            CollectionAssert.AreEqual(new[] { "Finished", "State:Finished" }, m_Events);
        }

        [Test]
        public void Abort_FromRunning_FinishesAsAborted()
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Abort(3.0, 7.5f));
            Assert.AreEqual(MissionState.Finished, m_Sm.State);
            Assert.AreEqual(1, m_Results.Count);
            Assert.AreEqual(MissionOutcome.Aborted, m_Results[0].Outcome);
            Assert.AreEqual(3.0, m_Results[0].SimDuration);
            Assert.AreEqual(7.5f, m_Results[0].FinalDistanceToGoal);
            CollectionAssert.AreEqual(new[] { "Finished", "State:Finished" }, m_Events);
        }

        [Test]
        public void FinishAndAbort_WhenFinished_AreRejectedAndRaiseNothing()
        {
            ToFinished(MissionOutcome.Reached);
            var result = m_Sm.LastResult;
            Assert.IsFalse(m_Sm.Finish(MissionOutcome.TimedOut, 99.0, 9f));
            Assert.IsFalse(m_Sm.Abort(99.0, 9f));
            Assert.AreSame(result, m_Sm.LastResult);
            Assert.AreEqual(MissionOutcome.Reached, m_Sm.LastResult.Outcome);
            Assert.AreEqual(MissionState.Finished, m_Sm.State);
            Assert.IsEmpty(m_Events);
            Assert.IsEmpty(m_Results);
        }

        [Test]
        public void ReturnToSetup_OnlyFromFinished()
        {
            Assert.IsFalse(m_Sm.ReturnToSetup());
            m_Sm.BeginStart(Req);
            Assert.IsFalse(m_Sm.ReturnToSetup());
            m_Sm.CompleteStart();
            m_Events.Clear();
            Assert.IsFalse(m_Sm.ReturnToSetup());
            Assert.AreEqual(MissionState.Running, m_Sm.State);
            Assert.IsEmpty(m_Events);
        }

        [Test]
        public void ReturnToSetup_KeepsRequestAndResultReadable()
        {
            ToFinished(MissionOutcome.TimedOut);
            Assert.IsTrue(m_Sm.ReturnToSetup());
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsFalse(m_Sm.IsStarting);
            Assert.IsTrue(m_Sm.HasRequest);
            Assert.AreEqual(Req.GoalId, m_Sm.Request.GoalId);
            Assert.AreEqual(Req.Seed, m_Sm.Request.Seed);
            Assert.IsNotNull(m_Sm.LastResult);
            Assert.AreEqual(MissionOutcome.TimedOut, m_Sm.LastResult.Outcome);
            CollectionAssert.AreEqual(new[] { "State:Setup" }, m_Events);
            Assert.IsEmpty(m_Results);
        }

        [Test]
        public void Restart_OnlyFromFinished()
        {
            Assert.IsFalse(m_Sm.Restart());
            m_Sm.BeginStart(Req);
            Assert.IsFalse(m_Sm.Restart());
            m_Sm.CompleteStart();
            m_Events.Clear();
            Assert.IsFalse(m_Sm.Restart());
            Assert.AreEqual(MissionState.Running, m_Sm.State);
            Assert.IsEmpty(m_Events);
        }

        [Test]
        public void Restart_ReplaysSameRequestAndIsStartingInSetup()
        {
            ToFinished();
            Assert.IsTrue(m_Sm.Restart());
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsTrue(m_Sm.IsStarting);
            Assert.AreEqual(Req.SpawnId, m_Sm.Request.SpawnId);
            Assert.AreEqual(Req.GoalId, m_Sm.Request.GoalId);
            Assert.AreEqual(Req.Scenario, m_Sm.Request.Scenario);
            Assert.AreEqual(Req.Seed, m_Sm.Request.Seed);
            Assert.IsNull(m_Sm.LastResult);
            Assert.IsNull(m_Sm.LastError);
            CollectionAssert.AreEqual(new[] { "State:Setup" }, m_Events);

            Assert.IsTrue(m_Sm.CompleteStart());
            Assert.AreEqual(MissionState.Running, m_Sm.State);
        }

        [Test]
        public void Restart_AfterReturnToSetup_IsRejected()
        {
            ToFinished();
            m_Sm.ReturnToSetup();
            Assert.IsFalse(m_Sm.Restart());
            Assert.IsFalse(m_Sm.IsStarting);
        }

        [Test]
        public void FullCycle_EmitsEachFinishOnce()
        {
            ToRunning();
            m_Sm.Abort(1.0, 2f);
            m_Sm.Restart();
            m_Sm.CompleteStart();
            m_Sm.Finish(MissionOutcome.Reached, 5.0, 0.1f);
            Assert.AreEqual(2, m_Results.Count);
            Assert.AreEqual(MissionOutcome.Aborted, m_Results[0].Outcome);
            Assert.AreEqual(MissionOutcome.Reached, m_Results[1].Outcome);
        }

        [Test]
        public void MissionResult_RoundTripsThroughJsonUtility()
        {
            var src = new MissionResult
            {
                Outcome = MissionOutcome.TimedOut,
                SpawnId = "s1",
                GoalId = "g2",
                Scenario = "pedestrians",
                Seed = 4000000000u,
                SimDuration = 123.456789012345,
                FinalDistanceToGoal = 3.25f,
            };
            var back = JsonUtility.FromJson<MissionResult>(JsonUtility.ToJson(src));
            Assert.AreEqual(src.Outcome, back.Outcome);
            Assert.AreEqual(src.SpawnId, back.SpawnId);
            Assert.AreEqual(src.GoalId, back.GoalId);
            Assert.AreEqual(src.Scenario, back.Scenario);
            Assert.AreEqual(src.Seed, back.Seed);
            Assert.AreEqual(src.SimDuration, back.SimDuration);
            Assert.AreEqual(src.FinalDistanceToGoal, back.FinalDistanceToGoal);
        }
    }
}
