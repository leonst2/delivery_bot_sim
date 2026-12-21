using System.Collections.Generic;
using NUnit.Framework;

namespace DeliveryBot.CityImport.Tests
{
    public class TramOverridesTests
    {
        [Test]
        public void AbsentSection_IsEmpty()
        {
            var problems = new List<string>();
            Assert.AreEqual(0, TramOverrides.Parse(@"{ ""_comment"": ""x"" }", problems).Count);
            Assert.AreEqual(0, TramOverrides.Parse("", problems).Count);
            Assert.AreEqual(0, TramOverrides.Parse(null, problems).Count);
            Assert.AreEqual(0, problems.Count);
        }

        [Test]
        public void EachValue_IsParsed()
        {
            var problems = new List<string>();
            TramOverrides o = TramOverrides.Parse(@"{ ""trams"": {
                ""way/1"": ""exclude"", ""2"": ""include"", ""way/3"": ""forward"",
                ""way/4"": ""Backward"", ""way/5"": ""both"", ""_c"": ""note"" } }", problems);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(5, o.Count);
            Assert.IsTrue(o.TryGet(1, out TramWayOverride v));
            Assert.AreEqual(TramWayOverride.Exclude, v);
            Assert.IsTrue(o.TryGet(2, out v));
            Assert.AreEqual(TramWayOverride.Include, v);
            Assert.IsTrue(o.TryGet(3, out v));
            Assert.AreEqual(TramWayOverride.Forward, v);
            Assert.IsTrue(o.TryGet(4, out v));
            Assert.AreEqual(TramWayOverride.Backward, v);
            Assert.IsTrue(o.TryGet(5, out v));
            Assert.AreEqual(TramWayOverride.Both, v);
            Assert.IsFalse(o.TryGet(6, out v));
        }

        [Test]
        public void BadKeysAndValues_AreReported()
        {
            var problems = new List<string>();
            TramOverrides o = TramOverrides.Parse(@"{ ""trams"": {
                ""node/1"": ""exclude"", ""way/x"": ""exclude"", ""way/2"": ""sideways"", ""way/-3"": ""both"", ""way/4"": ""both"" } }", problems);
            Assert.AreEqual(4, problems.Count);
            Assert.AreEqual(1, o.Count);
            Assert.IsTrue(o.TryGet(4, out _));
        }

        [Test]
        public void NonObjectSection_IsReported()
        {
            var problems = new List<string>();
            Assert.AreEqual(0, TramOverrides.Parse(@"{ ""trams"": ""exclude"" }", problems).Count);
            Assert.AreEqual(1, problems.Count);
        }

        [Test]
        public void ParseOverrides_SkipsTheTramsKey()
        {
            var problems = new List<string>();
            Dictionary<string, Classification> o = CityClassifier.ParseOverrides(
                @"{ ""way/1"": ""Sidewalk"", ""trams"": { ""way/2"": ""exclude"" } }", problems);
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(1, o.Count);
        }
    }
}
