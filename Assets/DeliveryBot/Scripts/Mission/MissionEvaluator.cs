using System;
using UnityEngine;

namespace DeliveryBot.Mission
{
    /// <summary>Outcome of a mission as seen by <see cref="MissionEvaluator"/>.</summary>
    public enum MissionStatus
    {
        Idle,
        Running,
        Reached,
        TimedOut,
    }

    /// <summary>
    /// Decides whether a mission is still running, reached its goal or timed out (#53). It is fed one ground-truth
    /// sample per physics step (sim time and planar position in the map frame, metres). The goal counts as reached
    /// when the robot is within <see cref="GoalTolerance"/> of it and has been at rest for <see cref="RestTime"/>.
    /// "At rest" comes from the position change between two consecutive samples divided by their time difference,
    /// never from a reported velocity. The timeout counts sim seconds from the first sample after
    /// <see cref="Start"/>. Reached wins over a timeout on the same sample. Deterministic: no randomness, no wall clock.
    /// </summary>
    public class MissionEvaluator
    {
        public const float DefaultGoalTolerance = 0.5f; // m
        public const float DefaultRestSpeed = 0.05f;    // m/s
        public const float DefaultRestTime = 0.5f;      // s
        public const float DefaultTimeout = 300f;       // s

        public float GoalTolerance = DefaultGoalTolerance;
        public float RestSpeed = DefaultRestSpeed;
        public float RestTime = DefaultRestTime;
        public float Timeout = DefaultTimeout;

        Vector2 m_Goal;
        double m_StartTime;
        double m_LastTime;
        Vector2 m_LastPosition;
        bool m_HasSample;
        double m_RestStart;
        bool m_Resting;

        public MissionStatus Status { get; private set; } = MissionStatus.Idle;
        public Vector2 Goal => m_Goal;

        /// <summary>Distance to the goal at the latest sample, metres. +Infinity before the first sample.</summary>
        public float DistanceToGoal { get; private set; } = float.PositiveInfinity;

        /// <summary>Sim seconds since the first sample after <see cref="Start"/>. 0 before it.</summary>
        public double Elapsed { get; private set; }

        /// <summary>Speed from the last two samples, m/s. 0 until there are two.</summary>
        public float Speed { get; private set; }

        /// <summary>Sim seconds the robot has been continuously at rest (0 if it is moving).</summary>
        public double RestDuration { get; private set; }

        /// <summary>Begins a mission towards <paramref name="goal"/> (map frame, metres) and clears all state.</summary>
        public void Start(Vector2 goal)
        {
            m_Goal = goal;
            m_HasSample = false;
            m_Resting = false;
            m_StartTime = 0.0;
            m_LastTime = 0.0;
            m_LastPosition = Vector2.zero;
            m_RestStart = 0.0;
            Elapsed = 0.0;
            Speed = 0f;
            RestDuration = 0.0;
            DistanceToGoal = float.PositiveInfinity;
            Status = MissionStatus.Running;
        }

        /// <summary>Back to <see cref="MissionStatus.Idle"/>; samples are ignored until the next <see cref="Start"/>.</summary>
        public void Cancel() => Status = MissionStatus.Idle;

        /// <summary>
        /// Feeds one sample. <paramref name="time"/> is sim seconds (must not decrease), <paramref name="position"/> the
        /// planar ground-truth position in the map frame. Returns the status after this sample. Once Reached or
        /// TimedOut the status stays until the next <see cref="Start"/>.
        /// </summary>
        public MissionStatus Sample(double time, Vector2 position)
        {
            if (Status != MissionStatus.Running) return Status;

            DistanceToGoal = Vector2.Distance(position, m_Goal);

            if (!m_HasSample)
            {
                m_HasSample = true;
                m_StartTime = time;
                m_RestStart = time;
            }
            else
            {
                double dt = time - m_LastTime;
                if (dt > 0.0)
                {
                    Speed = (float)((position - m_LastPosition).magnitude / dt);
                    if (Speed < RestSpeed)
                    {
                        if (!m_Resting)
                        {
                            m_Resting = true;
                            m_RestStart = m_LastTime;
                        }
                    }
                    else
                    {
                        m_Resting = false;
                    }
                }
            }

            m_LastTime = time;
            m_LastPosition = position;
            Elapsed = time - m_StartTime;
            RestDuration = m_Resting ? time - m_RestStart : 0.0;

            if (DistanceToGoal <= GoalTolerance && m_Resting && RestDuration >= RestTime)
                Status = MissionStatus.Reached;
            else if (Elapsed >= Timeout)
                Status = MissionStatus.TimedOut;
            return Status;
        }
    }
}
