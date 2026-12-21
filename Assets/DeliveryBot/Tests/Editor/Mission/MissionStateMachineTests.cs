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

        // ---- prepared-result overloads (#55) ----

        static MissionResult Prepared()
        {
            var p = new MissionResult
            {
                collisions = 3,
                driven_m = 17.5f,
                steps = 9,
                has_grid_data = true,
            };
            p.trajectory.Add(new TrajectoryPoint(1f, 2f));
            p.trajectory.Add(new TrajectoryPoint(3f, 4f));
            return p;
        }

        static MissionResult Sentinel()
        {
            return new MissionResult
            {
                Outcome = MissionOutcome.TimedOut,
                SpawnId = "stale-spawn",
                GoalId = "stale-goal",
                Scenario = "stale-scenario",
                Seed = 7u,
                SimDuration = 99.0,
                FinalDistanceToGoal = 88f,
                collisions = 5,
            };
        }

        static void AssertSentinelUntouched(MissionResult r)
        {
            Assert.AreEqual(MissionOutcome.TimedOut, r.Outcome);
            Assert.AreEqual("stale-spawn", r.SpawnId);
            Assert.AreEqual("stale-goal", r.GoalId);
            Assert.AreEqual("stale-scenario", r.Scenario);
            Assert.AreEqual(7u, r.Seed);
            Assert.AreEqual(99.0, r.SimDuration);
            Assert.AreEqual(88f, r.FinalDistanceToGoal);
            Assert.AreEqual(5, r.collisions);
        }

        [Test]
        public void Finish_WithPrepared_UsesSameInstanceAndKeepsStats()
        {
            ToRunning();
            var prepared = Prepared();
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 12.5, 0.4f, prepared));
            Assert.AreSame(prepared, m_Sm.LastResult);
            Assert.AreEqual(3, prepared.collisions);
            Assert.AreEqual(17.5f, prepared.driven_m);
            Assert.AreEqual(9, prepared.steps);
            Assert.IsTrue(prepared.has_grid_data);
            Assert.AreEqual(2, prepared.trajectory.Count);
            Assert.AreEqual(3f, prepared.trajectory[1].x);
            Assert.AreEqual(4f, prepared.trajectory[1].y);
        }

        [Test]
        public void Finish_WithPrepared_MachineFieldsOverwriteStaleValues()
        {
            ToRunning();
            var prepared = Sentinel();
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 12.5, 0.4f, prepared));
            Assert.AreEqual(MissionOutcome.Reached, prepared.Outcome);
            Assert.AreEqual("spawnA", prepared.SpawnId);
            Assert.AreEqual("goalB", prepared.GoalId);
            Assert.AreEqual("crossing", prepared.Scenario);
            Assert.AreEqual(42u, prepared.Seed);
            Assert.AreEqual(12.5, prepared.SimDuration);
            Assert.AreEqual(0.4f, prepared.FinalDistanceToGoal);
            Assert.AreEqual(5, prepared.collisions);
        }

        [Test]
        public void Finish_WithNullPrepared_BuildsDefaultResult()
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.TimedOut, 30.0, 2f, null));
            var r = m_Sm.LastResult;
            Assert.IsNotNull(r);
            Assert.AreEqual(MissionOutcome.TimedOut, r.Outcome);
            Assert.AreEqual("spawnA", r.SpawnId);
            Assert.AreEqual("goalB", r.GoalId);
            Assert.AreEqual("crossing", r.Scenario);
            Assert.AreEqual(42u, r.Seed);
            Assert.AreEqual(30.0, r.SimDuration);
            Assert.AreEqual(2f, r.FinalDistanceToGoal);
            Assert.AreEqual(0, r.collisions);
            Assert.AreEqual(0f, r.driven_m);
            Assert.IsFalse(r.has_grid_data);
            Assert.IsEmpty(r.trajectory);
        }

        [Test]
        public void Abort_WithPrepared_AbortedSameInstanceKeepsStats()
        {
            ToRunning();
            var prepared = Prepared();
            Assert.IsTrue(m_Sm.Abort(3.0, 7.5f, prepared));
            Assert.AreSame(prepared, m_Sm.LastResult);
            Assert.AreEqual(MissionOutcome.Aborted, prepared.Outcome);
            Assert.AreEqual(3.0, prepared.SimDuration);
            Assert.AreEqual(7.5f, prepared.FinalDistanceToGoal);
            Assert.AreEqual("spawnA", prepared.SpawnId);
            Assert.AreEqual(3, prepared.collisions);
            Assert.AreEqual(2, prepared.trajectory.Count);
        }

        [Test]
        public void Finish_WithPrepared_RaisesEventOnceWithPreparedBeforeStateChanged()
        {
            ToRunning();
            var prepared = Prepared();
            var statesInHandler = new List<MissionState>();
            m_Sm.MissionFinished += _ => statesInHandler.Add(m_Sm.State);

            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f, prepared));
            Assert.AreEqual(1, m_Results.Count);
            Assert.AreSame(prepared, m_Results[0]);
            Assert.AreEqual(3, m_Results[0].collisions);
            CollectionAssert.AreEqual(new[] { MissionState.Running }, statesInHandler);
            CollectionAssert.AreEqual(new[] { "Finished", "State:Finished" }, m_Events);

            m_Events.Clear();
            m_Results.Clear();
            Assert.IsFalse(m_Sm.Finish(MissionOutcome.TimedOut, 2.0, 1f, Prepared()));
            Assert.IsFalse(m_Sm.Abort(2.0, 1f, Prepared()));
            Assert.IsEmpty(m_Events);
            Assert.IsEmpty(m_Results);
            Assert.AreSame(prepared, m_Sm.LastResult);
        }

        [Test]
        public void FinishAndAbort_WithPrepared_FromSetupAndStarting_AreRejectedWithoutMutation()
        {
            var sentinel = Sentinel();
            Assert.IsFalse(m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f, sentinel));
            Assert.IsFalse(m_Sm.Abort(1.0, 0f, sentinel));
            m_Sm.BeginStart(Req);
            Assert.IsFalse(m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f, sentinel));
            Assert.IsFalse(m_Sm.Abort(1.0, 0f, sentinel));
            Assert.AreEqual(MissionState.Setup, m_Sm.State);
            Assert.IsNull(m_Sm.LastResult);
            Assert.IsEmpty(m_Events);
            Assert.IsEmpty(m_Results);
            AssertSentinelUntouched(sentinel);
        }

        [Test]
        public void FinishAndAbort_WithPrepared_FromFinished_AreRejectedWithoutMutation()
        {
            ToFinished(MissionOutcome.Reached);
            var last = m_Sm.LastResult;
            var sentinel = Sentinel();
            Assert.IsFalse(m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f, sentinel));
            Assert.IsFalse(m_Sm.Abort(1.0, 0f, sentinel));
            Assert.AreSame(last, m_Sm.LastResult);
            Assert.AreEqual(MissionOutcome.Reached, last.Outcome);
            Assert.IsEmpty(m_Events);
            Assert.IsEmpty(m_Results);
            AssertSentinelUntouched(sentinel);
        }

        [Test]
        public void BeginStartAndRestart_AfterPreparedFinish_ClearLastResultButNotInstance()
        {
            ToRunning();
            var prepared = Prepared();
            m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f, prepared);
            Assert.IsTrue(m_Sm.Restart());
            Assert.IsNull(m_Sm.LastResult);
            Assert.AreEqual(3, prepared.collisions);
            Assert.AreEqual(2, prepared.trajectory.Count);
            Assert.AreEqual(MissionOutcome.Reached, prepared.Outcome);

            m_Sm.CompleteStart();
            var second = Prepared();
            m_Sm.Abort(2.0, 1f, second);
            Assert.IsTrue(m_Sm.ReturnToSetup());
            Assert.AreSame(second, m_Sm.LastResult);
            Assert.IsTrue(m_Sm.BeginStart(Req));
            Assert.IsNull(m_Sm.LastResult);
            Assert.AreEqual(3, second.collisions);
        }

        [Test]
        public void OldOverloads_StillFillFieldsWithDefaultStats()
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.TimedOut, 4.0, 1.5f));
            var r = m_Sm.LastResult;
            Assert.AreEqual(MissionOutcome.TimedOut, r.Outcome);
            Assert.AreEqual("spawnA", r.SpawnId);
            Assert.AreEqual("goalB", r.GoalId);
            Assert.AreEqual("crossing", r.Scenario);
            Assert.AreEqual(42u, r.Seed);
            Assert.AreEqual(4.0, r.SimDuration);
            Assert.AreEqual(1.5f, r.FinalDistanceToGoal);
            Assert.AreEqual(0, r.collisions);
            Assert.IsEmpty(r.trajectory);

            m_Sm.Restart();
            m_Sm.CompleteStart();
            Assert.IsTrue(m_Sm.Abort(2.0, 0.5f));
            r = m_Sm.LastResult;
            Assert.AreEqual(MissionOutcome.Aborted, r.Outcome);
            Assert.AreEqual(2.0, r.SimDuration);
            Assert.AreEqual(0.5f, r.FinalDistanceToGoal);
            Assert.AreEqual(0, r.collisions);
            Assert.IsEmpty(r.trajectory);
        }

        [Test]
        public void Finish_WithPrepared_NaNDistancePassesThroughUnchanged()
        {
            ToRunning();
            var prepared = Prepared();
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Aborted, 1.0, float.NaN, prepared));
            Assert.IsTrue(float.IsNaN(m_Sm.LastResult.FinalDistanceToGoal));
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

        // ---- trams ----

        [Test]
        public void Request_TramsDefaultToOff()
        {
            Assert.IsFalse(new MissionRequest("a", "b", "s", 1u).Trams.Enabled);
            Assert.IsFalse(new MissionRequest(TwoLegFlow(), "s", 1u).Trams.Enabled);
            Assert.IsFalse(default(MissionRequest).Trams.Enabled);
        }

        [Test]
        public void Finish_CopiesTramsIntoTheResult()
        {
            Assert.IsTrue(m_Sm.BeginStart(new MissionRequest("a", "b", "s", 1u, new TramSettings(true, 300))));
            Assert.IsTrue(m_Sm.CompleteStart());
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 5.0, 0f));
            Assert.IsTrue(m_Sm.LastResult.trams_enabled);
            Assert.AreEqual(300, m_Sm.LastResult.tram_headway);
        }

        [Test]
        public void Finish_WithTramsOff_WritesZeroHeadway()
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 5.0, 0f));
            Assert.IsFalse(m_Sm.LastResult.trams_enabled);
            Assert.AreEqual(0, m_Sm.LastResult.tram_headway);
        }

        [Test]
        public void Restart_KeepsTheTramsChoice()
        {
            Assert.IsTrue(m_Sm.BeginStart(new MissionRequest(TwoLegFlow(), "s", 1u, new TramSettings(true, 60))));
            Assert.IsTrue(m_Sm.CompleteStart());
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 5.0, 0f));
            Assert.IsTrue(m_Sm.Restart());
            Assert.AreEqual(new TramSettings(true, 60), m_Sm.Request.Trams);
        }

        [Test]
        public void MissionResult_TramFieldsRoundTripAndOldJsonReadsAsOff()
        {
            var src = new MissionResult { SpawnId = "s", GoalId = "g", trams_enabled = true, tram_headway = 120 };
            var back = JsonUtility.FromJson<MissionResult>(JsonUtility.ToJson(src));
            Assert.IsTrue(back.trams_enabled);
            Assert.AreEqual(120, back.tram_headway);

            var old = JsonUtility.FromJson<MissionResult>("{\"SpawnId\":\"s\",\"GoalId\":\"g\",\"Seed\":7}");
            Assert.IsFalse(old.trams_enabled);
            Assert.AreEqual(0, old.tram_headway);
        }

        // ---- flows (delivery_bot_core#22) ----

        static MissionFlow TwoLegFlow()
        {
            var flow = new MissionFlow();
            flow.SetStart("map:0.0,0.0,0");
            flow.Append(FlowBrick.GoToMap("map:10.0,0.0,0"));
            flow.Append(FlowBrick.Wait(2f));
            flow.Append(FlowBrick.ReturnToStart());
            return flow;
        }

        [Test]
        public void FlowRequest_CopiesIdsAndSignatureToResult()
        {
            MissionFlow flow = TwoLegFlow();
            var req = new MissionRequest(flow, "crossing", 7u);
            Assert.IsTrue(m_Sm.BeginStart(req));
            Assert.IsTrue(m_Sm.CompleteStart());
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 20.0, 0.1f));
            MissionResult r = m_Sm.LastResult;
            Assert.AreEqual("map:0.0,0.0,0", r.SpawnId);
            Assert.AreEqual("map:0.0,0.0,0", r.GoalId, "a Return to start ends at the start");
            Assert.AreEqual(flow.Signature, r.flow_signature);
            Assert.AreEqual("crossing", r.Scenario);
            Assert.AreEqual(7u, r.Seed);
        }

        [Test]
        public void OneBrickFlow_HasNoSignatureButSpawnAndGoal()
        {
            var flow = new MissionFlow();
            flow.SetStart("map:0.0,0.0,0");
            flow.Append(FlowBrick.GoToMap("map:10.0,0.0,0"));
            var req = new MissionRequest(flow, "none", 1u);
            Assert.IsTrue(req.IsFlow);
            Assert.AreEqual(string.Empty, req.FlowSignature);
            Assert.AreEqual("map:10.0,0.0,0", req.GoalId);
        }

        [TestCase(MissionOutcome.Failed)]
        [TestCase(MissionOutcome.Partial)]
        public void FlowOutcomes_FinishLikeOthers(MissionOutcome outcome)
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Finish(outcome, 5.0, 1f));
            Assert.AreEqual(MissionState.Finished, m_Sm.State);
            Assert.AreEqual(outcome, m_Results[0].Outcome);
            Assert.AreEqual(1, m_Results.Count);
        }

        [Test]
        public void ClassicRequest_LeavesFlowFieldsEmpty()
        {
            ToRunning();
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 5.0, 1f));
            Assert.IsFalse(m_Sm.Request.IsFlow);
            Assert.AreEqual(string.Empty, m_Results[0].flow_signature);
            Assert.AreEqual(0, m_Results[0].legs.Count);
        }

        [Test]
        public void OutcomeValues_KeepTheirNumbers()
        {
            Assert.AreEqual(0, (int)MissionOutcome.Reached);
            Assert.AreEqual(1, (int)MissionOutcome.TimedOut);
            Assert.AreEqual(2, (int)MissionOutcome.Aborted);
            Assert.AreEqual(3, (int)MissionOutcome.Failed);
            Assert.AreEqual(4, (int)MissionOutcome.Partial);
        }

        [Test]
        public void Restart_KeepsTheFlow()
        {
            Assert.IsTrue(m_Sm.BeginStart(new MissionRequest(TwoLegFlow(), "none", 3u)));
            Assert.IsTrue(m_Sm.CompleteStart());
            Assert.IsTrue(m_Sm.Finish(MissionOutcome.Reached, 1.0, 0f));
            Assert.IsTrue(m_Sm.Restart());
            Assert.IsTrue(m_Sm.Request.IsFlow);
            Assert.AreEqual(3, m_Sm.Request.Flow.Count);
        }

        [Test]
        public void MissionResult_WithLegsRoundTripsThroughJsonUtility()
        {
            var src = new MissionResult { flow_signature = "start=a|goto=b" };
            src.legs.Add(new MissionLeg
            {
                index = 1, type = "goto", target_id = "b", status = "failed", sim_duration_s = 12.5f, driven_m = 9f,
                final_distance_m = 2f, steps = 4, replans = 1, yields = 0, message = "ERROR_NO_PATH", has_target = true,
                target_x = 3f, target_y = -4f,
            });
            var back = JsonUtility.FromJson<MissionResult>(JsonUtility.ToJson(src));
            Assert.AreEqual("start=a|goto=b", back.flow_signature);
            Assert.AreEqual(1, back.legs.Count);
            Assert.AreEqual("failed", back.legs[0].status);
            Assert.AreEqual(-4f, back.legs[0].target_y);
            Assert.IsTrue(back.legs[0].has_target);
        }

        [Test]
        public void OldJsonLine_HasNoLegsAndNoSignature()
        {
            var back = JsonUtility.FromJson<MissionResult>("{\"Outcome\":1,\"SpawnId\":\"a\",\"GoalId\":\"b\"}");
            Assert.AreEqual(string.Empty, back.flow_signature);
            Assert.IsNotNull(back.legs);
            Assert.AreEqual(0, back.legs.Count);
        }
    }
}
