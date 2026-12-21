using System;

namespace DeliveryBot.Trams
{
    /// <summary>State carried between <see cref="TramMotion.Step"/> calls.</summary>
    public readonly struct TramMotionState
    {
        /// <summary>Speed along the route, m/s, never negative.</summary>
        public readonly double Speed;

        /// <summary>Seconds the track has been clear since the tram was held (0 while blocked or not held).</summary>
        public readonly double ClearTime;

        /// <summary>True from the standstill for a blocker until the track has been clear for <see cref="TramMotion.HoldAfterClear"/>.</summary>
        public readonly bool Held;

        /// <summary>True while the tram is braking for or holding at a blocker.</summary>
        public readonly bool Stopping;

        public TramMotionState(double speed, double clearTime, bool held, bool stopping)
        {
            Speed = speed;
            ClearTime = clearTime;
            Held = held;
            Stopping = stopping;
        }
    }

    /// <summary>
    /// One step of the tram speed controller. Follows the segment limit, anticipates lower limits ahead with the
    /// service brake, stops at least <see cref="Margin"/> before a blocker (emergency rate when the service brake
    /// cannot make it) and drives on once the track has been clear for <see cref="HoldAfterClear"/>. Pure maths,
    /// deterministic.
    /// </summary>
    public static class TramMotion
    {
        public const double Accelerate = 1.0;
        public const double ServiceBrake = 1.3;
        public const double EmergencyBrake = 2.7;
        public const double Margin = 5.0;
        public const double HoldAfterClear = 2.0;
        /// <summary>Closer than this to the margin the tram counts as arrived and does not creep on.</summary>
        public const double StopTolerance = 0.05;
        public const double EnvelopeWidth = 3.0;
        public const double SampleSpacing = 1.0;

        /// <summary>How far ahead of the head the track is watched (covers 50 km/h with the service brake and the margin).</summary>
        public const double Lookahead = 90.0;

        /// <summary>Distance needed to stop from a speed with the service brake.</summary>
        public static double ServiceStopDistance(double speed)
        {
            return speed * speed / (2.0 * ServiceBrake);
        }

        /// <param name="state">Previous state.</param>
        /// <param name="limitHere">Speed limit at the head, m/s.</param>
        /// <param name="limitAhead">Lowest limit ahead, m/s (use <paramref name="limitHere"/> when none).</param>
        /// <param name="distanceToLimitAhead">Distance from the head to that lower limit, m.</param>
        /// <param name="freeDistance">Free distance to the nearest blocker along the track, m (infinity when clear).</param>
        /// <param name="dt">Step, s.</param>
        public static TramMotionState Step(TramMotionState state, double limitHere, double limitAhead,
            double distanceToLimitAhead, double freeDistance, double dt)
        {
            double v = Math.Max(0.0, state.Speed);
            bool blocked = !double.IsPositiveInfinity(freeDistance) && !double.IsNaN(freeDistance);
            bool held = state.Held;
            double clear = state.ClearTime;

            if (blocked)
            {
                clear = 0.0;
            }
            else if (held)
            {
                clear += dt;
                if (clear >= HoldAfterClear)
                {
                    held = false;
                    clear = 0.0;
                }
            }

            // Target speed from the limits and the blocker.
            double target = Math.Max(0.0, limitHere);
            if (limitAhead < limitHere)
            {
                double allowed = Math.Sqrt(Math.Max(0.0, limitAhead * limitAhead
                    + 2.0 * ServiceBrake * Math.Max(0.0, distanceToLimitAhead)));
                target = Math.Min(target, allowed);
            }
            double room = freeDistance - Margin;
            if (blocked)
            {
                target = Math.Min(target, room > StopTolerance ? Math.Sqrt(2.0 * ServiceBrake * room) : 0.0);
            }
            if (held)
            {
                target = 0.0;
            }

            double next;
            if (v > target)
            {
                double decel = ServiceBrake;
                if (blocked)
                {
                    if (room <= 0.0)
                    {
                        decel = EmergencyBrake;
                    }
                    else if (v * v > 2.0 * ServiceBrake * room)
                    {
                        decel = Math.Min(EmergencyBrake, v * v / (2.0 * room));
                    }
                }
                next = Math.Max(0.0, v - decel * dt);
            }
            else
            {
                next = Math.Min(target, v + Accelerate * dt);
            }

            if (blocked && next <= 0.0)
            {
                held = true;
            }
            return new TramMotionState(next, clear, held, blocked || held);
        }
    }
}
