using System;
using System.Collections.Generic;

namespace DeliveryBot.Trams
{
    /// <summary>One tram departure: the route index and the simulation time (s) it enters the route.</summary>
    public readonly struct TramDeparture
    {
        public readonly int Route;
        public readonly double Time;

        public TramDeparture(int route, double time)
        {
            Route = route;
            Time = time;
        }
    }

    /// <summary>
    /// Departure times per route: the first departure of route r is <c>draw[r] * headway</c> (one uniform draw in
    /// [0, 1) per route, in route order, supplied by the caller), then one every headway. Pure and deterministic.
    /// </summary>
    public sealed class TramSchedule
    {
        private readonly double[] m_Offsets;

        public double Headway { get; }

        public int RouteCount => m_Offsets.Length;

        public TramSchedule(IReadOnlyList<double> draws, double headway)
        {
            if (!(headway > 0))
            {
                throw new ArgumentOutOfRangeException(nameof(headway), "The headway must be positive.");
            }
            Headway = headway;
            int n = draws == null ? 0 : draws.Count;
            m_Offsets = new double[n];
            for (int i = 0; i < n; i++)
            {
                double d = draws[i];
                m_Offsets[i] = Math.Min(Math.Max(d, 0.0), 1.0 - 1e-12) * headway;
            }
        }

        /// <summary>First departure of a route, in [0, headway).</summary>
        public double FirstDeparture(int route)
        {
            return m_Offsets[route];
        }

        /// <summary>
        /// Appends the departures with <c>from &lt;= time &lt; to</c>, ordered by time and then by route.
        /// The list is not cleared.
        /// </summary>
        public void Departures(double from, double to, List<TramDeparture> into)
        {
            int start = into.Count;
            for (int r = 0; r < m_Offsets.Length; r++)
            {
                double off = m_Offsets[r];
                long k = (long)Math.Ceiling((from - off) / Headway);
                if (k < 0) { k = 0; }
                // Each time is off + k * Headway (no running sum), so a departure on a window boundary lands in
                // exactly one of two consecutive windows. Step k back/forward to correct the division's rounding.
                while (k > 0 && off + (k - 1) * Headway >= from) { k--; }
                while (off + k * Headway < from) { k++; }
                for (double t = off + k * Headway; t < to; t = off + (++k) * Headway)
                {
                    into.Add(new TramDeparture(r, t));
                }
            }
            if (into.Count - start > 1)
            {
                into.Sort(start, into.Count - start, s_Order);
            }
        }

        private sealed class OrderByTime : IComparer<TramDeparture>
        {
            public int Compare(TramDeparture a, TramDeparture b)
            {
                int c = a.Time.CompareTo(b.Time);
                return c != 0 ? c : a.Route.CompareTo(b.Route);
            }
        }

        private static readonly IComparer<TramDeparture> s_Order = new OrderByTime();
    }
}
