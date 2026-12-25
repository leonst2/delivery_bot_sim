using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// Builds the files of an area folder (<c>Assets/City/Osm/&lt;name&gt;/</c>: area.json, the query, overrides.json)
    /// as text, in the exact form of the committed Augsburg folder. <see cref="Write"/> is the only method that
    /// touches the disk.
    /// </summary>
    public static class AreaFolderWriter
    {
        public const string QueryFileName = "query.overpassql";
        public const string AreaFileName = "area.json";
        public const string OverridesFileName = "overrides.json";
        public const string Attribution = "© OpenStreetMap contributors, ODbL 1.0 (https://www.openstreetmap.org/copyright)";

        private static readonly Regex NamePattern = new Regex(@"^[a-z][a-z0-9_]*\z");

        /// <summary>Null when the map name is valid, else the reason (lowercase [a-z0-9_], starting with a letter).</summary>
        public static string ValidateName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "The map name is empty.";
            }
            if (!NamePattern.IsMatch(name))
            {
                return "The map name must be lowercase letters, digits and underscores, and start with a letter.";
            }
            return null;
        }

        /// <summary>area.json text with the Augsburg key order, 2-space indent, invariant culture, "\n" endings.</summary>
        public static string BuildAreaJson(string name, string description, GeoJsonArea area)
        {
            if (area == null || !area.IsValid)
            {
                throw new ArgumentException("The area is not valid.", nameof(area));
            }
            string nameError = ValidateName(name);
            if (nameError != null)
            {
                throw new ArgumentException(nameError, nameof(name));
            }

            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"city\": ").Append(Quote(name)).Append(",\n");
            sb.Append("  \"description\": ").Append(Quote(description ?? "")).Append(",\n");
            sb.Append("  \"bbox\": {\n");
            sb.Append("    \"south\": ").Append(Num(area.South)).Append(",\n");
            sb.Append("    \"west\": ").Append(Num(area.West)).Append(",\n");
            sb.Append("    \"north\": ").Append(Num(area.North)).Append(",\n");
            sb.Append("    \"east\": ").Append(Num(area.East)).Append("\n");
            sb.Append("  },\n");
            sb.Append("  \"origin\": {\n");
            sb.Append("    \"lat\": ").Append(Num(area.OriginLat)).Append(",\n");
            sb.Append("    \"lon\": ").Append(Num(area.OriginLon)).Append("\n");
            sb.Append("  },\n");
            // Optional "polygon" sits right after "origin" (open ring, one point per line). Numbers use Num(), the
            // shortest round-trip text like bbox/origin. Without a polygon nothing is written (older files unchanged).
            if (area.HasPolygon)
            {
                sb.Append("  \"polygon\": [\n");
                for (int i = 0; i < area.Polygon.Count; i++)
                {
                    GeoPoint p = area.Polygon[i];
                    sb.Append("    { \"lat\": ").Append(Num(p.Lat)).Append(", \"lon\": ").Append(Num(p.Lon)).Append(" }");
                    sb.Append(i < area.Polygon.Count - 1 ? ",\n" : "\n");
                }
                sb.Append("  ],\n");
            }
            sb.Append("  \"query\": ").Append(Quote(QueryFileName)).Append(",\n");
            sb.Append("  \"attribution\": ").Append(Quote(Attribution)).Append("\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        /// <summary>A default description such as "Area drawn in geojson.io (about 620 x 290 m)".</summary>
        public static string DefaultDescription(GeoJsonArea area)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "Area imported from GeoJSON (about {0:0} x {1:0} m)", area.WidthMetres, area.HeightMetres);
        }

        public static string BuildOverridesJson()
        {
            return "{}\n";
        }

        /// <summary>
        /// Writes area.json, the query (a copy of <paramref name="queryTemplate"/>) and overrides.json into
        /// <paramref name="folder"/>. An existing overrides.json is kept. Existing area.json/query are overwritten:
        /// the caller decides beforehand (see <see cref="AreaExists"/>).
        /// </summary>
        public static void Write(string folder, string name, string description, GeoJsonArea area, string queryTemplate)
        {
            string areaText = BuildAreaJson(name, description, area);
            if (string.IsNullOrEmpty(queryTemplate))
            {
                throw new ArgumentException("The query template is empty.", nameof(queryTemplate));
            }
            Directory.CreateDirectory(folder);
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(folder, AreaFileName), areaText, utf8);
            File.WriteAllText(Path.Combine(folder, QueryFileName), queryTemplate, utf8);
            string overrides = Path.Combine(folder, OverridesFileName);
            if (!File.Exists(overrides))
            {
                File.WriteAllText(overrides, BuildOverridesJson(), utf8);
            }
        }

        public static bool AreaExists(string folder)
        {
            return File.Exists(Path.Combine(folder, AreaFileName));
        }

        // Shortest round-trip text like Python repr ("R" on Mono can add a 17th digit).
        private static string Num(double v)
        {
            return OsmSnapshotWriter.PythonRepr(v);
        }

        private static string Quote(string s)
        {
            return JsonConvert.ToString(s, '"');
        }
    }
}
