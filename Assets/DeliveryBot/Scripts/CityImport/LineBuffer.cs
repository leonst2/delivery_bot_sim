using System;
using System.Collections.Generic;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// Polyline operations in map coordinates (doubles, metres): cleaning, offsetting, buffering to a polygon,
    /// clipping to a rectangle and trimming. Pure and deterministic. "Left" is the left of the travel direction in
    /// the map frame (x east, y north).
    /// </summary>
    public static class LineBuffer
    {
        /// <summary>Outer corners sharper than this (mitre length / half width) are bevelled instead of mitred.</summary>
        public const double DefaultMitreLimit = 2.0;

        /// <summary>Consecutive points closer than this (1 cm) are merged by <see cref="Clean"/>.</summary>
        public const double MinPointDistance = 0.01;

        public static double Distance(MapPoint a, MapPoint b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public static double Length(IReadOnlyList<MapPoint> line)
        {
            double sum = 0;
            for (int i = 1; i < line.Count; i++) { sum += Distance(line[i - 1], line[i]); }
            return sum;
        }

        /// <summary>Copy without consecutive points closer than <see cref="MinPointDistance"/>.</summary>
        public static List<MapPoint> Clean(IReadOnlyList<MapPoint> line)
        {
            var result = new List<MapPoint>(line.Count);
            foreach (MapPoint p in line)
            {
                if (result.Count == 0 || Distance(result[result.Count - 1], p) >= MinPointDistance)
                {
                    result.Add(p);
                }
            }
            return result;
        }

        private struct Dir
        {
            public double X, Y, Len;
        }

        private static Dir[] Directions(List<MapPoint> p)
        {
            var dirs = new Dir[p.Count - 1];
            for (int i = 0; i < dirs.Length; i++)
            {
                double dx = p[i + 1].X - p[i].X;
                double dy = p[i + 1].Y - p[i].Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                dirs[i] = new Dir { X = dx / len, Y = dy / len, Len = len };
            }
            return dirs;
        }

        /// <summary>
        /// One side of a polyline at signed distance <paramref name="h"/> (positive = left). Straight and outer
        /// corners get the mitre point (outer corners sharper than <paramref name="mitreLimit"/> are bevelled with two
        /// points). Inner corners get the mitre point, or, when the offset is longer than the shorter adjacent segment,
        /// either the path through the centre point (<paramref name="throughCentre"/>, used by <see cref="Buffer"/>:
        /// the result stays inside the stroke) or the mitre point clamped to the segment length.
        /// </summary>
        private static List<MapPoint> OffsetSide(List<MapPoint> p, double h, double mitreLimit, bool throughCentre)
        {
            Dir[] d = Directions(p);
            var result = new List<MapPoint>(p.Count + 4);
            result.Add(new MapPoint(p[0].X - d[0].Y * h, p[0].Y + d[0].X * h));
            for (int i = 1; i < p.Count - 1; i++)
            {
                Dir d0 = d[i - 1];
                Dir d1 = d[i];
                double cross = d0.X * d1.Y - d0.Y * d1.X;
                double dot = d0.X * d1.X + d0.Y * d1.Y;
                double n0x = -d0.Y, n0y = d0.X, n1x = -d1.Y, n1y = d1.X;
                double denom = 1.0 + dot;
                bool inner = h * cross > 1e-12;
                MapPoint c = p[i];
                if (denom < 1e-6)
                {
                    // U-turn: no mitre exists.
                    if (inner && throughCentre)
                    {
                        result.Add(new MapPoint(c.X + n0x * h, c.Y + n0y * h));
                        result.Add(c);
                        result.Add(new MapPoint(c.X + n1x * h, c.Y + n1y * h));
                    }
                    else
                    {
                        result.Add(new MapPoint(c.X + n0x * h, c.Y + n0y * h));
                        result.Add(new MapPoint(c.X + n1x * h, c.Y + n1y * h));
                    }
                    continue;
                }
                double mx = h * (n0x + n1x) / denom;
                double my = h * (n0y + n1y) / denom;
                if (inner)
                {
                    double foot = Math.Abs(h) * Math.Sqrt((1.0 - dot) / denom);
                    double limit = Math.Min(d0.Len, d1.Len);
                    if (foot <= limit)
                    {
                        result.Add(new MapPoint(c.X + mx, c.Y + my));
                    }
                    else if (throughCentre)
                    {
                        result.Add(new MapPoint(c.X + n0x * h, c.Y + n0y * h));
                        result.Add(c);
                        result.Add(new MapPoint(c.X + n1x * h, c.Y + n1y * h));
                    }
                    else
                    {
                        double s = limit / foot;
                        result.Add(new MapPoint(c.X + mx * s, c.Y + my * s));
                    }
                }
                else
                {
                    double mitreScale = Math.Sqrt(2.0 / denom);
                    if (mitreScale <= mitreLimit)
                    {
                        result.Add(new MapPoint(c.X + mx, c.Y + my));
                    }
                    else
                    {
                        result.Add(new MapPoint(c.X + n0x * h, c.Y + n0y * h));
                        result.Add(new MapPoint(c.X + n1x * h, c.Y + n1y * h));
                    }
                }
            }
            Dir last = d[d.Length - 1];
            MapPoint e = p[p.Count - 1];
            result.Add(new MapPoint(e.X - last.Y * h, e.Y + last.X * h));
            return result;
        }

        /// <summary>
        /// The polyline shifted sideways by <paramref name="distance"/> (positive = left, negative = right), as a
        /// new polyline. Corners are mitred (limit <paramref name="mitreLimit"/>). Null for fewer than two distinct points.
        /// </summary>
        public static List<MapPoint> Offset(IReadOnlyList<MapPoint> line, double distance, double mitreLimit = DefaultMitreLimit)
        {
            List<MapPoint> p = Clean(line);
            if (p.Count < 2)
            {
                return null;
            }
            return OffsetSide(p, distance, mitreLimit, false);
        }

        /// <summary>
        /// The polyline widened to <paramref name="width"/> metres as one closed ring (counter-clockwise, first point
        /// not repeated) with flat ends. Outer corners are mitred up to <paramref name="mitreLimit"/> and bevelled
        /// beyond it; inner corners that are too tight for the segment lengths go through the centre line, so the
        /// ring stays inside the stroke (it may still touch itself on tight loops: use <see cref="BufferPieces"/> then).
        /// With <paramref name="innerThroughCentre"/> false such inner corners get a clamped mitre point instead, which keeps
        /// the ring simple in practice but can leave a small notch (used for water, whose outline must be simple).
        /// Null for fewer than two distinct points or a non-positive width.
        /// </summary>
        public static List<MapPoint> Buffer(IReadOnlyList<MapPoint> line, double width, double mitreLimit = DefaultMitreLimit,
            bool innerThroughCentre = true)
        {
            List<MapPoint> p = Clean(line);
            if (p.Count < 2 || width <= 0)
            {
                return null;
            }
            double h = width * 0.5;
            List<MapPoint> right = OffsetSide(p, -h, mitreLimit, innerThroughCentre);
            List<MapPoint> left = OffsetSide(p, h, mitreLimit, innerThroughCentre);
            left.Reverse();
            right.AddRange(left);
            if (MapRing.ComputeSignedArea(right) < 0)
            {
                right.Reverse();
            }
            return right;
        }

        /// <summary>
        /// The same stroke as convex counter-clockwise pieces (one quad per segment plus one bevel wedge per
        /// corner). Always valid, may overlap on the inner side of corners. Fallback for <see cref="Buffer"/>
        /// when the ring cannot be triangulated; null for fewer than two distinct points or a non-positive width.
        /// </summary>
        public static List<List<MapPoint>> BufferPieces(IReadOnlyList<MapPoint> line, double width)
        {
            List<MapPoint> p = Clean(line);
            if (p.Count < 2 || width <= 0)
            {
                return null;
            }
            double h = width * 0.5;
            Dir[] d = Directions(p);
            var pieces = new List<List<MapPoint>>();
            for (int i = 0; i < d.Length; i++)
            {
                double nx = -d[i].Y * h, ny = d[i].X * h;
                pieces.Add(new List<MapPoint>
                {
                    new MapPoint(p[i].X - nx, p[i].Y - ny),
                    new MapPoint(p[i + 1].X - nx, p[i + 1].Y - ny),
                    new MapPoint(p[i + 1].X + nx, p[i + 1].Y + ny),
                    new MapPoint(p[i].X + nx, p[i].Y + ny),
                });
            }
            for (int i = 1; i < p.Count - 1; i++)
            {
                double cross = d[i - 1].X * d[i].Y - d[i - 1].Y * d[i].X;
                // Outer side: right of a left turn, left of a right turn.
                double side = cross > 0 ? -h : h;
                MapPoint c = p[i];
                var wedge = new List<MapPoint>
                {
                    c,
                    new MapPoint(c.X - d[i - 1].Y * side, c.Y + d[i - 1].X * side),
                    new MapPoint(c.X - d[i].Y * side, c.Y + d[i].X * side),
                };
                if (MapRing.ComputeSignedArea(wedge) < 0)
                {
                    wedge.Reverse();
                }
                pieces.Add(wedge);
            }
            return pieces;
        }

        /// <summary>
        /// The parts of a polyline inside a rectangle (border included). Each part has at least two points; a line
        /// leaving and re-entering gives several parts. Input order is kept.
        /// </summary>
        public static List<List<MapPoint>> ClipPolyline(IReadOnlyList<MapPoint> line, MapRect rect)
        {
            var parts = new List<List<MapPoint>>();
            List<MapPoint> current = null;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                MapPoint a = line[i];
                MapPoint b = line[i + 1];
                if (!PolygonClip.ClipSegment(a, b, rect, out double t0, out double t1))
                {
                    Flush(parts, ref current);
                    continue;
                }
                MapPoint pa = Lerp(a, b, t0);
                MapPoint pb = Lerp(a, b, t1);
                if (current == null || t0 > 0)
                {
                    Flush(parts, ref current);
                    current = new List<MapPoint> { pa };
                }
                current.Add(pb);
                if (t1 < 1)
                {
                    Flush(parts, ref current);
                }
            }
            Flush(parts, ref current);
            return parts;
        }

        private static void Flush(List<List<MapPoint>> parts, ref List<MapPoint> current)
        {
            if (current != null && current.Count >= 2 && Length(current) > 1e-6)
            {
                parts.Add(current);
            }
            current = null;
        }

        private static MapPoint Lerp(MapPoint a, MapPoint b, double t)
        {
            return t <= 0 ? a : t >= 1 ? b : new MapPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        /// <summary>The part between two arc lengths from the start (clamped to the line).</summary>
        public static List<MapPoint> SubLine(IReadOnlyList<MapPoint> line, double from, double to)
        {
            var result = new List<MapPoint>();
            double acc = 0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                MapPoint a = line[i];
                MapPoint b = line[i + 1];
                double len = Distance(a, b);
                double s0 = acc;
                double s1 = acc + len;
                acc = s1;
                if (len <= 0 || s1 <= from || s0 >= to)
                {
                    continue;
                }
                double t0 = Math.Max(0, (from - s0) / len);
                double t1 = Math.Min(1, (to - s0) / len);
                MapPoint pa = Lerp(a, b, t0);
                MapPoint pb = Lerp(a, b, t1);
                if (result.Count == 0)
                {
                    result.Add(pa);
                }
                result.Add(pb);
            }
            return result;
        }

        /// <summary>Removes <paramref name="startDist"/> and <paramref name="endDist"/> metres from the ends. Null if less than 5 cm remains.</summary>
        public static List<MapPoint> Trim(IReadOnlyList<MapPoint> line, double startDist, double endDist)
        {
            double total = Length(line);
            if (total - startDist - endDist < 0.05)
            {
                return null;
            }
            List<MapPoint> result = SubLine(line, Math.Max(0, startDist), total - Math.Max(0, endDist));
            return result.Count >= 2 ? result : null;
        }

        /// <summary>Points every <paramref name="step"/> metres along a line, including both ends.</summary>
        public static List<MapPoint> Sample(IReadOnlyList<MapPoint> line, double step)
        {
            var result = new List<MapPoint>();
            if (line.Count == 0)
            {
                return result;
            }
            result.Add(line[0]);
            double next = step;
            double acc = 0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double len = Distance(line[i], line[i + 1]);
                while (len > 0 && next <= acc + len)
                {
                    result.Add(Lerp(line[i], line[i + 1], (next - acc) / len));
                    next += step;
                }
                acc += len;
            }
            MapPoint last = line[line.Count - 1];
            if (Distance(result[result.Count - 1], last) > 1e-6)
            {
                result.Add(last);
            }
            return result;
        }
    }
}
