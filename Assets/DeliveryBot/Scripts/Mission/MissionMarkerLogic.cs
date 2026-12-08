using System;
using System.Globalization;

namespace DeliveryBot.Mission
{
    /// <summary>Which 3D mission markers are visible (#57).</summary>
    public readonly struct MarkerVisibility
    {
        public readonly bool Spawn;
        public readonly bool Goal;
        public readonly bool ToleranceRing;

        public MarkerVisibility(bool spawn, bool goal, bool toleranceRing)
        {
            Spawn = spawn;
            Goal = goal;
            ToleranceRing = toleranceRing;
        }

        public static MarkerVisibility None
        {
            get { return new MarkerVisibility(false, false, false); }
        }
    }

    /// <summary>
    /// Pure decisions for the spawn/goal markers (#57): visibility, label text and the arrival pulse. No scene access.
    /// </summary>
    public static class MissionMarkerLogic
    {
        /// <summary>Length of the arrival feedback in seconds.</summary>
        public const float PulseDuration = 0.8f;

        public const string UnknownDistanceText = "--";

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// Setup: only while the setup overlay is open and free drive is off (selection preview); spawn and goal each
        /// need a known point. Running: goal and tolerance ring, no spawn. Finished: same as Running (also while the
        /// result panel is dismissed), independent of the free-drive flag.
        /// </summary>
        public static MarkerVisibility Evaluate(MissionState state, bool setupOverlayOpen, bool freeDrive,
            bool hasSpawn, bool hasGoal)
        {
            switch (state)
            {
                case MissionState.Setup:
                    if (!setupOverlayOpen || freeDrive)
                    {
                        return MarkerVisibility.None;
                    }
                    return new MarkerVisibility(hasSpawn, hasGoal, hasGoal);
                case MissionState.Running:
                case MissionState.Finished:
                    return new MarkerVisibility(false, hasGoal, hasGoal);
                default:
                    return MarkerVisibility.None;
            }
        }

        /// <summary>"Name" and "12.3 m" on two lines; a placeholder while the distance is infinite, NaN or negative.</summary>
        public static string LabelText(string goalName, float distanceMeters)
        {
            string name = string.IsNullOrEmpty(goalName) ? "Goal" : goalName;
            string dist;
            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || distanceMeters < 0f)
            {
                dist = UnknownDistanceText;
            }
            else
            {
                dist = distanceMeters.ToString("0.0", Inv) + " m";
            }
            return name + "\n" + dist;
        }

        /// <summary>
        /// Arrival pulse: 0 before and after the pulse, rising smoothly to 1 at the middle of
        /// <see cref="PulseDuration"/> and back to 0 at its end. Use it as a scale/colour blend factor.
        /// </summary>
        public static float PulseFactor(float secondsSinceArrival)
        {
            if (float.IsNaN(secondsSinceArrival) || secondsSinceArrival <= 0f || secondsSinceArrival >= PulseDuration)
            {
                return 0f;
            }
            return (float)Math.Sin(Math.PI * secondsSinceArrival / PulseDuration);
        }
    }
}
