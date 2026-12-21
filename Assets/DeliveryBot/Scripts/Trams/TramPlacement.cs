using System;
using System.Collections.Generic;
using DeliveryBot.CityImport;

namespace DeliveryBot.Trams
{
    /// <summary>Pose of one tram module in map metres; <see cref="Yaw"/> is the heading in radians (atan2(y, x)).</summary>
    public readonly struct ModulePose
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Yaw;

        public ModulePose(double x, double y, double yaw)
        {
            X = x;
            Y = y;
            Yaw = yaw;
        }
    }

    /// <summary>
    /// Places the tram modules on a route from the arc position of the head. Each module has a front and a rear
    /// bogie on the route polyline (extended straight before the start and after the end); the module sits between
    /// them. Pure maths.
    /// </summary>
    public static class TramPlacement
    {
        public const int ModuleCount = 5;
        public const double ModuleLength = 8.0;
        public const double TramLength = ModuleCount * ModuleLength;

        /// <summary>Arc of the front bogie of a module (module 0 is the head).</summary>
        public static double FrontArc(double headArc, int module)
        {
            return headArc - module * ModuleLength;
        }

        /// <summary>Arc of the rear bogie of a module.</summary>
        public static double RearArc(double headArc, int module)
        {
            return headArc - (module + 1) * ModuleLength;
        }

        /// <summary>Head arc at which the whole tram has left the end of the route.</summary>
        public static double TailLeftArc(TramRoute route)
        {
            return route.Length + TramLength;
        }

        /// <summary>The point at an arc, extended straight along the first and last segment outside the route.</summary>
        public static MapPoint PointAt(TramRoute route, double arc)
        {
            int i = route.SegmentAt(arc);
            MapPoint a = route.Points[i];
            MapPoint b = route.Points[i + 1];
            double len = route.Arc[i + 1] - route.Arc[i];
            if (len <= 0)
            {
                return a;
            }
            double t = (arc - route.Arc[i]) / len;
            return new MapPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        /// <summary>Heading (radians) of the segment at an arc.</summary>
        public static double HeadingAt(TramRoute route, double arc)
        {
            int i = route.SegmentAt(arc);
            MapPoint a = route.Points[i];
            MapPoint b = route.Points[i + 1];
            return Math.Atan2(b.Y - a.Y, b.X - a.X);
        }

        /// <summary>Pose of one module for a head arc.</summary>
        public static ModulePose ModulePoseAt(TramRoute route, double headArc, int module)
        {
            double fa = FrontArc(headArc, module);
            double ra = RearArc(headArc, module);
            MapPoint f = PointAt(route, fa);
            MapPoint r = PointAt(route, ra);
            double dx = f.X - r.X;
            double dy = f.Y - r.Y;
            double yaw = dx * dx + dy * dy < 1e-12 ? HeadingAt(route, 0.5 * (fa + ra)) : Math.Atan2(dy, dx);
            return new ModulePose(0.5 * (f.X + r.X), 0.5 * (f.Y + r.Y), yaw);
        }

        /// <summary>Fills <paramref name="poses"/> (cleared first) with all module poses, head first.</summary>
        public static void ModulePoses(TramRoute route, double headArc, List<ModulePose> poses)
        {
            poses.Clear();
            for (int m = 0; m < ModuleCount; m++)
            {
                poses.Add(ModulePoseAt(route, headArc, m));
            }
        }

        /// <summary>
        /// Arcs of the track-envelope samples ahead of the head: head, head + 1 m, ... up to and including
        /// <paramref name="lookahead"/> (<see cref="TramMotion.SampleSpacing"/> apart). Appended to a cleared list.
        /// </summary>
        public static void EnvelopeArcs(double headArc, double lookahead, List<double> arcs)
        {
            arcs.Clear();
            int n = (int)Math.Floor(lookahead / TramMotion.SampleSpacing + 1e-9);
            for (int k = 0; k <= n; k++)
            {
                arcs.Add(headArc + k * TramMotion.SampleSpacing);
            }
        }
    }
}
