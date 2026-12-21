using NUnit.Framework;

namespace DeliveryBot.Mission.Tests
{
    public class MissionResultFormatterTests
    {
        static MissionResult Full()
        {
            return new MissionResult
            {
                Outcome = MissionOutcome.Reached,
                SpawnId = "A",
                GoalId = "B",
                SimDuration = 83,
                driven_m = 12.34f,
                path_efficiency = 0.87f,
                avg_speed_mps = 0.85f,
                max_speed_mps = 1.2f,
                collisions = 2,
                collision_events = 3,
                wall_duration_s = 10,
                has_clearance_data = true,
                dynamic_min_m = 0.853f,
                has_grid_data = true,
                steps = 24,
                replans = 3,
                yields = 1,
                has_localization_data = true,
                mean_position_error_m = 0.1f,
                max_position_error_m = 0.25f,
                mean_yaw_error_rad = 0.5f,
                max_yaw_error_rad = 1f,
                has_zone_data = true,
                zone_outside_m = 1.24f,
                zone_outside_s = 3.46f,
                zone_excursions = 2,
                zone_centre_outside_m = 0.5f,
                zone_centre_outside_s = 1.26f,
                zone_unknown_s = 0.76f,
            };
        }

        [Test]
        public void FullResult_CoreStrings()
        {
            var r = Full();
            Assert.AreEqual("Goal reached", MissionResultFormatter.OutcomeLabel(r));
            Assert.AreEqual("A -> B", MissionResultFormatter.Route(r));
            Assert.AreEqual("1:23", MissionResultFormatter.SimDuration(r));
            Assert.AreEqual("12.3 m", MissionResultFormatter.DrivenDistance(r));
            Assert.AreEqual("87 %", MissionResultFormatter.PathEfficiency(r));
            Assert.AreEqual("0.85 m/s", MissionResultFormatter.AverageSpeed(r));
            Assert.AreEqual("1.20 m/s", MissionResultFormatter.MaxSpeed(r));
            Assert.AreEqual("2", MissionResultFormatter.Collisions(r));
            Assert.IsFalse(MissionResultFormatter.HasNoStats(r));
            Assert.IsNull(MissionResultFormatter.NoStatsNote(r));
        }

        [Test]
        public void TramsLine_OffAndOn()
        {
            Assert.AreEqual("Trams: off", MissionResultFormatter.TramsLine(Full()));
            Assert.AreEqual("Trams: off", MissionResultFormatter.TramsLine(null));
            var r = Full();
            r.trams_enabled = true;
            r.tram_headway = 120;
            Assert.AreEqual("Trams: every 120 s", MissionResultFormatter.TramsLine(r));
        }

        [Test]
        public void HistoryRow_TramSuffixOnlyWhenOn()
        {
            var r = Full();
            string classic = MissionResultFormatter.HistoryRow(r);
            Assert.IsFalse(classic.Contains("tram"));
            r.trams_enabled = true;
            r.tram_headway = 60;
            Assert.AreEqual(classic + " | trams 60 s", MissionResultFormatter.HistoryRow(r));
            var bare = new MissionResult { Outcome = MissionOutcome.TimedOut, SimDuration = 125, trams_enabled = true, tram_headway = 300 };
            Assert.AreEqual("Timed out | 2:05 | trams 300 s", MissionResultFormatter.HistoryRow(bare));
        }

        [Test]
        public void FullResult_OptionalBlocks()
        {
            var r = Full();
            Assert.AreEqual("Min. clearance to dynamic obstacles: 0.85 m", MissionResultFormatter.ClearanceBlock(r));
            Assert.AreEqual("Steps: 24, replans: 3, yields: 1", MissionResultFormatter.GridBlock(r));
            Assert.AreEqual("Position error mean 0.10 m, max 0.25 m\nYaw error mean 28.6\u00b0, max 57.3\u00b0",
                MissionResultFormatter.LocalizationBlock(r));
            Assert.AreEqual("Zones: centre outside 0.5 m, 1.3 s; unknown 0.8 s", MissionResultFormatter.ZoneBlock(r));
        }

        [Test]
        public void OptionalBlocks_FlagFalse_ShowNotMeasured()
        {
            var r = Full();
            r.has_clearance_data = false;
            r.has_grid_data = false;
            r.has_localization_data = false;
            r.has_zone_data = false;
            Assert.AreEqual("Zones: not measured", MissionResultFormatter.ZoneBlock(r));
            Assert.AreEqual("Clearance: not measured", MissionResultFormatter.ClearanceBlock(r));
            Assert.AreEqual("Grid steps: not measured", MissionResultFormatter.GridBlock(r));
            Assert.AreEqual("Localization: not measured", MissionResultFormatter.LocalizationBlock(r));
        }

        [Test]
        public void EmptyStats_HasNoStatsAndNote()
        {
            var r = new MissionResult { Outcome = MissionOutcome.TimedOut, SpawnId = "A", GoalId = "B", SimDuration = 125 };
            Assert.IsTrue(MissionResultFormatter.HasNoStats(r));
            Assert.AreEqual(MissionResultFormatter.NoStatsText, MissionResultFormatter.NoStatsNote(r));
            Assert.AreEqual("-", MissionResultFormatter.PathEfficiency(r));
            Assert.AreEqual("0.0 m", MissionResultFormatter.DrivenDistance(r));
            Assert.AreEqual("Timed out | 2:05", MissionResultFormatter.HistoryRow(r));
        }

        [Test]
        public void HistoryRow_FullResult()
        {
            Assert.AreEqual("Reached | 1:23 | 12.3 m | 87 % | 2 coll. | off 1.2 m",
                MissionResultFormatter.HistoryRow(Full()));
        }

        [Test]
        public void HistoryRow_NoZoneData_HasNoZoneEntry()
        {
            var r = Full();
            r.has_zone_data = false;
            Assert.AreEqual("Reached | 1:23 | 12.3 m | 87 % | 2 coll.", MissionResultFormatter.HistoryRow(r));
        }

        [Test]
        public void ZoneLine_WithData()
        {
            Assert.AreEqual("Outside zones: 1.2 m, 3.5 s (2 x)", MissionResultFormatter.ZoneLine(Full()));
        }

        [Test]
        public void ZoneLine_WithoutData_ShowsNotMeasured()
        {
            var r = Full();
            r.has_zone_data = false;
            Assert.AreEqual("Outside zones: not measured", MissionResultFormatter.ZoneLine(r));
            Assert.AreEqual("Outside zones: not measured", MissionResultFormatter.ZoneLine(null));
            Assert.AreEqual("Zones: not measured", MissionResultFormatter.ZoneBlock(null));
        }

        [Test]
        public void ZoneLine_SmallAndLargeValues()
        {
            var r = new MissionResult
            {
                has_zone_data = true,
                zone_outside_m = 0.04f,
                zone_outside_s = 0.02f,
                zone_excursions = 1,
            };
            Assert.AreEqual("Outside zones: 0.0 m, 0.0 s (1 x)", MissionResultFormatter.ZoneLine(r));
            r.zone_outside_m = 1234.56f;
            r.zone_outside_s = 3600.04f;
            r.zone_excursions = 120;
            Assert.AreEqual("Outside zones: 1234.6 m, 3600.0 s (120 x)", MissionResultFormatter.ZoneLine(r));
            r.zone_outside_m = float.NaN;
            r.zone_outside_s = float.PositiveInfinity;
            Assert.AreEqual("Outside zones: 0.0 m, 0.0 s (120 x)", MissionResultFormatter.ZoneLine(r));
        }

        [Test]
        public void ZoneDataAlone_IsNotNoStats()
        {
            var r = new MissionResult { has_zone_data = true };
            Assert.IsFalse(MissionResultFormatter.HasNoStats(r));
            Assert.IsTrue(MissionResultFormatter.HasNoStats(new MissionResult()));
        }

        [Test]
        public void Duration_Formats()
        {
            Assert.AreEqual("0:00", MissionResultFormatter.Duration(0));
            Assert.AreEqual("2:05", MissionResultFormatter.Duration(125));
            Assert.AreEqual("1:00", MissionResultFormatter.Duration(59.5));
            Assert.AreEqual("1:02:05", MissionResultFormatter.Duration(3725));
        }

        [Test]
        public void Duration_InvalidValues_AreZero()
        {
            Assert.AreEqual("0:00", MissionResultFormatter.Duration(-5));
            Assert.AreEqual("0:00", MissionResultFormatter.Duration(double.NaN));
            Assert.AreEqual("0:00", MissionResultFormatter.Duration(double.PositiveInfinity));
        }

        [Test]
        public void NonFiniteValues_FormatAsZero()
        {
            var r = Full();
            r.driven_m = float.NaN;
            r.max_speed_mps = float.PositiveInfinity;
            Assert.AreEqual("0.0 m", MissionResultFormatter.DrivenDistance(r));
            Assert.AreEqual("0.00 m/s", MissionResultFormatter.MaxSpeed(r));
        }

        [Test]
        public void MissingIds_ShowQuestionMark()
        {
            Assert.AreEqual("? -> ?", MissionResultFormatter.Route(new MissionResult()));
        }

        [Test]
        public void OutcomeLabels()
        {
            Assert.AreEqual("Goal reached", MissionResultFormatter.OutcomeLabel(MissionOutcome.Reached));
            Assert.AreEqual("Timed out", MissionResultFormatter.OutcomeLabel(MissionOutcome.TimedOut));
            Assert.AreEqual("Aborted", MissionResultFormatter.OutcomeLabel(MissionOutcome.Aborted));
        }

        [Test]
        public void NullResult_NeverThrows()
        {
            MissionResult r = null;
            Assert.AreEqual(MissionResultFormatter.NoResultText, MissionResultFormatter.OutcomeLabel(r));
            Assert.AreEqual("?", MissionResultFormatter.Route(r));
            Assert.AreEqual("-", MissionResultFormatter.SimDuration(r));
            Assert.AreEqual("-", MissionResultFormatter.DrivenDistance(r));
            Assert.AreEqual("-", MissionResultFormatter.PathEfficiency(r));
            Assert.AreEqual("-", MissionResultFormatter.AverageSpeed(r));
            Assert.AreEqual("-", MissionResultFormatter.MaxSpeed(r));
            Assert.AreEqual("-", MissionResultFormatter.Collisions(r));
            Assert.IsTrue(MissionResultFormatter.HasNoStats(r));
            Assert.AreEqual(MissionResultFormatter.NoStatsText, MissionResultFormatter.NoStatsNote(r));
            Assert.AreEqual("Clearance: not measured", MissionResultFormatter.ClearanceBlock(r));
            Assert.AreEqual("Grid steps: not measured", MissionResultFormatter.GridBlock(r));
            Assert.AreEqual("Localization: not measured", MissionResultFormatter.LocalizationBlock(r));
            Assert.AreEqual(MissionResultFormatter.NoResultText, MissionResultFormatter.HistoryRow(r));
        }

        // ---- flows ----

        [Test]
        public void OutcomeLabels_AllFive()
        {
            Assert.AreEqual("Goal reached", MissionResultFormatter.OutcomeLabel(MissionOutcome.Reached));
            Assert.AreEqual("Timed out", MissionResultFormatter.OutcomeLabel(MissionOutcome.TimedOut));
            Assert.AreEqual("Aborted", MissionResultFormatter.OutcomeLabel(MissionOutcome.Aborted));
            Assert.AreEqual("Failed", MissionResultFormatter.OutcomeLabel(MissionOutcome.Failed));
            StringAssert.Contains("Partly", MissionResultFormatter.OutcomeLabel(MissionOutcome.Partial));
        }

        [Test]
        public void UnknownOutcome_DoesNotThrow()
        {
            var unknown = (MissionOutcome)99;
            Assert.AreEqual(MissionResultFormatter.UnknownOutcomeText, MissionResultFormatter.OutcomeLabel(unknown));
            var r = new MissionResult { Outcome = unknown };
            Assert.DoesNotThrow(() => MissionResultFormatter.HistoryRow(r));
            StringAssert.StartsWith("Unknown", MissionResultFormatter.HistoryRow(r));
        }

        [Test]
        public void HistoryRow_FlowOutcomesAndLegSuffix()
        {
            var r = new MissionResult { Outcome = MissionOutcome.Partial, SimDuration = 65 };
            r.legs.Add(new MissionLeg());
            r.legs.Add(new MissionLeg());
            Assert.AreEqual("Partial | 1:05 | 2 legs", MissionResultFormatter.HistoryRow(r));
            r.legs.RemoveAt(0);
            r.Outcome = MissionOutcome.Failed;
            Assert.AreEqual("Failed | 1:05 | 1 leg", MissionResultFormatter.HistoryRow(r));
            Assert.AreEqual(string.Empty, MissionResultFormatter.HistoryRowSuffix(null));
        }

        [Test]
        public void LegRow_GotoWaitAndReturn()
        {
            var go = new MissionLeg { index = 0, type = "goto", target_id = "Goal_B", status = "succeeded",
                sim_duration_s = 42f, driven_m = 18.44f };
            Assert.AreEqual("1. Go to Goal_B | succeeded | 0:42 | 18.4 m", MissionResultFormatter.LegRow(go));
            var wait = new MissionLeg { index = 1, type = "wait", status = "succeeded", sim_duration_s = 5f };
            Assert.AreEqual("2. Wait | succeeded | 0:05", MissionResultFormatter.LegRow(wait));
            var back = new MissionLeg { index = 2, type = "return_to_start", status = "failed", sim_duration_s = 3f };
            Assert.AreEqual("3. Return to start | failed | 0:03 | 0.0 m", MissionResultFormatter.LegRow(back));
            Assert.DoesNotThrow(() => MissionResultFormatter.LegRow(null));
            Assert.DoesNotThrow(() => MissionResultFormatter.LegRow(new MissionLeg()));
        }
    }
}
