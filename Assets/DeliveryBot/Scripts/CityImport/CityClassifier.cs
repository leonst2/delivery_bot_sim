using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeliveryBot.CityImport
{
    /// <summary>One classified element in the import result.</summary>
    public sealed class ClassifiedElement
    {
        public OsmElement Element { get; }
        public Classification Result { get; }

        public ClassifiedElement(OsmElement element, Classification result)
        {
            Element = element;
            Result = result;
        }
    }

    /// <summary>Result of classifying a whole snapshot: elements in (nodes, ways, relations) x id order.</summary>
    public sealed class CityClassification
    {
        public List<ClassifiedElement> Elements { get; } = new List<ClassifiedElement>();

        /// <summary>Count per class; marked and unmarked crosswalks are also counted separately below.</summary>
        public Dictionary<CityClass, int> Counts { get; } = new Dictionary<CityClass, int>();
        public int MarkedCrosswalks { get; set; }
        public int UnmarkedCrosswalks { get; set; }

        /// <summary>"way/12: highway=x, name=y" lines, sorted by type then id.</summary>
        public List<string> Unclassified { get; } = new List<string>();

        /// <summary>Override file problems (bad key or class name).</summary>
        public List<string> Problems { get; } = new List<string>();

        public int Count(CityClass cityClass)
        {
            return Counts.TryGetValue(cityClass, out int n) ? n : 0;
        }

        public string FormatSummary()
        {
            var sb = new StringBuilder();
            foreach (CityClass c in (CityClass[])Enum.GetValues(typeof(CityClass)))
            {
                sb.Append(c).Append(": ").Append(Count(c));
                if (c == CityClass.Crosswalk)
                {
                    sb.Append(" (marked ").Append(MarkedCrosswalks).Append(", unmarked ").Append(UnmarkedCrosswalks).Append(')');
                }
                sb.AppendLine();
            }
            sb.Append("Unclassified elements: ").Append(Unclassified.Count).AppendLine();
            foreach (string line in Unclassified) { sb.Append("  ").AppendLine(line); }
            foreach (string line in Problems) { sb.Append("Problem: ").AppendLine(line); }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Maps OSM tags to <see cref="CityClass"/> with one ordered rule table (first match wins), then applies
    /// overrides. Pure and deterministic. Elements without any tag are way/relation geometry carriers and are
    /// not classified at all.
    /// </summary>
    public static class CityClassifier
    {
        private delegate bool Match(OsmType type, IReadOnlyDictionary<string, string> tags);

        private sealed class Rule
        {
            public readonly string Name;
            public readonly Match Matches;
            public readonly CityClass Class;
            public readonly bool CrosswalkMarkedFromTags;

            public Rule(string name, Match matches, CityClass cityClass, bool crosswalk = false)
            {
                Name = name;
                Matches = matches;
                Class = cityClass;
                CrosswalkMarkedFromTags = crosswalk;
            }
        }

        private static bool Is(IReadOnlyDictionary<string, string> tags, string key, params string[] values)
        {
            return tags.TryGetValue(key, out string v) && Array.IndexOf(values, v) >= 0;
        }

        private static bool Has(IReadOnlyDictionary<string, string> tags, string key)
        {
            return tags.ContainsKey(key);
        }

        /// <summary>
        /// Underground elements are left out: any tunnel tag except "no" and "building_passage" (a passage through
        /// a building is at grade and walkable), a negative layer (invalid layer = 0), or
        /// location=underground.
        /// </summary>
        public static bool IsUnderground(IReadOnlyDictionary<string, string> tags)
        {
            if (tags.TryGetValue("tunnel", out string tunnel) && tunnel != "no" && tunnel != "building_passage")
            {
                return true;
            }
            if (tags.TryGetValue("layer", out string layer)
                && int.TryParse(layer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n < 0)
            {
                return true;
            }
            return Is(tags, "location", "underground");
        }

        /// <summary>
        /// Marked: crossing:markings present and not "no"; or, without crossing:markings, crossing in
        /// {marked, zebra, traffic_signals}. (traffic_signals crossings are marked in practice; an explicit
        /// markings=no wins.)
        /// </summary>
        public static bool IsMarkedCrossing(IReadOnlyDictionary<string, string> tags)
        {
            if (tags.TryGetValue("crossing:markings", out string markings))
            {
                return markings != "no";
            }
            return Is(tags, "crossing", "marked", "zebra", "traffic_signals");
        }

        // The ordered rule table. Order matters: specific before general.
        private static readonly Rule[] Rules =
        {
            // Crossings first: a crossing way is also highway=footway, a crossing node also highway=*.
            new Rule("crossing node", (t, g) => Is(g, "highway", "crossing"), CityClass.Crosswalk, true),
            new Rule("crossing way", (t, g) => Is(g, "footway", "crossing"),
                CityClass.Crosswalk, true),

            // Raised islands between carriageways; tagged on top of or beside highways, so before them.
            new Rule("traffic island", (t, g) => Is(g, "area:highway", "traffic_island"), CityClass.TrafficIsland),
            // Walkable footway areas (squares, plazas drawn as areas).
            new Rule("footway area", (t, g) => Is(g, "area:highway", "footway", "pedestrian"), CityClass.Sidewalk),

            // Bridges before buildings: building=bridge is a deck, not a house.
            new Rule("bridge outline", (t, g) => Is(g, "man_made", "bridge") || Is(g, "building", "bridge"), CityClass.Bridge),
            // Overhead roof parts (layer=1) hang over the ground; they have no footprint to collide with.
            new Rule("roof part", (t, g) => Is(g, "building:part", "roof"), CityClass.Ignored),
            // Building parts (3D detail) overlap the outline that carries building=*: class Building, but the
            // builder should not extrude a second footprint from them.
            new Rule("building part", (t, g) => Has(g, "building:part") && !Is(g, "building:part", "no"), CityClass.Building),
            new Rule("building", (t, g) => Has(g, "building") && !Is(g, "building", "no"), CityClass.Building),
            new Rule("power building", (t, g) => Is(g, "power", "generator", "substation"), CityClass.Building),

            // Tram: tracks run in the street, so before streets. Tram stops are platforms (below).
            new Rule("tram", (t, g) => Is(g, "railway", "tram", "tram_crossing", "light_rail", "rail"), CityClass.Tram),

            // Platforms: stop markers (nodes) carry no area; platform ways are raised walkable areas.
            new Rule("platform marker", (t, g) => t == OsmType.Node
                && (Is(g, "highway", "platform", "bus_stop") || Is(g, "railway", "platform") || Is(g, "public_transport", "platform")),
                CityClass.Ignored),
            new Rule("platform", (t, g) => Is(g, "highway", "platform") || Is(g, "railway", "platform")
                || Is(g, "public_transport", "platform"), CityClass.Sidewalk),

            new Rule("steps", (t, g) => Is(g, "highway", "steps"), CityClass.Steps),

            // Carriageways. Cycleways count as street: the robot must not use them. Service roads (driveways,
            // alleys, parking aisles) are vehicle space too.
            new Rule("street", (t, g) => Is(g, "highway", "motorway", "motorway_link", "trunk", "trunk_link", "primary",
                "primary_link", "secondary", "secondary_link", "tertiary", "tertiary_link", "unclassified",
                "residential", "living_street", "service", "road", "track", "cycleway"), CityClass.Street),
            // Walkways: footway=sidewalk and every other footway, path and pedestrian zone is walkable.
            new Rule("walkway", (t, g) => Is(g, "highway", "footway", "path", "pedestrian", "bridleway"), CityClass.Sidewalk),

            // Highway nodes: lamps and signal masts are furniture; anything else is a marker.
            new Rule("street lamp / signals", (t, g) => t == OsmType.Node
                && Is(g, "highway", "street_lamp", "traffic_signals"), CityClass.Furniture),
            new Rule("highway marker", (t, g) => t == OsmType.Node && Has(g, "highway"), CityClass.Ignored),

            // Water on the surface (underground culverts were filtered before the table).
            new Rule("water", (t, g) => Has(g, "waterway") || Is(g, "natural", "water", "bay") || Is(g, "amenity", "fountain")
                || Is(g, "landuse", "basin", "reservoir"), CityClass.Water),

            // Green areas.
            new Rule("meadow", (t, g) => Is(g, "landuse", "grass", "grass;gravel", "flowerbed", "meadow", "village_green",
                "recreation_ground") || Is(g, "leisure", "park", "garden", "nature_reserve"), CityClass.Meadow),
            new Rule("vegetation", (t, g) => Is(g, "natural", "tree", "tree_row", "wood", "scrub", "shrub")
                || Is(g, "landuse", "forest"), CityClass.Vegetation),

            // Surfaces of sport and play areas are plain ground (equipment is not modelled).
            new Rule("play/sport ground", (t, g) => Is(g, "leisure", "playground", "pitch") || Is(g, "landuse", "railway"),
                CityClass.Ground),

            // Barriers. Kerbs are low (0.05 m, drivable): the builder decides by the tag. Kerb metadata
            // (kerb=lowered/raised without barrier) carries no geometry.
            new Rule("barrier", (t, g) => Has(g, "barrier") && !Is(g, "barrier", "no"), CityClass.Barrier),
            new Rule("kerb metadata", (t, g) => Has(g, "kerb"), CityClass.Ignored),

            // Street furniture.
            new Rule("furniture", (t, g) => Is(g, "amenity", "bench", "vending_machine", "waste_basket", "bicycle_parking",
                "post_box", "waste_disposal", "telephone", "toilets", "drinking_water")
                || Is(g, "leisure", "picnic_table", "outdoor_seating", "bleachers")
                || Is(g, "emergency", "phone") || Is(g, "man_made", "street_cabinet", "mast", "surveillance", "canopy"),
                CityClass.Furniture),

            // Known and not modelled: flush covers, bare parking nodes, zoning backdrops, slopes.
            new Rule("not modelled", (t, g) => Is(g, "man_made", "manhole", "embankment") || Is(g, "amenity", "parking")
                || Is(g, "landuse", "residential", "commercial", "retail", "industrial") || Has(g, "boundary"), CityClass.Ignored),
        };

        private static readonly Rule UndergroundRule = new Rule("underground", null, CityClass.Ignored);

        /// <summary>Classifies one element by tags only (no overrides).</summary>
        public static Classification Classify(OsmType type, IReadOnlyDictionary<string, string> tags)
        {
            if (IsUnderground(tags))
            {
                return new Classification(CityClass.Ignored, false, UndergroundRule.Name);
            }
            foreach (Rule rule in Rules)
            {
                if (rule.Matches(type, tags))
                {
                    bool marked = rule.CrosswalkMarkedFromTags && IsMarkedCrossing(tags);
                    return new Classification(rule.Class, marked, rule.Name);
                }
            }
            return new Classification(CityClass.Unclassified, false, "none");
        }

        /// <summary>
        /// Parses overrides.json: {"type/id": "ClassName"}. "crosswalk" = marked, "crosswalk_unmarked" = unmarked.
        /// Keys starting with "_" are comments; the "trams" key belongs to <see cref="TramOverrides"/> and the "bridges" key to <see cref="BridgeOverrides"/>; both are skipped. Bad entries are reported in <paramref name="problems"/>.
        /// </summary>
        public static Dictionary<string, Classification> ParseOverrides(string json, List<string> problems)
        {
            var result = new Dictionary<string, Classification>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(json))
            {
                return result;
            }
            foreach (KeyValuePair<string, JToken> entry in ParseJson(json))
            {
                if (entry.Key.StartsWith("_", StringComparison.Ordinal)
                    || string.Equals(entry.Key, TramOverrides.SectionKey, StringComparison.Ordinal)
                    || string.Equals(entry.Key, BridgeOverrides.SectionKey, StringComparison.Ordinal))
                {
                    continue;
                }
                string value = Convert.ToString(entry.Value, CultureInfo.InvariantCulture);
                bool unmarked = string.Equals(value, "crosswalk_unmarked", StringComparison.OrdinalIgnoreCase);
                string className = unmarked ? "crosswalk" : value;
                bool keyOk = entry.Key.StartsWith("node/", StringComparison.Ordinal)
                    || entry.Key.StartsWith("way/", StringComparison.Ordinal)
                    || entry.Key.StartsWith("relation/", StringComparison.Ordinal);
                if (!keyOk || className.Length == 0 || char.IsDigit(className[0]) || className[0] == '-'
                    || !Enum.TryParse(className, true, out CityClass cityClass) || !Enum.IsDefined(typeof(CityClass), cityClass))
                {
                    problems?.Add("override \"" + entry.Key + "\": \"" + value + "\" is not a valid key or class");
                    continue;
                }
                result[entry.Key] = new Classification(cityClass, cityClass == CityClass.Crosswalk && !unmarked, "override");
            }
            return result;
        }

        private static JObject ParseJson(string json)
        {
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                return JObject.Load(reader);
            }
        }

        /// <summary>Classifies every tagged element and builds the summary. Overrides win over the rule table.</summary>
        public static CityClassification ClassifyAll(OsmData data, IReadOnlyDictionary<string, Classification> overrides = null)
        {
            var result = new CityClassification();
            foreach (OsmNode e in data.Nodes) { Add(result, e, overrides); }
            foreach (OsmWay e in data.Ways) { Add(result, e, overrides); }
            foreach (OsmRelation e in data.Relations) { Add(result, e, overrides); }
            if (overrides != null)
            {
                var keys = new List<string>(overrides.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string key in keys)
                {
                    if (!Exists(data, key))
                    {
                        result.Problems.Add("override \"" + key + "\" matches no element in the snapshot");
                    }
                }
            }
            return result;
        }

        private static bool Exists(OsmData data, string key)
        {
            int slash = key.IndexOf('/');
            if (slash < 0 || !long.TryParse(key.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out long id))
            {
                return false;
            }
            string kind = key.Substring(0, slash);
            return kind == "node" ? data.TryGetNode(id, out _)
                : kind == "way" ? data.TryGetWay(id, out _)
                : data.TryGetRelation(id, out _);
        }

        private static void Add(CityClassification result, OsmElement element, IReadOnlyDictionary<string, Classification> overrides)
        {
            Classification c;
            if (overrides != null && overrides.TryGetValue(element.Key, out Classification over))
            {
                c = over;
            }
            else if (!element.HasTags)
            {
                return;
            }
            else
            {
                c = Classify(element.Type, element.Tags);
            }

            result.Elements.Add(new ClassifiedElement(element, c));
            result.Counts[c.Class] = result.Count(c.Class) + 1;
            if (c.Class == CityClass.Crosswalk)
            {
                if (c.Marked) { result.MarkedCrosswalks++; } else { result.UnmarkedCrosswalks++; }
            }
            else if (c.Class == CityClass.Unclassified)
            {
                result.Unclassified.Add(Describe(element));
            }
        }

        private static string Describe(OsmElement element)
        {
            var keys = new List<string>(element.Tags.Keys);
            keys.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder(element.Key).Append(':');
            for (int i = 0; i < keys.Count && i < 6; i++)
            {
                sb.Append(i == 0 ? " " : ", ").Append(keys[i]).Append('=').Append(element.Tags[keys[i]]);
            }
            return sb.ToString();
        }
    }
}
