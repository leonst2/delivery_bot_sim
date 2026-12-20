using System.Collections.Generic;
using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>Trajectory, start and goal mapped into the normalised 0..1 rectangle (origin bottom-left, +x right, +y up).</summary>
    public struct TraceLayout
    {
        /// <summary>Trajectory points in order. Empty when the trajectory is empty.</summary>
        public List<Vector2> points;

        /// <summary>Start of the run (first trajectory point, or the goal when there is no trajectory).</summary>
        public Vector2 start;

        /// <summary>Goal position.</summary>
        public Vector2 goal;

        /// <summary>Start of the straight start-goal line.</summary>
        public Vector2 LineStart => start;

        /// <summary>End of the straight start-goal line.</summary>
        public Vector2 LineEnd => goal;
    }

    /// <summary>
    /// Pure helper that maps map-frame trajectory data into a normalised rectangle for the result panel graphic.
    /// No scene access. Degenerate input never produces NaN or Infinity.
    /// </summary>
    public static class MissionTraceGeometry
    {
        /// <summary>Window size in m used when a given size is zero, negative or not finite.</summary>
        public const float FallbackSize = 1f;

        /// <summary>Smallest content extent in m for fit-to-content, so a single point still gets a window.</summary>
        public const float MinContentSize = 1f;

        /// <summary>Maps into a given map window (min corner and size in m, map frame).</summary>
        public static TraceLayout MapToWindow(IReadOnlyList<TrajectoryPoint> trajectory, Vector2 goal,
            float minX, float minY, float sizeX, float sizeY)
        {
            goal = Sanitize(goal);
            Vector2 min = new Vector2(Finite(minX), Finite(minY));
            Vector2 size = new Vector2(ValidSize(sizeX), ValidSize(sizeY));
            return Build(trajectory, goal, min, size);
        }

        /// <summary>
        /// Fits trajectory, start and goal into the rectangle with a margin (fraction of the larger content extent
        /// on each side) and keeps the aspect ratio by letterboxing. <paramref name="aspect"/> is the target
        /// rectangle's width / height (values that are not positive and finite count as 1).
        /// </summary>
        public static TraceLayout FitToContent(IReadOnlyList<TrajectoryPoint> trajectory, Vector2 goal,
            float margin, float aspect)
        {
            return FitToContent(trajectory, new[] { goal }, margin, aspect);
        }

        /// <summary>
        /// Like the single-goal overload, but covers all <paramref name="targets"/>. The layout's goal is the last
        /// target (the last trajectory point, or the origin, when the list is empty).
        /// </summary>
        public static TraceLayout FitToContent(IReadOnlyList<TrajectoryPoint> trajectory,
            IReadOnlyList<Vector2> targets, float margin, float aspect)
        {
            Vector2 goal = LastTarget(trajectory, targets);
            if (!(aspect > 0f) || float.IsInfinity(aspect) || float.IsNaN(aspect))
            {
                aspect = 1f;
            }
            if (!(margin >= 0f) || float.IsInfinity(margin))
            {
                margin = 0f;
            }

            ContentBounds(trajectory, targets, out Vector2 lo, out Vector2 hi);
            Vector2 extent = new Vector2(Mathf.Max(hi.x - lo.x, MinContentSize), Mathf.Max(hi.y - lo.y, MinContentSize));
            Vector2 centre = 0.5f * (lo + hi);
            float pad = margin * Mathf.Max(extent.x, extent.y);
            float w = extent.x + 2f * pad;
            float h = extent.y + 2f * pad;

            // Grow the shorter side so the window has the target aspect ratio.
            if (w / h < aspect)
            {
                w = h * aspect;
            }
            else
            {
                h = w / aspect;
            }

            Vector2 size = new Vector2(ValidSize(w), ValidSize(h));
            Vector2 min = centre - 0.5f * size;
            return Build(trajectory, goal, min, size);
        }

        /// <summary>
        /// Square map window around trajectory and goal: the larger content extent plus a margin fraction on each
        /// side, at least <paramref name="minSide"/> m, centred on the content. Returns the min corner and side in m.
        /// </summary>
        public static void SquareWindow(IReadOnlyList<TrajectoryPoint> trajectory, Vector2 goal, float margin,
            float minSide, out Vector2 min, out float side)
        {
            SquareWindow(trajectory, new[] { goal }, margin, minSide, out min, out side);
        }

        /// <summary>
        /// Square map window around the trajectory and all <paramref name="targets"/>, same rule as the single-goal
        /// overload. An empty or null list counts like a missing goal: only the trajectory is covered.
        /// </summary>
        public static void SquareWindow(IReadOnlyList<TrajectoryPoint> trajectory, IReadOnlyList<Vector2> targets,
            float margin, float minSide, out Vector2 min, out float side)
        {
            if (!(margin >= 0f) || float.IsInfinity(margin))
            {
                margin = 0f;
            }
            ContentBounds(trajectory, targets, out Vector2 lo, out Vector2 hi);
            float extent = Mathf.Max(Mathf.Max(hi.x - lo.x, hi.y - lo.y), MinContentSize);
            float floor = minSide > 0f && !float.IsInfinity(minSide) ? minSide : MinContentSize;
            side = ValidSize(Mathf.Max(extent * (1f + 2f * margin), floor));
            min = 0.5f * (lo + hi) - new Vector2(0.5f * side, 0.5f * side);
        }

        private static void ContentBounds(IReadOnlyList<TrajectoryPoint> trajectory, IReadOnlyList<Vector2> targets,
            out Vector2 lo, out Vector2 hi)
        {
            bool any = false;
            lo = Vector2.zero;
            hi = Vector2.zero;
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    Include(Sanitize(targets[i]), ref any, ref lo, ref hi);
                }
            }
            if (trajectory != null)
            {
                for (int i = 0; i < trajectory.Count; i++)
                {
                    Include(Sanitize(new Vector2(trajectory[i].x, trajectory[i].y)), ref any, ref lo, ref hi);
                }
            }
        }

        private static void Include(Vector2 p, ref bool any, ref Vector2 lo, ref Vector2 hi)
        {
            if (!any)
            {
                lo = p;
                hi = p;
                any = true;
                return;
            }
            lo = Vector2.Min(lo, p);
            hi = Vector2.Max(hi, p);
        }

        private static Vector2 LastTarget(IReadOnlyList<TrajectoryPoint> trajectory, IReadOnlyList<Vector2> targets)
        {
            if (targets != null && targets.Count > 0)
            {
                return Sanitize(targets[targets.Count - 1]);
            }
            if (trajectory != null && trajectory.Count > 0)
            {
                TrajectoryPoint t = trajectory[trajectory.Count - 1];
                return Sanitize(new Vector2(t.x, t.y));
            }
            return Vector2.zero;
        }

        /// <summary>Maps one map-frame point into the window. The result may lie outside 0..1 when the point is outside.</summary>
        public static Vector2 ToNormalized(Vector2 point, Vector2 min, Vector2 size)
        {
            point = Sanitize(point);
            return new Vector2((point.x - min.x) / ValidSize(size.x), (point.y - min.y) / ValidSize(size.y));
        }

        private static TraceLayout Build(IReadOnlyList<TrajectoryPoint> trajectory, Vector2 goal, Vector2 min,
            Vector2 size)
        {
            TraceLayout layout = new TraceLayout { points = new List<Vector2>() };
            Vector2 goalN = ToNormalized(goal, min, size);
            layout.goal = goalN;
            layout.start = goalN;
            if (trajectory != null)
            {
                for (int i = 0; i < trajectory.Count; i++)
                {
                    layout.points.Add(ToNormalized(new Vector2(trajectory[i].x, trajectory[i].y), min, size));
                }
                if (layout.points.Count > 0)
                {
                    layout.start = layout.points[0];
                }
            }
            return layout;
        }

        private static float ValidSize(float s)
        {
            return s > 0f && !float.IsInfinity(s) ? s : FallbackSize;
        }

        private static float Finite(float v)
        {
            return float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;
        }

        private static Vector2 Sanitize(Vector2 v)
        {
            return new Vector2(Finite(v.x), Finite(v.y));
        }
    }
}
