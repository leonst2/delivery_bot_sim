using System;
using System.Collections.Generic;

namespace DeliveryBot.Mission
{
    /// <summary>
    /// Minimal record of a finished mission (#53). A plain class with public fields so JsonUtility can serialize it
    /// and #55 can extend it with more metrics.
    /// </summary>
    [Serializable]
    public class MissionResult
    {
        public MissionOutcome Outcome;
        public string SpawnId;
        public string GoalId;
        public string Scenario;
        public uint Seed;

        /// <summary>Sim seconds from the start of the mission to its end.</summary>
        public double SimDuration;

        /// <summary>Ground-truth distance to the goal at the end, metres.</summary>
        public float FinalDistanceToGoal;

        // Run statistics (#55). New fields use snake_case so the JSON keys match delivery_bot_core#23
        // (run_metrics.schema.json) where a metric overlaps; the fields above keep their PascalCase.
        // All values are finite (JSON-safe): a has_* flag says whether a value group carries data, and it is
        // 0 otherwise. Distances in metres, speeds in m/s, angles in radians, map frame (ROS FLU).

        /// <summary>Distance driven along the ground-truth trajectory, metres (core: path.driven_m).</summary>
        public float driven_m;

        /// <summary>Straight-line distance from the start pose to the final pose, metres.</summary>
        public float straight_m;

        /// <summary>Path efficiency straight_m / driven_m, 0 when nothing was driven. At most about 1.</summary>
        public float path_efficiency;

        /// <summary>Mean speed over the mission (driven_m / sim duration), m/s.</summary>
        public float avg_speed_mps;

        /// <summary>Maximum ground-truth speed, m/s.</summary>
        public float max_speed_mps;

        /// <summary>Real (wall-clock) seconds from the start of the mission to its end.</summary>
        public double wall_duration_s;

        /// <summary>Collisions after merging events that belong to one contact (core: collisions.count).</summary>
        public int collisions;

        /// <summary>Raw collision events before merging.</summary>
        public int collision_events;

        /// <summary>Largest collision impulse seen, N*s.</summary>
        public float max_collision_impulse;

        /// <summary>Minimum clearance to a dynamic obstacle, metres, negative = overlap (core: clearance.dynamic_min_m).
        /// Only valid while has_clearance_data is true.</summary>
        public float dynamic_min_m;

        public bool has_clearance_data;

        // Grid-step counters from /grid_step/state (core: steps, replans, yields). Only valid while has_grid_data.
        public int steps;
        public int replans;
        public int yields;
        public bool has_grid_data;

        // Localization error of /odom + map->odom against ground truth (core: localization.*). Only valid while
        // has_localization_data; localization_count is the number of samples.
        public int localization_count;
        public float mean_position_error_m;
        public float max_position_error_m;
        public float mean_yaw_error_rad;
        public float max_yaw_error_rad;
        public bool has_localization_data;

        // Zone violations against /map/zones (#109), measured from ground truth. zone_outside_* counts the time and
        // ground-truth distance with any footprint cell on a zone code that is neither 0 (no data) nor allowed;
        // zone_excursions counts the transitions into that state (a start outside counts 1). zone_centre_outside_* uses
        // only the footprint centre. zone_unknown_s is the time without a usable centre code (no window, centre outside
        // the window or code 0). Only valid while has_zone_data (a centre code other than 0 was seen).
        public float zone_outside_s;
        public float zone_outside_m;
        public int zone_excursions;
        public float zone_centre_outside_s;
        public float zone_centre_outside_m;
        public float zone_unknown_s;
        public bool has_zone_data;

        /// <summary>Ground-truth base_link positions in the map frame, thinned out by the recorder.</summary>
        public List<TrajectoryPoint> trajectory = new List<TrajectoryPoint>();
    }

    /// <summary>One map-frame trajectory point (ROS FLU, metres) of a <see cref="MissionResult"/>.</summary>
    [Serializable]
    public struct TrajectoryPoint
    {
        public float x;
        public float y;

        public TrajectoryPoint(float x, float y)
        {
            this.x = x;
            this.y = y;
        }
    }
}
