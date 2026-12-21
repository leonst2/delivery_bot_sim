using System.Collections.Generic;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class BridgeOverridesTests
    {
        private static BridgeOverrides Parse(string section, List<string> problems)
        {
            return BridgeOverrides.Parse("{ \"bridges\": " + section + " }", problems);
        }

        [Test]
        public void AbsentSection_IsEmpty()
        {
            var problems = new List<string>();
            Assert.AreEqual(0, BridgeOverrides.Parse(@"{ ""_comment"": ""x"", ""trams"": {} }", problems).Count);
            Assert.AreEqual(0, BridgeOverrides.Parse("", problems).Count);
            Assert.AreEqual(0, BridgeOverrides.Parse(null, problems).Count);
            Assert.AreEqual(0, problems.Count);
        }

        [Test]
        public void KeyForms_AndComments()
        {
            var problems = new List<string>();
            BridgeOverrides o = Parse(@"{ ""way/123"": ""flat"", ""456"": ""Cutting"", ""_comment"": ""note"", ""_x"": 5, ""way/7"": ""RAISED"" }", problems);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(3, o.Count);
            Assert.IsTrue(o.TryGet(123, out BridgeOverride v));
            Assert.AreEqual(BridgeMode.Flat, v.Mode);
            Assert.IsNull(v.Height);
            Assert.IsTrue(o.TryGet(456, out v));
            Assert.AreEqual(BridgeMode.Cutting, v.Mode);
            Assert.IsTrue(o.TryGet(7, out v));
            Assert.AreEqual(BridgeMode.Raised, v.Mode);
            CollectionAssert.AreEqual(new long[] { 7, 123, 456 }, new List<long>(o.WayIds));
        }

        [Test]
        public void BadKeys_AreReported()
        {
            var problems = new List<string>();
            BridgeOverrides o = Parse(@"{ ""node/1"": ""flat"", ""way/x"": ""flat"", ""way/-3"": ""flat"", """": ""flat"", ""way/4"": ""flat"" }", problems);
            Assert.AreEqual(4, problems.Count);
            Assert.AreEqual(1, o.Count);
            Assert.IsTrue(o.TryGet(4, out _));
        }

        [Test]
        public void ObjectForm_WithHeightOrDepth()
        {
            var problems = new List<string>();
            BridgeOverrides o = Parse(@"{ ""way/1"": { ""mode"": ""raised"", ""height"": 6.5 },
                ""way/2"": { ""mode"": ""cutting"", ""depth"": 5 },
                ""way/3"": { ""mode"": ""cutting"", ""_note"": ""x"" } }", problems);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(3, o.Count);
            Assert.IsTrue(o.TryGet(1, out BridgeOverride v));
            Assert.AreEqual(BridgeMode.Raised, v.Mode);
            Assert.AreEqual(6.5, v.Height.Value, 1e-9);
            Assert.IsTrue(o.TryGet(2, out v));
            Assert.AreEqual(BridgeMode.Cutting, v.Mode);
            Assert.AreEqual(5.0, v.Height.Value, 1e-9);
            Assert.IsTrue(o.TryGet(3, out v));
            Assert.IsNull(v.Height);
        }

        [Test]
        public void HeightAndDepthTogether_AreReported()
        {
            var problems = new List<string>();
            BridgeOverrides o = Parse(@"{ ""way/1"": { ""mode"": ""cutting"", ""height"": 4, ""depth"": 5 } }", problems);
            Assert.AreEqual(0, o.Count);
            Assert.AreEqual(1, problems.Count);
        }

        [Test]
        public void OutOfRangeAndNonNumericHeights_AreReported()
        {
            var problems = new List<string>();
            BridgeOverrides o = Parse(@"{
                ""way/1"": { ""mode"": ""raised"", ""height"": 31 },
                ""way/2"": { ""mode"": ""raised"", ""height"": 0 },
                ""way/3"": { ""mode"": ""raised"", ""height"": -2 },
                ""way/4"": { ""mode"": ""raised"", ""height"": ""6"" },
                ""way/5"": { ""mode"": ""raised"", ""height"": null },
                ""way/6"": { ""mode"": ""raised"", ""height"": 30 } }", problems);
            Assert.AreEqual(5, problems.Count);
            Assert.AreEqual(1, o.Count);
            Assert.IsTrue(o.TryGet(6, out BridgeOverride v));
            Assert.AreEqual(30.0, v.Height.Value, 1e-9);
        }

        [Test]
        public void HugeIntegerValue_IsReportedNotThrown()
        {
            var problems = new List<string>();
            BridgeOverrides o = null;
            Assert.DoesNotThrow(() => o = Parse(
                @"{ ""way/1"": { ""mode"": ""raised"", ""height"": 123456789012345678901234567890 },
                    ""way/3"": ""flat"" }", problems));
            Assert.IsFalse(o.TryGet(1, out _));
            Assert.IsTrue(o.TryGet(3, out _));
            Assert.GreaterOrEqual(problems.Count, 1);
            StringAssert.Contains("way/1", problems[0]);
        }

        [Test]
        public void MalformedEntries_AreReportedNotFatal()
        {
            var problems = new List<string>();
            BridgeOverrides o = Parse(@"{
                ""way/1"": ""sideways"",
                ""way/2"": 5,
                ""way/3"": [ ""flat"" ],
                ""way/4"": { ""height"": 3 },
                ""way/5"": { ""mode"": 3 },
                ""way/6"": { ""mode"": ""flat"", ""colour"": ""red"" },
                ""way/7"": ""flat"" }", problems);
            Assert.AreEqual(6, problems.Count);
            Assert.AreEqual(1, o.Count);
            Assert.IsTrue(o.TryGet(7, out _));
        }

        [Test]
        public void NonObjectSection_IsReported()
        {
            var problems = new List<string>();
            Assert.AreEqual(0, Parse(@"""flat""", problems).Count);
            Assert.AreEqual(1, problems.Count);
        }

        [Test]
        public void MalformedJson_Throws()
        {
            Assert.Catch(() => BridgeOverrides.Parse("{ \"bridges\": ", new List<string>()));
        }

        [Test]
        public void Set_AddsAndReplaces()
        {
            var o = new BridgeOverrides();
            o.Set(5, new BridgeOverride(BridgeMode.Flat, null));
            o.Set(5, new BridgeOverride(BridgeMode.Raised, 4.0));
            Assert.AreEqual(1, o.Count);
            Assert.IsTrue(o.TryGet(5, out BridgeOverride v));
            Assert.AreEqual(BridgeMode.Raised, v.Mode);
            Assert.IsFalse(o.TryGet(6, out _));
        }
    }
}
