using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeliveryBot.CityImport
{
    /// <summary>A WGS84 position in degrees.</summary>
    public readonly struct GeoPoint
    {
        public readonly double Lat;
        public readonly double Lon;

        public GeoPoint(double lat, double lon)
        {
            Lat = lat;
            Lon = lon;
        }
    }

    /// <summary>
    /// The area read from a GeoJSON text (for example a rectangle drawn in geojson.io): bounding box, projection
    /// origin and size in metres. Pure parsing, no Unity or disk access. Check <see cref="IsValid"/> first; warnings
    /// are for the caller to confirm.
    /// </summary>
    public sealed class GeoJsonArea
    {
        /// <summary>Longest side in metres above which a warning is added.</summary>
        public const double LongSideWarningMetres = 1500.0;

        /// <summary>
        /// Features whose bounding box diagonal is below this many metres are treated as strays (for example the
        /// 2 m circle geojson.io leaves behind) and ignored with a warning.
        /// </summary>
        public const double StrayFeatureMetres = 10.0;

        private readonly List<string> _errors = new List<string>();
        private readonly List<string> _warnings = new List<string>();
        private readonly List<GeoPoint> _polygon = new List<GeoPoint>();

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

        /// <summary>Number of geometries found in the file, ignored ones included.</summary>
        public int GeometryCount { get; private set; }

        /// <summary>
        /// Outer ring of the area polygon in lat/lon, open (the closing vertex is dropped), in file order; empty when
        /// the input is an axis-aligned rectangle or a bounding box area (then the bbox is the area).
        /// </summary>
        public IReadOnlyList<GeoPoint> Polygon => _polygon;
        public bool HasPolygon => _polygon.Count > 0;

        public static GeoJsonArea Parse(string geoJson)
        {
            var area = new GeoJsonArea();
            area.Read(geoJson);
            if (!area.IsValid)
            {
                area._polygon.Clear();
            }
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

            var shapes = new List<Shape>();
            CollectGeometries(root, shapes, 0);
            GeometryCount = CountGeometries(root, 0);

            if (shapes.Count == 0)
            {
                _errors.Add("The GeoJSON has no coordinates.");
                return;
            }

            List<double[]> points = SelectPoints(shapes);
            if (points == null)
            {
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

            if (Math.Max(WidthMetres, HeightMetres) > LongSideWarningMetres)
            {
                _warnings.Add(string.Format(CultureInfo.InvariantCulture,
                    "The area is {0:0} x {1:0} m; a side is longer than {2:0} m, so the import and export may be slow and large.",
                    WidthMetres, HeightMetres, LongSideWarningMetres));
            }
        }

        /// <summary>One geometry (or one polygon of a MultiPolygon) with its positions.</summary>
        private sealed class Shape
        {
            public bool IsPolygon;
            public int RingCount;
            public readonly List<double[]> Points = new List<double[]>(); // lon, lat; polygon: outer ring only
        }

        private static int CountGeometries(JToken token, int depth)
        {
            if (token == null || depth > 8 || !(token is JObject obj))
            {
                return 0;
            }
            int n = 0;
            switch (obj.Value<string>("type"))
            {
                case "FeatureCollection":
                    if (obj["features"] is JArray features)
                    {
                        foreach (JToken f in features) { n += CountGeometries(f, depth + 1); }
                    }
                    break;
                case "Feature":
                    n = CountGeometries(obj["geometry"], depth + 1);
                    break;
                case "GeometryCollection":
                    if (obj["geometries"] is JArray geometries)
                    {
                        foreach (JToken g in geometries) { n += CountGeometries(g, depth + 1); }
                    }
                    break;
                case "Point":
                case "MultiPoint":
                case "LineString":
                case "MultiLineString":
                case "Polygon":
                case "MultiPolygon":
                    n = 1;
                    break;
            }
            return n;
        }

        /// <summary>
        /// Picks the positions that define the area. Tiny features are dropped (only when something bigger exists, so
        /// a small rectangle alone stays valid as before). One real polygon wins over non-polygon features; two or more
        /// real polygons are an error. Without any polygon all positions are merged as before.
        /// </summary>
        private List<double[]> SelectPoints(List<Shape> shapes)
        {
            var real = new List<Shape>();
            int tiny = 0;
            foreach (Shape shape in shapes)
            {
                if (DiagonalMetres(shape.Points) >= StrayFeatureMetres) { real.Add(shape); }
                else { tiny++; }
            }
            if (real.Count == 0)
            {
                real = shapes; // nothing big: keep today's behaviour
                tiny = 0;
            }
            if (tiny > 0)
            {
                _warnings.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0} tiny feature(s) (bounding box diagonal under {1:0} m) were ignored.", tiny, StrayFeatureMetres));
            }

            var polygons = real.FindAll(x => x.IsPolygon);
            if (polygons.Count > 1)
            {
                _errors.Add(string.Format(CultureInfo.InvariantCulture,
                    "The GeoJSON has {0} separate polygons; draw one polygon (or one rectangle) for the area.", polygons.Count));
                return null;
            }

            var points = new List<double[]>();
            if (polygons.Count == 0)
            {
                foreach (Shape shape in real) { points.AddRange(shape.Points); }
                if (real.Count > 1)
                {
                    _warnings.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0} geometries were merged into one bounding box.", real.Count));
                }
                return points;
            }

            Shape polygon = polygons[0];
            if (real.Count > 1)
            {
                _warnings.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0} non-polygon feature(s) next to the polygon were ignored.", real.Count - 1));
            }
            if (polygon.RingCount > 1)
            {
                _warnings.Add("The polygon has holes; they are ignored (the outer ring is used).");
            }
            points.AddRange(polygon.Points);
            if (!IsAxisAlignedRectangle(polygon.Points, 0))
            {
                int n = polygon.Points.Count;
                if (n > 1 && polygon.Points[0][0] == polygon.Points[n - 1][0] && polygon.Points[0][1] == polygon.Points[n - 1][1])
                {
                    n--;
                }
                if (!HasDistinctCornersAndArea(polygon.Points, n))
                {
                    _errors.Add("The polygon needs at least 3 distinct corners and an area.");
                    return null;
                }
                for (int i = 0; i < n; i++)
                {
                    _polygon.Add(new GeoPoint(polygon.Points[i][1], polygon.Points[i][0]));
                }
            }
            return points;
        }

        /// <summary>At least 3 distinct vertices among the first n and a shoelace area of at least 1 m2.</summary>
        private static bool HasDistinctCornersAndArea(List<double[]> ring, int n)
        {
            var distinct = new HashSet<(double, double)>();
            double s = double.MaxValue, nn = double.MinValue, w = double.MaxValue, e = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                distinct.Add((ring[i][0], ring[i][1]));
                s = Math.Min(s, ring[i][1]); nn = Math.Max(nn, ring[i][1]);
                w = Math.Min(w, ring[i][0]); e = Math.Max(e, ring[i][0]);
            }
            if (distinct.Count < 3 || s < -90 || nn > 90)
            {
                return distinct.Count >= 3; // out-of-range latitude is reported later as an error
            }
            var projection = new GeoProjection((s + nn) / 2.0, (w + e) / 2.0);
            double twice = 0.0;
            for (int i = 0; i < n; i++)
            {
                double[] a = ring[i], b = ring[(i + 1) % n];
                double ax = (a[0] - w) * projection.MetersPerDegreeLon, ay = (a[1] - s) * projection.MetersPerDegreeLat;
                double bx = (b[0] - w) * projection.MetersPerDegreeLon, by = (b[1] - s) * projection.MetersPerDegreeLat;
                twice += ax * by - bx * ay;
            }
            return Math.Abs(twice) / 2.0 >= 1.0;
        }

        private static double DiagonalMetres(List<double[]> points)
        {
            double s = double.MaxValue, n = double.MinValue, w = double.MaxValue, e = double.MinValue;
            foreach (double[] p in points)
            {
                s = Math.Min(s, p[1]); n = Math.Max(n, p[1]);
                w = Math.Min(w, p[0]); e = Math.Max(e, p[0]);
            }
            if (points.Count == 0 || double.IsNaN(s + n + w + e) || s < -90 || n > 90 || w < -180 || e > 180)
            {
                return double.MaxValue; // out of range is reported later as an error
            }
            var projection = new GeoProjection((s + n) / 2.0, (w + e) / 2.0);
            double dx = (e - w) * projection.MetersPerDegreeLon;
            double dy = (n - s) * projection.MetersPerDegreeLat;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private void CollectGeometries(JToken token, List<Shape> shapes, int depth)
        {
            if (token == null || depth > 8 || !(token is JObject obj))
            {
                return;
            }

            switch (obj.Value<string>("type"))
            {
                case "FeatureCollection":
                    if (obj["features"] is JArray features)
                    {
                        foreach (JToken f in features)
                        {
                            CollectGeometries(f, shapes, depth + 1);
                        }
                    }
                    break;
                case "Feature":
                    CollectGeometries(obj["geometry"], shapes, depth + 1);
                    break;
                case "GeometryCollection":
                    if (obj["geometries"] is JArray geometries)
                    {
                        foreach (JToken g in geometries)
                        {
                            CollectGeometries(g, shapes, depth + 1);
                        }
                    }
                    break;
                case "Point":
                case "MultiPoint":
                case "LineString":
                case "MultiLineString":
                    {
                        var shape = new Shape();
                        AddCoordinates(obj["coordinates"], shape.Points);
                        if (shape.Points.Count > 0) { shapes.Add(shape); }
                    }
                    break;
                case "Polygon":
                    AddPolygon(obj["coordinates"], shapes);
                    break;
                case "MultiPolygon":
                    if (obj["coordinates"] is JArray polygons)
                    {
                        foreach (JToken poly in polygons)
                        {
                            AddPolygon(poly, shapes);
                        }
                    }
                    break;
            }
        }

        private static void AddPolygon(JToken rings, List<Shape> shapes)
        {
            if (!(rings is JArray ringArray) || ringArray.Count == 0)
            {
                return;
            }
            var shape = new Shape { IsPolygon = true, RingCount = ringArray.Count };
            AddCoordinates(ringArray[0], shape.Points); // outer ring only
            if (shape.Points.Count > 0) { shapes.Add(shape); }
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
