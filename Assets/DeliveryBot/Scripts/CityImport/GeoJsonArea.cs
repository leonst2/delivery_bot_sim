using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// The area read from a GeoJSON text (for example a rectangle drawn in geojson.io): bounding box, projection
    /// origin and size in metres. Pure parsing, no Unity or disk access. Check <see cref="IsValid"/> first; warnings
    /// are for the caller to confirm.
    /// </summary>
    public sealed class GeoJsonArea
    {
        /// <summary>Longest side in metres above which a warning is added.</summary>
        public const double LongSideWarningMetres = 1500.0;

        private readonly List<string> _errors = new List<string>();
        private readonly List<string> _warnings = new List<string>();

        public IReadOnlyList<string> Errors => _errors;
        public IReadOnlyList<string> Warnings => _warnings;
        public bool IsValid => _errors.Count == 0;

        public double South { get; private set; }
        public double West { get; private set; }
        public double North { get; private set; }
        public double East { get; private set; }

        /// <summary>Bbox centre rounded to 5 decimals.</summary>
        public double OriginLat { get; private set; }
        public double OriginLon { get; private set; }

        public double WidthMetres { get; private set; }
        public double HeightMetres { get; private set; }

        /// <summary>Number of geometries found (a FeatureCollection with several features gives several).</summary>
        public int GeometryCount { get; private set; }

        public static GeoJsonArea Parse(string geoJson)
        {
            var area = new GeoJsonArea();
            area.Read(geoJson);
            return area;
        }

        private void Read(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _errors.Add("The GeoJSON is empty.");
                return;
            }

            JToken root;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None })
                {
                    root = JToken.ReadFrom(reader);
                }
            }
            catch (JsonException e)
            {
                _errors.Add("The file is not valid JSON: " + e.Message);
                return;
            }

            var points = new List<double[]>();
            bool nonRectangle = false;
            CollectGeometries(root, points, ref nonRectangle, 0);

            if (points.Count == 0)
            {
                _errors.Add("The GeoJSON has no coordinates.");
                return;
            }

            double south = double.MaxValue, north = double.MinValue, west = double.MaxValue, east = double.MinValue;
            foreach (double[] p in points)
            {
                double lon = p[0], lat = p[1];
                if (double.IsNaN(lon) || double.IsNaN(lat) || lat < -90 || lat > 90 || lon < -180 || lon > 180)
                {
                    _errors.Add(string.Format(CultureInfo.InvariantCulture,
                        "Coordinate out of range (lon {0}, lat {1}); GeoJSON order is [lon, lat].", lon, lat));
                    return;
                }
                south = Math.Min(south, lat);
                north = Math.Max(north, lat);
                west = Math.Min(west, lon);
                east = Math.Max(east, lon);
            }

            South = south;
            North = north;
            West = west;
            East = east;
            OriginLat = Math.Round((south + north) / 2.0, 5);
            OriginLon = Math.Round((west + east) / 2.0, 5);

            var projection = new GeoProjection(OriginLat, OriginLon);
            WidthMetres = (east - west) * projection.MetersPerDegreeLon;
            HeightMetres = (north - south) * projection.MetersPerDegreeLat;

            if (!(east > west) || !(north > south))
            {
                _errors.Add("The area has zero width or height.");
                return;
            }

            if (GeometryCount > 1)
            {
                _warnings.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0} geometries were merged into one bounding box.", GeometryCount));
            }
            if (nonRectangle)
            {
                _warnings.Add("A polygon is not an axis-aligned rectangle; its bounding box is used.");
            }
            if (Math.Max(WidthMetres, HeightMetres) > LongSideWarningMetres)
            {
                _warnings.Add(string.Format(CultureInfo.InvariantCulture,
                    "The area is {0:0} x {1:0} m; a side is longer than {2:0} m, so the import and export may be slow and large.",
                    WidthMetres, HeightMetres, LongSideWarningMetres));
            }
        }

        private void CollectGeometries(JToken token, List<double[]> points, ref bool nonRectangle, int depth)
        {
            if (token == null || depth > 8 || !(token is JObject obj))
            {
                return;
            }

            string type = obj.Value<string>("type");
            switch (type)
            {
                case "FeatureCollection":
                    if (obj["features"] is JArray features)
                    {
                        foreach (JToken f in features)
                        {
                            CollectGeometries(f, points, ref nonRectangle, depth + 1);
                        }
                    }
                    break;
                case "Feature":
                    CollectGeometries(obj["geometry"], points, ref nonRectangle, depth + 1);
                    break;
                case "GeometryCollection":
                    if (obj["geometries"] is JArray geometries)
                    {
                        foreach (JToken g in geometries)
                        {
                            CollectGeometries(g, points, ref nonRectangle, depth + 1);
                        }
                    }
                    break;
                case "Point":
                case "MultiPoint":
                case "LineString":
                case "MultiLineString":
                    GeometryCount++;
                    AddCoordinates(obj["coordinates"], points);
                    break;
                case "Polygon":
                    GeometryCount++;
                    AddPolygon(obj["coordinates"], points, ref nonRectangle);
                    break;
                case "MultiPolygon":
                    GeometryCount++;
                    if (obj["coordinates"] is JArray polygons)
                    {
                        foreach (JToken poly in polygons)
                        {
                            AddPolygon(poly, points, ref nonRectangle);
                        }
                    }
                    break;
            }
        }

        private static void AddPolygon(JToken rings, List<double[]> points, ref bool nonRectangle)
        {
            if (!(rings is JArray ringArray))
            {
                return;
            }
            int before = points.Count;
            AddCoordinates(ringArray, points);
            // Only the outer ring decides rectangularity; more rings (holes) make it a non-rectangle.
            if (ringArray.Count != 1 || !IsAxisAlignedRectangle(points, before))
            {
                nonRectangle = true;
            }
        }

        private static bool IsAxisAlignedRectangle(List<double[]> points, int start)
        {
            int count = points.Count - start;
            if (count == 5 && points[start][0] == points[start + 4][0] && points[start][1] == points[start + 4][1])
            {
                count = 4;
            }
            if (count != 4)
            {
                return false;
            }
            for (int i = 0; i < 4; i++)
            {
                double[] a = points[start + i];
                double[] b = points[start + (i + 1) % 4];
                bool sameLon = a[0] == b[0];
                bool sameLat = a[1] == b[1];
                if (sameLon == sameLat)
                {
                    return false; // diagonal edge, or a zero-length edge
                }
            }
            return true;
        }

        /// <summary>Walks nested arrays and adds every [lon, lat(, alt)] position.</summary>
        private static void AddCoordinates(JToken token, List<double[]> points)
        {
            if (!(token is JArray array) || array.Count == 0)
            {
                return;
            }
            if (array[0].Type == JTokenType.Float || array[0].Type == JTokenType.Integer)
            {
                if (array.Count >= 2 && (array[1].Type == JTokenType.Float || array[1].Type == JTokenType.Integer))
                {
                    points.Add(new[] { array[0].Value<double>(), array[1].Value<double>() });
                }
                return;
            }
            foreach (JToken child in array)
            {
                AddCoordinates(child, points);
            }
        }
    }
}
