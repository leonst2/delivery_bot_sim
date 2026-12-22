using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeliveryBot.CityImport
{
    /// <summary>What an override says about one bridge: the mode, and optionally a height in metres.</summary>
    public readonly struct BridgeOverride
    {
        /// <summary>The mode to use instead of the rule-table default.</summary>
        public BridgeMode Mode { get; }

        /// <summary>
        /// Deck height above ground (<see cref="BridgeMode.Raised"/>) or cutting depth below the deck
        /// (<see cref="BridgeMode.Cutting"/>), metres. Null keeps the estimated clearance.
        /// </summary>
        public double? Height { get; }

        public BridgeOverride(BridgeMode mode, double? height)
        {
            Mode = mode;
            Height = height;
        }
    }

    /// <summary>
    /// The "bridges" section of overrides.json: an object from a way id ("way/123" or "123") of any deck way of the
    /// bridge to either a mode string ("flat", "cutting", "raised") or an object
    /// <c>{"mode": "raised", "height": 6.0}</c> (<c>"depth"</c> is accepted as a synonym of <c>"height"</c>). Problems
    /// are added to the list per entry; malformed JSON still throws. Pure, no Unity objects.
    /// </summary>
    public sealed class BridgeOverrides
    {
        /// <summary>Top-level key in overrides.json.</summary>
        public const string SectionKey = "bridges";

        /// <summary>Largest height or depth an override may give, metres.</summary>
        public const double MaxHeight = 30.0;

        private readonly SortedDictionary<long, BridgeOverride> m_ByWay = new SortedDictionary<long, BridgeOverride>();

        /// <summary>Number of parsed entries.</summary>
        public int Count => m_ByWay.Count;

        /// <summary>The way ids that have an override, ascending.</summary>
        public IEnumerable<long> WayIds => m_ByWay.Keys;

        /// <summary>The override for a deck way, if there is one.</summary>
        public bool TryGet(long wayId, out BridgeOverride value)
        {
            return m_ByWay.TryGetValue(wayId, out value);
        }

        /// <summary>Adds or replaces an entry (for code and tests that don't go through JSON).</summary>
        public void Set(long wayId, BridgeOverride value)
        {
            m_ByWay[wayId] = value;
        }

        /// <summary>Parses the whole overrides.json text. An absent section gives an empty result.</summary>
        public static BridgeOverrides Parse(string json, List<string> problems)
        {
            var result = new BridgeOverrides();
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
                problems?.Add("bridge overrides: \"" + SectionKey + "\" must be an object");
                return result;
            }
            foreach (KeyValuePair<string, JToken> entry in entries)
            {
                if (entry.Key.StartsWith("_", StringComparison.Ordinal))
                {
                    continue;
                }
                if (!TryParseKey(entry.Key, out long id))
                {
                    problems?.Add("bridge override \"" + entry.Key + "\": not a way id");
                    continue;
                }
                if (!TryParseEntry(entry.Value, out BridgeOverride parsed, out string error))
                {
                    problems?.Add("bridge override \"" + entry.Key + "\": " + error);
                    continue;
                }
                result.m_ByWay[id] = parsed;
            }
            return result;
        }

        private static bool TryParseEntry(JToken token, out BridgeOverride parsed, out string error)
        {
            parsed = default;
            error = null;
            if (token.Type == JTokenType.String)
            {
                if (!TryParseMode(token.Value<string>(), out BridgeMode mode))
                {
                    error = "\"" + token.Value<string>() + "\" is not flat, cutting or raised";
                    return false;
                }
                parsed = new BridgeOverride(mode, null);
                return true;
            }
            if (!(token is JObject obj))
            {
                error = "must be a mode string or an object";
                return false;
            }
            foreach (KeyValuePair<string, JToken> property in obj)
            {
                if (property.Key != "mode" && property.Key != "height" && property.Key != "depth"
                    && !property.Key.StartsWith("_", StringComparison.Ordinal))
                {
                    error = "unknown field \"" + property.Key + "\"";
                    return false;
                }
            }
            if (!obj.TryGetValue("mode", StringComparison.Ordinal, out JToken modeToken)
                || modeToken.Type != JTokenType.String
                || !TryParseMode(modeToken.Value<string>(), out BridgeMode objMode))
            {
                error = "\"mode\" must be flat, cutting or raised";
                return false;
            }
            bool hasHeight = obj.TryGetValue("height", StringComparison.Ordinal, out JToken heightToken);
            bool hasDepth = obj.TryGetValue("depth", StringComparison.Ordinal, out JToken depthToken);
            if (hasHeight && hasDepth)
            {
                error = "give either \"height\" or \"depth\", not both";
                return false;
            }
            double? height = null;
            if (hasHeight || hasDepth)
            {
                JToken valueToken = hasHeight ? heightToken : depthToken;
                if ((valueToken.Type != JTokenType.Float && valueToken.Type != JTokenType.Integer)
                    || !TryReadNumber(valueToken, out double value)
                    || value <= 0.0 || value > MaxHeight)
                {
                    error = "height must be a number above 0 and at most " + MaxHeight.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
                height = value;
            }
            parsed = new BridgeOverride(objMode, height);
            return true;
        }

        private static bool TryReadNumber(JToken token, out double value)
        {
            try
            {
                value = token.Value<double>();
            }
            catch (Exception)
            {
                value = 0.0;
                return false;
            }
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool TryParseKey(string key, out long id)
        {
            string number = key.StartsWith("way/", StringComparison.Ordinal) ? key.Substring(4) : key;
            return long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out id);
        }

        private static bool TryParseMode(string value, out BridgeMode mode)
        {
            switch ((value ?? "").ToLowerInvariant())
            {
                case "flat": mode = BridgeMode.Flat; return true;
                case "cutting": mode = BridgeMode.Cutting; return true;
                case "raised": mode = BridgeMode.Raised; return true;
                default: mode = BridgeMode.Flat; return false;
            }
        }
    }
}
