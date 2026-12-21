using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeliveryBot.CityImport
{
    /// <summary>What an override does to one tram way.</summary>
    public enum TramWayOverride
    {
        /// <summary>The way is not part of any route.</summary>
        Exclude,
        /// <summary>A yard or siding way is forced into the routes.</summary>
        Include,
        /// <summary>Trams run along the node order only.</summary>
        Forward,
        /// <summary>Trams run against the node order only.</summary>
        Backward,
        /// <summary>Trams run both ways.</summary>
        Both
    }

    /// <summary>
    /// The "trams" section of overrides.json: an object from way id ("way/123" or "123") to
    /// exclude, include, forward, backward or both. Pure, no Unity objects.
    /// </summary>
    public sealed class TramOverrides
    {
        /// <summary>Top-level key in overrides.json.</summary>
        public const string SectionKey = "trams";

        private readonly Dictionary<long, TramWayOverride> m_ByWay = new Dictionary<long, TramWayOverride>();

        /// <summary>Number of parsed entries.</summary>
        public int Count => m_ByWay.Count;

        /// <summary>The override for a way, if there is one.</summary>
        public bool TryGet(long wayId, out TramWayOverride value)
        {
            return m_ByWay.TryGetValue(wayId, out value);
        }

        /// <summary>Parses the whole overrides.json text. An absent section gives an empty result.</summary>
        public static TramOverrides Parse(string json, List<string> problems)
        {
            var result = new TramOverrides();
            if (string.IsNullOrWhiteSpace(json))
            {
                return result;
            }
            JObject root;
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                root = JObject.Load(reader);
            }
            if (!root.TryGetValue(SectionKey, StringComparison.Ordinal, out JToken section))
            {
                return result;
            }
            if (!(section is JObject entries))
            {
                problems?.Add("tram overrides: \"" + SectionKey + "\" must be an object");
                return result;
            }
            foreach (KeyValuePair<string, JToken> entry in entries)
            {
                if (entry.Key.StartsWith("_", StringComparison.Ordinal))
                {
                    continue;
                }
                string value = Convert.ToString(entry.Value, CultureInfo.InvariantCulture) ?? "";
                if (!TryParseKey(entry.Key, out long id) || !TryParseValue(value, out TramWayOverride parsed))
                {
                    problems?.Add("tram override \"" + entry.Key + "\": \"" + value + "\" is not a valid way id or value");
                    continue;
                }
                result.m_ByWay[id] = parsed;
            }
            return result;
        }

        private static bool TryParseKey(string key, out long id)
        {
            string number = key.StartsWith("way/", StringComparison.Ordinal) ? key.Substring(4) : key;
            return long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out id);
        }

        private static bool TryParseValue(string value, out TramWayOverride parsed)
        {
            switch (value.ToLowerInvariant())
            {
                case "exclude": parsed = TramWayOverride.Exclude; return true;
                case "include": parsed = TramWayOverride.Include; return true;
                case "forward": parsed = TramWayOverride.Forward; return true;
                case "backward": parsed = TramWayOverride.Backward; return true;
                case "both": parsed = TramWayOverride.Both; return true;
                default: parsed = TramWayOverride.Both; return false;
            }
        }
    }
}
