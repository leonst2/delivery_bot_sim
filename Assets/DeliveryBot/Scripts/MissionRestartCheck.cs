using System;
using System.Collections.Generic;
using DeliveryBot.Mission;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// Scripted check for #53 criterion 4: starts the same mission twice (first spawn, first goal, no scenario, seed 42),
    /// drives the fixed command script of <see cref="SimDeterminismProbe"/> through <c>SetCommand</c> (no stack, no
    /// keyboard), records the base_link pose on every fixed step and compares both runs bit for bit. It also compares
    /// the number of fixed steps between the start call and the Running state. Only Unity's side is covered (grid-aligned
    /// reset, scenario load, goal publish on fixed steps); the stack is not part of it. Everything runs in FixedUpdate.
    /// Play mode only, started from the context menu, never automatically.
    /// The start steps are compared from the grid-aligned reset on: the controller's grid wait depends on the fixed-time
    /// phase at the start call (run 1 starts at an arbitrary phase), so it is subtracted. The check must run without a
    /// stack publishing /drive_cmd: the gate is open while Running and those commands would mix into the script.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after MissionController, so its grid wait is computed on the step after the start call
    public class MissionRestartCheck : MonoBehaviour
    {
        const string LogTag = "[MissionRestartCheck]";
        const int StartTimeoutSteps = 2000;

        enum Phase
        {
            Idle,
            BeginRun,
            Starting,
            Recording,
        }

        class Run
        {
            public readonly List<Vector3> positions = new List<Vector3>();
            public readonly List<Quaternion> rotations = new List<Quaternion>();
            public int startToRunningSteps = -1;
            public int gridWait = -1;
            public double runningTime;
            public string endedEarly; // outcome name when the mission finished before the script ended
        }

        [SerializeField] MissionController mission;
        [SerializeField] SimControl sim;

        Phase m_Phase = Phase.Idle;
        int m_RunIndex;
        long m_Step;
        long m_StartStep;
        long m_RunningStep = -1;
        double m_RunningTime;
        bool m_Finished;
        MissionOutcome m_FinishOutcome;
        string m_Spawn;
        string m_Goal;
        string m_Scenario;
        uint m_Seed;
        Run m_Current;
        readonly Run[] m_Runs = new Run[2];
        Transform m_BaseLink;
        bool m_Subscribed;

        void OnDisable()
        {
            Unsubscribe();
            if (m_Phase != Phase.Idle)
            {
                m_Phase = Phase.Idle;
                CleanUpMission();
                Debug.LogWarning($"{LogTag} Check cancelled (component disabled).");
            }
        }

        void Subscribe()
        {
            if (m_Subscribed || mission == null) return;
            mission.StateChanged += OnStateChanged;
            mission.MissionFinished += OnMissionFinished;
            m_Subscribed = true;
        }

        void Unsubscribe()
        {
            if (!m_Subscribed) return;
            if (mission != null)
            {
                mission.StateChanged -= OnStateChanged;
                mission.MissionFinished -= OnMissionFinished;
            }
            m_Subscribed = false;
        }

        void OnStateChanged(MissionState state)
        {
            if (m_Phase == Phase.Starting && state == MissionState.Running)
            {
                m_RunningStep = m_Step;
                m_RunningTime = Time.fixedTimeAsDouble;
            }
        }

        void OnMissionFinished(MissionResult result)
        {
            if (m_Phase == Phase.Recording)
            {
                m_Finished = true;
                m_FinishOutcome = result.Outcome;
            }
        }

        [ContextMenu("Run restart determinism check")]
        void RunCheck()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning($"{LogTag} Enter Play mode first.");
                return;
            }
            if (m_Phase != Phase.Idle)
            {
                Debug.LogWarning($"{LogTag} A check is already running.");
                return;
            }
            if (mission == null) mission = GetComponent<MissionController>();
            if (mission == null) mission = FindFirstObjectByType<MissionController>();
            if (sim == null) sim = FindFirstObjectByType<SimControl>();
            if (mission == null || sim == null)
            {
                Debug.LogWarning($"{LogTag} FAIL: no MissionController or SimControl in the scene.");
                return;
            }
            var locations = Locations.SimLocations.Current;
            if (locations == null || locations.Spawns.Count == 0 || locations.Goals.Count == 0)
            {
                Debug.LogWarning($"{LogTag} FAIL: needs at least one spawn and one goal in SimLocations.");
                return;
            }
            if (mission.State != MissionState.Setup || mission.IsStarting)
            {
                Debug.LogWarning($"{LogTag} FAIL: mission controller is not in Setup (state {mission.State}).");
                return;
            }
            m_Spawn = locations.Spawns[0].id;
            m_Goal = locations.Goals[0].id;
            m_Scenario = MissionController.EmptyScenario;
            m_Seed = 42;
            m_RunIndex = 0;
            m_Runs[0] = null;
            m_Runs[1] = null;
            var subscriber = FindFirstObjectByType<DriveCommandSubscriber>();
            if (subscriber != null && subscriber.CommandsFresh)
                Debug.LogWarning($"{LogTag} /drive_cmd is being published; its commands would mix into the script. Stop the stack first.");
            Subscribe();
            m_Phase = Phase.BeginRun;
            Debug.Log($"{LogTag} Started ({m_Spawn} -> {m_Goal}, scenario {m_Scenario}, seed {m_Seed}).");
        }

        void FixedUpdate()
        {
            if (m_Phase == Phase.Idle) return;
            m_Step++;

            if (sim == null || mission == null)
            {
                Finish("FAIL: SimControl or MissionController destroyed");
                return;
            }

            switch (m_Phase)
            {
                case Phase.BeginRun:
                    BeginRun();
                    break;
                case Phase.Starting:
                    StepStarting();
                    break;
                case Phase.Recording:
                    StepRecording();
                    break;
            }
        }

        void BeginRun()
        {
            m_Current = new Run();
            m_RunningStep = -1;
            m_Finished = false;
            m_StartStep = m_Step;
            // The controller runs before this component (execution order), so it samples the fixed time on the next step.
            m_Current.gridWait = SensorGrid.StepsUntilGrid(Time.fixedTimeAsDouble + Time.fixedDeltaTime, Time.fixedDeltaTime);
            if (!mission.StartMission(m_Spawn, m_Goal, m_Scenario, m_Seed))
            {
                Finish($"FAIL: run {m_RunIndex + 1} start rejected ({mission.LastError ?? "see console"})");
                return;
            }
            m_Phase = Phase.Starting;
        }

        void StepStarting()
        {
            if (mission.State == MissionState.Running)
            {
                if (m_RunningStep < 0) m_RunningStep = m_Step;
                m_Current.startToRunningSteps = (int)(m_RunningStep - m_StartStep);
                m_Current.runningTime = m_RunningTime;
                var robot = sim.Robot;
                if (robot == null || robot.Root == null)
                {
                    Finish($"FAIL: run {m_RunIndex + 1} has no robot");
                    return;
                }
                m_BaseLink = robot.Root.transform;
                m_Phase = Phase.Recording;
                StepRecording(); // first sample on the first step after Running (script step 0)
                return;
            }
            if (!mission.IsStarting)
            {
                Finish($"FAIL: run {m_RunIndex + 1} start failed: {mission.LastError ?? "unknown"}");
                return;
            }
            if (m_Step - m_StartStep > StartTimeoutSteps)
            {
                CleanUpMission();
                Finish($"FAIL: run {m_RunIndex + 1} did not reach Running within {StartTimeoutSteps} steps");
            }
        }

        void StepRecording()
        {
            if (m_Finished)
            {
                m_Current.endedEarly = m_FinishOutcome.ToString();
                EndRun();
                return;
            }
            if (mission.State != MissionState.Running)
            {
                Finish($"FAIL: run {m_RunIndex + 1} left Running unexpectedly (state {mission.State})");
                return;
            }

            int scriptStep = m_Current.positions.Count;
            var robot = sim.Robot;
            foreach (var c in SimDeterminismProbe.Commands)
                if (c.step == scriptStep) robot.SetCommand(c.speed, c.steering);

            m_Current.positions.Add(m_BaseLink.position);
            m_Current.rotations.Add(m_BaseLink.rotation);

            if (m_Current.positions.Count >= SimDeterminismProbe.CommandSteps) EndRun();
        }

        void EndRun()
        {
            var robot = sim.Robot;
            if (robot != null) robot.SetCommand(0f, 0f);
            m_Runs[m_RunIndex] = m_Current;

            // Abort returns to Setup right away; after an early finish only ReturnToSetup applies.
            if (mission.State == MissionState.Running) mission.Abort();
            else mission.ReturnToSetup();
            if (mission.State != MissionState.Setup)
            {
                Finish($"FAIL: run {m_RunIndex + 1} could not return to Setup (state {mission.State})");
                return;
            }

            m_RunIndex++;
            if (m_RunIndex < 2)
            {
                m_Phase = Phase.BeginRun;
                return;
            }
            Finish(Compare(m_Runs[0], m_Runs[1]));
        }

        static string Compare(Run a, Run b)
        {
            if (a.endedEarly != null || b.endedEarly != null)
                Debug.LogWarning($"{LogTag} Mission finished early (run 1: {a.endedEarly ?? "no"}, run 2: {b.endedEarly ?? "no"}); recording was shortened.");
            string counts = $"start to Running {a.startToRunningSteps}/{b.startToRunningSteps} steps, grid wait {a.gridWait}/{b.gridWait}";
            if (a.gridWait < 0 || b.gridWait < 0)
                return $"FAIL: fixed time step never hits the 10 Hz grid ({counts})";
            int sa = a.startToRunningSteps - a.gridWait;
            int sb = b.startToRunningSteps - b.gridWait;
            if (sa != sb)
                return $"FAIL: grid-aligned reset to Running took {sa} steps in run 1 and {sb} steps in run 2 ({counts})";
            double fa = GridFraction(a.runningTime);
            double fb = GridFraction(b.runningTime);
            if (Math.Abs(fa - fb) > 1e-3)
                return $"FAIL: Running entered on different grid phases ({fa:F4} vs {fb:F4}, {counts})";
            if (a.positions.Count != b.positions.Count)
                return $"FAIL: recorded {a.positions.Count} steps in run 1 and {b.positions.Count} steps in run 2";
            if (a.positions.Count == 0) return "FAIL: nothing recorded";

            int firstDiff = -1;
            double maxDeviation = 0;
            for (int i = 0; i < a.positions.Count; i++)
            {
                double d = Deviation(a.positions[i], b.positions[i], a.rotations[i], b.rotations[i], out bool equal);
                if (d > maxDeviation) maxDeviation = d;
                if (!equal && firstDiff < 0) firstDiff = i;
            }
            if (firstDiff >= 0)
                return $"FAIL: trajectories differ, first at step {firstDiff} of {a.positions.Count}, max deviation {maxDeviation:G9}";
            return $"PASS: {a.positions.Count} steps identical bit for bit, {sa} steps from the grid-aligned reset to Running in both runs ({counts})";
        }

        static double GridFraction(double fixedTime)
        {
            double ticks = fixedTime * 10.0;
            return ticks - Math.Round(ticks);
        }

        // Stops a mission that is still starting or running (the start cannot be cancelled without Running, so only Abort applies).
        void CleanUpMission()
        {
            if (mission == null) return;
            if (mission.State == MissionState.Running) mission.Abort();
            else if (mission.State == MissionState.Finished) mission.ReturnToSetup();
        }

        // Exact comparison; the deviation is the largest absolute component difference (position m, quaternion units).
        static double Deviation(Vector3 pa, Vector3 pb, Quaternion ra, Quaternion rb, out bool equal)
        {
            equal = pa.x == pb.x && pa.y == pb.y && pa.z == pb.z
                    && ra.x == rb.x && ra.y == rb.y && ra.z == rb.z && ra.w == rb.w;
            double d = Math.Abs((double)pa.x - pb.x);
            d = Math.Max(d, Math.Abs((double)pa.y - pb.y));
            d = Math.Max(d, Math.Abs((double)pa.z - pb.z));
            d = Math.Max(d, Math.Abs((double)ra.x - rb.x));
            d = Math.Max(d, Math.Abs((double)ra.y - rb.y));
            d = Math.Max(d, Math.Abs((double)ra.z - rb.z));
            d = Math.Max(d, Math.Abs((double)ra.w - rb.w));
            return d;
        }

        void Finish(string message)
        {
            m_Phase = Phase.Idle;
            var robot = sim != null ? sim.Robot : null;
            if (robot != null) robot.SetCommand(0f, 0f);
            if (mission != null && mission.State == MissionState.Running) mission.Abort();
            string text = $"{LogTag} {message}";
            if (message.StartsWith("PASS")) Debug.Log(text);
            else Debug.LogError(text);
        }
    }
}
