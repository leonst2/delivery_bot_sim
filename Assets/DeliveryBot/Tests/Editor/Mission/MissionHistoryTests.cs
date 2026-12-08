using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MissionHistoryTests
    {
        static MissionResult Run(uint seed, string spawn = "A", string goal = "B",
            MissionOutcome outcome = MissionOutcome.Reached, double duration = 60, float driven = 10)
        {
            return new MissionResult
            {
                Outcome = outcome,
                SpawnId = spawn,
                GoalId = goal,
                Scenario = "s",
                Seed = seed,
                SimDuration = duration,
                driven_m = driven,
            };
        }

        static string Jsonl(string eol, params MissionResult[] results)
        {
            var lines = new List<string>();
            foreach (var r in results)
            {
                lines.Add(JsonUtility.ToJson(r));
            }
            return string.Join(eol, lines) + eol;
        }

        [Test]
        public void EmptyOrNullInput_GivesEmptyList()
        {
            Assert.IsEmpty(MissionHistory.Load(null, "A", "B"));
            Assert.IsEmpty(MissionHistory.Load("", "A", "B"));
            Assert.IsEmpty(MissionHistory.Load("\n\n  \n", "A", "B"));
        }

        [Test]
        public void CountZeroOrNegative_GivesEmptyList()
        {
            string text = Jsonl("\n", Run(1));
            Assert.IsEmpty(MissionHistory.Load(text, "A", "B", null, 0));
            Assert.IsEmpty(MissionHistory.Load(text, "A", "B", null, -3));
        }

        [Test]
        public void ValidLines_AreParsedInFileOrder()
        {
            var list = MissionHistory.Load(Jsonl("\n", Run(1), Run(2), Run(3)), "A", "B");
            Assert.AreEqual(3, list.Count);
            Assert.AreEqual(1u, list[0].Result.Seed);
            Assert.AreEqual(2u, list[1].Result.Seed);
            Assert.AreEqual(3u, list[2].Result.Seed);
        }

        [Test]
        public void BlankAndCorruptLines_AreSkipped()
        {
            string text = JsonUtility.ToJson(Run(1)) + "\n\n   \nthis is not json\n{\"Outcome\": \n"
                + JsonUtility.ToJson(Run(2)) + "\n";
            var list = MissionHistory.Load(text, "A", "B");
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(1u, list[0].Result.Seed);
            Assert.AreEqual(2u, list[1].Result.Seed);
        }

        [Test]
        public void CrlfLineEndings_AreHandled()
        {
            var list = MissionHistory.Load(Jsonl("\r\n", Run(1), Run(2)), "A", "B");
            Assert.AreEqual(2, list.Count);
        }

        [Test]
        public void FiltersBySpawnGoalPair()
        {
            string text = Jsonl("\n", Run(1), Run(2, "A", "C"), Run(3, "X", "B"), Run(4, "B", "A"), Run(5));
            var list = MissionHistory.Load(text, "A", "B");
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(1u, list[0].Result.Seed);
            Assert.AreEqual(5u, list[1].Result.Seed);
        }

        [Test]
        public void AbortedRuns_AreExcluded()
        {
            string text = Jsonl("\n", Run(1), Run(2, outcome: MissionOutcome.Aborted),
                Run(3, outcome: MissionOutcome.TimedOut));
            var list = MissionHistory.Load(text, "A", "B");
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(MissionOutcome.Reached, list[0].Result.Outcome);
            Assert.AreEqual(MissionOutcome.TimedOut, list[1].Result.Outcome);
        }

        [Test]
        public void KeepsNewestFive_InChronologicalOrder()
        {
            var runs = new List<MissionResult>();
            for (uint i = 1; i <= 8; i++)
            {
                runs.Add(Run(i));
            }
            var list = MissionHistory.Load(Jsonl("\n", runs.ToArray()), "A", "B");
            Assert.AreEqual(MissionHistory.DefaultCount, list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                Assert.AreEqual((uint)(4 + i), list[i].Result.Seed);
            }
        }

        [Test]
        public void CustomCount_IsRespected()
        {
            var list = MissionHistory.Load(Jsonl("\n", Run(1), Run(2), Run(3)), "A", "B", null, 2);
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(2u, list[0].Result.Seed);
            Assert.AreEqual(3u, list[1].Result.Seed);
        }

        [Test]
        public void CurrentRun_IsMarked()
        {
            var current = Run(2, duration: 61.5, driven: 11.25f);
            string text = Jsonl("\n", Run(1), current, Run(3));
            var list = MissionHistory.Load(text, "A", "B", current);
            Assert.AreEqual(3, list.Count);
            Assert.IsFalse(list[0].IsCurrent);
            Assert.IsTrue(list[1].IsCurrent);
            Assert.IsFalse(list[2].IsCurrent);
        }

        [Test]
        public void CurrentRun_NotInFile_NothingMarked()
        {
            var list = MissionHistory.Load(Jsonl("\n", Run(1), Run(2)), "A", "B", Run(99));
            Assert.AreEqual(2, list.Count);
            Assert.IsFalse(list[0].IsCurrent);
            Assert.IsFalse(list[1].IsCurrent);
        }

        [Test]
        public void NullCurrent_NothingMarked()
        {
            var list = MissionHistory.Load(Jsonl("\n", Run(1)), "A", "B", null);
            Assert.IsFalse(list[0].IsCurrent);
        }

        [Test]
        public void DuplicateCurrent_OnlyNewestIsMarked()
        {
            var current = Run(7);
            var list = MissionHistory.Load(Jsonl("\n", Run(7), Run(7)), "A", "B", current);
            Assert.IsFalse(list[0].IsCurrent);
            Assert.IsTrue(list[1].IsCurrent);
        }

        [Test]
        public void IsSameRun_ComparesSeedScenarioDurationDistance()
        {
            Assert.IsTrue(MissionHistory.IsSameRun(Run(1), Run(1)));
            Assert.IsFalse(MissionHistory.IsSameRun(Run(1), Run(2)));
            Assert.IsFalse(MissionHistory.IsSameRun(Run(1), Run(1, duration: 61)));
            Assert.IsFalse(MissionHistory.IsSameRun(Run(1), Run(1, driven: 11)));
            var other = Run(1);
            other.Scenario = "t";
            Assert.IsFalse(MissionHistory.IsSameRun(Run(1), other));
            Assert.IsFalse(MissionHistory.IsSameRun(null, Run(1)));
            Assert.IsFalse(MissionHistory.IsSameRun(Run(1), null));
        }
    }
}
