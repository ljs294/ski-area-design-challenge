using System;
using Unity.Profiling;

namespace MountainPlanner.App
{
    /// <summary>The steps of the viewer's frame that <see cref="FrameSteps"/> times, in the order they run.</summary>
    public enum FrameStep
    {
        Tools, BuiltWork, Hovers, SnowSync, Clock, Weather, Hud,
        Ride, Skiers, Groomers, Lights, Chairs, Layers, Labels,
    }

    /// <summary>
    /// The main thread's time in each step of the viewer's Update and LateUpdate (task 4.36, the game audit): one
    /// profiler marker a step, <c>MountainPlanner.Frame.&lt;step&gt;</c>, so the Profiler shows them and the benchmark
    /// can write each one's mean and worst time. <see cref="Begin"/> opens a step, <see cref="Next"/> closes it and
    /// opens another, <see cref="End"/> closes the last: one line between the frame's existing lines. A release player
    /// compiles the markers out, and <see cref="Summarise"/> then returns nothing. Allocates only in
    /// <see cref="StartRecording"/> and <see cref="Summarise"/>.
    /// </summary>
    public static class FrameSteps
    {
        static readonly string[] Names = Enum.GetNames(typeof(FrameStep));
        static readonly ProfilerMarker[] Markers = CreateMarkers();
        static ProfilerRecorder[] s_recorders;
        static readonly long[] Sum = new long[Names.Length], Most = new long[Names.Length];
        static int s_frames, s_open = -1;

        [Serializable]
        public struct StepTime
        {
            public string name;
            public float meanMs, maxMs;
        }

        static ProfilerMarker[] CreateMarkers()
        {
            var markers = new ProfilerMarker[Names.Length];
            for (int i = 0; i < markers.Length; i++) markers[i] = new ProfilerMarker("MountainPlanner.Frame." + Names[i]);
            return markers;
        }

        public static void Begin(FrameStep step)
        {
            if (s_open >= 0) Markers[s_open].End();   // a step that threw last frame never reached its End
            s_open = (int)step;
            Markers[s_open].Begin();
        }

        public static void Next(FrameStep step)
        {
            End();
            Begin(step);
        }

        public static void End()
        {
            if (s_open < 0) return;
            Markers[s_open].End();
            s_open = -1;
        }

        /// <summary>Starts (or restarts) the per-step sums; the benchmark calls it as its measured laps begin.</summary>
        public static void StartRecording()
        {
            if (s_recorders == null)
            {
                s_recorders = new ProfilerRecorder[Names.Length];
                for (int i = 0; i < s_recorders.Length; i++) s_recorders[i] = ProfilerRecorder.StartNew(Markers[i]);
            }
            Array.Clear(Sum, 0, Sum.Length);
            Array.Clear(Most, 0, Most.Length);
            s_frames = 0;
        }

        /// <summary>Adds the last frame's step times; once a measured frame.</summary>
        public static void Sample()
        {
            if (s_recorders == null) return;
            s_frames++;
            for (int i = 0; i < s_recorders.Length; i++)
            {
                if (!s_recorders[i].Valid) continue;
                long ns = s_recorders[i].LastValue;
                Sum[i] += ns;
                if (ns > Most[i]) Most[i] = ns;
            }
        }

        /// <summary>Each step's mean and worst time over the sampled frames; empty where the player records no markers.</summary>
        public static StepTime[] Summarise()
        {
            if (s_recorders == null || s_frames == 0 || !s_recorders[0].Valid) return Array.Empty<StepTime>();
            long any = 0;
            foreach (long sum in Sum) any += sum;
            if (any == 0) return Array.Empty<StepTime>();
            var steps = new StepTime[Names.Length];
            for (int i = 0; i < steps.Length; i++)
                steps[i] = new StepTime { name = Names[i], meanMs = (float)(Sum[i] / (double)s_frames / 1e6), maxMs = Most[i] / 1e6f };
            return steps;
        }
    }
}
