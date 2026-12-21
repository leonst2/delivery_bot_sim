using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Mission.Tests
{
    public class MissionSetupModelTests
    {
        MissionSetupModel m_Model;

        static SetupLocation Loc(string id, float x, float y) => new SetupLocation(id, "Name " + id, new Vector2(x, y));

        static List<SetupLocation> Locs(params SetupLocation[] locs) => new List<SetupLocation>(locs);

        [SetUp]
        public void SetUp()
        {
            m_Model = new MissionSetupModel { GoalTolerance = 2f };
        }

        void Fill()
        {
            m_Model.SetSpawns(Locs(Loc("s1", 0, 0), Loc("s2", 10, 0)));
            m_Model.SetGoals(Locs(Loc("g1", 20, 0), Loc("g2", 30, 0)));
            m_Model.SetScenarios(new List<string> { "a", "none", "b" });
        }

        // ---- trams ----

        [Test]
        public void Trams_DefaultOffWithTwoMinuteInterval()
        {
            Assert.IsFalse(m_Model.TramsEnabled);
            Assert.AreEqual(1, m_Model.TramIntervalIndex);
            CollectionAssert.AreEqual(new[] { 60, 120, 300 }, m_Model.TramIntervals);
            Assert.AreEqual(TramSettings.Off, m_Model.Trams);
        }

        [Test]
        public void Trams_ToggleAndSelectEachInterval()
        {
            m_Model.TramsEnabled = true;
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(m_Model.SelectTramInterval(i));
                Assert.AreEqual(i, m_Model.TramIntervalIndex);
                Assert.IsTrue(m_Model.Trams.Enabled);
                Assert.AreEqual(m_Model.TramIntervals[i], m_Model.Trams.HeadwaySeconds);
            }
            m_Model.TramsEnabled = false;
            Assert.IsFalse(m_Model.Trams.Enabled);
            Assert.AreEqual(300, m_Model.Trams.HeadwaySeconds);
        }

        [Test]
        public void Trams_OutOfRangeIntervalIsIgnored()
        {
            m_Model.SelectTramInterval(2);
            Assert.IsFalse(m_Model.SelectTramInterval(-1));
            Assert.IsFalse(m_Model.SelectTramInterval(3));
            Assert.AreEqual(2, m_Model.TramIntervalIndex);
        }

        [Test]
        public void Trams_ChoiceSurvivesRefillingTheLists()
        {
            m_Model.TramsEnabled = true;
            m_Model.SelectTramInterval(0);
            Fill();
            Fill();
            m_Model.SetSpawns(Locs(Loc("s2", 10, 0)));
            m_Model.SetGoals(Locs(Loc("g2", 30, 0)));
            m_Model.SetScenarios(new List<string> { "none" });
            Assert.AreEqual(new TramSettings(true, 60), m_Model.Trams);
        }

        [Test]
        public void Trams_NeverBlockStart()
        {
            Fill();
            m_Model.TramsEnabled = true;
            Assert.IsTrue(m_Model.CanStart);
            m_Model.TramsEnabled = false;
            Assert.IsTrue(m_Model.CanStart);
            m_Model.SeedText = "x";
            m_Model.TramsEnabled = true;
            Assert.IsFalse(m_Model.CanStart, "only the seed blocks");
        }

        // ---- defaults ----

        [Test]
        public void Defaults_PickFirstSpawnFirstGoalNoneAndSeed42()
        {
            Fill();
            Assert.AreEqual(0, m_Model.SpawnIndex);
            Assert.AreEqual("s1", m_Model.Spawn.Id);
            Assert.AreEqual(0, m_Model.GoalIndex);
            Assert.AreEqual("g1", m_Model.Goal.Id);
            Assert.AreEqual("none", m_Model.Scenario);
            Assert.AreEqual(1, m_Model.ScenarioIndex);
            Assert.AreEqual("42", m_Model.SeedText);
            Assert.AreEqual(42u, m_Model.Seed);
            Assert.IsTrue(m_Model.SeedValid);
            Assert.IsTrue(m_Model.CanStart);
            Assert.AreEqual(string.Empty, m_Model.Hint);
        }

        [Test]
        public void Empty_HasNoChoice()
        {
            Assert.AreEqual(-1, m_Model.SpawnIndex);
            Assert.AreEqual(-1, m_Model.GoalIndex);
            Assert.AreEqual(-1, m_Model.ScenarioIndex);
            Assert.IsFalse(m_Model.HasSpawn);
            Assert.IsFalse(m_Model.HasGoal);
            Assert.AreEqual("none", m_Model.Scenario);
            Assert.IsTrue(float.IsPositiveInfinity(m_Model.SpawnGoalDistance));
        }

        [Test]
        public void EmptySpawns_DisableStartWithHint()
        {
            m_Model.SetGoals(Locs(Loc("g1", 20, 0)));
            Assert.IsFalse(m_Model.CanStart);
            Assert.AreEqual("No spawn available.", m_Model.Hint);
        }

        [Test]
        public void EmptyGoals_DisableStartWithHint()
        {
            m_Model.SetSpawns(Locs(Loc("s1", 0, 0)));
            Assert.IsFalse(m_Model.CanStart);
            Assert.AreEqual("No goal available.", m_Model.Hint);
        }

        [Test]
        public void NullLists_AreTreatedAsEmpty()
        {
            Fill();
            m_Model.SetSpawns(null);
            m_Model.SetGoals(null);
            m_Model.SetScenarios(null);
            Assert.AreEqual(-1, m_Model.SpawnIndex);
            Assert.AreEqual(-1, m_Model.GoalIndex);
            Assert.AreEqual(-1, m_Model.ScenarioIndex);
        }

        // ---- refill ----

        [Test]
        public void RefillSpawns_KeepsChoiceById()
        {
            Fill();
            Assert.IsTrue(m_Model.SelectSpawn(1));
            m_Model.SetSpawns(Locs(Loc("x", 5, 5), Loc("s3", 1, 1), Loc("s2", 10, 0)));
            Assert.AreEqual(2, m_Model.SpawnIndex);
            Assert.AreEqual("s2", m_Model.Spawn.Id);
        }

        [Test]
        public void RefillSpawns_FallsBackToFirstWhenIdGone()
        {
            Fill();
            m_Model.SelectSpawn(1);
            m_Model.SetSpawns(Locs(Loc("x", 5, 5), Loc("y", 1, 1)));
            Assert.AreEqual(0, m_Model.SpawnIndex);
            Assert.AreEqual("x", m_Model.Spawn.Id);
        }

        [Test]
        public void RefillGoals_KeepsChoiceById()
        {
            Fill();
            m_Model.SelectGoal(1);
            m_Model.SetGoals(Locs(Loc("g2", 30, 0), Loc("g1", 20, 0)));
            Assert.AreEqual(0, m_Model.GoalIndex);
            Assert.AreEqual("g2", m_Model.Goal.Id);
        }

        [Test]
        public void RefillGoals_FallsBackToFirstWhenIdGone()
        {
            Fill();
            m_Model.SelectGoal(1);
            m_Model.SetGoals(Locs(Loc("z", 40, 0), Loc("w", 50, 0)));
            Assert.AreEqual(0, m_Model.GoalIndex);
            Assert.AreEqual("z", m_Model.Goal.Id);
        }

        [Test]
        public void RefillWithEmpty_ClearsChoice()
        {
            Fill();
            m_Model.SetSpawns(new List<SetupLocation>());
            Assert.AreEqual(-1, m_Model.SpawnIndex);
            Assert.IsFalse(m_Model.HasSpawn);
        }

        [Test]
        public void RefillScenarios_KeepsChoiceByName()
        {
            Fill();
            m_Model.SelectScenario(2);
            m_Model.SetScenarios(new List<string> { "x", "b", "none" });
            Assert.AreEqual("b", m_Model.Scenario);
            Assert.AreEqual(1, m_Model.ScenarioIndex);
        }

        [Test]
        public void RefillScenarios_FallsBackToNoneWhenNameGone()
        {
            Fill();
            m_Model.SelectScenario(2);
            m_Model.SetScenarios(new List<string> { "x", "none", "y" });
            Assert.AreEqual("none", m_Model.Scenario);
            Assert.AreEqual(1, m_Model.ScenarioIndex);
        }

        [Test]
        public void RefillScenarios_FallsBackToFirstWhenNoneAbsent()
        {
            Fill();
            m_Model.SelectScenario(2);
            m_Model.SetScenarios(new List<string> { "x", "y" });
            Assert.AreEqual(0, m_Model.ScenarioIndex);
            Assert.AreEqual("x", m_Model.Scenario);
        }

        [Test]
        public void RefillScenarios_EmptyListGivesNoneName()
        {
            Fill();
            m_Model.SetScenarios(new List<string>());
            Assert.AreEqual(-1, m_Model.ScenarioIndex);
            Assert.AreEqual("none", m_Model.Scenario);
        }

        [Test]
        public void InitialScenarios_WithoutNone_PickFirst()
        {
            m_Model.SetScenarios(new List<string> { "p", "q" });
            Assert.AreEqual(0, m_Model.ScenarioIndex);
            Assert.AreEqual("p", m_Model.Scenario);
        }

        // ---- Select* ----

        [Test]
        public void SelectSpawn_RangeChecked()
        {
            Fill();
            Assert.IsFalse(m_Model.SelectSpawn(-1));
            Assert.IsFalse(m_Model.SelectSpawn(2));
            Assert.AreEqual(0, m_Model.SpawnIndex);
            Assert.IsTrue(m_Model.SelectSpawn(1));
            Assert.AreEqual(1, m_Model.SpawnIndex);
            Assert.IsFalse(m_Model.SelectSpawn(99));
            Assert.AreEqual(1, m_Model.SpawnIndex);
        }

        [Test]
        public void SelectGoal_RangeChecked()
        {
            Fill();
            Assert.IsFalse(m_Model.SelectGoal(-1));
            Assert.IsFalse(m_Model.SelectGoal(2));
            Assert.IsTrue(m_Model.SelectGoal(1));
            Assert.AreEqual(1, m_Model.GoalIndex);
            Assert.IsFalse(m_Model.SelectGoal(2));
            Assert.AreEqual(1, m_Model.GoalIndex);
        }

        [Test]
        public void SelectScenario_RangeChecked()
        {
            Fill();
            Assert.IsFalse(m_Model.SelectScenario(-1));
            Assert.IsFalse(m_Model.SelectScenario(3));
            Assert.AreEqual(1, m_Model.ScenarioIndex);
            Assert.IsTrue(m_Model.SelectScenario(2));
            Assert.AreEqual("b", m_Model.Scenario);
        }

        [Test]
        public void Select_OnEmptyLists_ReturnsFalse()
        {
            Assert.IsFalse(m_Model.SelectSpawn(0));
            Assert.IsFalse(m_Model.SelectGoal(0));
            Assert.IsFalse(m_Model.SelectScenario(0));
        }

        // ---- seed parsing ----

        [TestCase("0", 0u)]
        [TestCase("42", 42u)]
        [TestCase("123456", 123456u)]
        [TestCase("4294967295", uint.MaxValue)]
        [TestCase("0042", 42u)]
        [TestCase("0000000042", 42u)]
        public void TryParseSeed_Valid(string text, uint expected)
        {
            Assert.IsTrue(MissionSetupModel.TryParseSeed(text, out uint seed));
            Assert.AreEqual(expected, seed);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        [TestCase(" 42")]
        [TestCase("42 ")]
        [TestCase("4 2")]
        [TestCase("abc")]
        [TestCase("12a")]
        [TestCase("-1")]
        [TestCase("+5")]
        [TestCase("1.5")]
        [TestCase("1,5")]
        [TestCase("4294967296")]
        [TestCase("9999999999")]
        [TestCase("99999999999")]
        public void TryParseSeed_Invalid(string text)
        {
            Assert.IsFalse(MissionSetupModel.TryParseSeed(text, out _));
        }

        [Test]
        public void SeedText_NullBecomesEmptyAndInvalid()
        {
            m_Model.SeedText = null;
            Assert.AreEqual(string.Empty, m_Model.SeedText);
            Assert.IsFalse(m_Model.SeedValid);
        }

        [Test]
        public void Seed_FollowsText()
        {
            m_Model.SeedText = "4294967295";
            Assert.IsTrue(m_Model.SeedValid);
            Assert.AreEqual(uint.MaxValue, m_Model.Seed);
        }

        [Test]
        public void Seed_FallsBackToDefaultWhileInvalid()
        {
            m_Model.SeedText = "x";
            Assert.IsFalse(m_Model.SeedValid);
            Assert.AreEqual(MissionSetupModel.DefaultSeed, m_Model.Seed);
        }

        // ---- seed errors ----

        [Test]
        public void SeedError_Texts()
        {
            Assert.AreEqual("Seed is empty.", MissionSetupModel.SeedErrorFor(""));
            Assert.AreEqual("Seed is empty.", MissionSetupModel.SeedErrorFor(null));
            Assert.AreEqual("Seed must be a whole number (digits only).", MissionSetupModel.SeedErrorFor("abc"));
            Assert.AreEqual("Seed must be a whole number (digits only).", MissionSetupModel.SeedErrorFor("-1"));
            Assert.AreEqual("Seed must be a whole number (digits only).", MissionSetupModel.SeedErrorFor(" 42"));
            Assert.AreEqual("Seed is too large (max 4294967295).", MissionSetupModel.SeedErrorFor("4294967296"));
            Assert.AreEqual(string.Empty, MissionSetupModel.SeedErrorFor("4294967295"));
            Assert.AreEqual(string.Empty, MissionSetupModel.SeedErrorFor("42"));
        }

        [Test]
        public void SeedError_DisablesStartWithItsOwnHint()
        {
            Fill();
            m_Model.SeedText = "4294967296";
            Assert.IsFalse(m_Model.CanStart);
            Assert.AreEqual("Seed is too large (max 4294967295).", m_Model.SeedError);
            Assert.AreEqual(m_Model.SeedError, m_Model.Hint);
        }

        // ---- distance rule ----

        [Test]
        public void Distance_ExactlyAtTolerance_DisablesStart()
        {
            m_Model.SetSpawns(Locs(Loc("s", 0, 0)));
            m_Model.SetGoals(Locs(Loc("g", 2f, 0)));
            Assert.AreEqual(2f, m_Model.SpawnGoalDistance);
            Assert.IsFalse(m_Model.CanStart);
            StringAssert.Contains("too close", m_Model.Hint);
        }

        [Test]
        public void Distance_JustAboveTolerance_EnablesStart()
        {
            m_Model.SetSpawns(Locs(Loc("s", 0, 0)));
            m_Model.SetGoals(Locs(Loc("g", 2.01f, 0)));
            Assert.IsTrue(m_Model.CanStart);
            Assert.AreEqual(string.Empty, m_Model.Hint);
        }

        [Test]
        public void Distance_UsesPlanarDistance()
        {
            m_Model.SetSpawns(Locs(Loc("s", 1, 1)));
            m_Model.SetGoals(Locs(Loc("g", 4, 5)));
            Assert.AreEqual(5f, m_Model.SpawnGoalDistance, 1e-5f);
        }

        [Test]
        public void Distance_GoalToleranceIsConfigurable()
        {
            m_Model.SetSpawns(Locs(Loc("s", 0, 0)));
            m_Model.SetGoals(Locs(Loc("g", 5, 0)));
            Assert.IsTrue(m_Model.CanStart);
            m_Model.GoalTolerance = 5f;
            Assert.IsFalse(m_Model.CanStart);
            m_Model.GoalTolerance = 4.9f;
            Assert.IsTrue(m_Model.CanStart);
        }

        [Test]
        public void Distance_SameSpawnAndGoalPosition_DisablesStart()
        {
            m_Model.SetSpawns(Locs(Loc("s", 3, 3)));
            m_Model.SetGoals(Locs(Loc("g", 3, 3)));
            Assert.IsFalse(m_Model.CanStart);
        }

        // ---- hint priority ----

        [Test]
        public void Hint_SeedErrorBeatsMissingSpawnAndGoal()
        {
            m_Model.SeedText = "";
            Assert.AreEqual("Seed is empty.", m_Model.Hint);
        }

        [Test]
        public void Hint_MissingSpawnBeatsMissingGoal()
        {
            Assert.AreEqual("No spawn available.", m_Model.Hint);
        }

        [Test]
        public void Hint_MissingGoalBeatsDistance()
        {
            m_Model.SetSpawns(Locs(Loc("s", 0, 0)));
            Assert.AreEqual("No goal available.", m_Model.Hint);
        }

        [Test]
        public void Hint_SeedErrorBeatsDistance()
        {
            m_Model.SetSpawns(Locs(Loc("s", 0, 0)));
            m_Model.SetGoals(Locs(Loc("g", 0.5f, 0)));
            m_Model.SeedText = "abc";
            Assert.AreEqual(m_Model.SeedError, m_Model.Hint);
        }

        [Test]
        public void Hint_NamesToleranceInTooCloseText()
        {
            m_Model.SetSpawns(Locs(Loc("s", 0, 0)));
            m_Model.SetGoals(Locs(Loc("g", 1, 0)));
            Assert.AreEqual("Goal is too close to the spawn (needs more than 2 m).", m_Model.Hint);
        }

        [Test]
        public void CanStart_EqualsEmptyHint()
        {
            Assert.AreEqual(m_Model.Hint.Length == 0, m_Model.CanStart);
            Fill();
            Assert.AreEqual(m_Model.Hint.Length == 0, m_Model.CanStart);
            m_Model.SeedText = "-";
            Assert.AreEqual(m_Model.Hint.Length == 0, m_Model.CanStart);
        }

        // ---- copies ----

        [Test]
        public void Lists_AreCopies()
        {
            var spawns = Locs(Loc("s1", 0, 0), Loc("s2", 10, 0));
            var goals = Locs(Loc("g1", 20, 0));
            var scenarios = new List<string> { "none", "a" };
            m_Model.SetSpawns(spawns);
            m_Model.SetGoals(goals);
            m_Model.SetScenarios(scenarios);

            spawns.Clear();
            goals.Add(Loc("g2", 30, 0));
            scenarios[0] = "changed";

            Assert.AreEqual(2, m_Model.Spawns.Count);
            Assert.AreEqual(1, m_Model.Goals.Count);
            Assert.AreEqual("none", m_Model.Scenarios[0]);
            Assert.AreEqual("none", m_Model.Scenario);
        }

        // ---- scenario filter per city ----

        static readonly string[] k_Names = { "a", "none", "b", "c", "d" };
        static readonly string[] k_Cities = { "hand", null, "", "maps", "hand" };

        [Test]
        public void FilterScenarios_KeepsNoneAndScenariosWithoutCity()
        {
            var result = MissionSetupModel.FilterScenarios(k_Names, k_Cities, "maps");
            CollectionAssert.Contains(result, "none");
            CollectionAssert.Contains(result, "b");
        }

        [Test]
        public void FilterScenarios_RemovesOtherCities()
        {
            var result = MissionSetupModel.FilterScenarios(k_Names, k_Cities, "maps");
            CollectionAssert.DoesNotContain(result, "a");
            CollectionAssert.DoesNotContain(result, "d");
            CollectionAssert.Contains(result, "c");
        }

        [Test]
        public void FilterScenarios_KeepsOrder()
        {
            CollectionAssert.AreEqual(new[] { "a", "none", "b", "d" },
                MissionSetupModel.FilterScenarios(k_Names, k_Cities, "hand"));
        }

        [Test]
        public void FilterScenarios_NoneStaysEvenWithCity()
        {
            var result = MissionSetupModel.FilterScenarios(new[] { "none" }, new[] { "hand" }, "maps");
            CollectionAssert.AreEqual(new[] { "none" }, result);
        }

        [Test]
        public void FilterScenarios_NullInputsGiveEmptyOrKeepAll()
        {
            Assert.AreEqual(0, MissionSetupModel.FilterScenarios(null, null, "maps").Count);
            CollectionAssert.AreEqual(k_Names, MissionSetupModel.FilterScenarios(k_Names, null, "maps"));
        }

        [Test]
        public void FilterScenarios_RefillKeepsChoiceOrFallsBackToNone()
        {
            m_Model.SetScenarios(MissionSetupModel.FilterScenarios(k_Names, k_Cities, "hand"));
            m_Model.SelectScenario(m_Model.Scenarios.Count - 1);
            Assert.AreEqual("d", m_Model.Scenario);

            m_Model.SetScenarios(MissionSetupModel.FilterScenarios(k_Names, k_Cities, "hand"));
            Assert.AreEqual("d", m_Model.Scenario);

            m_Model.SetScenarios(MissionSetupModel.FilterScenarios(k_Names, k_Cities, "maps"));
            Assert.AreEqual("none", m_Model.Scenario);
        }

        // ---- map picks ----

        [Test]
        public void MapSpawn_ReplacesDropdownChoice()
        {
            Fill();
            Assert.IsTrue(m_Model.SetMapSpawn(new Vector2(5.04f, -2f), 90f));
            Assert.IsTrue(m_Model.HasSpawn);
            Assert.IsTrue(m_Model.IsMapSpawn);
            Assert.AreEqual(-1, m_Model.SpawnIndex);
            Assert.AreEqual(MapLocationId.Format(new Vector2(5.04f, -2f), 90f), m_Model.Spawn.Id);
            Assert.AreEqual("map (5.0, -2.0)", m_Model.Spawn.Name);
            Assert.AreEqual(new Vector2(5f, -2f), m_Model.Spawn.Position);
            Assert.IsTrue(m_Model.CanStart);
        }

        [Test]
        public void MapGoal_ReplacesDropdownChoice()
        {
            Fill();
            Assert.IsTrue(m_Model.SetMapGoal(new Vector2(40f, 3f), 0f));
            Assert.IsTrue(m_Model.IsMapGoal);
            Assert.AreEqual(-1, m_Model.GoalIndex);
            Assert.IsTrue(MapLocationId.IsMapId(m_Model.Goal.Id));
            Assert.AreEqual(new Vector2(40f, 3f), m_Model.Goal.Position);
            Assert.IsFalse(m_Model.IsMapSpawn);
        }

        [Test]
        public void SelectingNamedLocation_ClearsMapPick()
        {
            Fill();
            m_Model.SetMapSpawn(new Vector2(5f, 5f), 0f);
            m_Model.SetMapGoal(new Vector2(40f, 3f), 0f);
            Assert.IsFalse(m_Model.SelectSpawn(9), "out of range keeps the pick");
            Assert.IsTrue(m_Model.IsMapSpawn);
            Assert.IsTrue(m_Model.SelectSpawn(1));
            Assert.IsTrue(m_Model.SelectGoal(0));
            Assert.IsFalse(m_Model.IsMapSpawn);
            Assert.IsFalse(m_Model.IsMapGoal);
            Assert.AreEqual("s2", m_Model.Spawn.Id);
            Assert.AreEqual("g1", m_Model.Goal.Id);
        }

        [Test]
        public void MapPick_SurvivesRefill()
        {
            Fill();
            m_Model.SetMapSpawn(new Vector2(5f, 5f), 0f);
            string id = m_Model.Spawn.Id;
            m_Model.SetSpawns(Locs(Loc("s1", 0, 0)));
            Assert.IsTrue(m_Model.IsMapSpawn);
            Assert.AreEqual(id, m_Model.Spawn.Id);
            Assert.AreEqual(-1, m_Model.SpawnIndex);
        }

        [Test]
        public void MapPick_RefusesNonFinite()
        {
            Fill();
            Assert.IsFalse(m_Model.SetMapSpawn(new Vector2(float.NaN, 0f), 0f));
            Assert.IsFalse(m_Model.SetMapGoal(new Vector2(0f, 0f), float.PositiveInfinity));
            Assert.IsFalse(m_Model.IsMapSpawn);
            Assert.IsFalse(m_Model.IsMapGoal);
        }

        [Test]
        public void SpawnAndGoalCloserThanOneMetre_AreRefusedWithMessage()
        {
            m_Model.GoalTolerance = 0.2f;
            Fill();
            m_Model.SetMapSpawn(new Vector2(10f, 10f), 0f);
            m_Model.SetMapGoal(new Vector2(10.5f, 10f), 0f);
            Assert.IsFalse(m_Model.CanStart);
            Assert.AreEqual("Spawn and goal must be at least 1 m apart.", m_Model.Hint);
            m_Model.SetMapGoal(new Vector2(11.5f, 10f), 0f);
            Assert.IsTrue(m_Model.CanStart);
        }
    }
}
