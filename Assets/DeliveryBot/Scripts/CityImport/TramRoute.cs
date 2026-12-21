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
    /// One border-to-border tram route: a polyline in map metres with the cumulative arc length, the speed
    /// limit of every segment (m/s), the arc positions of tram_crossing nodes and the source way ids. Pure data
    /// with a JSON writer and reader shared by the importer and the runtime.
    /// </summary>
    public sealed class TramRoute
    {
        /// <summary>Version field of the JSON format.</summary>
        public const int JsonVersion = 1;

        private readonly MapPoint[] m_Points;
        private readonly double[] m_Arc;
        private readonly double[] m_SegmentSpeed;
        private readonly double[] m_CrossingArcs;
        private readonly long[] m_WayIds;

        /// <summary>Polyline vertices, at least two.</summary>
        public IReadOnlyList<MapPoint> Points => m_Points;

        /// <summary>Cumulative arc length at every vertex (first is 0).</summary>
        public IReadOnlyList<double> Arc => m_Arc;

        /// <summary>Speed limit per segment (Points.Count - 1 values), m/s.</summary>
        public IReadOnlyList<double> SegmentSpeed => m_SegmentSpeed;

        /// <summary>Arc positions of tram_crossing nodes along the route, ascending.</summary>
        public IReadOnlyList<double> CrossingArcs => m_CrossingArcs;

        /// <summary>OSM ids of the ways the route follows, in order, without repeats.</summary>
        public IReadOnlyList<long> WayIds => m_WayIds;

        /// <summary>Total length in metres.</summary>
        public double Length => m_Arc[m_Arc.Length - 1];

        public TramRoute(IReadOnlyList<MapPoint> points, IReadOnlyList<double> segmentSpeed,
            IReadOnlyList<double> crossingArcs, IReadOnlyList<long> wayIds)
        {
            if (points == null || points.Count < 2)
            {
                throw new ArgumentException("A route needs at least two points.", nameof(points));
            }
            if (segmentSpeed == null || segmentSpeed.Count != points.Count - 1)
            {
                throw new ArgumentException("One speed per segment is required.", nameof(segmentSpeed));
            }
            m_Points = new MapPoint[points.Count];
            m_Arc = new double[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                m_Points[i] = points[i];
                if (i > 0)
                {
                    m_Arc[i] = m_Arc[i - 1] + LineBuffer.Distance(points[i - 1], points[i]);
                }
            }
            m_SegmentSpeed = ToArray(segmentSpeed);
            m_CrossingArcs = crossingArcs == null ? new double[0] : ToArray(crossingArcs);
            m_WayIds = wayIds == null ? new long[0] : ToArray(wayIds);
        }

        private static T[] ToArray<T>(IReadOnlyList<T> list)
        {
            var a = new T[list.Count];
            for (int i = 0; i < a.Length; i++) { a[i] = list[i]; }
            return a;
        }

        /// <summary>Index of the segment that contains the arc position (clamped to the route).</summary>
        public int SegmentAt(double arc)
        {
            int lo = 0;
            int hi = m_Points.Length - 2;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (m_Arc[mid] <= arc) { lo = mid; } else { hi = mid - 1; }
            }
            return lo;
        }

        /// <summary>Speed limit (m/s) at an arc position; before the start and after the end the first/last segment applies.</summary>
        public double SpeedLimitAt(double arc)
        {
            return m_SegmentSpeed[SegmentAt(arc)];
        }

        /// <summary>The point at an arc position (clamped to the route).</summary>
        public MapPoint PointAt(double arc)
        {
            int i = SegmentAt(arc);
            double len = m_Arc[i + 1] - m_Arc[i];
            double t = len <= 0 ? 0 : Math.Min(1, Math.Max(0, (arc - m_Arc[i]) / len));
            return new MapPoint(m_Points[i].X + (m_Points[i + 1].X - m_Points[i].X) * t,
                m_Points[i].Y + (m_Points[i + 1].Y - m_Points[i].Y) * t);
        }

        // ------------------------------------------------------------------ JSON

        private static string N(double v)
        {
            double r = Math.Round(v, 3, MidpointRounding.AwayFromZero);
            if (r == 0) { r = 0; }
            return r.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>Writes routes in fixed order with invariant culture and millimetre rounding. Byte-stable for equal input.</summary>
        public static string ToJson(IReadOnlyList<TramRoute> routes)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"version\": ").Append(JsonVersion.ToString(CultureInfo.InvariantCulture)).Append(",\n  \"routes\": [");
            for (int r = 0; r < routes.Count; r++)
            {
                TramRoute route = routes[r];
                sb.Append(r == 0 ? "\n" : ",\n").Append("    {\n");
                sb.Append("      \"ways\": [");
                for (int i = 0; i < route.m_WayIds.Length; i++)
                {
                    sb.Append(i == 0 ? "" : ", ").Append(route.m_WayIds[i].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append("],\n      \"points\": [");
                for (int i = 0; i < route.m_Points.Length; i++)
                {
                    sb.Append(i == 0 ? "" : ", ").Append('[').Append(N(route.m_Points[i].X)).Append(", ").Append(N(route.m_Points[i].Y)).Append(']');
                }
                sb.Append("],\n      \"speeds\": [");
                for (int i = 0; i < route.m_SegmentSpeed.Length; i++)
                {
                    sb.Append(i == 0 ? "" : ", ").Append(N(route.m_SegmentSpeed[i]));
                }
                sb.Append("],\n      \"crossings\": [");
                for (int i = 0; i < route.m_CrossingArcs.Length; i++)
                {
                    sb.Append(i == 0 ? "" : ", ").Append(N(route.m_CrossingArcs[i]));
                }
                sb.Append("]\n    }");
            }
            sb.Append(routes.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");
            return sb.ToString();
        }

        private static double D(JToken t)
        {
            if (t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer)) { return (double)t; }
            throw new FormatException("tram network: a number was expected");
        }

        private static long L(JToken t)
        {
            if (t != null && t.Type == JTokenType.Integer) { return (long)t; }
            throw new FormatException("tram network: an integer was expected");
        }

        private static JArray Array(JToken route, string key)
        {
            if (route[key] is JArray a) { return a; }
            throw new FormatException("tram network: \"" + key + "\" is missing");
        }

        /// <summary>Reads the JSON written by <see cref="ToJson"/>. Throws <see cref="FormatException"/> on a wrong version or shape.</summary>
        public static List<TramRoute> FromJson(string json)
        {
            JObject root;
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                root = JObject.Load(reader);
            }
            int version = (int?)root["version"] ?? -1;
            if (version != JsonVersion)
            {
                throw new FormatException("Unsupported tram network version " + version);
            }
            var result = new List<TramRoute>();
            if (!(root["routes"] is JArray routes))
            {
                throw new FormatException("tram network: \"routes\" is missing");
            }
            foreach (JToken t in routes)
            {
                var points = new List<MapPoint>();
                foreach (JToken p in Array(t, "points"))
                {
                    if (!(p is JArray xy) || xy.Count < 2)
                    {
                        throw new FormatException("tram network: a point needs x and y");
                    }
                    points.Add(new MapPoint(D(xy[0]), D(xy[1])));
                }
                var speeds = new List<double>();
                foreach (JToken s in Array(t, "speeds")) { speeds.Add(D(s)); }
                var crossings = new List<double>();
                foreach (JToken c in Array(t, "crossings")) { crossings.Add(D(c)); }
                var ways = new List<long>();
                foreach (JToken w in Array(t, "ways")) { ways.Add(L(w)); }
                try
                {
                    result.Add(new TramRoute(points, speeds, crossings, ways));
                }
                catch (ArgumentException e)
                {
                    throw new FormatException("tram network: " + e.Message);
                }
            }
            return result;
        }
    }
}
