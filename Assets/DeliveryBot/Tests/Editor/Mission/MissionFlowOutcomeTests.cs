using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class MissionFlowOutcomeTests
    {
        [TestCase(FlowRunState.Succeeded, MissionOutcome.Reached)]
        [TestCase(FlowRunState.Partial, MissionOutcome.Partial)]
        [TestCase(FlowRunState.Failed, MissionOutcome.Failed)]
        [TestCase(FlowRunState.Cancelled, MissionOutcome.Aborted)]
        public void TerminalStatesMapToOutcomes(FlowRunState state, MissionOutcome expected)
        {
            Assert.IsTrue(MissionFlowOutcome.TryFromRunState(state, out MissionOutcome outcome));
            Assert.AreEqual(expected, outcome);
        }

        [TestCase(FlowRunState.Unknown)]
        [TestCase(FlowRunState.Idle)]
        [TestCase(FlowRunState.Running)]
        public void NonTerminalStatesAreRefused(FlowRunState state)
        {
            Assert.IsFalse(MissionFlowOutcome.TryFromRunState(state, out _));
        }

        [Test]
        public void EveryTerminalDocumentStateMaps()
        {
            foreach (string name in new[] { "succeeded", "partial", "failed", "cancelled" })
            {
                var doc = new MissionStateDoc { state = name };
                Assert.IsTrue(doc.IsTerminal, name);
                Assert.IsTrue(MissionFlowOutcome.TryFromRunState(doc.RunState, out _), name);
            }
        }
    }
}
