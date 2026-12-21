using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class MissionStateDocTests
    {
        // The example of the core README ("State"), a running mission with an active goto.
        const string CoreExample =
            "{\"mission_id\": \"augsburg_centre-1\", \"name\": \"augsburg_centre\", \"state\": \"running\", \"current\": 0, "
            + "\"message\": \"started\", \"steps\": [{\"type\": \"goto\", \"label\": \"Goal_Centre\", \"status\": \"active\", "
            + "\"attempts\": 1, \"message\": \"\", \"steps\": 0, \"replans\": 0, \"yields\": 0, \"start_time\": 12.5, "
            + "\"end_time\": null, \"goal\": {\"x\": 39.5, \"y\": -124.5, \"yaw\": -1.7261}}]}";

        static MissionStateDoc Parse(string json)
        {
            Assert.IsTrue(MissionStateDoc.TryParse(json, out MissionStateDoc doc), json);
            return doc;
        }

        static string Doc(string state, int current, string steps) =>
            "{\"mission_id\":\"m-1\",\"name\":\"flow\",\"state\":\"" + state + "\",\"current\":" + current
            + ",\"message\":\"msg\",\"steps\":[" + steps + "]}";

        static string Step(string type, string status, string extra = "", string goal = "null", string message = "") =>
            "{\"type\":\"" + type + "\",\"label\":\"L\",\"status\":\"" + status + "\",\"attempts\":1,\"message\":\""
            + message + "\",\"steps\":3,\"replans\":2,\"yields\":1,\"start_time\":1.5,\"end_time\":null,\"goal\":"
            + goal + extra + "}";

        [Test]
        public void CoreExample_Running()
        {
            MissionStateDoc doc = Parse(CoreExample);
            Assert.AreEqual("augsburg_centre-1", doc.mission_id);
            Assert.AreEqual("augsburg_centre", doc.name);
            Assert.AreEqual(FlowRunState.Running, doc.RunState);
            Assert.IsTrue(doc.IsRunning);
            Assert.IsFalse(doc.IsTerminal);
            Assert.AreEqual(0, doc.current);
            Assert.AreEqual(1, doc.steps.Length);
            MissionStateStep step = doc.CurrentStep;
            Assert.AreEqual("goto", step.type);
            Assert.AreEqual("Goal_Centre", step.label);
            Assert.AreEqual(FlowStepStatus.Active, step.Status);
            Assert.IsTrue(step.Started);
            Assert.IsFalse(step.Ended);
            Assert.IsTrue(step.HasGoal);
            Assert.AreEqual(39.5f, step.goal.x, 1e-4f);
            Assert.AreEqual(-124.5f, step.goal.y, 1e-4f);
            Assert.AreEqual(-1.7261f, step.goal.yaw, 1e-4f);
            Assert.AreEqual(12.5, step.start_time, 1e-9);
        }

        [TestCase("succeeded", FlowRunState.Succeeded)]
        [TestCase("partial", FlowRunState.Partial)]
        [TestCase("failed", FlowRunState.Failed)]
        [TestCase("cancelled", FlowRunState.Cancelled)]
        public void TerminalStates(string state, FlowRunState expected)
        {
            MissionStateDoc doc = Parse(Doc(state, -1, Step("goto", "succeeded", "", "{\"x\":1,\"y\":2,\"yaw\":0}")));
            Assert.AreEqual(expected, doc.RunState);
            Assert.IsTrue(doc.IsTerminal);
            Assert.IsFalse(doc.IsRunning);
            Assert.IsNull(doc.CurrentStep);
        }

        [Test]
        public void IdleDocument_CurrentMinusOne()
        {
            MissionStateDoc doc = Parse(
                "{\"mission_id\":\"\",\"name\":\"\",\"state\":\"idle\",\"current\":-1,\"message\":\"waiting for a mission\",\"steps\":[]}");
            Assert.AreEqual(FlowRunState.Idle, doc.RunState);
            Assert.IsFalse(doc.IsTerminal);
            Assert.AreEqual(-1, doc.current);
            Assert.AreEqual(0, doc.steps.Length);
            Assert.IsNull(doc.CurrentStep);
        }

        [Test]
        public void WaitStep_NullGoalAndTimes()
        {
            MissionStateDoc doc = Parse(Doc("running", 0, Step("wait", "active")));
            MissionStateStep step = doc.CurrentStep;
            Assert.IsFalse(step.HasGoal);
            Assert.IsTrue(step.Started);
            Assert.IsFalse(step.Ended);
            Assert.AreEqual(0.0, step.end_time, "null end_time reads as 0, status decides");
        }

        [Test]
        public void StatusesDeriveStartedAndEnded()
        {
            string steps = string.Join(",",
                Step("goto", "succeeded", "", "{\"x\":1,\"y\":1,\"yaw\":0}"),
                Step("goto", "failed", "", "{\"x\":1,\"y\":1,\"yaw\":0}", "ERROR_NO_PATH: x"),
                Step("goto", "skipped", "", "{\"x\":1,\"y\":1,\"yaw\":0}"),
                Step("goto", "cancelled", "", "{\"x\":1,\"y\":1,\"yaw\":0}", "cancelled"),
                Step("goto", "cancelled", "", "{\"x\":1,\"y\":1,\"yaw\":0}", "not run"),
                Step("goto", "pending", "", "{\"x\":1,\"y\":1,\"yaw\":0}"));
            MissionStateDoc doc = Parse(Doc("failed", -1, steps));
            bool[] started = { true, true, true, true, false, false };
            bool[] ended = { true, true, true, true, true, false };
            for (int i = 0; i < started.Length; i++)
            {
                Assert.AreEqual(started[i], doc.steps[i].Started, "started " + i);
                Assert.AreEqual(ended[i], doc.steps[i].Ended, "ended " + i);
            }
            Assert.AreEqual("ERROR_NO_PATH: x", doc.steps[1].message);
        }

        [Test]
        public void RetryMessageAndCounters()
        {
            MissionStateDoc doc = Parse(Doc("running", 0,
                Step("goto", "active", "", "{\"x\":1,\"y\":1,\"yaw\":0}", "retry 1 of 2: ERROR_BLOCKED: stuck")));
            Assert.AreEqual("retry 1 of 2: ERROR_BLOCKED: stuck", doc.CurrentStep.message);
            Assert.AreEqual(1, doc.CurrentStep.attempts);
            Assert.AreEqual(3, doc.CurrentStep.steps);
            Assert.AreEqual(2, doc.CurrentStep.replans);
            Assert.AreEqual(1, doc.CurrentStep.yields);
        }

        [Test]
        public void UnknownFieldsAndValuesAreIgnored()
        {
            MissionStateDoc doc = Parse(
                "{\"future\":{\"a\":1},\"mission_id\":\"m\",\"name\":\"n\",\"state\":\"paused\",\"current\":2,\"message\":\"\","
                + "\"steps\":[{\"type\":\"dance\",\"status\":\"weird\",\"extra\":5}]}");
            Assert.AreEqual(FlowRunState.Unknown, doc.RunState);
            Assert.IsFalse(doc.IsTerminal);
            Assert.AreEqual(FlowStepStatus.Unknown, doc.steps[0].Status);
            Assert.IsFalse(doc.steps[0].Started);
            Assert.IsNull(doc.CurrentStep, "current is out of range");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not json")]
        [TestCase("{")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("{\"state\":\"running\",\"steps\":[{\"type\":\"goto\"")]
        [TestCase("{\"mission_id\":\"m\",\"state\":\"run")]
        [TestCase("{\"state\":}")]
        public void MalformedInput_ReturnsFalseWithoutThrowing(string json)
        {
            Assert.IsFalse(MissionStateDoc.TryParse(json, out MissionStateDoc doc));
            Assert.IsNull(doc);
        }

        [Test]
        public void SurroundingWhitespaceIsFine()
        {
            Assert.IsTrue(MissionStateDoc.TryParse("\n  " + CoreExample + "  \n", out _));
        }
    }
}
