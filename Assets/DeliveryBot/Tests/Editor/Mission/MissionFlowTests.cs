using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MissionFlowTests
    {
        const string StartMap = "map:0.0,0.0,90";

        static bool Resolve(string id, out Vector2 position, out float yawDeg)
        {
            yawDeg = 0f;
            switch (id)
            {
                case "Spawn_A": position = new Vector2(-10f, 5f); yawDeg = 180f; return true;
                case "Goal_B": position = new Vector2(20.25f, -3.5f); return true;
                default: position = default; return false;
            }
        }

        static MissionFlow Basic()
        {
            var flow = new MissionFlow();
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.GoToMap("map:10.0,0.0,0"));
            return flow;
        }

        // ---- editing ----

        [Test]
        public void Edit_AppendInsertRemoveMove()
        {
            var flow = Basic();
            Assert.IsTrue(flow.Append(FlowBrick.Wait(5f)));
            Assert.IsTrue(flow.Insert(0, FlowBrick.ReturnToStart()));
            Assert.AreEqual(FlowBrickKind.ReturnToStart, flow.Bricks[0].Kind);
            Assert.AreEqual(3, flow.Count);
            Assert.IsTrue(flow.MoveDown(0));
            Assert.AreEqual(FlowBrickKind.GoToMap, flow.Bricks[0].Kind);
            Assert.AreEqual(FlowBrickKind.ReturnToStart, flow.Bricks[1].Kind);
            Assert.IsTrue(flow.MoveUp(2));
            Assert.AreEqual(FlowBrickKind.Wait, flow.Bricks[1].Kind);
            Assert.IsTrue(flow.RemoveAt(1));
            Assert.AreEqual(2, flow.Count);
        }

        [Test]
        public void Edit_BoundsAreRefused()
        {
            var flow = Basic();
            Assert.IsFalse(flow.Insert(-1, FlowBrick.Wait(1f)));
            Assert.IsFalse(flow.Insert(2, FlowBrick.Wait(1f)));
            Assert.IsFalse(flow.RemoveAt(1));
            Assert.IsFalse(flow.RemoveAt(-1));
            Assert.IsFalse(flow.MoveUp(0));
            Assert.IsFalse(flow.MoveDown(0));
            Assert.IsFalse(flow.MoveUp(5));
            Assert.IsFalse(flow.MoveDown(-1));
            Assert.IsFalse(flow.SetTarget(5, "x"));
            Assert.IsFalse(flow.SetWaitSeconds(0, 1f), "not a wait");
            flow.Append(FlowBrick.Wait(1f));
            Assert.IsFalse(flow.SetTarget(1, "x"), "not a go to");
        }

        [Test]
        public void Edit_ReplaceTargetAndSeconds()
        {
            var flow = Basic();
            flow.Append(FlowBrick.Wait(1f));
            Assert.IsTrue(flow.SetTarget(0, "map:30.0,0.0,0"));
            Assert.AreEqual("map:30.0,0.0,0", flow.Bricks[0].TargetId);
            Assert.IsTrue(flow.SetWaitSeconds(1, 7f));
            Assert.AreEqual(7f, flow.Bricks[1].Seconds);
        }

        [Test]
        public void Edit_BrickLimit()
        {
            var flow = Basic();
            while (flow.Count < MissionFlow.MaxBricks)
                Assert.IsTrue(flow.Append(FlowBrick.Wait(1f)));
            Assert.IsFalse(flow.Append(FlowBrick.Wait(1f)));
            Assert.IsFalse(flow.Insert(0, FlowBrick.Wait(1f)));
            Assert.AreEqual(MissionFlow.MaxBricks, flow.Count);
            Assert.AreEqual(string.Empty, flow.Validate(Resolve));
        }

        // ---- validation ----

        [Test]
        public void Validate_Valid()
        {
            Assert.AreEqual(string.Empty, Basic().Validate(Resolve));
        }

        [Test]
        public void Validate_MissingStart()
        {
            var flow = new MissionFlow();
            flow.Append(FlowBrick.GoToMap("map:10.0,0.0,0"));
            StringAssert.Contains("start", flow.Validate(Resolve));
        }

        [Test]
        public void Validate_NoGoTo()
        {
            var flow = new MissionFlow();
            flow.SetStart(StartMap);
            StringAssert.Contains("Go to", flow.Validate(Resolve));
            flow.Append(FlowBrick.Wait(3f));
            flow.Append(FlowBrick.ReturnToStart());
            StringAssert.Contains("Go to", flow.Validate(Resolve));
        }

        [Test]
        public void Validate_WaitMustBePositive()
        {
            var flow = Basic();
            flow.Append(FlowBrick.Wait(0f));
            StringAssert.Contains("Wait", flow.Validate(Resolve));
            flow.SetWaitSeconds(1, -2f);
            StringAssert.Contains("Wait", flow.Validate(Resolve));
            flow.SetWaitSeconds(1, 0.5f);
            Assert.AreEqual(string.Empty, flow.Validate(Resolve));
        }

        [Test]
        public void Validate_SeparationFromStart()
        {
            var flow = new MissionFlow();
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.GoToMap("map:0.5,0.0,0"));
            StringAssert.Contains("closer than", flow.Validate(Resolve));
        }

        [Test]
        public void Validate_SeparationBetweenTargets()
        {
            var flow = Basic();
            flow.Append(FlowBrick.Wait(2f));
            flow.Append(FlowBrick.GoToMap("map:10.5,0.0,0"));
            StringAssert.Contains("Brick 3", flow.Validate(Resolve));
        }

        [Test]
        public void Validate_ReturnToStartNextToStart()
        {
            var flow = new MissionFlow();
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.ReturnToStart());
            flow.Append(FlowBrick.GoToMap("map:10.0,0.0,0"));
            StringAssert.Contains("Brick 1", flow.Validate(Resolve));

            flow.Clear();
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.GoToMap("map:10.0,0.0,0"));
            flow.Append(FlowBrick.ReturnToStart());
            Assert.AreEqual(string.Empty, flow.Validate(Resolve));
        }

        [Test]
        public void Validate_UnknownAndMisusedIds()
        {
            var flow = Basic();
            flow.Append(FlowBrick.GoToLocation("Nowhere"));
            StringAssert.Contains("Nowhere", flow.Validate(Resolve));

            flow = new MissionFlow();
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.GoToMap("Goal_B"));
            StringAssert.Contains("map", flow.Validate(Resolve));

            flow = Basic();
            flow.SetStart("Unknown_Spawn");
            StringAssert.Contains("Start", flow.Validate(Resolve));
        }

        [Test]
        public void Validate_RetryRange()
        {
            var flow = Basic();
            flow.Policy = FlowFailurePolicy.Retry;
            flow.Retries = 0;
            StringAssert.Contains("Retries", flow.Validate(Resolve));
            flow.Retries = MissionFlow.MaxRetries + 1;
            StringAssert.Contains("Retries", flow.Validate(Resolve));
            flow.Retries = 2;
            Assert.AreEqual(string.Empty, flow.Validate(Resolve));
            flow.Policy = FlowFailurePolicy.Abort;
            flow.Retries = 99;
            Assert.AreEqual(string.Empty, flow.Validate(Resolve), "retries only matter for the retry policy");
        }

        // ---- mission JSON ----

        [Test]
        public void Json_StrictFieldSetAndValues()
        {
            var flow = new MissionFlow { Policy = FlowFailurePolicy.Retry, Retries = 2, GoalTolerance = 0.25f };
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.GoToMap("map:10.5,-3.0,90"));
            flow.Append(FlowBrick.Wait(5f));
            flow.Append(FlowBrick.GoToLocation("Goal_B"));
            flow.Append(FlowBrick.ReturnToStart());

            Assert.IsTrue(flow.TryToMissionJson(Resolve, out string json, out string error), error);
            string yaw90 = (90f * Mathf.Deg2Rad).ToString("0.#####", CultureInfo.InvariantCulture);
            Assert.AreEqual(
                "{\"name\":\"flow\",\"frame\":\"map\",\"goal_tolerance\":0.25,"
                + "\"on_failure\":{\"policy\":\"retry\",\"retries\":2},\"steps\":["
                + "{\"type\":\"goto\",\"x\":10.5,\"y\":-3,\"yaw\":" + yaw90 + ",\"label\":\"map:10.5,-3.0,90\"},"
                + "{\"type\":\"wait\",\"seconds\":5},"
                + "{\"type\":\"goto\",\"x\":20.25,\"y\":-3.5,\"yaw\":0,\"label\":\"Goal_B\"},"
                + "{\"type\":\"return_to_start\"}]}",
                json);
        }

        [Test]
        public void Json_PolicyWithoutRetriesField()
        {
            var flow = Basic();
            flow.Policy = FlowFailurePolicy.Skip;
            StringAssert.Contains("\"on_failure\":{\"policy\":\"skip\"}", flow.ToMissionJson(Resolve));
            flow.Policy = FlowFailurePolicy.Abort;
            StringAssert.Contains("\"on_failure\":{\"policy\":\"abort\"}", flow.ToMissionJson(Resolve));
        }

        [Test]
        public void Json_InvariantCultureUnderGerman()
        {
            CultureInfo old = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                var flow = new MissionFlow { GoalTolerance = 0.25f };
                flow.SetStart(StartMap);
                flow.Append(FlowBrick.GoToLocation("Goal_B"));
                flow.Append(FlowBrick.Wait(2.5f));
                string json = flow.ToMissionJson(Resolve);
                StringAssert.Contains("\"x\":20.25", json);
                StringAssert.Contains("\"y\":-3.5", json);
                StringAssert.Contains("\"seconds\":2.5", json);
                StringAssert.Contains("\"goal_tolerance\":0.25", json);
                StringAssert.DoesNotContain("20,25", json);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = old;
            }
        }

        [Test]
        public void Json_ResolvesNamedIdThroughDelegate()
        {
            var flow = new MissionFlow();
            flow.SetStart("Spawn_A");
            flow.Append(FlowBrick.GoToLocation("Goal_B"));
            Assert.IsTrue(flow.TryToMissionJson(Resolve, out string json, out _));
            StringAssert.Contains("\"label\":\"Goal_B\"", json);
            // the start pose is not part of the document: the manager takes it from tf
            StringAssert.DoesNotContain("Spawn_A", json);
        }

        [Test]
        public void Json_MissingIdIsReported()
        {
            var flow = Basic();
            flow.Append(FlowBrick.GoToLocation("Nowhere"));
            Assert.IsFalse(flow.TryToMissionJson(Resolve, out string json, out string error));
            Assert.AreEqual(string.Empty, json);
            StringAssert.Contains("Nowhere", error);
            Assert.AreEqual(string.Empty, flow.ToMissionJson(Resolve));
            Assert.IsFalse(flow.TryToMissionJson(null, out _, out _), "no resolver, named id");
        }

        [Test]
        public void Json_LabelIsEscaped()
        {
            var flow = new MissionFlow();
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.GoToLocation("Goal \"B\""));
            bool Named(string id, out Vector2 p, out float y)
            {
                p = new Vector2(5f, 5f);
                y = 0f;
                return true;
            }
            StringAssert.Contains("\"label\":\"Goal \\\"B\\\"\"", flow.ToMissionJson(Named));
        }

        [Test]
        public void Json_NegativeZeroIsNotEmitted()
        {
            var flow = new MissionFlow();
            flow.SetStart("map:5.0,5.0,0");
            flow.Append(FlowBrick.GoToMap("map:-0.0,-0.0,0"));
            string json = flow.ToMissionJson(Resolve);
            StringAssert.Contains("\"x\":0,\"y\":0,", json);
        }

        // ---- signature, last target, timeout ----

        [Test]
        public void Signature_StableAndSensitive()
        {
            MissionFlow a = Basic();
            MissionFlow b = Basic();
            a.Append(FlowBrick.Wait(5f));
            b.Append(FlowBrick.Wait(5f));
            Assert.AreEqual(a.Signature, b.Signature);

            b.SetWaitSeconds(1, 6f);
            Assert.AreNotEqual(a.Signature, b.Signature, "wait seconds");

            b = Basic();
            b.Append(FlowBrick.Wait(5f));
            b.SetTarget(0, "map:11.0,0.0,0");
            Assert.AreNotEqual(a.Signature, b.Signature, "target");

            b = Basic();
            b.Insert(0, FlowBrick.Wait(5f));
            Assert.AreNotEqual(a.Signature, b.Signature, "order");

            b = Basic();
            b.Append(FlowBrick.Wait(5f));
            b.SetStart("map:1.0,0.0,0");
            Assert.AreNotEqual(a.Signature, b.Signature, "start");
        }

        [Test]
        public void Signature_IgnoresPolicyAndTolerance()
        {
            MissionFlow a = Basic();
            MissionFlow b = Basic();
            b.Policy = FlowFailurePolicy.Retry;
            b.Retries = 3;
            b.GoalTolerance = 1f;
            Assert.AreEqual(a.Signature, b.Signature);
        }

        [Test]
        public void LastTargetId_GoToOrStart()
        {
            var flow = Basic();
            Assert.AreEqual("map:10.0,0.0,0", flow.LastTargetId);
            flow.Append(FlowBrick.Wait(1f));
            Assert.AreEqual("map:10.0,0.0,0", flow.LastTargetId);
            flow.Append(FlowBrick.ReturnToStart());
            Assert.AreEqual(StartMap, flow.LastTargetId);
            flow.Append(FlowBrick.Wait(1f));
            Assert.AreEqual(StartMap, flow.LastTargetId);
        }

        [Test]
        public void EstimatedTimeout_LegsPlusWaits()
        {
            var flow = Basic();
            flow.Append(FlowBrick.Wait(10f));
            flow.Append(FlowBrick.ReturnToStart());
            Assert.AreEqual(2, flow.LegCount);
            Assert.AreEqual(2 * 100f + 10f, flow.EstimatedTimeout(100f), 1e-4f);
            Assert.AreEqual(2 * MissionEvaluator.DefaultTimeout + 10f, flow.EstimatedTimeout(), 1e-4f);
        }

        [Test]
        public void Validate_RoundedValuesMustStayPositive()
        {
            var flow = Basic();
            flow.Append(FlowBrick.Wait(0.0004f));
            StringAssert.Contains("Wait", flow.Validate(Resolve));
            Assert.IsFalse(flow.TryToMissionJson(Resolve, out _, out _));

            flow = Basic();
            flow.GoalTolerance = 0.00004f;
            StringAssert.Contains("tolerance", flow.Validate(Resolve));
        }

        [Test]
        public void Validate_CoordinatesBeyondCoreLimit()
        {
            var flow = new MissionFlow();
            flow.SetStart(StartMap);
            flow.Append(FlowBrick.GoToMap("map:2000000.0,0.0,0"));
            StringAssert.Contains("beyond", flow.Validate(Resolve));
            flow.SetTarget(0, "map:0.0,-1000000.1,0");
            StringAssert.Contains("beyond", flow.Validate(Resolve));
            flow.SetTarget(0, "map:1000000.0,0.0,0");
            Assert.AreEqual(string.Empty, flow.Validate(Resolve));
        }

        [Test]
        public void Clone_IsDeepAndIndependent()
        {
            var flow = Basic();
            flow.Append(FlowBrick.Wait(3f));
            flow.Policy = FlowFailurePolicy.Retry;
            flow.Retries = 3;
            flow.GoalTolerance = 0.75f;
            MissionFlow copy = flow.Clone();
            Assert.AreEqual(flow.Signature, copy.Signature);
            Assert.AreEqual(FlowFailurePolicy.Retry, copy.Policy);
            Assert.AreEqual(3, copy.Retries);
            Assert.AreEqual(0.75f, copy.GoalTolerance);
            Assert.AreEqual(flow.LastTargetId, copy.LastTargetId);
            string before = copy.Signature;
            flow.SetStart("map:5.0,5.0,0");
            flow.Append(FlowBrick.ReturnToStart());
            flow.SetTarget(0, "map:30.0,0.0,0");
            Assert.AreEqual(before, copy.Signature);
            Assert.AreEqual(2, copy.Count);
        }
    }
}
