using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// Turns an Overpass response into the snapshot text exactly as scripts/fetch_osm.py writes it (merged duplicates, sorted
    /// elements, one compact element per line, Python number formatting), so either tool can refresh a snapshot without a
    /// spurious diff.
    /// </summary>
    public static class OsmSnapshotWriter
    {
        public readonly struct Result
        {
            public readonly string Text;
            public readonly int ElementCount;
            /// <summary>osm3s.timestamp_osm_base, or "unknown".</summary>
            public readonly string OsmBase;

            public Result(string text, int elementCount, string osmBase)
            {
                Text = text;
                ElementCount = elementCount;
                OsmBase = osmBase;
            }
        }

        /// <summary>Throws <see cref="FormatException"/> with the script's messages when the response is unusable.</summary>
        public static Result Build(string overpassJson)
        {
            JObject data;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(overpassJson)) { DateParseHandling = DateParseHandling.None })
                {
                    data = JToken.Load(reader) as JObject;
                }
            }
            catch (JsonException e)
            {
                throw new FormatException("Overpass did not return valid JSON: " + e.Message);
            }
            if (data == null)
                throw new FormatException("Overpass did not return a JSON object");
            if (!(data["elements"] is JArray elements))
                throw new FormatException("Overpass response has no 'elements'");
            if (data["remark"] is JToken remark && IsTruthy(remark))
                throw new FormatException("Overpass reported a problem: " + (remark.Type == JTokenType.String ? (string)remark : remark.ToString(Formatting.None)));

            List<JObject> merged = Dedupe(elements);

            var sb = new StringBuilder();
            bool anyHead = false;
            sb.Append("{\n");
            foreach (string key in new[] { "version", "generator", "osm3s" })
            {
                if (!data.TryGetValue(key, out JToken value))
                    continue;
                if (anyHead)
                    sb.Append(",\n");
                anyHead = true;
                sb.Append("  ");
                WriteString(sb, key, false);
                sb.Append(": ");
                WriteIndented(sb, value, 1);
            }
            if (anyHead)
                sb.Append(",\n");
            sb.Append("  \"elements\": [\n");
            for (int i = 0; i < merged.Count; i++)
            {
                if (i > 0)
                    sb.Append(",\n");
                sb.Append("    ");
                WriteCompact(sb, merged[i]);
            }
            sb.Append("\n  ]\n}\n");

            string stamp = "unknown";
            if (data["osm3s"] is JObject osm && osm["timestamp_osm_base"] is JToken ts)
                stamp = ts.Type == JTokenType.String ? (string)ts : ts.ToString(Formatting.None);
            return new Result(sb.ToString(), merged.Count, stamp);
        }

        static bool IsTruthy(JToken t)
        {
            switch (t.Type)
            {
                case JTokenType.Null: return false;
                case JTokenType.String: return ((string)t).Length > 0;
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer: return t.ToString(Formatting.None) != "0";
                case JTokenType.Float: return (double)t != 0.0;
                case JTokenType.Array: return ((JArray)t).Count > 0;
                case JTokenType.Object: return ((JObject)t).Count > 0;
                default: return true;
            }
        }

        // Port of dedupe(): sort by (type, id), keep the copy with the most fields, then tags, then the larger sorted-keys string.
        static List<JObject> Dedupe(JArray elements)
        {
            var best = new Dictionary<(int, long), JObject>();
            var bestDump = new Dictionary<(int, long), string>();
            foreach (JToken token in elements)
            {
                if (!(token is JObject e))
                    throw new FormatException("Overpass element is not an object: " + token.ToString(Formatting.None));
                int typeOrder;
                switch (e["type"]?.Type == JTokenType.String ? (string)e["type"] : null)
                {
                    case "node": typeOrder = 0; break;
                    case "way": typeOrder = 1; break;
                    case "relation": typeOrder = 2; break;
                    default: throw new FormatException("Overpass element has no valid 'type': " + e.ToString(Formatting.None));
                }
                if (e["id"] == null || e["id"].Type != JTokenType.Integer)
                    throw new FormatException("Overpass element has no integer 'id': " + e.ToString(Formatting.None));
                var key = (typeOrder, (long)e["id"]);
                string dump = PythonSortedDump(e);
                if (!best.TryGetValue(key, out JObject current) || CompareRichness(e, dump, current, bestDump[key]) > 0)
                {
                    best[key] = e;
                    bestDump[key] = dump;
                }
            }
            var keys = new List<(int, long)>(best.Keys);
            keys.Sort((a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : a.Item2.CompareTo(b.Item2));
            var result = new List<JObject>(keys.Count);
            foreach (var k in keys)
                result.Add(best[k]);
            return result;
        }

        static int CompareRichness(JObject a, string dumpA, JObject b, string dumpB)
        {
            int c = a.Count.CompareTo(b.Count);
            if (c != 0)
                return c;
            c = TagCount(a).CompareTo(TagCount(b));
            if (c != 0)
                return c;
            return string.CompareOrdinal(dumpA, dumpB);
        }

        static int TagCount(JObject e)
        {
            return e["tags"] is JObject tags ? tags.Count : 0;
        }

        // json.dumps(e, sort_keys=True): separators ", " and ": ", ensure_ascii=True.
        static string PythonSortedDump(JToken token)
        {
            var sb = new StringBuilder();
            WriteSortedAscii(sb, token);
            return sb.ToString();
        }

        static void WriteSortedAscii(StringBuilder sb, JToken token)
        {
            switch (token.Type)
            {
                case JTokenType.Object:
                    var props = new List<JProperty>(((JObject)token).Properties());
                    props.Sort((x, y) => string.CompareOrdinal(x.Name, y.Name));
                    sb.Append('{');
                    for (int i = 0; i < props.Count; i++)
                    {
                        if (i > 0)
                            sb.Append(", ");
                        WriteString(sb, props[i].Name, true);
                        sb.Append(": ");
                        WriteSortedAscii(sb, props[i].Value);
                    }
                    sb.Append('}');
                    break;
                case JTokenType.Array:
                    sb.Append('[');
                    bool first = true;
                    foreach (JToken child in (JArray)token)
                    {
                        if (!first)
                            sb.Append(", ");
                        first = false;
                        WriteSortedAscii(sb, child);
                    }
                    sb.Append(']');
                    break;
                default:
                    WriteScalar(sb, token, true);
                    break;
            }
        }

        // separators "," and ":", ensure_ascii=False, key order preserved.
        static void WriteCompact(StringBuilder sb, JToken token)
        {
            switch (token.Type)
            {
                case JTokenType.Object:
                    sb.Append('{');
                    bool firstProp = true;
                    foreach (JProperty p in ((JObject)token).Properties())
                    {
                        if (!firstProp)
                            sb.Append(',');
                        firstProp = false;
                        WriteString(sb, p.Name, false);
                        sb.Append(':');
                        WriteCompact(sb, p.Value);
                    }
                    sb.Append('}');
                    break;
                case JTokenType.Array:
                    sb.Append('[');
                    bool first = true;
                    foreach (JToken child in (JArray)token)
                    {
                        if (!first)
                            sb.Append(',');
                        first = false;
                        WriteCompact(sb, child);
                    }
                    sb.Append(']');
                    break;
                default:
                    WriteScalar(sb, token, false);
                    break;
            }
        }

        // json.dumps(indent=2) of a nested value, whose opening line sits at the given level.
        static void WriteIndented(StringBuilder sb, JToken token, int level)
        {
            switch (token.Type)
            {
                case JTokenType.Object:
                    var obj = (JObject)token;
                    if (obj.Count == 0)
                    {
                        sb.Append("{}");
                        break;
                    }
                    sb.Append("{\n");
                    bool firstProp = true;
                    foreach (JProperty p in obj.Properties())
                    {
                        if (!firstProp)
                            sb.Append(",\n");
                        firstProp = false;
                        sb.Append(' ', (level + 1) * 2);
                        WriteString(sb, p.Name, false);
                        sb.Append(": ");
                        WriteIndented(sb, p.Value, level + 1);
                    }
                    sb.Append('\n').Append(' ', level * 2).Append('}');
                    break;
                case JTokenType.Array:
                    var arr = (JArray)token;
                    if (arr.Count == 0)
                    {
                        sb.Append("[]");
                        break;
                    }
                    sb.Append("[\n");
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (i > 0)
                            sb.Append(",\n");
                        sb.Append(' ', (level + 1) * 2);
                        WriteIndented(sb, arr[i], level + 1);
                    }
                    sb.Append('\n').Append(' ', level * 2).Append(']');
                    break;
                default:
                    WriteScalar(sb, token, false);
                    break;
            }
        }

        static void WriteScalar(StringBuilder sb, JToken token, bool ensureAscii)
        {
            switch (token.Type)
            {
                case JTokenType.String:
                    WriteString(sb, (string)token, ensureAscii);
                    break;
                case JTokenType.Integer:
                    sb.Append(token.ToString(Formatting.None));
                    break;
                case JTokenType.Float:
                    sb.Append(PythonRepr((double)token));
                    break;
                case JTokenType.Boolean:
                    sb.Append((bool)token ? "true" : "false");
                    break;
                case JTokenType.Null:
                    sb.Append("null");
                    break;
                default:
                    throw new FormatException("Unsupported JSON token " + token.Type);
            }
        }

        static void WriteString(StringBuilder sb, string s, bool ensureAscii)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20 || (ensureAscii && c > 0x7e))
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        /// <summary>Python's repr(float): shortest round-trip digits, fixed notation for exponents -4..15, else d.ddde+XX.</summary>
        internal static string PythonRepr(double d)
        {
            if (double.IsNaN(d))
                return "NaN";
            if (double.IsInfinity(d))
                return d > 0 ? "Infinity" : "-Infinity";
            if (d == 0.0)
                return (1.0 / d < 0) ? "-0.0" : "0.0";

            string e = null;
            for (int precision = 0; precision <= 16; precision++)
            {
                e = d.ToString("E" + precision, CultureInfo.InvariantCulture);
                if (double.Parse(e, CultureInfo.InvariantCulture) == d)
                    break;
            }
            bool negative = e[0] == '-';
            if (negative)
                e = e.Substring(1);
            int ePos = e.IndexOf('E');
            int exp = int.Parse(e.Substring(ePos + 1), CultureInfo.InvariantCulture);
            string digits = e.Substring(0, ePos).Replace(".", "").TrimEnd('0');
            if (digits.Length == 0)
                digits = "0";

            var sb = new StringBuilder();
            if (negative)
                sb.Append('-');
            if (exp >= -4 && exp < 16)
            {
                if (exp >= 0)
                {
                    if (digits.Length <= exp + 1)
                        sb.Append(digits).Append('0', exp + 1 - digits.Length).Append(".0");
                    else
                        sb.Append(digits, 0, exp + 1).Append('.').Append(digits, exp + 1, digits.Length - exp - 1);
                }
                else
                {
                    sb.Append("0.").Append('0', -exp - 1).Append(digits);
                }
            }
            else
            {
                sb.Append(digits[0]);
                if (digits.Length > 1)
                    sb.Append('.').Append(digits, 1, digits.Length - 1);
                sb.Append('e').Append(exp < 0 ? '-' : '+').Append(Math.Abs(exp).ToString("00", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }
}
