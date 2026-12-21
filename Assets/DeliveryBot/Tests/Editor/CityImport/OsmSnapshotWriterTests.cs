using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CityImport.Tests
{
    /// <summary>OsmSnapshotWriter reproduces scripts/fetch_osm.py's snapshot text.</summary>
    public class OsmSnapshotWriterTests
    {
        private static string SnapshotPath
        {
            get { return Path.Combine(Application.dataPath, "City", "Osm", "augsburg", "snapshot.osm.json"); }
        }

        private static string Wrap(params string[] elements)
        {
            return "{\"version\":0.6,\"generator\":\"test\",\"elements\":[" + string.Join(",", elements) + "]}";
        }

        private static string[] ElementLines(string text)
        {
            return text.Split('\n').Where(l => l.StartsWith("    {")).Select(l => l.Trim().TrimEnd(',')).ToArray();
        }

        [Test]
        public void CommittedSnapshot_RoundTripsByteEqual()
        {
            string original = File.ReadAllText(SnapshotPath);
            OsmSnapshotWriter.Result r = OsmSnapshotWriter.Build(original);
            Assert.AreEqual(original, r.Text);
            Assert.AreEqual("2026-12-15T16:06:22Z", r.OsmBase);
            Assert.Greater(r.ElementCount, 0);
        }

        [Test]
        public void ShuffledElements_GiveTheSameText()
        {
            string original = File.ReadAllText(SnapshotPath);
            string[] lines = original.Split('\n');
            int start = Array.FindIndex(lines, l => l.StartsWith("  \"elements\": ["));
            var elements = lines.Skip(start + 1).Where(l => l.StartsWith("    {")).Select(l => l.Trim().TrimEnd(',')).ToList();
            var rng = new System.Random(12345);
            var shuffled = elements.OrderBy(_ => rng.Next()).ToList();
            Assert.IsFalse(elements.SequenceEqual(shuffled), "shuffle must change the order");
            string head = string.Join("\n", lines.Take(start + 1));
            string json = head + "\n" + string.Join(",\n", shuffled) + "\n  ]\n}\n";
            Assert.AreEqual(original, OsmSnapshotWriter.Build(json).Text);
        }

        [Test]
        public void Elements_AreSortedByTypeThenId()
        {
            string json = Wrap(
                "{\"type\":\"relation\",\"id\":1}", "{\"type\":\"way\",\"id\":5}", "{\"type\":\"node\",\"id\":9}",
                "{\"type\":\"way\",\"id\":2}", "{\"type\":\"node\",\"id\":3}");
            string[] lines = ElementLines(OsmSnapshotWriter.Build(json).Text);
            CollectionAssert.AreEqual(new[]
            {
                "{\"type\":\"node\",\"id\":3}", "{\"type\":\"node\",\"id\":9}",
                "{\"type\":\"way\",\"id\":2}", "{\"type\":\"way\",\"id\":5}", "{\"type\":\"relation\",\"id\":1}",
            }, lines);
        }

        [Test]
        public void Duplicates_KeepTheRicherCopy_InAnyOrder()
        {
            string poor = "{\"type\":\"node\",\"id\":1,\"lat\":1.5,\"lon\":2.5}";
            string moreFields = "{\"type\":\"node\",\"id\":1,\"lat\":1.5,\"lon\":2.5,\"version\":3}";
            string moreTags = "{\"type\":\"node\",\"id\":2,\"lat\":1.5,\"lon\":2.5,\"tags\":{\"a\":\"1\",\"b\":\"2\"}}";
            string fewerTags = "{\"type\":\"node\",\"id\":2,\"lat\":1.5,\"lon\":2.5,\"tags\":{\"a\":\"1\"}}";
            string[] expected = { moreFields, moreTags };

            OsmSnapshotWriter.Result r1 = OsmSnapshotWriter.Build(Wrap(poor, moreFields, fewerTags, moreTags));
            OsmSnapshotWriter.Result r2 = OsmSnapshotWriter.Build(Wrap(moreTags, fewerTags, moreFields, poor));
            Assert.AreEqual(2, r1.ElementCount);
            CollectionAssert.AreEqual(expected, ElementLines(r1.Text));
            Assert.AreEqual(r1.Text, r2.Text);
        }

        [Test]
        public void EqualRichness_BreaksTheTieOnTheAsciiEscapedSortedDump()
        {
            // Python compares json.dumps(sort_keys=True) with ensure_ascii: "\u00e4" (backslash 0x5c) sorts before "z".
            // A raw non-ASCII comparison would pick the umlaut instead.
            string umlaut = "{\"type\":\"node\",\"id\":1,\"lat\":1.0,\"lon\":2.0,\"tags\":{\"name\":\"\u00e4\"}}";
            string zed = "{\"type\":\"node\",\"id\":1,\"lat\":1.0,\"lon\":2.0,\"tags\":{\"name\":\"z\"}}";
            string a = OsmSnapshotWriter.Build(Wrap(umlaut, zed)).Text;
            string b = OsmSnapshotWriter.Build(Wrap(zed, umlaut)).Text;
            Assert.AreEqual(a, b);
            CollectionAssert.AreEqual(new[] { zed }, ElementLines(a));
        }

        [Test]
        public void NonAsciiTags_AreWrittenRaw()
        {
            string text = OsmSnapshotWriter.Build(Wrap("{\"type\":\"node\",\"id\":1,\"tags\":{\"name\":\"K\u00f6ln \u2013 \u00e4\"}}")).Text;
            StringAssert.Contains("\"name\":\"K\u00f6ln \u2013 \u00e4\"", text);
        }

        [Test]
        public void Numbers_AreFormattedLikePython()
        {
            string json = Wrap(
                "{\"type\":\"node\",\"id\":1,\"lat\":48.3500000,\"lon\":10.0,\"tags\":{}}",
                "{\"type\":\"node\",\"id\":2,\"lat\":1e-05,\"lon\":100000.0}",
                "{\"type\":\"node\",\"id\":3,\"lat\":0.0001,\"lon\":1e16}",
                "{\"type\":\"node\",\"id\":4,\"lat\":-0.5,\"lon\":123456789.125}",
                "{\"type\":\"node\",\"id\":5,\"lat\":7,\"lon\":-12}",
                "{\"type\":\"node\",\"id\":6,\"lat\":1e15,\"lon\":0.1}");
            string[] lines = ElementLines(OsmSnapshotWriter.Build(json).Text);
            CollectionAssert.AreEqual(new[]
            {
                "{\"type\":\"node\",\"id\":1,\"lat\":48.35,\"lon\":10.0,\"tags\":{}}",
                "{\"type\":\"node\",\"id\":2,\"lat\":1e-05,\"lon\":100000.0}",
                "{\"type\":\"node\",\"id\":3,\"lat\":0.0001,\"lon\":1e+16}",
                "{\"type\":\"node\",\"id\":4,\"lat\":-0.5,\"lon\":123456789.125}",
                "{\"type\":\"node\",\"id\":5,\"lat\":7,\"lon\":-12}",
                "{\"type\":\"node\",\"id\":6,\"lat\":1000000000000000.0,\"lon\":0.1}",
            }, lines);
        }

        [Test]
        public void HeaderAndStamp_AreWrittenInFixedOrder()
        {
            string json = "{\"elements\":[],\"osm3s\":{\"timestamp_osm_base\":\"T\",\"copyright\":\"c\"},\"generator\":\"g\",\"version\":0.6}";
            OsmSnapshotWriter.Result r = OsmSnapshotWriter.Build(json);
            Assert.AreEqual("T", r.OsmBase);
            Assert.AreEqual(0, r.ElementCount);
            Assert.AreEqual(
                "{\n  \"version\": 0.6,\n  \"generator\": \"g\",\n  \"osm3s\": {\n    \"timestamp_osm_base\": \"T\",\n    \"copyright\": \"c\"\n  },\n  \"elements\": [\n\n  ]\n}\n",
                r.Text);
            Assert.AreEqual("unknown", OsmSnapshotWriter.Build("{\"elements\":[]}").OsmBase);
        }

        [Test]
        public void Remark_IsRejected()
        {
            var e = Assert.Throws<FormatException>(() => OsmSnapshotWriter.Build(
                "{\"remark\":\"runtime error: Query timed out\",\"elements\":[]}"));
            Assert.AreEqual("Overpass reported a problem: runtime error: Query timed out", e.Message);
        }

        [Test]
        public void EmptyRemark_IsIgnored()
        {
            Assert.DoesNotThrow(() => OsmSnapshotWriter.Build("{\"remark\":\"\",\"elements\":[]}"));
        }

        [Test]
        public void MissingElements_AreRejected()
        {
            var e = Assert.Throws<FormatException>(() => OsmSnapshotWriter.Build("{\"version\":0.6}"));
            Assert.AreEqual("Overpass response has no 'elements'", e.Message);
        }

        [Test]
        public void NotAnObject_AndInvalidJson_AreRejected()
        {
            var e1 = Assert.Throws<FormatException>(() => OsmSnapshotWriter.Build("[1,2]"));
            Assert.AreEqual("Overpass did not return a JSON object", e1.Message);
            var e2 = Assert.Throws<FormatException>(() => OsmSnapshotWriter.Build("<html>"));
            StringAssert.StartsWith("Overpass did not return valid JSON: ", e2.Message);
        }

        [Test]
        public void BadElements_AreRejected()
        {
            var noType = Assert.Throws<FormatException>(() => OsmSnapshotWriter.Build(Wrap("{\"id\":1}")));
            StringAssert.StartsWith("Overpass element has no valid 'type': ", noType.Message);
            var noId = Assert.Throws<FormatException>(() => OsmSnapshotWriter.Build(Wrap("{\"type\":\"node\",\"id\":\"1\"}")));
            StringAssert.StartsWith("Overpass element has no integer 'id': ", noId.Message);
            var notObject = Assert.Throws<FormatException>(() => OsmSnapshotWriter.Build(Wrap("5")));
            StringAssert.StartsWith("Overpass element is not an object: ", notObject.Message);
        }
    }
}
