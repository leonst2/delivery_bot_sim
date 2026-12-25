using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeliveryBot.CityImport
{
    /// <summary>Kind of an OSM element.</summary>
    public enum OsmType
    {
        Node,
        Way,
        Relation
    }

    /// <summary>Common base of nodes, ways and relations: id and tags. (Type, Id) is unique in a snapshot.</summary>
    public abstract class OsmElement
    {
        private static readonly IReadOnlyDictionary<string, string> NoTags = new Dictionary<string, string>();

        public long Id { get; protected set; }
        public IReadOnlyDictionary<string, string> Tags { get; protected set; } = NoTags;
        public abstract OsmType Type { get; }

        /// <summary>Stable key "node/12", "way/12" or "relation/12", used by overrides and reports.</summary>
        public string Key => OsmData.Key(Type, Id);

        public bool HasTags => Tags.Count > 0;

        /// <summary>Returns the tag value, or null if the tag is absent.</summary>
        public string Tag(string key)
        {
            return Tags.TryGetValue(key, out string value) ? value : null;
        }

        protected static IReadOnlyDictionary<string, string> ParseTags(JToken tags)
        {
            if (!(tags is JObject obj) || obj.Count == 0)
            {
                return NoTags;
            }
            var result = new Dictionary<string, string>(obj.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, JToken> property in obj)
            {
                result[property.Key] = Convert.ToString(property.Value, CultureInfo.InvariantCulture);
            }
            return result;
        }
    }

    public sealed class OsmNode : OsmElement
    {
        public double Lat { get; }
        public double Lon { get; }
        public override OsmType Type => OsmType.Node;

        internal OsmNode(JObject json)
        {
            Id = json.Value<long>("id");
            Lat = json.Value<double>("lat");
            Lon = json.Value<double>("lon");
            Tags = ParseTags(json["tags"]);
        }
    }

    public sealed class OsmWay : OsmElement
    {
        /// <summary>Node ids in order. A closed way repeats its first id at the end.</summary>
        public IReadOnlyList<long> NodeIds { get; }
        public override OsmType Type => OsmType.Way;
        public bool IsClosed => NodeIds.Count >= 4 && NodeIds[0] == NodeIds[NodeIds.Count - 1];

        internal OsmWay(JObject json)
        {
            Id = json.Value<long>("id");
            Tags = ParseTags(json["tags"]);
            var ids = new List<long>();
            if (json["nodes"] is JArray nodes)
            {
                foreach (JToken node in nodes)
                {
                    ids.Add(node.Value<long>());
                }
            }
            NodeIds = ids;
        }
    }

    public readonly struct OsmMember
    {
        public OsmType Type { get; }
        public long Ref { get; }
        public string Role { get; }

        public OsmMember(OsmType type, long reference, string role)
        {
            Type = type;
            Ref = reference;
            Role = role ?? string.Empty;
        }
    }

    public sealed class OsmRelation : OsmElement
    {
        public IReadOnlyList<OsmMember> Members { get; }
        public override OsmType Type => OsmType.Relation;

        internal OsmRelation(JObject json)
        {
            Id = json.Value<long>("id");
            Tags = ParseTags(json["tags"]);
            var members = new List<OsmMember>();
            if (json["members"] is JArray array)
            {
                foreach (JToken token in array)
                {
                    members.Add(new OsmMember(
                        OsmData.ParseType(token.Value<string>("type")),
                        token.Value<long>("ref"),
                        token.Value<string>("role")));
                }
            }
            Members = members;
        }
    }

    /// <summary>
    /// A parsed Overpass OSM JSON snapshot. Nodes, ways and relations are held in ascending id order, so every
    /// traversal is deterministic. Pure data: no Unity scene or editor access.
    /// </summary>
    public sealed class OsmData
    {
        private readonly Dictionary<long, OsmNode> nodeById = new Dictionary<long, OsmNode>();
        private readonly Dictionary<long, OsmWay> wayById = new Dictionary<long, OsmWay>();
        private readonly Dictionary<long, OsmRelation> relationById = new Dictionary<long, OsmRelation>();

        public IReadOnlyList<OsmNode> Nodes { get; }
        public IReadOnlyList<OsmWay> Ways { get; }
        public IReadOnlyList<OsmRelation> Relations { get; }

        private OsmData(List<OsmNode> nodes, List<OsmWay> ways, List<OsmRelation> relations)
        {
            nodes.Sort((a, b) => a.Id.CompareTo(b.Id));
            ways.Sort((a, b) => a.Id.CompareTo(b.Id));
            relations.Sort((a, b) => a.Id.CompareTo(b.Id));
            Nodes = nodes;
            Ways = ways;
            Relations = relations;
            foreach (OsmNode node in nodes) { nodeById[node.Id] = node; }
            foreach (OsmWay way in ways) { wayById[way.Id] = way; }
            foreach (OsmRelation relation in relations) { relationById[relation.Id] = relation; }
        }

        public static string Key(OsmType type, long id)
        {
            return (type == OsmType.Node ? "node/" : type == OsmType.Way ? "way/" : "relation/")
                + id.ToString(CultureInfo.InvariantCulture);
        }

        internal static OsmType ParseType(string type)
        {
            switch (type)
            {
                case "node": return OsmType.Node;
                case "way": return OsmType.Way;
                case "relation": return OsmType.Relation;
                default: throw new FormatException("Unknown OSM element type: " + type);
            }
        }

        public bool TryGetNode(long id, out OsmNode node) { return nodeById.TryGetValue(id, out node); }
        public bool TryGetWay(long id, out OsmWay way) { return wayById.TryGetValue(id, out way); }
        public bool TryGetRelation(long id, out OsmRelation relation) { return relationById.TryGetValue(id, out relation); }

        public static OsmData Parse(string json)
        {
            using (var reader = new StringReader(json))
            {
                return Parse(reader);
            }
        }

        /// <summary>Parses Overpass OSM JSON ("elements" array). Duplicate (type, id) entries: the last one wins.</summary>
        public static OsmData Parse(TextReader text)
        {
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
            {
                JObject root = JObject.Load(reader);
                var nodes = new Dictionary<long, OsmNode>();
                var ways = new Dictionary<long, OsmWay>();
                var relations = new Dictionary<long, OsmRelation>();
                if (root["elements"] is JArray elements)
                {
                    foreach (JToken token in elements)
                    {
                        var element = (JObject)token;
                        switch (ParseType(element.Value<string>("type")))
                        {
                            case OsmType.Node:
                                var node = new OsmNode(element);
                                nodes[node.Id] = node;
                                break;
                            case OsmType.Way:
                                var way = new OsmWay(element);
                                ways[way.Id] = way;
                                break;
                            default:
                                var relation = new OsmRelation(element);
                                relations[relation.Id] = relation;
                                break;
                        }
                    }
                }
                return new OsmData(
                    new List<OsmNode>(nodes.Values),
                    new List<OsmWay>(ways.Values),
                    new List<OsmRelation>(relations.Values));
            }
        }
    }

    /// <summary>The imported area (area.json): bounding box and projection origin, in degrees.</summary>
    public sealed class AreaDefinition
    {
        public string City { get; private set; }
        public double South { get; private set; }
        public double West { get; private set; }
        public double North { get; private set; }
        public double East { get; private set; }
        public double OriginLat { get; private set; }
        public double OriginLon { get; private set; }

        private static readonly GeoPoint[] NoPolygon = new GeoPoint[0];

        /// <summary>Optional "polygon" of area.json (open ring, lat/lon); empty when the key is absent.</summary>
        public IReadOnlyList<GeoPoint> Polygon { get; private set; } = NoPolygon;
        public bool HasPolygon => Polygon.Count > 0;

        public static AreaDefinition Parse(string json)
        {
            JObject root;
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                root = JObject.Load(reader);
            }
            JToken bbox = root["bbox"];
            JToken origin = root["origin"];
            if (bbox == null || origin == null)
            {
                throw new FormatException("area.json needs \"bbox\" and \"origin\".");
            }
            IReadOnlyList<GeoPoint> polygon = ParsePolygon(root["polygon"]);
            return new AreaDefinition
            {
                Polygon = polygon,
                City = root.Value<string>("city"),
                South = bbox.Value<double>("south"),
                West = bbox.Value<double>("west"),
                North = bbox.Value<double>("north"),
                East = bbox.Value<double>("east"),
                OriginLat = origin.Value<double>("lat"),
                OriginLon = origin.Value<double>("lon"),
            };
        }

        private static IReadOnlyList<GeoPoint> ParsePolygon(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
            {
                return NoPolygon;
            }
            var array = token as JArray;
            if (array == null || array.Count < 3)
            {
                throw new FormatException("area.json \"polygon\" needs a list of at least 3 points.");
            }
            var points = new List<GeoPoint>(array.Count);
            for (int index = 0; index < array.Count; index++)
            {
                JToken item = array[index];
                JToken latToken = (item as JObject)?["lat"];
                JToken lonToken = (item as JObject)?["lon"];
                if (latToken == null || lonToken == null
                    || (latToken.Type != JTokenType.Float && latToken.Type != JTokenType.Integer)
                    || (lonToken.Type != JTokenType.Float && lonToken.Type != JTokenType.Integer))
                {
                    throw new FormatException("area.json polygon point " + index + ": needs numeric \"lat\" and \"lon\".");
                }
                double lat = latToken.Value<double>();
                double lon = lonToken.Value<double>();
                if (!(lat >= -90 && lat <= 90) || !(lon >= -180 && lon <= 180))
                {
                    throw new FormatException("area.json polygon point " + index + ": out of range, lat "
                        + lat.ToString("R", CultureInfo.InvariantCulture) + ", lon " + lon.ToString("R", CultureInfo.InvariantCulture) + ".");
                }
                points.Add(new GeoPoint(lat, lon));
            }
            return points;
        }

        /// <summary>The polygon in map coordinates (metres) of <paramref name="projection"/>; empty without a polygon.</summary>
        public MapPoint[] ProjectPolygon(GeoProjection projection)
        {
            var result = new MapPoint[Polygon.Count];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = projection.ToMap(Polygon[i].Lat, Polygon[i].Lon);
            }
            return result;
        }

        public GeoProjection CreateProjection()
        {
            return new GeoProjection(OriginLat, OriginLon);
        }
    }
}
